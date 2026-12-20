using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using MiniJSON;
using EngineCard = SabberStoneCore.Model.Card;

public enum ArenaDraftCurve { Aggro, Midrange, Control }

public sealed record LegendaryGroupSynergy
{
    public IReadOnlyList<Race> Races { get; }
    public IReadOnlyList<string> Keywords { get; }
    public CardType? CardType { get; }
    public ArenaDraftCurve Curve { get; }

    internal LegendaryGroupSynergy(IEnumerable<Race> races, IEnumerable<string> keywords, CardType? cardType, ArenaDraftCurve curve)
    {
        Races = Array.AsReadOnly(races.ToArray());
        Keywords = Array.AsReadOnly(keywords.ToArray());
        CardType = cardType;
        Curve = curve;
    }
}

public sealed record LegendaryGroup
{
    public string Legendary { get; }
    public string Hero { get; }
    public string Theme { get; }
    public IReadOnlyList<string> Cards { get; }
    public LegendaryGroupSynergy Synergy { get; }

    internal LegendaryGroup(string legendary, string hero, string theme, IEnumerable<string> cards, LegendaryGroupSynergy synergy)
    {
        Legendary = legendary;
        Hero = hero;
        Theme = theme;
        Cards = Array.AsReadOnly(cards.ToArray());
        Synergy = synergy;
    }
}

// Versioned inputs and stable integer draws keep every offer reproducible across runtimes and save reloads.
public sealed class DraftRules
{
    public const int CurrentVersion = 3;
    // Keep the v2 random streams. A new support preference changes only decisions it influences.
    internal int SeedVersion => Version == 3 ? 2 : Version;
    private static readonly Lazy<DraftRules> packages = new Lazy<DraftRules>(() => new DraftRules(2));
    public static DraftRules Arena(int version = CurrentVersion) => version == CurrentVersion ? arena.Value : version == 2 ? packages.Value : version == 1 ? legacy.Value
        : throw new InvalidOperationException("Unknown Arena rules version.");
    private static readonly Lazy<DraftRules> arena = new Lazy<DraftRules>(() => new DraftRules(CurrentVersion));
    private static readonly Lazy<DraftRules> legacy = new Lazy<DraftRules>(() => new DraftRules(1));
    private static readonly Lazy<DraftRules> underground = new Lazy<DraftRules>(() => new DraftRules(CurrentVersion, mode: ArenaMode.Underground));
    private static readonly Lazy<DraftRules> regular = new Lazy<DraftRules>(() => new DraftRules(CurrentVersion, mode: ArenaMode.Regular));
    // Classic 2014 Arena: its own table (the "classic" section), VAN_ pool, no packages and no nudge. One table serves every
    // rules version: the versioned v1-v3 differences (package size, nudge) are all Regular/Legacy-only.
    private static readonly Lazy<DraftRules> classicRules = new Lazy<DraftRules>(() => new DraftRules(CurrentVersion, mode: ArenaMode.Classic));

    public static DraftRules For(ArenaMode mode, int version = CurrentVersion)
    {
        switch (mode)
        {
            case ArenaMode.Regular when version == CurrentVersion: return regular.Value;
            case ArenaMode.Classic when version >= 1 && version <= CurrentVersion: return classicRules.Value;
            case ArenaMode.Legacy: return Arena(version);
            case ArenaMode.Underground when version == CurrentVersion: return underground.Value;
            default: throw new InvalidOperationException("Unknown Arena mode or rules version.");
        }
    }
    public int Version { get; }
    public int EntryGold { get; }
    public int DeckSize { get; }
    public int OfferSize { get; }
    public int MaxWins { get; }
    public int MaxLosses { get; }
    public int ClassWeight { get; }
    public int LegendaryPackageSize { get; }
    // The synergy nudge (#504): the chance one offer card is drawn from the cards that fit the deck's build, decaying
    // from the early to the late slots. Legacy v1 rules expose no chance, so they can never nudge.
    public int SynergyEarlyChance => nudgeOn ? synergyEarly : 0;
    public int SynergyLateChance => nudgeOn ? synergyLate : 0;
    public int SynergyEmergentThreshold { get; }
    public int SynergyCopyDecayPercent { get; }
    public int MaxSlot => DeckSize - LegendaryPackageSize;
    private readonly string[] heroes;
    private readonly KeyValuePair<Rarity, int>[] rarities;
    private readonly HashSet<string> denyIds;
    private readonly int[][] rewards;
    private readonly int synergyEarly, synergyLate, beastCoverageChance;
    private readonly bool nudgeOn;
    private readonly ArenaMode mode;
    private readonly bool focusedSupport;
    // Built on the first offer only: reading the rules (View with no run, validation) never touches the card pool.
    private readonly Lazy<EngineCard[]> pool;
    private readonly Lazy<IReadOnlyDictionary<string, LegendaryGroup>> staticGroups;
    private IReadOnlyDictionary<string, string[]> previousPackages;
    private readonly Lazy<IReadOnlyDictionary<string, LegendaryGroup>> legendaryGroups;

    // Tests only: the same rules over a fixed card list (a tiny pool exercises the offer fallback). synergyNudge: false
    // gives the same rules with the nudge switched off, the controlled baseline the statistical tests compare against.
    internal static DraftRules WithPool(IEnumerable<EngineCard> cards, int version = 1, bool synergyNudge = true, ArenaMode mode = ArenaMode.Legacy) =>
        new DraftRules(version, cards.ToArray(), synergyNudge, mode: mode);
    // Paired balance samples compare offer policies while holding the current curated groups fixed.
    internal static DraftRules WithoutFocusedSupport() => new DraftRules(CurrentVersion, focusedSupport: false);
    // Called once with a message when an offer had to fall back (the plugin logs it); never throws.
    internal static Action<string> FallbackLog;
    internal static bool fallbackLogged;
    // Tests only: called with the offer position a fired synergy nudge placed its card at.
    internal static Action<int> NudgeTrace = null;

    private DraftRules(int version, EngineCard[] poolOverride = null, bool synergyNudge = true, bool focusedSupport = true, ArenaMode mode = ArenaMode.Legacy)
    {
        Version = version;
        this.mode = mode;
        nudgeOn = version >= 2 && synergyNudge && mode != ArenaMode.Classic;
        this.focusedSupport = version >= 3 && focusedSupport;
        using (var stream = typeof(DraftRules).Assembly.GetManifestResourceStream("SoloStone.Arena.arena-rules-v1.json"))
        {
            var root = EmbeddedJson.Object(EmbeddedJson.Read(stream));
            if (Required(root, "version") != CurrentVersion) throw new InvalidOperationException("Invalid Arena rules version.");
            // Regular and Classic carry their own section; Legacy reads the root table (which holds every key it needs).
            var run = mode == ArenaMode.Legacy ? root : EmbeddedJson.Object(root[mode.ToString().ToLowerInvariant()]);
            EntryGold = Required(run, "entryGold");
            DeckSize = Required(root, "deckSize"); OfferSize = Required(root, "offerSize");
            MaxWins = Required(run, "maxWins"); MaxLosses = Required(run, "maxLosses");
            ClassWeight = Required(mode == ArenaMode.Classic ? run : root, "classWeight");
            // Classic 2014 has no companion packages and no first-pick legendary; every rarity (legendary included) rolls its weight.
            LegendaryPackageSize = mode == ArenaMode.Classic || version == 1 ? 0 : Required(root, "legendaryPackageSize");
            var nudge = root.TryGetValue("synergyNudge", out object nudgeValue) && nudgeValue is JsonNode nudgeRow ? nudgeRow : null;
            if (nudge == null) throw new InvalidOperationException("Missing Arena rule: synergyNudge.");
            synergyEarly = Required(nudge, "earlyChance");
            beastCoverageChance = Required(nudge, "beastCoverageChance");
            synergyLate = Required(nudge, "lateChance");
            SynergyEmergentThreshold = Required(nudge, "emergentThreshold");
            SynergyCopyDecayPercent = Required(nudge, "copyDecayPercent");
            heroes = EmbeddedJson.Array((mode == ArenaMode.Classic ? run : root)["heroes"]).Cast<string>().ToArray();
            denyIds = new HashSet<string>(EmbeddedJson.Array((mode == ArenaMode.Classic ? run : root)["denyIds"]).Cast<string>(), StringComparer.Ordinal);
            rarities = EmbeddedJson.Array((mode == ArenaMode.Classic ? run : root)["rarities"]).Select(value => {
                var row = EmbeddedJson.Object(value);
                return new KeyValuePair<Rarity, int>((Rarity)Enum.Parse(typeof(Rarity), EmbeddedJson.Text(row, "rarity")), Required(row, "weight"));
            }).ToArray();
            rewards = EmbeddedJson.Array(run["rewards"]).Select((value, index) => {
                var row = EmbeddedJson.Object(value);
                if (Required(row, "wins") != index) throw new InvalidOperationException("Invalid Arena reward order.");
                return new[] { Required(row, "packs"), Required(row, "gold"), Required(row, "dust") };
            }).ToArray();
        }
        if (EntryGold <= 0 || DeckSize <= 0 || OfferSize < 2 || MaxWins <= 0 || MaxLosses <= 0
            || LegendaryPackageSize >= DeckSize || version >= 2 && LegendaryPackageSize != 3 && mode != ArenaMode.Classic
            || ClassWeight <= 0 || heroes.Distinct().Count() != heroes.Length || heroes.Length < OfferSize
            || rarities.Length == 0 || rarities.Any(row => row.Value <= 0 || row.Key == Rarity.LEGENDARY && mode != ArenaMode.Classic)
            || rewards.Length != MaxWins + 1 || rewards.Any(row => row.Any(value => value < 0))
            || beastCoverageChance < 0 || beastCoverageChance > 100 || synergyEarly < 0 || synergyEarly > 100 || synergyLate < 0 || synergyLate > synergyEarly
            || SynergyEmergentThreshold < 1 || SynergyCopyDecayPercent < 1 || SynergyCopyDecayPercent > 100)
            throw new InvalidOperationException("Invalid Arena rules.");
        var activeCards = new Lazy<EngineCard[]>(() => poolOverride ?? (mode == ArenaMode.Classic
            ? LocalDecks.ClassicCards.Value
            : LocalCardCatalog.ActivePoolIds().Select(Cards.FromId).Where(LocalCardCatalog.IsStandard).ToArray()));
        pool = new Lazy<EngineCard[]>(() => poolOverride ?? activeCards.Value.Where(Eligible)
            .OrderBy(card => card.Id, StringComparer.Ordinal).ToArray());
        staticGroups = new Lazy<IReadOnlyDictionary<string, LegendaryGroup>>(() => LegendaryPackageSize == 0
            ? new Dictionary<string, LegendaryGroup>() : LoadLegendaryGroups());
        legendaryGroups = new Lazy<IReadOnlyDictionary<string, LegendaryGroup>>(() =>
            EligibleGroups(Version >= 3 ? activeCards.Value : Array.Empty<EngineCard>()));
    }

    // Keep the five original v2 groups available for saved packages and reproducible v2 offers.
    private IReadOnlyDictionary<string, LegendaryGroup> LoadLegendaryGroups()
    {
        using var stream = typeof(DraftRules).Assembly.GetManifestResourceStream("SoloStone.Arena.legendary-groups-v1.json")
            ?? throw new InvalidOperationException("Missing Arena legendary groups.");
        var root = EmbeddedJson.Object(EmbeddedJson.Read(stream));
        if (Required(root, "version") != 1 || Required(root, "packageSize") != LegendaryPackageSize)
            throw new InvalidOperationException("Invalid Arena legendary groups version or size.");

        previousPackages = EmbeddedJson.Object(root["previousPackages"]).ToDictionary(
            pair => pair.Key, pair => EmbeddedJson.Array(pair.Value).Cast<string>().ToArray(), StringComparer.Ordinal);
        var groups = new Dictionary<string, LegendaryGroup>(StringComparer.Ordinal);
        var v2Replacements = Version == 2 ? EmbeddedJson.Object(root["v2Replacements"]) : null;
        foreach (var value in EmbeddedJson.Array(root["groups"]))
        {
            var row = EmbeddedJson.Object(value);
            string legendary = EmbeddedJson.Text(row, "legendary");
            if (v2Replacements != null && v2Replacements.TryGetValue(legendary, out var replacement))
            {
                row = EmbeddedJson.Object(replacement);
                legendary = EmbeddedJson.Text(row, "legendary");
            }
            string hero = EmbeddedJson.Text(row, "hero");
            string theme = EmbeddedJson.Text(row, "theme");
            var supports = EmbeddedJson.Array(row["cards"]).Cast<string>().ToList();
            if (Version == 2 && previousPackages.TryGetValue(legendary, out var historical))
                supports = historical.ToList();
            if (!ArenaRun.ValidOffer(new List<string> { legendary }, 1) || groups.ContainsKey(legendary)
                || !ArenaRun.ValidOffer(supports, LegendaryPackageSize) || supports.Contains(legendary)
                || hero != null && !heroes.Contains(hero) || string.IsNullOrWhiteSpace(theme))
                throw new InvalidOperationException("Invalid Arena legendary group: " + legendary);

            var synergy = EmbeddedJson.Object(row["synergy"]);
            string type = EmbeddedJson.Text(synergy, "cardType");
            var traits = new LegendaryGroupSynergy(
                EmbeddedJson.Array(synergy["races"]).Cast<string>().Select(race => (Race)Enum.Parse(typeof(Race), race)),
                EmbeddedJson.Array(synergy["keywords"]).Cast<string>(),
                type == "ANY" ? (CardType?)null : (CardType)Enum.Parse(typeof(CardType), type),
                (ArenaDraftCurve)Enum.Parse(typeof(ArenaDraftCurve), EmbeddedJson.Text(synergy, "curve"), true));

            groups.Add(legendary, new LegendaryGroup(legendary, hero, theme, supports, traits));
        }
        return groups;
    }

    private IReadOnlyDictionary<string, LegendaryGroup> EligibleGroups(EngineCard[] activeCards)
    {
        var groups = new Dictionary<string, LegendaryGroup>(StringComparer.Ordinal);
        if (staticGroups.Value.Count == 0) return groups;
        var eligible = Pool.ToDictionary(card => card.Id, StringComparer.Ordinal);
        var quests = activeCards.Where(EligiblePackageLeader).ToDictionary(card => card.Id, StringComparer.Ordinal);
        foreach (var group in staticGroups.Value.Values)
        {
            // A card can rotate or lose eligibility. Drop the whole group from new offers.
            if ((!eligible.TryGetValue(group.Legendary, out var leader) && !quests.TryGetValue(group.Legendary, out leader))
                || leader.Rarity != Rarity.LEGENDARY
                || group.Cards.Any(id => !eligible.TryGetValue(id, out var card) || card.Rarity == Rarity.LEGENDARY || !Eligible(card))) continue;
            var cards = new[] { leader }.Concat(group.Cards.Select(id => eligible[id])).ToArray();
            if (group.Hero == null ? cards.Any(card => WeightFor(card) != 1) : !LegalGroup(cards, group.Hero)) continue;
            groups.Add(group.Legendary, group);
        }
        return groups;
    }

    private static bool LegalGroup(EngineCard[] cards, string hero) =>
        cards.All(card => LocalDecks.IsAllowedInDeck(card, LocalDecks.HeroClass(hero)))
        && (hero != "HERO_11" || LocalDecks.RuneCounts(cards).Sum() <= 3);

    public IEnumerable<LegendaryGroup> LegendaryGroups => legendaryGroups.Value.Values;
    public LegendaryGroup GroupFor(string legendary) => legendaryGroups.Value.TryGetValue(legendary, out var group) ? group : null;
    public IReadOnlyList<string> PackageFor(string legendary) => GroupFor(legendary)?.Cards ?? Array.Empty<string>();
    // Validate saved packages against their versioned table even after cards rotate out of the live pool.
    internal bool MatchesStaticPackage(string legendary, string hero, IReadOnlyList<string> cards) =>
        cards != null && staticGroups.Value.TryGetValue(legendary, out var group)
        && (group.Hero == null || group.Hero == hero)
        && (cards.SequenceEqual(group.Cards, StringComparer.Ordinal)
            || previousPackages.TryGetValue(legendary, out var previous) && cards.SequenceEqual(previous, StringComparer.Ordinal));

    private static int Required(JsonNode row, string key) =>
        EmbeddedJson.Integer(row, key) ?? throw new InvalidOperationException("Missing Arena rule: " + key);

    public bool Eligible(EngineCard card)
    {
        // #481: random draft and loot pools exclude every banned group, including Quests.
        if (SabberStoneCore.Model.GenerationBans.DraftExcluded(card)) return false;
        if (mode == ArenaMode.Classic)
            return card != null && card.Collectible && card.Id.StartsWith("VAN_", StringComparison.Ordinal) && !denyIds.Contains(card.Id);
        return EligibleArenaCard(card);
    }

    private bool EligiblePackageLeader(EngineCard card) =>
        GenerationBans.CuratedQuestAllowed(card) && EligibleArenaCard(card);

    private bool EligibleArenaCard(EngineCard card)
    {
        if (card == null || !card.Collectible || !card.Implemented || denyIds.Contains(card.Id)
            || LocalDecks.FabledBundle(card.Id).Count != 0 || LocalDecks.IsFabledCompanion(card.Id)
            || card[(GameTag)2931] > 0 || card[(GameTag)997] > 0 || card[(GameTag)1048] > 0) return false;
#if ENGINE_SOURCE
        if (SabberStoneCore.Actions.DeckbuildingRules.HasSideboard(card.Id)) return false;
#endif
        string text = card.Text ?? "";
        // Printed deck conditions have no single engine tag (highlander, parity, starting-deck replacements).
        string plain = System.Text.RegularExpressions.Regex.Replace(
            System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", ""), @"[\s_]+", " ").ToLowerInvariant();
        if (plain.Contains("your deck has") || plain.Contains("your deck contains") || plain.Contains("your deck had")
            || plain.Contains("your starting deck") || plain.Contains("start of game:") || plain.Contains("start of game,")
            || plain.Contains("you started the game with") || plain.Contains("whizbang")) return false;
        return card.Cost <= 10 || !string.IsNullOrWhiteSpace(text);
    }

    // Build-around keywords the emergent counter can fire on. Generic lines (Battlecry, Taunt, Rush, Quest) never
    // trigger it on their own; a Pick-1 group that names them still steers toward them through its own synergy.
    private static readonly string[] EmergentKeywords =
    {
        "Deathrattle", "Discover", "Divine Shield", "Lifesteal", "Reborn", "Freeze", "Spell Damage", "Choose",
        "Combo", "Outcast", "Imbue", "Kindred", "Poisonous", "Stealth", "Windfury", "Elusive", "Dormant",
        "Rewind", "Prepare", "Charge"
    };

    // The specific tribes a card carries (single or dual race). INVALID (no tribe) and ALL (counts as every tribe)
    // name no build of their own, so neither is counted or nudged toward.
    internal static IEnumerable<Race> CardRaces(EngineCard card) =>
        card.Races.Where(race => race != Race.INVALID && race != Race.ALL);

    // Shared keyword check for the offer nudge and the draft bot's scoring. The curated file splits "Choose One" into
    // two tokens. Tags identify the mechanic and referenced tags identify effects that interact with it.
    internal static bool HasKeyword(EngineCard card, string cardText, string keyword)
    {
        const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        if (keyword.Equals("One", StringComparison.OrdinalIgnoreCase)) return false;
        if (keyword.Equals("Choose", StringComparison.OrdinalIgnoreCase)) keyword = "Choose One";
        string tagName = keyword.Equals("Spell Damage", StringComparison.OrdinalIgnoreCase)
            ? nameof(GameTag.SPELLPOWER) : keyword.Replace(' ', '_');
        if (Enum.TryParse(tagName, true, out GameTag tag)
            && (card[tag] > 0 || card.RefTags.TryGetValue(tag, out int reference) && reference > 0)) return true;
        if (string.IsNullOrWhiteSpace(cardText)) return false;

        // Some cards reference Choose One in bold without a ref tag. Plain "choose one" is also an instruction.
        if (tag == GameTag.CHOOSE_ONE)
            return Regex.Matches(cardText, @"<b>(.*?)</b>", options | RegexOptions.Singleline).Cast<Match>()
                .Any(match => Regex.IsMatch(PlainText(match.Groups[1].Value), @"\bChoose One\b", options));

        string plural = keyword.ToUpperInvariant() switch
        {
            "BATTLECRY" => "Battlecries",
            "COMBO" => "Combos",
            "DEATHRATTLE" => "Deathrattles",
            "DIVINE SHIELD" => "Divine Shields",
            "SECRET" => "Secrets",
            _ => null
        };
        string pattern = Regex.Escape(keyword);
        if (plural != null) pattern = "(?:" + pattern + "|" + Regex.Escape(plural) + ")";
        return Regex.IsMatch(PlainText(cardText), @"\b" + pattern + @"\b", options);

        static string PlainText(string text) => Regex.Replace(Regex.Replace(text, "<[^>]+>", ""), @"[\s_]+", " ");
    }

    internal IReadOnlyList<EngineCard> Pool => pool.Value;
    public IReadOnlyList<string> Heroes => heroes;
    public IReadOnlyList<string> HeroOffers(long seed) => Draw(heroes.ToList(), seed, 0);

    private static EngineCard KnownCard(string id) { try { return Cards.FromId(id); } catch (KeyNotFoundException) { return null; } }

    public IReadOnlyList<string> Offers(long seed, int slot, string hero, IEnumerable<string> deck)
    {
        var ids = deck.ToArray();
        if (!heroes.Contains(hero) || slot < 1 || slot > MaxSlot || ids.Length != (slot == 1 ? 0 : slot - 1 + LegendaryPackageSize))
            throw new InvalidOperationException("Invalid draft slot or hero.");
        return DrawOffers(seed, slot, hero, ids, ids, ids.FirstOrDefault(), ids.Skip(1 + LegendaryPackageSize));
    }

    // Use all picks to keep every combination of the reserve and active deck rune-compatible.
    internal IReadOnlyList<string> RedraftOffers(ArenaRun run)
    {
        if (mode != ArenaMode.Underground || run.Phase != ArenaPhase.Redrafting)
            throw new InvalidOperationException("No redraft is in progress.");
        var playable = run.Deck.Concat(run.CurrentRedraft().Select(copy => copy.Id)).ToArray();
        string leader = run.Picks[0].Offers[run.Picks[0].Index];
        long stream = StableSeed.Derive(run.Seed, 701, run.RedraftPicks.Count);
        return DrawOffers(stream, MaxSlot, run.Hero, run.DraftPool(), playable, playable.Contains(leader) ? leader : null, playable);
    }

    private IReadOnlyList<string> DrawOffers(long seed, int slot, string hero, IEnumerable<string> runePool,
        string[] ids, string leader, IEnumerable<string> emergent)
    {
        int decision = StableSeed.Derive(seed, SeedVersion, slot, Hash(hero), Hash(string.Join("|", ids)));
        if (slot == 1 && LegendaryPackageSize > 0) return GroupOffers(hero, decision);
        var heroClass = LocalDecks.HeroClass(hero);
        // Runes matter for Death Knight only; a drafted card a later card-data update no longer knows adds none instead of throwing.
        var runes = hero == "HERO_11" ? LocalDecks.RuneCounts(runePool.Select(KnownCard).Where(card => card != null)) : new int[3];
        var allowed = pool.Value.Where(card => LocalDecks.IsAllowedInDeck(card, heroClass)
            && (LegendaryPackageSize == 0 || card.Rarity != Rarity.LEGENDARY)
            && (hero != "HERO_11" || Enumerable.Range(0, 3).Sum(i => Math.Max(runes[i], card[(GameTag)(2196 + i)])) <= 3)).ToArray();
        Rarity rarity = Rarity.LEGENDARY;
        if (slot != 1 || mode == ArenaMode.Classic)
        {
            int roll = StableSeed.Index(decision, rarities.Sum(row => row.Value));
            foreach (var row in rarities) { roll -= row.Value; if (roll < 0) { rarity = row.Key; break; } }
        }
        var candidates = allowed.Where(card => card.Rarity == rarity || rarity == Rarity.COMMON && card.Rarity == Rarity.FREE).ToList();
        if (candidates.Count < OfferSize) candidates = Fallback(allowed, rarity, slot);
        var result = new List<string>();
        var nudged = SynergyPick(decision, slot, ids, leader, emergent, candidates, out int nudgePosition);
        for (int i = 0; i < OfferSize - (nudged == null ? 0 : 1); i++)
        {
            int roll = StableSeed.Index(StableSeed.Derive(decision, i), candidates.Sum(WeightFor));
            var chosen = candidates[0];
            foreach (var card in candidates) { roll -= WeightFor(card); if (roll < 0) { chosen = card; break; } }
            result.Add(chosen.Id); candidates.Remove(chosen);
        }
        if (nudged != null)
        {
            result.Insert(nudgePosition, nudged.Id);
            NudgeTrace?.Invoke(nudgePosition);
        }
        return result.AsReadOnly();
    }

    // Esho itself is no longer in the deck when its Battlecry checks the remaining minions.
    internal static bool FitsEsho(EngineCard c) => c.Type != CardType.MINION || c.IsRace(Race.ELEMENTAL);

    // Direct enablers outrank related cards. Null keeps the generic profile for flexible packages.
    // These are draft-time estimates. Generated cards and in-game buffs may also advance a quest.
    internal static Func<EngineCard, int> Support(string leader, IEnumerable<EngineCard> deck)
    {
        switch (leader)
        {
            case "CORE_OG_044":
                return c => c.ChooseOne ? 3 : HasKeyword(c, c.Text ?? "", "Choose") ? 1 : 0;
            case "TLC_836":
                return c => c.Cost == 1 && (c.Type == CardType.MINION || c.Type == CardType.SPELL) ? 3 : 0;
            case "CAP_106":
                return c => (c.Text ?? "").Contains("Cannoneer") ? 3 : CardRaces(c).Contains(Race.PIRATE) ? 1 : 0;
            case "TLC_426":
                return c => c.IsRace(Race.MURLOC) ? 3 : (c.Text ?? "").Contains("Murloc") ? 1 : 0;
            case "TLC_830":
                // One copy often stays in the deck all game. Aim for two ways to draw each rung.
                var counts = new Dictionary<int, int> { [1] = 0, [3] = 0, [5] = 0, [7] = 0 };
                foreach (var card in deck.Where(c => c.IsRace(Race.BEAST)))
                    if (counts.ContainsKey(card.ATK)) counts[card.ATK]++;
                return c => !c.IsRace(Race.BEAST) ? 0
                    : counts.TryGetValue(c.ATK, out int copies) ? Math.Max(1, 3 - copies) : 0;
            case "TLC_110":
                // If the player pivots, stop reserving a compatible choice.
                var otherCards = deck.ToList();
                int eshoIndex = otherCards.FindIndex(c => c.Id == leader);
                if (eshoIndex >= 0) otherCards.RemoveAt(eshoIndex);
                if (otherCards.Any(c => !FitsEsho(c))) return c => 0;
                return c => c.IsRace(Race.ELEMENTAL) ? 3 : FitsEsho(c) ? 1 : 0;
            case "TLC_229":
                var seen = new HashSet<Race>(deck.Where(c => c.Type == CardType.MINION).SelectMany(CardRaces));
                return c => c.Type == CardType.MINION && (c.IsRace(Race.ALL) || CardRaces(c).Any(r => !seen.Contains(r))) ? 3 : 0;
            case "CATA_458":
            case "CORE_EX1_012":
                return c => c.Type == CardType.SPELL && (c.Text ?? "").Contains("$")
                    && c.Text.IndexOf("damage", StringComparison.OrdinalIgnoreCase) >= 0 ? 3 : 0;
            default:
                return null;
        }
    }

    // The synergy nudge (#504): on slots 2..MaxSlot one offer card can be drawn from the cards that fit the deck's
    // build instead of the plain rarity roll. The build is the Pick-1 legendary group's synergy plus the races and
    // build-around keywords the post-package picks have already stacked. It fires with a chance decaying from
    // SynergyEarlyChance at slot 2 to SynergyLateChance at MaxSlot; on a fire it removes its pick from candidates and
    // reports the offer position to insert it at, otherwise it returns null and the offer draws as before.
    private EngineCard SynergyPick(int decision, int slot, string[] ids, string leader, IEnumerable<string> emergent,
        List<EngineCard> candidates, out int position)
    {
        position = -1;
        if (slot < 2 || LegendaryPackageSize <= 0 || SynergyEarlyChance <= 0) return null;
        var activeRaces = new List<Race>();
        var activeKeywords = new List<string>();
        CardType? activeCardType = null;
        var support = focusedSupport && leader != null
            ? Support(leader, ids.Select(KnownCard).Where(c => c != null)) : null;
        // Pick-1 anchor: what the curated group of the deck's legendary builds around. Minions never pass as the card
        // type — a minion bias would drag every offer against the draft curve.
        if (support == null && leader != null && staticGroups.Value.TryGetValue(leader, out var group))
        {
            activeRaces.AddRange(group.Synergy.Races.Where(race => race != Race.INVALID && race != Race.ALL));
            activeKeywords.AddRange(group.Synergy.Keywords.Where(keyword => keyword != "One"));
            activeCardType = group.Synergy.CardType == CardType.SPELL || group.Synergy.CardType == CardType.WEAPON ? group.Synergy.CardType : null;
        }
        // Emergent synergies: a race or build-around keyword the drafted cards already carry SynergyEmergentThreshold
        // times joins the profile too.
        var raceCounts = new Dictionary<Race, int>();
        var keywordCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var card in emergent.Select(KnownCard).Where(card => card != null))
        {
            foreach (var race in CardRaces(card)) raceCounts[race] = raceCounts.TryGetValue(race, out int races) ? races + 1 : 1;
            string cardText = card.Text ?? "";
            foreach (var keyword in EmergentKeywords)
                if (HasKeyword(card, cardText, keyword)) keywordCounts[keyword] = keywordCounts.TryGetValue(keyword, out int seen) ? seen + 1 : 1;
        }
        foreach (var pair in raceCounts)
            if (pair.Value >= SynergyEmergentThreshold && !activeRaces.Contains(pair.Key)) activeRaces.Add(pair.Key);
        foreach (var pair in keywordCounts)
            if (pair.Value >= SynergyEmergentThreshold && !activeKeywords.Contains(pair.Key)) activeKeywords.Add(pair.Key);
        if (support == null && activeRaces.Count == 0 && activeKeywords.Count == 0 && !activeCardType.HasValue) return null;
        int span = Math.Max(1, MaxSlot - 2);
        int chance = SynergyEarlyChance - (SynergyEarlyChance - SynergyLateChance) * (slot - 2) / span;
        int nudgeSeed = StableSeed.Derive(decision, 0x53594E /* SYN */);
        // Preserve the rarity roll and two ordinary slots. While the Esho package is intact,
        // always leave a legal way to keep it intact. The other slots still allow a pivot.
        bool esho = support != null && leader == "TLC_110" && candidates.Any(c => support(c) > 0);
        bool ladder = support != null && leader == "TLC_830" && candidates.Any(c => support(c) >= 2);
        if (ladder) chance = Math.Max(chance, beastCoverageChance);
        if (!esho && StableSeed.Index(nudgeSeed, 100) >= chance) return null;
        int best = ladder ? candidates.Max(support) : 0;
        var synergyCandidates = candidates.Where(card => esho ? FitsEsho(card) : ladder ? support(card) == best :
            (support != null && support(card) > 0) || CardRaces(card).Any(activeRaces.Contains)
            || activeKeywords.Any(keyword => HasKeyword(card, card.Text ?? "", keyword))
            || activeCardType.HasValue && card.Type == activeCardType.Value).ToList();
        if (synergyCandidates.Count == 0) return null;
        // Copies already drafted soften the pull toward another one: decay per existing copy, never a hard cap.
        var copyCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string id in ids) copyCounts[id] = copyCounts.TryGetValue(id, out int copies) ? copies + 1 : 1;
        int total = 0;
        var weights = new int[synergyCandidates.Count];
        for (int i = 0; i < synergyCandidates.Count; i++)
        {
            int weight = WeightFor(synergyCandidates[i]) * 100;
            if (support != null && support(synergyCandidates[i]) == 3) weight *= 4;
            copyCounts.TryGetValue(synergyCandidates[i].Id, out int count);
            for (int k = 0; k < count; k++) weight = Math.Max(1, weight * SynergyCopyDecayPercent / 100);
            weights[i] = weight; total += weight;
        }
        int roll = StableSeed.Index(StableSeed.Derive(nudgeSeed, 1), total);
        var chosenCard = synergyCandidates[0];
        for (int i = 0; i < synergyCandidates.Count; i++) { roll -= weights[i]; if (roll < 0) { chosenCard = synergyCandidates[i]; break; } }
        candidates.Remove(chosenCard);
        position = StableSeed.Index(StableSeed.Derive(nudgeSeed, 2), OfferSize);
        return chosenCard;
    }

    private IReadOnlyList<string> GroupOffers(string hero, int decision)
    {
        var candidates = LegendaryGroups.Where(group => group.Hero == null || group.Hero == hero)
            .OrderBy(group => group.Legendary, StringComparer.Ordinal).ToList();
        if (candidates.Count < OfferSize) throw new InvalidOperationException("Arena cannot fill a legendary group offer for " + hero + ".");
        int Weight(LegendaryGroup group) => group.Hero == null ? 1 : ClassWeight;
        var offer = new List<string>();
        for (int i = 0; i < OfferSize; i++)
        {
            int roll = StableSeed.Index(StableSeed.Derive(decision, i), candidates.Sum(Weight));
            var chosen = candidates.First(group => (roll -= Weight(group)) < 0);
            offer.Add(chosen.Legendary);
            candidates.Remove(chosen);
        }
        return offer.AsReadOnly();
    }

    // Widen a thin rarity bucket in table order, then by card id. The caller limits which cards can enter the fallback.
    private List<EngineCard> Fallback(EngineCard[] allowed, Rarity rarity, int slot)
    {
        var order = new List<Rarity> { rarity };
        order.AddRange(rarities.Select(row => row.Key).Where(key => key != rarity));
        if (!order.Contains(Rarity.LEGENDARY)) order.Add(Rarity.LEGENDARY);
        var result = new List<EngineCard>();
        foreach (var next in order) {
            result.AddRange(allowed.Where(card => (card.Rarity == next || next == Rarity.COMMON && card.Rarity == Rarity.FREE) && !result.Contains(card)));
            if (result.Count >= OfferSize) break;
        }
        if (result.Count < OfferSize) result = allowed.OrderBy(card => card.Id, StringComparer.Ordinal).ToList();
        if (result.Count < OfferSize) throw new InvalidOperationException("Draft pool cannot fill an offer.");
        if (!fallbackLogged) { fallbackLogged = true; FallbackLog?.Invoke("Arena offer for slot " + slot + " fell back: fewer than " + OfferSize + " " + rarity + " cards in the pool."); }
        return result;
    }

    private int WeightFor(EngineCard card) => card.Class == CardClass.NEUTRAL && card.MultiClassGroup == 0
        && card[(GameTag)476] == 0 ? 1 : ClassWeight;
    private IReadOnlyList<string> Draw(List<string> choices, long seed, int slot)
    {
        var result = new List<string>();
        for (int i = 0; i < OfferSize; i++) {
            int index = StableSeed.Index(StableSeed.Derive(seed, SeedVersion, slot, i), choices.Count);
            result.Add(choices[index]); choices.RemoveAt(index);
        }
        return result.AsReadOnly();
    }
    private static long Hash(string value)
    {
        unchecked { ulong hash = 14695981039346656037UL; foreach (char c in value) { hash ^= c; hash *= 1099511628211UL; } return (long)hash; }
    }

    // The reward for every win count at one pace, for the native rewards list (season reward levels). Preview only: the paid
    // reward is computed at the end of the run with the run's own pack set.
    public IReadOnlyList<ArenaReward> RewardTable(string tierId, string packType)
    {
        string key = tierId + "|" + packType;
        lock (rewardTables)
        {
            if (!rewardTables.TryGetValue(key, out var table))
                rewardTables[key] = table = Enumerable.Range(0, MaxWins + 1).Select(wins => Reward(null, wins, tierId, packType)).ToList().AsReadOnly();
            return table;
        }
    }
    private readonly Dictionary<string, IReadOnlyList<ArenaReward>> rewardTables = new Dictionary<string, IReadOnlyList<ArenaReward>>();
    internal static string PreviewPackType => FairPackRules.PackTypes.Contains(FairPackRules.Standard) ? FairPackRules.Standard : FairPackRules.PackTypes.FirstOrDefault();
    // Classic runs preview and pay Classic packs only (a saved run stays payable even if the Classic client pool went away).
    internal string ModePreviewPackType => mode == ArenaMode.Classic ? FairPackRules.Classic : PreviewPackType;

    // A legendary by card id, for feats that ask whether a drafted card is one. Unknown ids (a retired card) are not.
    public bool IsLegendary(string id) => !string.IsNullOrEmpty(id) && KnownCard(id)?.Rarity == Rarity.LEGENDARY;

    public ArenaReward Reward(string runId, int wins, string tierId, string packType)
    {
        if (wins < 0 || wins > MaxWins || !FairPackRules.PackTypes.Contains(packType)
            && !(mode == ArenaMode.Classic && packType == FairPackRules.Classic))
            throw new InvalidOperationException("Invalid Arena reward inputs.");
        var row = rewards[wins]; var tier = GrindTiers.Find(tierId);
        return new ArenaReward { RunId = runId, Wins = wins, Gold = tier.Gold(row[1]), Dust = tier.Dust(row[2]),
            PackTypes = Enumerable.Repeat(packType, row[0]).ToList() };
    }
}

public sealed class DraftBotResult
{
    public string Hero;
    public LegendaryGroup LegendaryGroup;
    public List<string> Deck = new List<string>();
    public double Quality;
    public double Synergy;
}

public static class DraftBot
{
    private static readonly int[] AggroCurve = { 1, 5, 8, 7, 4, 3, 1, 1 };
    private static readonly int[] MidrangeCurve = { 1, 3, 6, 6, 5, 4, 2, 3 };
    private static readonly int[] ControlCurve = { 1, 2, 5, 5, 5, 4, 3, 5 };
    private static readonly string[] ValueKeywords = { "draw", "discover", "damage", "destroy", "rush", "taunt", "divine shield", "lifesteal", "summon" };

    public static DraftBotResult Draft(long seed, double skill) => Draft(seed, skill, DraftRules.Arena().HeroOffers(seed)[0]);

    internal static DraftBotResult Draft(long seed, double skill, string hero)
    {
        if (double.IsNaN(skill) || skill < 0 || skill > 1) throw new ArgumentOutOfRangeException(nameof(skill));
        var rules = DraftRules.Arena();
        if (!rules.HeroOffers(seed).Contains(hero)) throw new ArgumentException("Hero was not offered.", nameof(hero));

        var offers = rules.Offers(seed, 1, hero, Array.Empty<string>());
        // Sample the weighted offer uniformly so every curated group can anchor a draft at every skill.
        string legendary = offers[StableSeed.Index(StableSeed.Derive(seed, 1, 0x424f54), offers.Count)];
        var group = rules.GroupFor(legendary);
        var result = new DraftBotResult { Hero = hero, LegendaryGroup = group };
        result.Deck.Add(legendary);
        result.Deck.AddRange(group.Cards);
        result.Quality = result.Deck.Select(Cards.FromId).Sum(CardValue);
        for (int slot = 2; slot <= rules.MaxSlot; slot++)
        {
            var cards = result.Deck.Select(Cards.FromId).ToArray();
            var choices = rules.Offers(seed, slot, result.Hero, result.Deck).Select(Cards.FromId).ToArray();
            var chosen = Pick(seed, slot, choices, cards, group, skill);
            result.Deck.Add(chosen.Id);
            // Use the same rubric for every draft, regardless of the skill that made the picks.
            result.Quality += Score(chosen, cards, group, 1);
            result.Synergy += SynergyScore(chosen, group.Synergy);
        }
        result.Quality /= rules.DeckSize;
        result.Synergy /= rules.MaxSlot - 1;
        return result;
    }

    internal static EngineCard Pick(long seed, int slot, EngineCard[] choices, EngineCard[] deck,
        LegendaryGroup group, double skill, bool focused = true)
    {
        if (focused && group.Legendary == "TLC_110" && deck.Skip(1).All(DraftRules.FitsEsho)
            && choices.Any(DraftRules.FitsEsho))
            choices = choices.Where(DraftRules.FitsEsho).ToArray();
        var ordered = choices.OrderByDescending(card => Score(card, deck, group, skill, focused))
            .ThenBy(card => card.Id, StringComparer.Ordinal).ToArray();
        bool miss = StableSeed.Index(StableSeed.Derive(seed, slot, 0x424f54), 10000) < (1 - skill) * 8000;
        return ordered[miss && ordered.Length > 1 ? 1 : 0];
    }

    internal static double Score(EngineCard card, IReadOnlyList<EngineCard> deck, LegendaryGroup group, double skill, bool focused = true)
    {
        var synergy = group.Synergy;
        int[] target = synergy.Curve == ArenaDraftCurve.Aggro ? AggroCurve
            : synergy.Curve == ArenaDraftCurve.Control ? ControlCurve : MidrangeCurve;
        int bucket = ManaBucket(card);
        double pressure = deck.Count(c => ManaBucket(c) == bucket) - target[bucket] * (deck.Count + 1) / 30.0;
        var support = focused ? DraftRules.Support(group.Legendary, deck) : null;
        double fit = support == null ? SynergyScore(card, synergy) : 0.5 * support(card);
        if (focused && group.Legendary == "TLC_830" && support(card) >= 2)
            fit += 1.0;
        return CardValue(card) + skill * fit - (0.25 + 0.25 * skill) * pressure;
    }

    internal static double SynergyScore(EngineCard card, LegendaryGroupSynergy synergy)
    {
        double value = synergy.CardType == card.Type ? 0.35 : 0;
        if (synergy.Races.Any(card.IsRace)) value += 1.2;
        string cardText = card.Text ?? "";
        if (synergy.Keywords.Any(keyword => DraftRules.HasKeyword(card, cardText, keyword))) value += 0.85;
        return value;
    }

    private static int ManaBucket(EngineCard card) => Math.Max(0, Math.Min(7, card.Cost));

    private static double CardValue(EngineCard card)
    {
        double value = card.Type == CardType.MINION ? (card.ATK + card.Health) / (double)(card.Cost + 1)
            : card.Type == CardType.WEAPON ? (card.ATK * card[GameTag.DURABILITY] + 1.0) / (card.Cost + 1) : 1.5 + ManaBucket(card) * 0.08;
        string text = (card.Text ?? "").ToLowerInvariant();
        foreach (string keyword in ValueKeywords)
            if (text.Contains(keyword)) value += 0.35;
        return value;
    }
}
