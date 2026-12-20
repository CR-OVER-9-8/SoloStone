using System.Xml.Serialization;
using SabberStoneCore.Model;
using SabberStoneCore.Enums;

internal static class ArenaChecks
{
    private static readonly XmlSerializer Xml = new XmlSerializer(typeof(LocalProfileData));
    private static void Check(bool ok, string message) { if (!ok) throw new Exception("Arena: " + message); }
    private static LocalProfileData Read(string path) { using var input = File.OpenRead(path); return (LocalProfileData)Xml.Deserialize(input)!; }
    private static void Write(string path, LocalProfileData data) { using var output = File.Create(path); Xml.Serialize(output, data); }
    private static void Reject(Action action, string message)
    {
        try { action(); } catch (InvalidOperationException) { return; }
        throw new Exception("Arena accepted " + message);
    }
    private static void Ok(ArenaView view) => Check(view.Error == null, view.Error ?? "");
    private static void Fund(LocalProfile profile, int gold = 1000) => profile.CommitChange(next => { next.GoldBalance = gold; return true; });
    private static void Draft(ArenaService service)
    {
        var view = service.Choose(0, 0); Ok(view);
        for (int slot = 1; slot <= view.MaxSlot; slot++) { view = service.Choose(slot, slot % 3); Ok(view); }
        Check(view.Phase == ArenaPhase.Ready && view.Slot == view.MaxSlot && view.Deck.Count == 30, "draft completes 30 cards");
    }
    private static void Unchanged(LocalProfile profile, string path, Func<ArenaView> action, string message)
    {
        var bytes = File.ReadAllBytes(path); var before = profile.ArenaRun;
        Check(action().Error != null && bytes.SequenceEqual(File.ReadAllBytes(path)), message + " bytes");
        Check(profile.ArenaRun?.Picks.Count == before?.Picks.Count && profile.ArenaRun?.Phase == before?.Phase, message + " memory");
    }
    private static void FailsAtomically(LocalProfile profile, string path, Func<ArenaView> action)
    {
        foreach (string stage in new[] { "write", "flush", "replace" }) {
            profile.CommitFailure = point => { if (point == stage) throw new IOException("Arena injected " + stage); };
            try { Unchanged(profile, path, action, "failed " + stage); }
            finally { profile.CommitFailure = null; }
        }
    }

    internal static void Run(string root)
    {
        ReportedGroups(); Offers(); SynergyNudge(); Rewards(); RegularRewards();
        using (var poor = new LocalProfile(Path.Combine(root, "arena-poor.xml"))) {
            Fund(poor, 40);
            Check(new ArenaService(poor, () => true).Begin("poor-1").Error == "Arena costs 150 gold. You have 40 gold.", "refusal names the cost and the gold");
        }
        string path = Path.Combine(root, "arena-run.xml");
        string runId; List<string> offers; List<List<string>> packages;
        using (var profile = new LocalProfile(path)) {
            Fund(profile);
            var service = new ArenaService(profile, () => true);
            FailsAtomically(profile, path, () => service.Begin("entry-1"));
            Unchanged(profile, path, () => service.Begin(""), "empty request");
            Ok(service.Begin("entry-1")); runId = service.View().RunId;
            Check(profile.Gold == 850 && service.View().Phase == ArenaPhase.ChoosingHero && service.View().MaxSlot == 27
                && service.Mode == ArenaMode.Regular && service.View().Mode == ArenaMode.Regular
                && service.View().MaxWins == 5 && service.View().MaxLosses == 2
                && profile.ArenaRun.RulesVersion == 3, "Regular entry cost, phase and v3 limits");
            var bytes = File.ReadAllBytes(path);
            Ok(service.Begin("entry-1")); Check(bytes.SequenceEqual(File.ReadAllBytes(path)), "retry entry no write");
            Unchanged(profile, path, () => service.Begin("entry-2"), "second active run");
            Unchanged(profile, path, () => service.Choose(-1, 0), "wrong hero slot");
            Unchanged(profile, path, () => service.Choose(0, 3), "wrong hero index");
            FailsAtomically(profile, path, () => service.Choose(0, 1));
            Ok(service.Choose(0, 1));
            bytes = File.ReadAllBytes(path); Ok(service.Choose(0, 1)); Check(bytes.SequenceEqual(File.ReadAllBytes(path)), "hero retry no write");
            Unchanged(profile, path, () => service.Choose(0, 2), "different old hero");
            offers = service.View().Offers;
            packages = service.View().OfferPackages;
            Check(packages.Count == offers.Count && packages.All(package => package.Count == 3), "each first-pick offer has three companion cards");
        }
        // Reopen is the simulated crash after a successful entry/pick commit but before the caller got its reply.
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true);
            Ok(service.Begin("entry-1")); Check(profile.Gold == 850 && profile.ArenaRun.RunId == runId, "restart entry not charged twice");
            var before = service.View();
            Check(before.Offers.SequenceEqual(offers) && before.OfferPackages.Zip(packages, (a, b) => a.SequenceEqual(b)).Count(same => same) == 3,
                "restart exact offer and packages");
            FailsAtomically(profile, path, () => service.Choose(1, 2));
            Ok(service.Choose(1, 2));
            var chosen = profile.ArenaRun;
            Check(chosen.Picks.Single().PackageCards.SequenceEqual(packages[2])
                && chosen.Deck.SequenceEqual(new[] { offers[2] }.Concat(packages[2]))
                && service.View().Slot == 2 && service.View().MaxSlot == 27 && service.View().OfferPackages.Count == 0,
                "one pack pick writes four ordered cards and advances one slot");
            var bytes = File.ReadAllBytes(path); Ok(service.Choose(1, 2)); Check(bytes.SequenceEqual(File.ReadAllBytes(path)), "card retry no write");
            Unchanged(profile, path, () => service.Choose(1, 1), "different old card");
            Unchanged(profile, path, () => service.Choose(3, 0), "future slot");
            Unchanged(profile, path, () => service.Choose(2, -1), "negative index");
            for (int slot = 2; slot <= 27; slot++) Ok(service.Choose(slot, 0));
            Check(service.View().Phase == ArenaPhase.Ready && service.View().Slot == 27 && service.View().Deck.Count == 30, "draft ready");
            bytes = File.ReadAllBytes(path); Ok(service.Choose(27, 0)); Check(bytes.SequenceEqual(File.ReadAllBytes(path)), "last card retry");
            Unchanged(profile, path, () => service.Choose(28, 0), "28th pick");
            Check(!service.StartMatch(out string error) && error == "Arena matches are not available here.", "no match starter without the plugin");
            profile.CommitChange(next => { next.ArenaRun.Wins = 4; return true; });   // a non-zero reward: 0 wins would pass trivially
            FailsAtomically(profile, path, service.Retire);
            long dust = profile.DustBalance; int gold = profile.Gold, packs = profile.FeatsSnapshot().UnopenedPacks.Sum(row => row.Count);
            Ok(service.Retire());
            var reward = service.View().Reward;
            Check(reward.Wins == 4 && reward.Gold == profile.GrindTier.Gold(300) && reward.Dust == profile.GrindTier.Dust(112) && reward.Gold > 0
                && reward.PackTypes.Count == 2 && profile.Gold == gold + reward.Gold && profile.DustBalance == dust + reward.Dust
                && profile.FeatsSnapshot().UnopenedPacks.Sum(row => row.Count) == packs + 2, "retire paid atomically");
            bytes = File.ReadAllBytes(path); Ok(service.Retire()); Check(bytes.SequenceEqual(File.ReadAllBytes(path)), "retire retry");
            Unchanged(profile, path, () => service.AcknowledgeReward("wrong"), "wrong reward ack");
            FailsAtomically(profile, path, () => service.AcknowledgeReward(runId));
        }
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true);
            Check(service.View().Phase == ArenaPhase.RewardPending && service.View().Reward.RunId == runId, "reward restart");
            Ok(service.AcknowledgeReward(runId)); Ok(service.AcknowledgeReward(runId));
            Check(service.View().Phase == ArenaPhase.None && profile.FeatsSnapshot().ArenaReceipts.Count == 1, "ack keeps receipt");
            Unchanged(profile, path, () => service.Begin("entry-1"), "spent entry id is refused, not a fake success"); var bytes = File.ReadAllBytes(path);
            Ok(service.Begin("entry-2")); Ok(service.Retire());
            Check(service.View().Reward.Wins == 0, "retire at hero choice");
            Ok(service.AcknowledgeReward(service.View().RunId));
            Ok(service.Begin("entry-3")); Ok(service.Choose(0, 0)); Ok(service.Retire());
            Check(service.View().Reward.Wins == 0, "retire before first card");
            Ok(service.AcknowledgeReward(service.View().RunId));
            for (int i = 0; i < 21; i++) {
                Fund(profile); Ok(service.Begin("rolling-" + i)); Ok(service.Retire());
                Ok(service.AcknowledgeReward(service.View().RunId));
            }
            Check(profile.FeatsSnapshot().ArenaReceipts.Count == 20 && !profile.FeatsSnapshot().ArenaReceipts.Any(row => row.RunId == runId), "audit receipts bounded");
            Unchanged(profile, path, () => service.Begin("entry-1"), "pruned entry id stays spent");
        }
        RetireAfterPackage(root); PackageTamper(root);
        Gates(root); Settlement(root); Compatibility(root); SaveVersion(root); PreBumpFixture(root); V3SaveVersion(root); LegacyDraft(root); PackageResume(root); Registry(root); Bot();
        StoredHistory(root); Premiums(root); V19Migration(root); ModeSlots(root);
        ArenaMatchChecks.Run(root);
        Console.WriteLine("PASS Arena: deterministic draft, restart/retries, atomic rewards, tamper rejection, V15/V20 upgrades, current Arena v1/v2/v3 saves, NPC drafter");
    }

    internal static void ReportedGroups()
    {
        var rules = DraftRules.For(ArenaMode.Regular);
        var replacements = new (string Leader, string[] Cards)[] {
            ("TIME_064", new[] { "TIME_100" }),                         // Double the end-of-turn hand buff.
            ("EDR_031", new[] { "CATA_476", "TIME_014", "EDR_453" }), // Expensive plays from the deck.
            ("EDR_259", new[] { "CORE_TSC_076", "EDR_255", "DINO_424" }), // Repeat high-impact spells.
            ("EDR_844", new[] { "CATA_476", "CORE_LOOT_137" }),        // Cheaper late-game Dragons.
            ("JAIL_850", new[] { "TLC_245", "TLC_246", "TIME_056" }),  // Shield, Lifesteal and Windfury scale with stats.
            ("CATA_139", new[] { "CORE_EX1_160" }),                    // Buff all four legs.
            ("CATA_570", new[] { "TLC_829" }),                         // Draw and discount expensive removal.
            ("FIR_907", new[] { "CATA_130" }),                         // Spend the last crystal again after refreshing mana.
            ("CORE_EX1_323", new[] { "JAIL_399" }),                    // Defensive Demon for the Infernal package.
            ("EDR_421", new[] { "DINO_137" }),                         // Discount Omen or Felbat in hand.
            ("CATA_470", new[] { "EDR_102" }),                         // Supply Dark Gift for Matriarch.
            ("TLC_102", new[] { "TLC_829" }),                          // Double the Kindred stat gain.
        };
        var failures = new List<string>();
        foreach (var (leader, cards) in replacements)
        {
            var group = rules.GroupFor(leader);
            if (group == null || !cards.All(id => group.Cards.Contains(id) && rules.Pool.Any(card => card.Id == id && card.Implemented && card.Collectible)))
                failures.Add(leader);
        }
        Check(failures.Count == 0, "#689 live groups missing synergistic Arena companions: " + string.Join(", ", failures));
        var oldDeios = new[] { "CATA_185", "CORE_DMF_067", "CATA_897" };
        Check(rules.MatchesStaticPackage("TIME_064", "HERO_01", oldDeios),
            "#689 a saved Deios package still validates after the draft group changes");
        Check(!rules.MatchesStaticPackage("TIME_064", "HERO_01", new[] { "CATA_185", "TIME_100", "CATA_897" }),
            "#689 saved packages must match a complete shipped group");
    }

    private static void RetireAfterPackage(string root)
    {
        string path = Path.Combine(root, "arena-retire-after-package.xml");
        ArenaReward reward;
        (int Gold, long Dust, int Packs) Balances(LocalProfile profile) =>
            (profile.Gold, profile.DustBalance, profile.FeatsSnapshot().UnopenedPacks.Sum(row => row.Count));
        (int Gold, long Dust, int Packs) paid;
        using (var profile = new LocalProfile(path)) {
            Fund(profile);
            var service = new ArenaService(profile, () => true);
            Ok(service.Begin("mid-draft-retire")); Ok(service.Choose(0, 0)); Ok(service.Choose(1, 0));
            var draft = service.View();
            Check(draft.Phase == ArenaPhase.Drafting && draft.Slot == 2 && draft.Deck.Count == 4, "retire immediately after the four-card pick");
            var before = Balances(profile);
            var retired = service.Retire(); Ok(retired);
            reward = retired.Reward;
            paid = Balances(profile);
            Check(retired.Phase == ArenaPhase.RewardPending && reward.Wins == 0 && reward.PackTypes.Count == 1
                && paid == (before.Gold + reward.Gold, before.Dust + reward.Dust, before.Packs + reward.PackTypes.Count),
                "mid-draft retire pays the zero-win chest once");
        }
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true);
            var restored = service.View();
            Check(restored.Phase == ArenaPhase.RewardPending && restored.Deck.Count == 4 && restored.Reward.RunId == reward.RunId
                && restored.Reward.Wins == reward.Wins && restored.Reward.Gold == reward.Gold && restored.Reward.Dust == reward.Dust
                && restored.Reward.PackTypes.SequenceEqual(reward.PackTypes) && Balances(profile) == paid,
                "reloading the mid-draft chest preserves the four cards and paid reward");
            byte[] pending = File.ReadAllBytes(path);
            Ok(service.Retire()); Ok(service.Retire());
            Check(pending.SequenceEqual(File.ReadAllBytes(path)) && Balances(profile) == paid, "repeated mid-draft retire leaves the chest and payout unchanged");
            Ok(service.AcknowledgeReward(reward.RunId));
            byte[] claimed = File.ReadAllBytes(path);
            Ok(service.AcknowledgeReward(reward.RunId));
            Check(service.View().Phase == ArenaPhase.None && Balances(profile) == paid && claimed.SequenceEqual(File.ReadAllBytes(path))
                && profile.FeatsSnapshot().ArenaReceipts.Single().RunId == reward.RunId, "repeated mid-draft chest claims leave one paid receipt");
        }
    }

    private static void PackageTamper(string root)
    {
        string path = Path.Combine(root, "arena-package-tamper.xml");
        using (var profile = new LocalProfile(path)) {
            Fund(profile);
            var service = new ArenaService(profile, () => true);
            Ok(service.Begin("package-tamper")); Ok(service.Choose(0, 0));
        }
        byte[] valid = File.ReadAllBytes(path);
        var saved = Read(path).ArenaRun;
        var rotated = DraftRules.WithPool(Array.Empty<Card>(), saved.RulesVersion);
        Check(rotated.GroupFor(saved.PendingOffers[0]) == null
            && rotated.MatchesStaticPackage(saved.PendingOffers[0], saved.Hero, saved.PendingPackages[0]),
            "a rotated group is ineligible for new offers but remains valid in a saved offer");
        foreach (Action<ArenaRun> mutate in new Action<ArenaRun>[] {
            run => run.PendingPackages[0][0] = "UNKNOWN_COMPANION",
            run => run.PendingPackages[1].Reverse(),
        }) {
            File.WriteAllBytes(path, valid);
            var tampered = Read(path); mutate(tampered.ArenaRun); Write(path, tampered);
            byte[] bytes = File.ReadAllBytes(path);
            Reject(() => { using var profile = new LocalProfile(path); }, "tampered pending package");
            Check(bytes.SequenceEqual(File.ReadAllBytes(path)), "rejected pending package leaves the save unchanged");
        }
        File.WriteAllBytes(path, valid);
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true);
            Ok(service.Choose(1, 0));
            Check(profile.ArenaRun.Deck.SequenceEqual(new[] { saved.PendingOffers[0] }.Concat(saved.PendingPackages[0])),
                "the original stored package still reloads and can be chosen");
        }
    }

    private static void Offers()
    {
        var rules = DraftRules.Arena();
        var activeIds = new HashSet<string>(LocalCardCatalog.ActivePoolIds(), StringComparer.Ordinal);
        var groups = rules.LegendaryGroups.ToArray();
        var questLeaders = new[] { "TLC_229", "TLC_426", "TLC_830", "TLC_239", "TLC_433" };
        var targetedLeaders = new[] { "CORE_OG_044", "TLC_836", "CAP_106", "TLC_426", "TLC_830", "TLC_110", "TLC_229", "CATA_458", "CORE_EX1_012" };
        using (var stream = typeof(DraftRules).Assembly.GetManifestResourceStream("SoloStone.Arena.legendary-groups-v1.json"))
        using (var source = System.Text.Json.JsonDocument.Parse(stream!))
        {
            var rows = source.RootElement.GetProperty("groups").EnumerateArray().ToArray();
            var missingGroups = rows.Select(row => row.GetProperty("legendary").GetString()).Where(id => rules.GroupFor(id) == null).ToArray();
            Check(rows.Length == 124 && groups.Length == 124 && missingGroups.Length == 0,
                "all 124 groups resolve via GroupFor. Missing: " + string.Join(", ", missingGroups));
        }
        Check(groups.Select(group => group.Hero).Distinct().Count() == 12, "curated groups cover all eleven heroes and Neutral");
        Check(targetedLeaders.All(id => rules.GroupFor(id) != null), "all nine build-around leaders are live");
        Check(groups.Where(group => Cards.FromId(group.Legendary)[GameTag.QUEST] > 0).Select(group => group.Legendary)
            .ToHashSet(StringComparer.Ordinal).SetEquals(questLeaders), "exactly five curated Quest leaders");
        foreach (string id in questLeaders)
        {
            var questCard = Cards.FromId(id);
            Check(!rules.Eligible(questCard) && GenerationBans.Banned(questCard), "Quest is still banned from ordinary picks and generation: " + id);
            Check(rules.GroupFor(id).Cards.Select(Cards.FromId).All(rules.Eligible), "all three Quest companions are eligible: " + id);
        }
        foreach (var group in groups)
        {
            var cards = new[] { group.Legendary }.Concat(group.Cards).Select(Cards.FromId).ToArray();
            Check(cards.Length == 4 && cards.Select(card => card.Id).Distinct().Count() == 4 && cards[0].Rarity == Rarity.LEGENDARY
                && (questLeaders.Contains(group.Legendary) || rules.Eligible(cards[0]))
                && cards.Skip(1).All(card => card.Rarity != Rarity.LEGENDARY && rules.Eligible(card))
                && cards.All(card => activeIds.Contains(card.Id) && LocalCardCatalog.IsStandard(card)),
                "eligible legendary and three distinct nonlegendary supports: " + group.Legendary);
            foreach (string hero in group.Hero == null ? rules.Heroes : new[] { group.Hero })
            {
                var heroClass = LocalDecks.HeroClass(hero);
                Check(cards.All(card => LocalDecks.IsAllowedInDeck(card, heroClass)), "group class legal: " + group.Legendary + " for " + hero);
                if (hero == "HERO_11") Check(LocalDecks.RuneCounts(cards).Sum() <= 3, "group rune legal: " + group.Legendary);
            }
        }
        // Arena uses the Ranked pool: every card it can offer is one a player may put in a current Standard deck.
        Console.WriteLine("ARENA pool size " + rules.Pool.Count + " (ActivePoolIds " + activeIds.Count + ")");
        Check(rules.Pool.Count > 0 && rules.Pool.All(LocalCardCatalog.IsStandard), "pool is only Standard-legal cards");
        Check(!rules.Pool.Any(card => card.Id == "GIL_213" || card.Id == "CFM_305"), "Wild pack-pool cards are not in the pool");
        // A pool change can leave a rarity bucket under three cards: offers fall back deterministically instead of failing the pick.
        var tiny = DraftRules.WithPool(Cards.All.Where(c => c.Collectible && c.Rarity == Rarity.COMMON && c.Class == CardClass.NEUTRAL).Take(5));
        var logged = new List<string>(); DraftRules.FallbackLog = logged.Add; DraftRules.fallbackLogged = false;
        try {
            string tinyHero = rules.Heroes[0];
            for (int slot = 1; slot <= 2; slot++) {
                var deck = slot == 1 ? new string[0] : new[] { "x" };
                if (slot == 2) deck = new[] { tiny.Pool[0].Id };
                var a = tiny.Offers(7, slot, tinyHero, deck);
                Check(a.Count == 3 && a.Distinct().Count() == 3 && a.SequenceEqual(tiny.Offers(7, slot, tinyHero, deck)), "tiny pool offer falls back deterministically, slot " + slot);
            }
            Check(logged.Count == 1, "the fallback is logged once");
        } finally { DraftRules.FallbackLog = null; }
        foreach (string hero in rules.Heroes)
            for (int seed = 0; seed < 60; seed++)
                foreach (string id in rules.Offers(seed * 7919L + 13, 1, hero, new string[0]))
                    Check(LocalCardCatalog.IsStandard(Cards.FromId(id)) && id != "GIL_213" && id != "CFM_305", "offered card outside the Ranked pool: " + id);
        foreach (var card in Cards.All.Where(card => SabberStoneCore.Actions.FabledRules.IsFabled(card.Id)
            || SabberStoneCore.Actions.FabledRules.IsCompanion(card.Id) || SabberStoneCore.Actions.DeckbuildingRules.HasSideboard(card.Id)
            || card[(GameTag)2931] > 0 || card[(GameTag)997] > 0 || card[(GameTag)1048] > 0))
            Check(!rules.Eligible(card), "excluded metadata " + card.Id);
        // #481: the retail-banned groups (quests, Fabled, Old Gods, Titans, three-rune, hard-coded wiki ids) and the
        // conditional groups (Imbue consumers, Herald including Herald-group Colossals, C'Thun, Galakrond, Invoke)
        // stay out of the ordinary pool. Sidequests and standalone Colossal minions stay draftable.
        Check(new[] { "EDR_800", "END_000", "CATA_722", "CATA_530", "CATA_190h", "CATA_150", "TIME_852", "TLC_446", "CATA_EVENT_110", "DRG_099" }
            .All(id => !rules.Eligible(Cards.FromId(id))), "retail-banned groups and Herald Colossals are not draftable");
        Check(!SabberStoneCore.Model.GenerationBans.DraftExcluded(Cards.FromId("DRG_008"))
            && rules.Eligible(Cards.FromId("TLC_EVENT_400")), "sidequests are not banned from drafts");
        Check(rules.Eligible(Cards.FromId("CATA_139")) && rules.Eligible(Cards.FromId("CATA_488")),
            "standalone Colossal minions stay draftable");
        Check(!rules.Pool.Any(card => GenerationBans.Banned(card)), "the Arena pool holds no banned-group card");
        Check(rules.Eligible(Cards.FromId("EDR_001")) && rules.Eligible(Cards.FromId("CATA_452")),
            "ordinary Standard minions and spells stay draftable");
        // denyIds that do not exist in this engine are dead entries (reported by name below, never silently passing as "excluded").
        var missing = new[] { "TLC_248", "ETC_080", "TOY_330", "REV_018", "BOT_914", "TOY_700", "DAL_800", "GIL_692", "GIL_826" }.Where(x => !Cards.All.Any(c => c.Id == x)).ToList();
        Console.WriteLine("ARENA denyIds not in the engine: " + string.Join(",", missing));
        foreach (string id in new[] { "TLC_248", "BOT_914", "DAL_800", "GIL_692", "GIL_826" })
        {
            var card = Cards.All.FirstOrDefault(c => c.Id == id);
            Check(card != null, "explicit exclusion id exists " + id);
            Check(!rules.Eligible(card), "explicit exclusion " + id);
        }
        // The cards the dead ids meant, found by name: each must exist and be ineligible.
        foreach (string name in new[] { "Zilliax", "Renathal", "Whizbang", "Ultragigasaur", "E.T.C., Band Manager" })
        {
            var named = Cards.All.Where(c => c.Name != null && c.Name.Contains(name) && c.Collectible).ToList();
            Console.WriteLine("ARENA named " + name + ": " + string.Join(", ", named.Select(c => c.Id + (rules.Eligible(c) ? " eligible" : " excluded"))));
        }
        // One real card per printed-text heuristic: collectible, implemented and otherwise eligible, so the heuristic alone excludes it.
        var deny = new HashSet<string>(new[] { "TLC_248", "ETC_080", "TOY_330", "REV_018", "BOT_914", "TOY_700", "DAL_800", "GIL_692", "GIL_826", "CORE_GIL_692", "CORE_GIL_826" });
        bool Otherwise(Card c) => c.Collectible && c.Implemented && !deny.Contains(c.Id) && !SabberStoneCore.Actions.FabledRules.IsFabled(c.Id)
            && !SabberStoneCore.Actions.FabledRules.IsCompanion(c.Id) && !SabberStoneCore.Actions.DeckbuildingRules.HasSideboard(c.Id)
            && c[(GameTag)2931] == 0 && c[(GameTag)997] == 0 && c[(GameTag)1048] == 0;
        string Plain(Card c) => System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(c.Text ?? "", "<[^>]+>", ""), @"[\s_]+", " ").ToLowerInvariant();
        foreach (var heuristic in new (string, Func<Card, bool>)[] {
            ("your deck has", c => Plain(c).Contains("your deck has")), ("start of game", c => Plain(c).Contains("start of game:") || Plain(c).Contains("start of game,")),
            ("cost over 10 without text", c => c.Cost > 10 && string.IsNullOrWhiteSpace(c.Text)) }) {
            var found = Cards.All.Where(c => Otherwise(c) && activeIds.Contains(c.Id) && heuristic.Item2(c)).ToList();
            Check(found.Count > 0 || heuristic.Item1.StartsWith("cost over"), "a real card for the heuristic: " + heuristic.Item1);   // none exists in today's pool
            foreach (var card in found) Check(!rules.Eligible(card), "heuristic excludes " + heuristic.Item1 + " " + card.Id);
        }
        int runeOffers = 0;
        var offeredQuests = new HashSet<string>(StringComparer.Ordinal);
        for (int seed = 0; seed < 200; seed++) {
            var heroes = rules.HeroOffers(seed);
            Check(heroes.Count == 3 && heroes.Distinct().Count() == 3 && heroes.SequenceEqual(rules.HeroOffers(seed)), "hero offers");
            string hero = seed % 2 == 0 ? "HERO_11" : LocalCoreProgression.Heroes[seed % LocalCoreProgression.Heroes.Length];
            var deck = new List<string>();
            for (int slot = 1; slot <= rules.MaxSlot; slot++) {
                var offers = rules.Offers(seed, slot, hero, deck);
                Check(offers.Count == 3 && offers.Distinct().Count() == 3 && offers.SequenceEqual(rules.Offers(seed, slot, hero, deck)), "card offers");
                foreach (string id in offers) {
                    var card = Cards.FromId(id);
                    Check((rules.Eligible(card) || slot == 1 && questLeaders.Contains(id)) && activeIds.Contains(id)
                        && LocalDecks.IsAllowedInDeck(card, LocalDecks.HeroClass(hero)), "active class offer " + id);
                    if (card[GameTag.QUEST] > 0) {
                        Check(slot == 1, "Quests appear only in the first pick: " + id);
                        offeredQuests.Add(id);
                    }
                    Check((card.Rarity == Rarity.LEGENDARY) == (slot == 1), "legendary slot");
                    var package = slot == 1 ? rules.PackageFor(id) : Array.Empty<string>();
                    if (slot == 1)
                        Check(package.Count == 3 && (rules.GroupFor(id).Hero == null || rules.GroupFor(id).Hero == hero), "hero-eligible curated offer");
                    if (hero == "HERO_11") {
                        Check(LocalDecks.RuneCounts(deck.Append(id).Concat(package).Select(Cards.FromId)).Sum() <= 3, "cumulative DK rune bound");
                        if (LocalDecks.RuneCounts(new[] { card }).Sum() > 0) runeOffers++;
                    }
                }
                // Force rune commitments where possible, including repeated two/three-rune cards.
                string pick = hero == "HERO_11" ? offers.OrderByDescending(id => LocalDecks.RuneCounts(new[] { id }
                    .Concat(slot == 1 ? rules.PackageFor(id) : Array.Empty<string>()).Select(Cards.FromId)).Sum()).First() : offers[seed % 3];
                deck.Add(pick);
                if (slot == 1) deck.AddRange(rules.PackageFor(pick));
            }
            Check(deck.Count == 30, "offer loop drafts 30 cards");
        }
        Check(offeredQuests.SetEquals(questLeaders), "every curated Quest is offered at pick one");
        Check(runeOffers > 100, "rune test exercised requirements");
    }

    private static void Rewards()
    {
        var rules = DraftRules.Arena();
        foreach (var tier in GrindTiers.Selectable)
            for (int wins = 0; wins <= 12; wins++) {
                var reward = rules.Reward("test", wins, tier.Id, FairPackRules.NewestSet);
                int packs = wins < 3 ? 1 : wins < 7 ? 2 : wins < 10 ? 3 : wins < 12 ? 4 : 5;
                Check(reward.Gold == tier.Gold(75 * wins + (wins == 12 ? 200 : 0))
                    && reward.Dust == tier.Dust(28 * wins) && reward.PackTypes.Count == packs, "reward table " + tier.Id + "/" + wins);
            }
        // No run pays back more than its entry without a win (instant retire must never farm gold, on any pace).
        foreach (var pace in GrindTiers.All) {
            var none = rules.Reward("test", 0, pace.Id, FairPackRules.NewestSet);
            Check(none.Gold + none.Dust / 2.0 + 100 * none.PackTypes.Count < rules.EntryGold, "0-win reward below entry " + pace.Id);
        }
        double expectedWins = 0, games = 0, gold = 0, dust = 0, packValue = 0, probability = 0;
        void End(double p, int wins, int losses) {
            var reward = rules.Reward("test", wins, GrindTiers.Standard.Id, FairPackRules.NewestSet);
            probability += p; expectedWins += p * wins; games += p * (wins + losses);
            gold += p * reward.Gold; dust += p * reward.Dust; packValue += p * reward.PackTypes.Count * 100;
        }
        void Walk(int wins, int losses, double p) {
            if (wins == 12 || losses == 3) { End(p, wins, losses); return; }
            Walk(wins + 1, losses, p / 2); Walk(wins, losses + 1, p / 2);
        }
        Walk(0, 0, 1);
        Check(Math.Abs(probability - 1) < 1e-10 && Math.Abs(expectedWins - 2.99) < .01 && Math.Abs(games - 5.98) < .01
            && gold / games > 36.67 && dust / games > 13.33 && packValue > 150, "historical 1× Standard Legacy Arena at 50% beats 1× Ranked, with packs covering entry");
        Console.WriteLine($"PASS Legacy Arena 1× Standard at 50%: {expectedWins:F4} wins, {games:F4} games, {gold/games:F4} gold + {dust/games:F4} dust/game, {packValue/100:F4} packs/run (Ranked 36.67g + 13.33d)");
    }

    private static void RegularRewards()
    {
        var rules = DraftRules.For(ArenaMode.Regular);
        var legacy = DraftRules.Arena();
        Check(rules.Version == legacy.Version && rules.EntryGold == 150 && rules.MaxWins == 5 && rules.MaxLosses == 2
            && rules.MaxSlot == legacy.MaxSlot, "Regular changes run length while keeping the v3 draft");
        foreach (var tier in GrindTiers.All) {
            var reward = rules.RewardTable(tier.Id, FairPackRules.NewestSet).ToArray();
            Check(reward.Length == 6 && reward[0].Gold == 0 && reward[0].Dust == 0 && reward[0].PackTypes.Count == 1
                && reward[5].Gold == tier.Gold(450) && reward[5].Dust == tier.Dust(140) && reward[5].PackTypes.Count == 3,
                "Regular reward bounds and pace " + tier.Id);
            for (int i = 1; i < reward.Length; i++)
                Check(reward[i].Gold >= reward[i - 1].Gold && reward[i].Dust >= reward[i - 1].Dust
                    && reward[i].PackTypes.Count >= reward[i - 1].PackTypes.Count, "Regular rewards grow with wins");
        }
        var pay = rules.RewardTable(GrindTiers.Standard.Id, FairPackRules.NewestSet);
        Check(GrindTiers.Default == GrindTiers.Standard2x && GrindTiers.Selectable.Contains(GrindTiers.Default),
            "fresh saves use selectable 2× Standard");
        var defaultPay = rules.RewardTable(GrindTiers.Default.Id, FairPackRules.NewestSet);
        Check(defaultPay.Zip(pay, (current, historical) => current.Gold == 2 * historical.Gold
            && current.Dust == 2 * historical.Dust && current.PackTypes.SequenceEqual(historical.PackTypes)).All(same => same),
            "2× Standard doubles Regular gold and dust, with flat entry and unchanged pack counts");
        // Terminal win probabilities with independent 50% games and a five-win/two-loss cap.
        double[] probability = { .25, .25, .1875, .125, .078125, .109375 };
        double gold = pay.Select((row, i) => row.Gold * probability[i]).Sum();
        double packValue = pay.Select((row, i) => row.PackTypes.Count * 100 * probability[i]).Sum();
        Check(Math.Abs(gold - rules.EntryGold) <= 5 && packValue > rules.EntryGold, "historical 1× Standard Regular at 50% is near gold-neutral with packs worth the entry");
        double defaultGold = defaultPay.Select((row, i) => row.Gold * probability[i]).Sum();
        Check(Math.Abs(defaultGold - 2 * rules.EntryGold) <= 10, "default 2× Standard Regular at 50% returns about twice the entry in gold");
    }

    private static void V19Migration(string root)
    {
        string path = Path.Combine(root, "arena-v19.xml");
        string runId;
        using (var profile = new LocalProfile(path)) {
            Fund(profile);
            var service = new ArenaService(profile, () => true);
            InstallLegacyDraft(profile, version: 1, request: "v19-legacy", seed: 19);
            Draft(service);
            runId = service.View().RunId;
        }
        var history = new LocalMatchRecord { ArenaRunId = runId };
        Check(!history.ShouldSerializeArenaMode(), "Legacy match history stays byte-compatible with pre-mode saves");
        history.ArenaMode = ArenaMode.Regular;
        Check(history.ShouldSerializeArenaMode(), "new match history persists its mode");
        var old = Read(path);
        old.Version = 19;
        old.ArenaRun.Wins = 11;
        Write(path, old);
        byte[] v19 = File.ReadAllBytes(path);
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true);
            var view = service.Begin("v19-legacy");
            Check(view.Error == null && view.RunId == runId && view.Mode == ArenaMode.Legacy && view.Wins == 11
                && view.MaxWins == 12 && view.MaxLosses == 3 && service.Mode == ArenaMode.Regular,
                "Regular slot resumes its V19 run under Legacy caps");
            var pending = profile.Begin(ArenaRules.DeckKey(runId), "arena-npc", 1, null, null, 1300, ArenaRules.Mode);
            var settled = profile.Settle(pending.Id, "Won", 8, false);
            Check(settled.ArenaWins == 12 && settled.ArenaMode == ArenaMode.Legacy, "historical 12th win settles");
            Check(profile.AcknowledgeRewardPresentation(settled.Id), "Legacy match acknowledgement");
        }
        Check(v19.SequenceEqual(File.ReadAllBytes(path + ".v19.bak")), "schema upgrade keeps a byte-exact V19 backup");
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true);
            Check(service.View().Mode == ArenaMode.Legacy && service.View().Reward.Wins == 12
                && service.View().Reward.Gold == profile.GrindTier.Gold(1100) && profile.RegularArenaLifetimeWins == 0,
                "V19 run pays Legacy chest and earns no Regular lifetime wins");
            Ok(service.AcknowledgeReward(runId));
            var current = service.Begin("v22-regular");
            Check(current.Error == null && current.Mode == ArenaMode.Regular && current.MaxWins == 5 && current.RunId != runId,
                "new run in migrated slot is Regular");
            Ok(service.AcknowledgeReward(runId));
            Check(service.View().RunId == current.RunId, "old reward retry preserves the newer run");
        }
    }

    private static void InstallLegacyDraft(LocalProfile profile, int version, string request, long seed)
    {
        var rules = DraftRules.Arena(version);
        profile.CommitChange(next => {
            next.ArenaRun = new ArenaRun {
                RunId = Guid.NewGuid().ToString("D"), Seed = seed, RulesVersion = version,
                Phase = ArenaPhase.ChoosingHero, HeroOffers = rules.HeroOffers(seed).ToList(),
                EntryGold = rules.EntryGold, EntryRequestId = request, GrindTier = next.GrindTier
            };
            next.GoldBalance -= rules.EntryGold;
            next.ArenaEntryRequestIds.Add(request);
            return true;
        });
    }

    private static void ModeSlots(string root)
    {
        string path = Path.Combine(root, "arena-mode-slots.xml");
        string classicId, undergroundId, regularId;
        using (var profile = new LocalProfile(path)) {
            Fund(profile);
            var regular = new ArenaService(profile, () => true);
            var classic = new ArenaService(profile, () => true, ArenaMode.Classic);
            var underground = new ArenaService(profile, () => true, ArenaMode.Underground);
            Check(classic.View().Mode == ArenaMode.Classic && underground.View().Mode == ArenaMode.Underground,
                "inactive slots expose their selected mode");
            Ok(regular.Begin("mode-template"));
            var template = profile.ArenaRun;
            Ok(regular.Retire());
            Ok(regular.AcknowledgeReward(template.RunId));
            var classicRun = template.Copy();
            classicRun.RunId = classicId = Guid.NewGuid().ToString("D");
            classicRun.EntryRequestId = "mode-classic";
            classicRun.Mode = ArenaMode.Classic;
            Ok(underground.Begin("mode-underground"));
            undergroundId = underground.View().RunId;
            profile.CommitChange(next => {
                next.SetArenaRun(classicRun.Mode, classicRun);
                next.ArenaEntryRequestIds.Add(classicRun.EntryRequestId);
                return true;
            });
            Draft(underground);
            Ok(regular.Begin("premium-isolation"));
            profile.CommitChange(next => {
                next.UndergroundArenaRun.DeckPremiums[0] = 1;
                next.UndergroundArenaRun.DraftedPremiums[0] = 1;
                return true;
            });
            string key = ArenaRules.DeckKey(undergroundId);
            Check(ArenaService.PremiumEntries(profile.FindArenaRunByDeckKey(key)).First().Premium == 1,
                "match deck key resolves its own pick-time premiums");
            Ok(underground.DisablePremiums());
            Check(profile.FindArenaRun(undergroundId).PremiumsDisabled && !profile.ArenaRun.PremiumsDisabled
                && !profile.FindArenaRun(classicId).PremiumsDisabled
                && ArenaService.PremiumEntries(profile.FindArenaRunByDeckKey(key)).All(card => card.Premium == 0),
                "disabling Underground premiums only affects its deck");
            Ok(regular.Retire());
            Ok(regular.AcknowledgeReward(regular.View().RunId));
            // Simulate a historical paid receipt even on a headless client without Classic packs.
            profile.CommitChange(next => {
                var old = next.ClassicArenaRun;
                old.End(true, FairPackRules.Standard);
                LocalProfile.PayArenaReward(next, old);
                return true;
            });
            Check(underground.AcknowledgeReward(classicId).Error != null, "another mode cannot claim a pending chest");
            var snapshot = profile.GetArenaRun(ArenaMode.Classic);
            snapshot.Reward.PackTypes.Clear();
            Check(classic.View().Reward.PackTypes.Count == 1, "mode snapshots detach nested reward data");
            Reject(() => profile.CommitChange(next => { next.UndergroundArenaRun.Mode = ArenaMode.Classic; return true; }), "run in wrong mode slot");
            Reject(() => profile.CommitChange(next => { next.UndergroundArenaRun.RunId = classicId; return true; }), "duplicate run id across slots");
            Reject(() => profile.CommitChange(next => { next.RegularArenaLifetimeWins = -1; return true; }), "negative lifetime wins");
            for (int i = 0; i < 21; i++) {
                Fund(profile);
                Ok(regular.Begin("mode-rolling-" + i));
                Ok(regular.Retire());
                Ok(regular.AcknowledgeReward(regular.View().RunId));
            }
            Check(profile.FeatsSnapshot().ArenaReceipts.Count == 20
                && profile.FeatsSnapshot().ArenaReceipts.Any(row => row.RunId == classicId && row.Mode == ArenaMode.Classic),
                "pruning preserves a different mode's pending receipt");
            var run = profile.FindArenaRun(undergroundId);
            var match = profile.Begin(ArenaRules.DeckKey(undergroundId), "arena-npc", 41, null, null, null, ArenaRules.Mode);
            Check(match.ArenaRunId == undergroundId && match.DeckHero == run.Hero, "match uses the deck key's run and hero");
        }
        using (var profile = new LocalProfile(path)) {
            var regular = new ArenaService(profile, () => true);
            var classic = new ArenaService(profile, () => true, ArenaMode.Classic);
            var underground = new ArenaService(profile, () => true, ArenaMode.Underground);
            Check(classic.View().RunId == classicId && classic.View().Phase == ArenaPhase.RewardPending
                && underground.View().RunId == undergroundId && underground.View().Phase == ArenaPhase.Ready
                && profile.Pending?.ArenaRunId == undergroundId, "each mode reloads its own run and phase");
            profile.RecoverInterrupted();
            Check(profile.History.Single().ArenaRunId == undergroundId && underground.View().Losses == 1
                && classic.View().Phase == ArenaPhase.RewardPending && regular.View().Phase == ArenaPhase.None,
                "restart settles only the interrupted match's mode");
            byte[] before = File.ReadAllBytes(path);
            Check(regular.Begin("mode-underground").Error == "Entry request already used."
                && File.ReadAllBytes(path).SequenceEqual(before), "entry request cannot be reused in another mode");
            Ok(regular.Begin("three-slots"));
            regularId = regular.View().RunId;
            Ok(classic.AcknowledgeReward(classicId));
            Ok(classic.AcknowledgeReward(classicId));
            Check(profile.FindArenaRun(classicId) == null && profile.FindArenaRun(undergroundId)?.Mode == ArenaMode.Underground
                && profile.FindArenaRun(regularId)?.Mode == ArenaMode.Regular, "reward acknowledgement only clears its own slot");
        }
    }

    private static void Gates(string root)
    {
        string path = Path.Combine(root, "arena-gates.xml");
        using var profile = new LocalProfile(path);
        Fund(profile, 149); var service = new ArenaService(profile, () => true);
        Unchanged(profile, path, () => service.Begin("poor"), "under 150");
        Fund(profile, 150); Ok(service.Begin("exact")); Check(profile.Gold == 0, "exact 150 entry");
        Ok(service.Retire()); Ok(service.AcknowledgeReward(service.View().RunId)); Fund(profile);
        var match = profile.Begin("mage", "mage", 101);
        Unchanged(profile, path, () => service.Begin("pending"), "pending match");
        profile.Settle(match.Id, "Won", 12, false);
        Unchanged(profile, path, () => service.Begin("reward"), "unacknowledged match reward");
        foreach (var tier in GrindTiers.Selectable) {
            using var paced = new LocalProfile(Path.Combine(root, "arena-pace-" + tier.Id + ".xml"), new ProfileOptions { GrindTier = tier.Id });
            Fund(paced); paced.SetGrindTier(tier.Id);
            var arena = new ArenaService(paced, () => true); Ok(arena.Begin("pace"));
            Check(paced.Gold == 850 && paced.ArenaRun.GrindTier == tier.Id, "flat entry and stamped pace " + tier.Id);
            Draft(arena); paced.CommitChange(next => { next.ArenaRun.Wins = 4; return true; });
            paced.SetGrindTier(tier == GrindTiers.Retail ? GrindTiers.Relaxed6x.Id : GrindTiers.Retail.Id);
            Ok(arena.Retire());
            Check(arena.View().Reward.Wins == 4 && arena.View().Reward.Gold == tier.Gold(300) && arena.View().Reward.Dust == tier.Dust(112),
                "retire uses stamped pace " + tier.Id);
        }
    }

    private static void Settlement(string root)
    {
        string path = Path.Combine(root, "arena-settlement.xml");
        using var profile = new LocalProfile(path); Fund(profile, 10000);
        var service = new ArenaService(profile, () => true); Ok(service.Begin("settle")); Draft(service);
        var initial = profile.ArenaRun;
        string pack = FairPackRules.NewestSet;
        foreach (string result in new[] { "Lost", "Conceded", "Abandoned" })
            Check(initial.SettleMatch(result, pack).Losses == 1 && initial.Losses == 0, result + " pure loss");
        Check(initial.SettleMatch("Won", pack).Wins == 1 && initial.Wins == 0, "pure win");
        Check(initial.SettleMatch("Tied", pack).Wins == 0 && initial.SettleMatch("Tied", pack).Losses == 0, "tie");
        Reject(() => initial.SettleMatch("bogus", pack), "bad match result");
        initial.Wins = 4;
        var finished = initial.SettleMatch("Won", pack);
        Check(finished.Wins == 5 && finished.Phase == ArenaPhase.RewardPending && finished.Reward.Gold == profile.GrindTier.Gold(450), "Regular five-win end");
        initial.Wins = 0; initial.Losses = 1; finished = initial.SettleMatch("Abandoned", pack);
        Check(finished.Losses == 2 && finished.Phase == ArenaPhase.RewardPending && finished.Reward.PackTypes.Count == 1, "Regular two-loss end");
        // The match, rating, lifetime wins and terminal reward share one commit.
        profile.CommitChange(next => { next.ArenaRun.Wins = 4; return true; });
        var pending = profile.Begin(ArenaRules.DeckKey(initial.RunId), "arena-npc", 1, null, null, 1300, ArenaRules.Mode);
        foreach (string stage in new[] { "write", "flush", "replace" }) {
            byte[] before = File.ReadAllBytes(path); int oldGold = profile.Gold;
            profile.CommitFailure = point => { if (point == stage) throw new IOException("Arena settle injected"); };
            try { profile.Settle(pending.Id, "Won", 8, false); throw new Exception("expected failure"); }
            catch (IOException) { }
            finally { profile.CommitFailure = null; }
            Check(before.SequenceEqual(File.ReadAllBytes(path)) && profile.Gold == oldGold && profile.ArenaRun.Wins == 4 && profile.RegularArenaLifetimeWins == 0, "terminal settlement failure");
        }
        int gold = profile.Gold; long dust = profile.DustBalance;
        profile.Settle(pending.Id, "Won", 8, false);
        Check(profile.ArenaRun.Phase == ArenaPhase.RewardPending && profile.Gold == gold + profile.ArenaRun.Reward.Gold
            && profile.DustBalance == dust + profile.ArenaRun.Reward.Dust && profile.FeatsSnapshot().ArenaReceipts.Count == 1
            && profile.RegularArenaLifetimeWins == 1, "terminal settlement and lifetime wins commit together");
        Reject(() => profile.CommitChange(next => {
            next.ArenaRun.Retired = true; next.ArenaReceipts.Last().Retired = true; return true;
        }), "retired terminal run");
        int paidGold = profile.Gold;
        Check(profile.Settle(pending.Id, "Won", 8, false).Id == pending.Id && profile.Gold == paidGold
            && profile.RegularArenaLifetimeWins == 1, "duplicate match settlement pays and counts once");
        Check(profile.AcknowledgeRewardPresentation(pending.Id), "terminal match receipt acknowledged");
        Ok(service.AcknowledgeReward(service.View().RunId)); Ok(service.Begin("loss-settle")); Draft(service);
        profile.CommitChange(next => { next.ArenaRun.Losses = 1; return true; });
        var loss = profile.Begin(ArenaRules.DeckKey(service.View().RunId), "arena-npc", 2, null, null, null, ArenaRules.Mode);
        profile.Settle(loss.Id, "Lost", 8, false);
        Check(profile.ArenaRun.Losses == 2 && profile.ArenaRun.Reward.Wins == 0 && profile.FeatsSnapshot().ArenaReceipts.Count == 2, "Regular two losses pay once");
    }

    private static void Compatibility(string root)
    {
        string path = Path.Combine(root, "arena-compat.xml");
        using (var profile = new LocalProfile(path)) Fund(profile);
        var old = File.ReadAllBytes(path);
        Check(!File.ReadAllText(path).Contains("Arena"), "current profile omits empty Arena elements");
        var data = Read(path); Write(path, data); Check(old.SequenceEqual(File.ReadAllBytes(path)), "old XML round trip byte identical");
        using (var profile = new LocalProfile(path)) {
            Check(profile.ArenaRun == null, "current profile starts without a run");
            profile.CommitChange(next => true);
            Check(old.SequenceEqual(File.ReadAllBytes(path)), "current profile no-op commit byte identical");
            var service = new ArenaService(profile, () => true); Ok(service.Begin("tamper")); Ok(service.Choose(0, 0)); Ok(service.Choose(1, 0)); Ok(service.Choose(2, 0));
        }
        var valid = Read(path);
        foreach (Action<LocalProfileData> mutate in new Action<LocalProfileData>[] {
            next => next.ArenaRun.Wins = 6, next => next.ArenaRun.Deck[0] = "TLC_248",
            next => next.ArenaRun.Picks[0].Offers.Reverse(), next => next.ArenaRun.EntryGold = 0,
            next => next.ArenaRun.Picks[0].PackageCards.Reverse(),
            next => { next.ArenaRun.Picks[0].PackageCards.Reverse(); next.ArenaRun.Deck.Reverse(1, 3); },
            next => { next.ArenaRun.Picks[0].PackageCards[0] = next.ArenaRun.Deck[1] = "UNKNOWN_COMPANION"; },
            next => next.ArenaRun.Picks[0].PackageCards.Clear(),
            next => next.ArenaRun.Deck.Reverse(1, 3),
            next => next.ArenaRun.Picks[1].PackageCards.Add("UNEXPECTED_CARD"),
            next => { next.ArenaRun.Picks[0].PackageCards[1] = next.ArenaRun.Deck[2] = next.ArenaRun.Deck[1]; },
            next => next.ArenaRun.HeroOffers.Reverse(), next => next.ArenaEntryRequestIds.Clear(),
            next => next.ArenaRun.Phase = ArenaPhase.Ready,
        }) {
            Write(path, valid); var tampered = Read(path); mutate(tampered); Write(path, tampered);
            byte[] bytes = File.ReadAllBytes(path);
            Reject(() => { using var bad = new LocalProfile(path); }, "tampered run");
            Check(bytes.SequenceEqual(File.ReadAllBytes(path)), "tamper rejection leaves file");
        }
    }

    private static void SaveVersion(string root)
    {
        string path = Path.Combine(root, "arena-v15-upgrade.xml");
        long draftId;
        using (var profile = new LocalProfile(path)) {
            Fund(profile);
            Check(Read(path).Version == LocalProfile.SaveVersion, "fresh profiles write the current version");
            draftId = profile.CreateDraft("Classic Mage", "HERO_08").Id;
            var service = new ArenaService(profile, () => true);
            InstallLegacyDraft(profile, version: 1, request: "v15-upgrade", seed: 15);
            Ok(service.Choose(0, 1));
            Ok(service.Choose(1, 2)); Ok(service.Choose(2, 0));
        }
        var legacy = Read(path);
        var before = legacy.ArenaRun;
        Check(before.Phase == ArenaPhase.Drafting && before.Picks.Count == 2 && legacy.Version == LocalProfile.SaveVersion,
            "new Arena run uses the current schema");
        legacy.Version = 15;
        legacy.Collection.Add(new LocalCardCount { Id = "CS2_029", Count = 1, Acquired = 1 });
        var classic = legacy.CustomDecks.Single(deck => deck.Id == draftId);
        classic.Format = null;
        classic.CardEntries = new List<LocalDeckCard> { new LocalDeckCard { Id = "CS2_029" } };
        Write(path, legacy);
        byte[] original = File.ReadAllBytes(path);
        Check(Read(path).Version == 15, "simulate an earlier Arena test build's V15 save");
        using (var profile = new LocalProfile(path)) {
            var run = profile.ArenaRun;
            Check(run.RunId == before.RunId && run.Phase == before.Phase && run.Picks.Count == before.Picks.Count
                && run.Picks.Zip(before.Picks, (a, b) => a.Index == b.Index && a.Offers.SequenceEqual(b.Offers)
                    && a.PackageCards.SequenceEqual(b.PackageCards)).All(same => same)
                && run.Deck.SequenceEqual(before.Deck) && run.PendingOffers.SequenceEqual(before.PendingOffers),
                "V15 upgrade keeps the run, phase, picks, deck and offer in progress");
        }
        Check(Read(path).Version == LocalProfile.SaveVersion && Read(path).Version > 15, "upgraded Arena save is current and 0.2.x preflight refuses it");
        Check(original.SequenceEqual(File.ReadAllBytes(path + ".v15.bak")), "V15 Arena upgrade keeps a byte-exact rollback backup");
        var migrated = Read(path);
        var standard = migrated.CustomDecks.Single(deck => deck.Id == draftId);
        Check(standard.Format == LocalProfile.StandardFormat && standard.Cards.SequenceEqual(new[] { "CORE_CS2_029" })
            && migrated.CoreGrants.Any(card => card.Id == "CORE_CS2_029" && card.Count >= 1),
            "V15 Arena save also receives the Classic deck migration and Core reprint");
        byte[] upgraded = File.ReadAllBytes(path);
        using (var profile = new LocalProfile(path)) Check(profile.ArenaRun.RunId == before.RunId, "upgraded Arena run reopens");
        Check(upgraded.SequenceEqual(File.ReadAllBytes(path)), "second open leaves upgraded Arena bytes unchanged");
    }

    // The pre-bump Arena test build (566bc92, on the owner's Steam Deck and lane 0) wrote Arena data at V15. This fixture is that
    // build's own output (a synthetic save generated by running the 566bc92 code: one finished run with a win, a loss and a claimed
    // reward, a second run Ready at 1-0, three Arena matches). This build must open it with the run, matches, receipts and gold intact.
    private static void PreBumpFixture(string root)
    {
        string source = Path.Combine(AppContext.BaseDirectory, "profile-fixtures", "v15-arena-566bc92.xml");
        string path = Path.Combine(root, "arena-566bc92", "profile.xml");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Copy(source, path);
        byte[] original = File.ReadAllBytes(path);
        var before = Read(path);
        Check(before.Version == 15 && before.ArenaRun != null && before.Matches.Count(m => m.Mode == ArenaRules.Mode) == 3
            && before.ArenaReceipts.Count == 1 && before.ArenaEntryRequestIds.Count == 2, "fixture is the pre-bump V15 Arena save");
        using (var profile = new LocalProfile(path)) {
            var run = profile.ArenaRun;
            Check(run.RunId == "30e426b2-b08b-4489-9584-dddd439541b2" && run.Phase == ArenaPhase.Ready && run.Wins == 1 && run.Losses == 0
                && run.Deck.Count == 30 && run.Deck.SequenceEqual(before.ArenaRun.Deck), "the run in progress survives the upgrade");
            Check(profile.Gold == before.GoldBalance && profile.History.Count(m => m.Mode == ArenaRules.Mode) == 3, "gold and Arena matches survive");
            var view = new ArenaService(profile, () => true).View();
            Check(view.Mode == ArenaMode.Legacy && view.MaxWins == 12 && view.MaxLosses == 3
                && view.Error == null && view.Phase == ArenaPhase.Ready && view.Wins == 1 && view.Slot == 30 && view.MaxSlot == 30
                && view.OfferPackages.Count == 0 && run.RulesVersion == 1 && run.Picks.Count == 30
                && run.Picks.All(pick => pick.PackageCards.Count == 0), "the upgraded v1 run is playable");
            profile.CommitChange(next => true);
        }
        var after = Read(path);
        Check(after.Version == LocalProfile.SaveVersion && after.ArenaReceipts.Count == 1 && after.ArenaReceipts[0].Mode == ArenaMode.Legacy && after.ArenaEntryRequestIds.Count == 2,
            "upgraded to the current version with receipts and spent entry ids");
        Check(original.SequenceEqual(File.ReadAllBytes(path + ".v15.bak")), "byte-exact V15 backup for a rollback");
        Check(!File.ReadAllText(path).Contains("PackageCards") && !File.ReadAllText(path).Contains("PendingPackages"),
            "legacy picks do not serialize package fields");

        string v20Path = Path.Combine(root, "arena-v20-upgrade.xml");
        after.Version = 20;
        Write(v20Path, after);
        byte[] v20 = File.ReadAllBytes(v20Path);
        using (var upgraded = new LocalProfile(v20Path)) {
            var run = upgraded.ArenaRun;
            var receipt = upgraded.FeatsSnapshot().ArenaReceipts.Single();
            Check(run.RulesVersion == 1 && run.RunId == after.ArenaRun.RunId && run.Phase == ArenaPhase.Ready
                && run.Deck.SequenceEqual(after.ArenaRun.Deck) && receipt.RulesVersion == 1
                && receipt.RunId == after.ArenaReceipts.Single().RunId, "V20 upgrade keeps the legacy v1 run and receipt");
        }
        Check(Read(v20Path).Version == LocalProfile.SaveVersion && LocalProfile.SaveVersion >= 21,
            "opening a V20 Arena profile writes the current schema version above V20");
        Check(v20.SequenceEqual(File.ReadAllBytes(v20Path + ".v20.bak")), "V20 Arena upgrade keeps a byte-exact rollback backup");
    }

    private static void V3SaveVersion(string root)
    {
        string path = Path.Combine(root, "arena-v3-v21-upgrade.xml");
        using (var profile = new LocalProfile(path)) {
            Fund(profile);
            InstallLegacyDraft(profile, version: 3, request: "v21-v3", seed: 21);
            var service = new ArenaService(profile, () => true);
            Ok(service.Choose(0, 0)); Ok(service.Choose(1, 0));
        }
        var old = Read(path);
        old.Version = 21;
        Write(path, old);
        byte[] v21 = File.ReadAllBytes(path);
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true);
            var view = service.View();
            Check(view.Mode == ArenaMode.Legacy && view.Phase == ArenaPhase.Drafting && view.Slot == 2
                && profile.ArenaRun.RulesVersion == 3 && view.Deck.SequenceEqual(old.ArenaRun.Deck)
                && view.Offers.SequenceEqual(old.ArenaRun.PendingOffers), "V21 reload preserves actual v3 Legacy package and next pick");
            while (view.Phase == ArenaPhase.Drafting) { view = service.Choose(view.Slot, 0); Ok(view); }
            SettleLosses(profile, service);
        }
        Check(v21.SequenceEqual(File.ReadAllBytes(path + ".v21.bak")), "v3 Legacy upgrade keeps a byte-exact V21 backup");
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true);
            Check(service.View().Phase == ArenaPhase.RewardPending && service.View().Mode == ArenaMode.Legacy
                && service.View().Losses == 3 && profile.ArenaRun.RulesVersion == 3, "v3 Legacy chest reloads");
            Ok(service.AcknowledgeReward(old.ArenaRun.RunId));
            Ok(service.Begin("v22-v3"));
            Draft(service);
        }
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true);
            Check(service.View().Mode == ArenaMode.Regular && service.View().Phase == ArenaPhase.Ready
                && profile.ArenaRun.RulesVersion == 3 && Read(path).Version == LocalProfile.SaveVersion,
                "the next run persists as Regular v3 on the current schema");
            SettleLosses(profile, service);
            Check(service.View().Phase == ArenaPhase.RewardPending && service.View().Losses == 2, "Regular v3 settles at two losses");
            Ok(service.AcknowledgeReward(service.View().RunId));
        }
        using (var profile = new LocalProfile(path)) {
            var receipts = profile.FeatsSnapshot().ArenaReceipts;
            Check(profile.ArenaRun == null && receipts.Select(row => row.Mode).SequenceEqual(new[] { ArenaMode.Legacy, ArenaMode.Regular })
                && receipts.All(row => row.RulesVersion == 3), "claim preserves both v3 receipts after reload");
        }
    }

    private static void SettleLosses(LocalProfile profile, ArenaService service)
    {
        var view = service.View();
        for (int loss = view.Losses + 1; loss <= view.MaxLosses; loss++) {
            var pending = profile.Begin(ArenaRules.DeckKey(view.RunId), "arena-npc", loss, null, null, null, ArenaRules.Mode);
            var settled = profile.Settle(pending.Id, "Lost", 8, false);
            Check(settled.ArenaMode == view.Mode && settled.ArenaLosses == loss, "loss settles in its saved mode");
            Check(profile.AcknowledgeRewardPresentation(settled.Id), "match receipt acknowledged");
        }
    }

    private static void PackageResume(string root)
    {
        using var table = typeof(DraftRules).Assembly.GetManifestResourceStream("SoloStone.Arena.legendary-groups-v1.json");
        Check(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(table)) ==
            "95ADC70B5DECE92FD1F81B5F995EAF8A02ECA6B860B82727C63C60137362C698", "pin the current curated table and v2 replacements");
        // Captured from 2eb0433a. This seed offers the v2 Druid leader that v3 replaced with Restore the Wild.
        const int seed = 21;
        const string hero = "HERO_06", leader = "TLC_257";
        var rules = DraftRules.Arena(2);
        string path = Path.Combine(root, "arena-v2-resume.xml");
        using (var profile = new LocalProfile(path))
        {
            Fund(profile);
            InstallLegacyDraft(profile, version: 2, request: "v2-resume", seed: seed);
        }
        var v21 = Read(path);
        v21.Version = 21;
        Write(path, v21);
        byte[] original = File.ReadAllBytes(path);
        var trace = new List<string>();
        // Reload across every boundary, including the pending package and completed deck.
        for (int slot = 0; slot <= rules.MaxSlot + 1; slot++)
        {
            using var profile = new LocalProfile(path);
            var service = new ArenaService(profile, () => true);
            var view = service.View();
            Check(profile.ArenaRun.RulesVersion == 2, "resuming never upgrades the draft");
            if (slot > rules.MaxSlot) {
                Check(view.Phase == ArenaPhase.Ready && view.Mode == ArenaMode.Legacy && view.Deck.Count == rules.DeckSize, "v2 ready");
                SettleLosses(profile, service);
                break;
            }
            trace.Add(string.Join(",", slot == 0 ? view.HeroOffers : view.Offers));
            int index = slot == 0 ? view.HeroOffers.ToList().IndexOf(hero)
                : slot == 1 ? view.Offers.ToList().IndexOf(leader) : slot == 2 ? 1 : 0;
            Check(index >= 0, "v2 preserves the canonical hero and package offers");
            if (slot == 1) trace.Add(string.Join(",", view.OfferPackages[index]));
            Ok(service.Choose(slot, index));
        }
        Check(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", trace)))) ==
            "415B0EFC4A41F362F5A2087E4F27C2399662248F2E8D09CC551FE5BE0E4EC3B7", "v2 resumes the canonical hero, package and all 26 subsequent offers");
        Check(original.SequenceEqual(File.ReadAllBytes(path + ".v21.bak")), "v2 Legacy upgrade keeps a byte-exact V21 backup");
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true);
            Check(service.View().Phase == ArenaPhase.RewardPending && service.View().Losses == 3, "v2 Legacy terminal chest reloads");
            Ok(service.AcknowledgeReward(v21.ArenaRun.RunId));
        }
        using (var profile = new LocalProfile(path)) {
            var receipt = profile.FeatsSnapshot().ArenaReceipts.Single();
            Check(profile.ArenaRun == null && receipt.Mode == ArenaMode.Legacy && receipt.RulesVersion == 2,
                "v2 Legacy receipt outlives chest acknowledgement");
        }
    }

    private static void LegacyDraft(string root)
    {
        string source = Path.Combine(AppContext.BaseDirectory, "profile-fixtures", "v15-arena-566bc92.xml");
        var fixture = Read(source);
        var rules = DraftRules.Arena(1);
        Check(!rules.Pool.Any(card => GenerationBans.Banned(card)), "legacy v1 pool excludes all banned groups");
        string path = Path.Combine(root, "arena-v1-mid-draft.xml");
        // Seed an old save's run before and after the legendary pick, with its stored offers.
        foreach (int picks in new[] { 0, 12 })
        {
            using (var profile = new LocalProfile(path))
            {
                var run = fixture.ArenaRun.Copy();
                run.Phase = ArenaPhase.Drafting; run.Wins = run.Losses = 0;
                run.PendingOffers = run.Picks[picks].Offers.ToList();
                run.Picks = run.Picks.Take(picks).ToList();
                run.Deck = run.Deck.Take(picks).ToList();
                profile.CommitChange(next => {
                    if (!next.ArenaEntryRequestIds.Contains(run.EntryRequestId)) next.ArenaEntryRequestIds.Add(run.EntryRequestId);
                    next.ArenaRun = run;
                    return true;
                });
            }
            using var resumed = new LocalProfile(path);
            var service = new ArenaService(resumed, () => true);
            var view = service.View();
            Check(view.Slot == picks + 1 && view.MaxSlot == 30 && view.OfferPackages.Count == 0
                && view.Offers.SequenceEqual(fixture.ArenaRun.Picks[picks].Offers), "legacy mid-draft resumes the exact offer");
            while (view.Phase == ArenaPhase.Drafting) {
                Check(view.Offers.All(id => Cards.FromId(id)[GameTag.QUEST] == 0), "legacy v1 never offers a Quest");
                view = service.Choose(view.Slot, 0); Ok(view);
            }
            Check(view.Phase == ArenaPhase.Ready && view.Slot == rules.MaxSlot && view.Deck.Count == rules.DeckSize
                && resumed.ArenaRun.Picks.Count == 30 && resumed.ArenaRun.Picks.All(pick => pick.PackageCards.Count == 0)
                && !File.ReadAllText(path).Contains("PackageCards"), "legacy draft completes with 30 single-card picks");
        }
    }

    // Offers and rewards are stored history: a card-pool, rules or pace change after they were made must neither fail the load nor
    // reroll the pick in progress. Simulated by editing the saved record to values today's rules would not generate.
    private static void StoredHistory(string root)
    {
        string path = Path.Combine(root, "arena-stored.xml");
        string shown;
        using (var profile = new LocalProfile(path)) {
            Fund(profile); var service = new ArenaService(profile, () => true);
            Ok(service.Begin("old-run")); Ok(service.Retire()); Ok(service.AcknowledgeReward(service.View().RunId));
            Ok(service.Begin("live-run")); Ok(service.Choose(0, 0));
            for (int slot = 1; slot <= 5; slot++) Ok(service.Choose(slot, 1));
            shown = string.Join(",", service.View().Offers);
            Check(service.View().Slot == 6 && service.View().Offers.Count == 3, "mid-draft");
        }
        string Other(Rarity rarity, IEnumerable<string> used) => Cards.All.First(c => c.Rarity == rarity && c.Collectible && !used.Contains(c.Id)).Id;
        var data = Read(path); var run = data.ArenaRun;
        run.PendingOffers[2] = Other(Cards.FromId(run.PendingOffers[2]).Rarity, run.PendingOffers.Concat(run.Deck));
        run.Picks[0].Offers[0] = Other(Rarity.LEGENDARY, run.Picks[0].Offers);   // an unchosen legendary the current pool would not have offered
        // A card the engine no longer knows, and a legendary in a later pick (a rarity fix in card data): neither may lock the save.
        run.Picks[0].Offers[2] = "GONE_ARENA_CARD"; run.Picks[1].Offers[0] = Other(Rarity.LEGENDARY, run.Picks[1].Offers);
        run.PendingOffers[0] = "GONE_ARENA_PENDING";
        run.HeroOffers[2] = LocalCoreProgression.Heroes.First(hero => !run.HeroOffers.Contains(hero));
        data.ArenaReceipts[0].Reward.Gold += 1; data.ArenaReceipts[0].Reward.Dust += 1;
        Write(path, data);
        string edited = string.Join(",", run.PendingOffers);
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true);
            Check(string.Join(",", service.View().Offers) == edited && edited != shown, "stored offer is shown unchanged after the rules moved on");
            Ok(service.Choose(6, 2)); Check(profile.ArenaRun.Deck.Last() == edited.Split(',')[2], "the pick takes the stored offer");
            Check(service.View().Slot == 7 && profile.FeatsSnapshot().ArenaReceipts[0].Reward.Gold > 0, "run continues, receipt loads");
        }
    }

    // Retail Arena card quality (#520): drafted copies use the best premium version owned, frozen at pick time.
    // Tier budgets are per version (a Signature copy never spends a Golden one), a tier at the deck maximum (1 legendary,
    // 2 otherwise) covers every drafted copy, a Diamond covers only the first, and Arena's lack of a copy limit is why the
    // "full playset" case exists at all (own 2 golden, draft 5: all golden).
    private static void Premiums(string root)
    {
        Check(ArenaRun.PremiumPlan(3, 2, 0, 0, 1).SequenceEqual(new[] { 1, 0, 0 }), "one golden covers only the first copy");
        Check(ArenaRun.PremiumPlan(5, 2, 0, 0, 2).SequenceEqual(new[] { 1, 1, 1, 1, 1 }), "a full golden playset covers every copy");
        Check(ArenaRun.PremiumPlan(3, 2, 0, 1, 1).SequenceEqual(new[] { 3, 1, 0 }), "signature then golden then normal");
        Check(ArenaRun.PremiumPlan(2, 2, 1, 1, 0).SequenceEqual(new[] { 2, 3 }), "diamond first copy, signature second");
        Check(ArenaRun.PremiumPlan(3, 1, 0, 1, 0).SequenceEqual(new[] { 3, 3, 3 }), "one signature legendary covers every copy");
        Check(ArenaRun.PremiumPlan(4, 2, 1, 0, 1).SequenceEqual(new[] { 2, 1, 0, 0 }), "diamond, golden, then normal");
        Check(ArenaRun.PremiumPlan(2, 2, 0, 0, 0).SequenceEqual(new[] { 0, 0 }), "no premium copies owned drafts Normal");

        string path = Path.Combine(root, "arena-premium.xml");
        // Neutral collectible cards of the active meta, so IsAvailable (the premium ownership gate) is true for each.
        var pool = LocalCardCatalog.ActivePoolIds().Select(Known).Where(card => card != null && card.Class == CardClass.NEUTRAL
            && card.Type == CardType.MINION && LocalClassRewards.IsAvailable(card.Id)).ToList();
        Check(pool.Count(card => card.Rarity == Rarity.COMMON) >= 8 && pool.Any(card => card.Rarity == Rarity.LEGENDARY), "premium test pool");
        string legendary = pool.First(card => card.Rarity == Rarity.LEGENDARY).Id;
        // One golden owned / a golden playset / signature+golden / diamond+golden / unowned during the draft.
        var targets = pool.Where(card => card.Rarity == Rarity.COMMON && card.Id != legendary).Select(card => card.Id).Take(5).ToList();
        // Three unowned fillers, so a wanted filler still leaves two distinct offer mates (offers must be three distinct ids).
        string[] fillers = pool.Where(card => card.Rarity == Rarity.RARE && !targets.Contains(card.Id) && card.Id != legendary)
            .Take(3).Select(card => card.Id).ToArray();
        // These sequences exercise V1 single-card picks. The V2 package runs through the real transport checks.
        void BeginLegacy(ArenaService service, LocalProfile profile, string requestId)
        {
            InstallLegacyDraft(profile, version: 1, request: requestId, seed: 1);
            Ok(service.Choose(0, 0));
        }
        void Grant(LocalProfile owner, string id, int premium, int copies) =>
            owner.CommitChange(next => {
                var row = next.PremiumCollection.SingleOrDefault(entry => entry.Id == id && entry.Premium == premium);
                if (row == null) { row = new LocalCardCount { Id = id, Premium = premium }; next.PremiumCollection.Add(row); }
                row.Count = checked(row.Count + copies); row.Acquired = Math.Min(2, row.Count); return true;
            });

        string runId; ArenaView view;
        using (var profile = new LocalProfile(path)) {
            Fund(profile);
            Grant(profile, targets[0], 1, 1);                       // one golden
            Grant(profile, targets[1], 1, 2);                       // golden playset
            Grant(profile, targets[2], 3, 1); Grant(profile, targets[2], 1, 1);   // one signature + one golden
            Grant(profile, targets[3], 2, 1); Grant(profile, targets[3], 1, 1);   // one diamond + one golden
            Grant(profile, legendary, 1, 1);                       // one golden legendary (a full playset at maximum 1)
            var service = new ArenaService(profile, () => true);
            BeginLegacy(service, profile, "premium");
            // Picks are driven, not hoped for: two copies of the legendary, the owned-premium targets, then unowned fillers.
            void Offer(string wanted) => profile.CommitChange(next =>
                { next.ArenaRun.PendingOffers = new[] { wanted }.Concat(fillers.Where(id => id != wanted)).Take(3).ToList(); return true; });
            var order = new List<string> { legendary, legendary, targets[0], targets[0],
                targets[1], targets[1], targets[1], targets[2], targets[2], targets[2],
                targets[3], targets[3], targets[3], targets[4], targets[4] }
                .Concat(Enumerable.Repeat(fillers[0], 8)).Concat(Enumerable.Repeat(fillers[1], 7)).ToList();
            Check(order.Count == 30, "premium draft order fills the deck");
            for (int slot = 1; slot <= 30; slot++) {
                string wanted = order[slot - 1];
                Offer(wanted);
                view = service.View();
                int copy = view.Deck.Count(id => id == wanted) + 1;
                int expected = ArenaRun.PremiumPlan(copy, wanted == legendary ? 1 : 2,
                    profile.OwnedCount(wanted, 2), profile.OwnedCount(wanted, 3), profile.OwnedCount(wanted, 1))[copy - 1];
                Check(view.OfferPremiums.Count == 3 && view.OfferPremiums[0] == expected,
                    "offer " + slot + " shows the premium the next copy would get (" + wanted + ":" + expected + ")");
                Ok(service.Choose(slot, 0));
            }
            view = service.View();
            Check(view.Phase == ArenaPhase.Ready, "premium run ready");
            var deck = view.Deck; var premiums = view.DeckPremiums;
            Check(premiums.Count == 30 && deck.Count == 30, "premium per deck copy");
            void CheckCopies(string id, params int[] expectedPremiums) => Check(deck.Zip(premiums, (card, premium) => (card, premium))
                .Where(row => row.card == id).Select(row => row.premium).SequenceEqual(expectedPremiums), id + " copies " + string.Join(",", expectedPremiums));
            CheckCopies(legendary, 1, 1);
            CheckCopies(targets[0], 1, 0);
            CheckCopies(targets[1], 1, 1, 1);
            CheckCopies(targets[2], 3, 1, 0);
            CheckCopies(targets[3], 2, 1, 0);
            CheckCopies(targets[4], 0, 0);
            Check(deck.Zip(premiums, (card, premium) => (card, premium)).Where(row => row.card == fillers[0] || row.card == fillers[1])
                .All(row => row.premium == 0), "unowned cards draft Normal");
            runId = view.RunId;
        }
        using (var profile = new LocalProfile(path)) {
            var run = profile.ArenaRun;
            var reopened = ArenaService.PremiumEntries(run);
            Check(run.RunId == runId && reopened.Count == 30 && reopened.Select(entry => entry.Id).SequenceEqual(run.Deck)
                && reopened.Select(entry => entry.Premium).SequenceEqual(ArenaService.PaddedPremiums(run)), "premium entries reopen with the run");
            // Frozen at pick time (retail): gaining a golden playset for an unowned drafted card changes nothing already drafted.
            string draftedUnowned = run.Deck.First(id => id == fillers[0] || id == fillers[1]);
            profile.CommitChange(next => { next.PremiumCollection.Add(new LocalCardCount { Id = draftedUnowned, Premium = 1, Count = 2, Acquired = 2 }); return true; });
            Check(profile.ArenaRun.DeckPremiums.SequenceEqual(run.DeckPremiums) && profile.ArenaRun.Deck.SequenceEqual(run.Deck),
                "a later craft never rewrites drafted premiums");
        }
        // A run drafted before premiums (no DeckPremiums rows) keeps loading, its old picks stay Normal and new picks get premiums.
        string legacy = Path.Combine(root, "arena-premium-legacy.xml");
        using (var profile = new LocalProfile(legacy)) {
            Fund(profile); var service = new ArenaService(profile, () => true);
            BeginLegacy(service, profile, "legacy");
            profile.CommitChange(next => { next.ArenaRun.PendingOffers = new List<string> { targets[0], fillers[0], fillers[1] }; return true; });
            Ok(service.Choose(1, 0));
            var data = Read(legacy); Check(data.ArenaRun.Deck.Count == 1 && data.ArenaRun.DeckPremiums.Count == 0, "legacy save has no premium rows");
        }
        using (var profile = new LocalProfile(legacy)) {
            var service = new ArenaService(profile, () => true);
            var view2 = service.View();
            Check(view2.Deck.Count == 1 && view2.DeckPremiums.SequenceEqual(new[] { 0 }), "legacy pick reads as Normal");
            Grant(profile, targets[0], 1, 1);   // the golden copy is gained between sessions, after the legacy pick
            profile.CommitChange(next => { next.ArenaRun.PendingOffers = new List<string> { targets[0], fillers[0], fillers[1] }; return true; });
            Ok(service.Choose(2, 0));
            Check(service.View().DeckPremiums.SequenceEqual(new[] { 0, 1 }), "the next pick of the same card takes the golden copy");
            Check(profile.ArenaRun.DeckPremiums.SequenceEqual(new[] { 0, 1 }), "the run commit stored the padded premiums");
        }
        // Tampered premium rows refuse the save.
        var saved = Read(path);
        foreach (Action<LocalProfileData> mutate in new Action<LocalProfileData>[] {
            next => next.ArenaRun.DeckPremiums[0] = 4,
            next => next.ArenaRun.DeckPremiums[0] = -1,
            next => next.ArenaRun.DeckPremiums = next.ArenaRun.DeckPremiums.Take(3).ToList(),
        }) {
            Write(path, saved); var tampered = Read(path); mutate(tampered); Write(path, tampered);
            Reject(() => { using var bad = new LocalProfile(path); }, "tampered premium row");
        }
        Write(path, saved); using (new LocalProfile(path)) { }
    }

    private static Card Known(string id) { try { return Cards.FromId(id); } catch (KeyNotFoundException) { return null; } }

    private static void Registry(string root)
    {
        using var profile = new LocalProfile(Path.Combine(root, "arena-registry.xml"));
        // Binding is explicit (NativeUIProbe.BindSave): the crafting ledger no longer sets Arena as a side effect.
        var service = new ArenaService(profile, () => true);
        ArenaServiceRegistry.Current = service;
        CraftingLedgerRegistry.Current = new LocalCraftingLedger(profile);
        CraftingLedgerRegistry.Current = null;
        Check(ReferenceEquals(ArenaServiceRegistry.Current, service), "ledger changes never rebind or clear Arena");
        ArenaServiceRegistry.Current = null;
    }

    private static void Bot()
    {
        double high = 0, low = 0, highSynergy = 0, lowSynergy = 0;
        for (int seed = 0; seed < 100; seed++) {
            var best = DraftBot.Draft(seed, 1); var weaker = DraftBot.Draft(seed, 0);
            var repeat = DraftBot.Draft(seed, 1);
            Check(best.Deck.Count == 30 && weaker.Deck.Count == 30 && best.Deck.SequenceEqual(repeat.Deck)
                && best.Hero == repeat.Hero && best.Quality == repeat.Quality && best.Synergy == repeat.Synergy, "valid deterministic bot draft");
            Check(best.LegendaryGroup == weaker.LegendaryGroup && best.Deck.Take(4)
                .SequenceEqual(new[] { best.LegendaryGroup.Legendary }.Concat(best.LegendaryGroup.Cards)), "bot drafts the package first at both skills");
            LocalDecks.ValidateRunes(best.Deck.Select(Cards.FromId), LocalDecks.HeroClass(best.Hero));
            high += best.Quality; low += weaker.Quality;
            highSynergy += best.Synergy; lowSynergy += weaker.Synergy;
        }
        Check(high > low && highSynergy > lowSynergy, "skill 1 has higher mean quality and synergy");
        Console.WriteLine($"PASS Arena NPC drafts (100 paired seeds): skill 1 quality {high/100:F4}, synergy {highSynergy/100:F4}; skill 0 quality {low/100:F4}, synergy {lowSynergy/100:F4}");
    }

    private static void BuildArounds()
    {
        Func<Card, int> Fit(string id, params string[] deck) => DraftRules.Support(id, deck.Select(Cards.FromId));
        var choose = Fit("CORE_OG_044");
        Check(choose(Cards.FromId("CORE_EX1_154")) == 3 && choose(Cards.FromId("CORE_OG_044")) < 3,
            "a Choose One payoff is not itself a Choose One play");
        Check(Fit("TLC_836")(Cards.FromId("CORE_EX1_509")) == 3 && Fit("TLC_836")(Cards.FromId("CORE_EX1_154")) == 0,
            "Niri needs a one-cost card");
        var amalgam = Cards.FromId("DINO_435");
        Check(Fit("CAP_106")(Cards.FromId("CAP_102")) == 3 && Fit("CAP_106")(Cards.FromId("CORE_EX1_509")) == 0
            && amalgam.IsRace(Race.PIRATE) && Fit("CAP_106")(amalgam) == 0 && DraftRules.FitsEsho(amalgam),
            "Crowley counts Cannoneer spells and specific Pirates, Esho allows Amalgams");
        Check(Fit("TLC_426")(Cards.FromId("CORE_EX1_509")) == 3 && Fit("TLC_426")(Cards.FromId("CORE_EX1_154")) == 0,
            "unrelated spells do not advance the Murloc quest");
        var murloc = Cards.FromId("CORE_EX1_509");
        Check(Fit("TLC_229")(murloc) == 3 && Fit("TLC_229", murloc.Id)(murloc) == 0, "favor missing types");
        var beast = DraftRules.Arena().Pool.First(c => c.IsRace(Race.BEAST) && c.ATK == 3);
        Check(Fit("TLC_830")(beast) == 3 && Fit("TLC_830", beast.Id)(beast) == 2 && Fit("TLC_830", beast.Id, beast.Id)(beast) == 1, "favor missing Attack values");
        Check(Fit("CATA_458")(Cards.FromId("CORE_EX1_154")) == 3 && Fit("CORE_EX1_012")(Cards.FromId("CAP_102")) == 0,
            "Spell Damage favors scaling damage spells");
    }

    private static void BuildAroundDrafts()
    {
        var rules = DraftRules.Arena();
        var esho = rules.GroupFor("TLC_110");
        bool sawPivot = false;
        foreach (var hero in rules.Heroes)
        {
            var deck = new List<string> { esho.Legendary };
            deck.AddRange(esho.Cards);
            for (int slot = 2; slot <= rules.MaxSlot; slot++)
            {
                var choices = rules.Offers(7201, slot, hero, deck).Select(Cards.FromId).ToArray();
                Check(choices.Any(DraftRules.FitsEsho), "Esho has a compatible choice for " + hero + " at " + slot);
                sawPivot |= choices.Any(c => !DraftRules.FitsEsho(c));
                deck.Add(DraftBot.Pick(7201, slot, choices, deck.Select(Cards.FromId).ToArray(), esho, 0).Id);
            }
            Check(Card.MinionsShareRace(deck.Skip(1).Select(Cards.FromId)), "Esho is active after a low-skill draft");
        }
        Check(sawPivot, "Esho leaves alternatives");
        var pivot = new[] { esho.Legendary }.Concat(esho.Cards).Append("CORE_EX1_509").Select(Cards.FromId);
        Check(DraftRules.Support(esho.Legendary, pivot)(Cards.FromId(esho.Cards[0])) == 0,
            "a different tribe releases the Esho restriction");

        var ladder = rules.GroupFor("TLC_830");
        int complete = 0;
        for (int seed = 0; seed < 24; seed++)
        {
            var deck = new List<string> { ladder.Legendary };
            deck.AddRange(ladder.Cards);
            for (int slot = 2; slot <= rules.MaxSlot; slot++)
            {
                var choices = rules.Offers(seed, slot, ladder.Hero, deck).Select(Cards.FromId).ToArray();
                deck.Add(DraftBot.Pick(seed, slot, choices, deck.Select(Cards.FromId).ToArray(), ladder, 0.75).Id);
            }
            var attacks = deck.Select(Cards.FromId).Where(c => c.IsRace(Race.BEAST)).Select(c => c.ATK).ToHashSet();
            if (new[] { 1, 3, 5, 7 }.All(attacks.Contains)) complete++;
        }
        Check(complete >= 18, "Beast Ladder covers all printed Attack values in " + complete + "/24 drafts");
    }

    private static void SynergyNudge()
    {
        BuildArounds();
        BuildAroundDrafts();
        var rules = DraftRules.Arena();
        var legacy = DraftRules.Arena(1);
        var baseline = DraftRules.WithPool(rules.Pool, DraftRules.CurrentVersion, synergyNudge: false);
        Check(rules.SynergyEarlyChance == 35 && rules.SynergyLateChance == 15
            && rules.SynergyEmergentThreshold == 2 && rules.SynergyCopyDecayPercent == 50, "synergy nudge rules load from table");
        Check(legacy.SynergyEarlyChance == 0 && legacy.SynergyLateChance == 0, "legacy v1 disables synergy nudge");
        Check(baseline.SynergyEarlyChance == 0 && baseline.SynergyLateChance == 0, "baseline test helper disables synergy nudge");

        // Legacy v1 never fires the nudge trace.
        int legacyFires = 0;
        DraftRules.NudgeTrace = _ => legacyFires++;
        try {
            var v1Deck = new[] { legacy.Offers(11, 1, "HERO_08", Array.Empty<string>())[0] };
            for (int seed = 0; seed < 50; seed++) legacy.Offers(seed, 2, "HERO_08", v1Deck);
        } finally { DraftRules.NudgeTrace = null; }
        Check(legacyFires == 0, "legacy v1 never triggers synergy nudge");

        var vanillaFillers = new[] { "CS2_182", "CS2_186", "CS2_200" }.Select(Cards.FromId).ToArray();
        Check(vanillaFillers.All(card => card.Class == CardClass.NEUTRAL && card.Races.Count == 0
            && string.IsNullOrWhiteSpace(card.Text)), "controlled pool fillers are keyword-free and tribeless");
        string filler = vanillaFillers[0].Id;
        KeywordMatching(vanillaFillers[0]);
        AmalgamNudge(rules, vanillaFillers);

        // Siamat's offer synergy is Elemental only. Minion is too broad to activate an offer nudge.
        var narrowTribeGroup = rules.GroupFor("CORE_ULD_178");
        Check(narrowTribeGroup != null && narrowTribeGroup.Synergy.Races.SequenceEqual(new[] { Race.ELEMENTAL })
            && narrowTribeGroup.Synergy.Keywords.Count == 0 && narrowTribeGroup.Synergy.CardType == CardType.MINION,
            "Siamat anchors a race-only offer nudge");
        bool IsElemental(string id) => DraftRules.CardRaces(Cards.FromId(id)).Contains(Race.ELEMENTAL);
        var keywordGroup = rules.LegendaryGroups.OrderBy(g => g.Legendary, StringComparer.Ordinal)
            .First(g => g.Hero != null && g.Synergy.Races.Count == 0 && g.Synergy.Keywords.Count > 0);
        bool MatchesKeywordGroup(string id)
        {
            var card = Cards.FromId(id);
            return keywordGroup.Synergy.Keywords.Any(keyword => DraftRules.HasKeyword(card, card.Text, keyword));
        }

        var tribeEarlyDeck = new[] { narrowTribeGroup.Legendary }.Concat(narrowTribeGroup.Cards).ToArray();
        var tribeLateDeck = tribeEarlyDeck.Concat(Enumerable.Repeat(filler, 25)).ToArray();
        var kwEarlyDeck = new[] { keywordGroup.Legendary }.Concat(keywordGroup.Cards).ToArray();

        // Determinism on nudged offers.
        for (int seed = 0; seed < 30; seed++) {
            var first = rules.Offers(seed, 2, narrowTribeGroup.Hero, tribeEarlyDeck);
            var second = rules.Offers(seed, 2, narrowTribeGroup.Hero, tribeEarlyDeck);
            Check(first.SequenceEqual(second), "nudged offers are deterministic");
        }

        int earlyFires = 0, lateFires = 0;
        var posCounts = new int[rules.OfferSize];
        int tribeNudgeHits = 0, tribeBaseHits = 0, kwNudgeHits = 0, kwBaseHits = 0;
        const int Samples = 300;
        for (int seed = 0; seed < Samples; seed++) {
            DraftRules.NudgeTrace = pos => { earlyFires++; posCounts[pos]++; };
            IReadOnlyList<string> offered;
            try { offered = rules.Offers(seed + 1000, 2, narrowTribeGroup.Hero, tribeEarlyDeck); }
            finally { DraftRules.NudgeTrace = null; }
            tribeNudgeHits += offered.Count(IsElemental);
            tribeBaseHits += baseline.Offers(seed + 1000, 2, narrowTribeGroup.Hero, tribeEarlyDeck).Count(IsElemental);

            DraftRules.NudgeTrace = pos => { lateFires++; posCounts[pos]++; };
            try { rules.Offers(seed + 2000, 27, narrowTribeGroup.Hero, tribeLateDeck); }
            finally { DraftRules.NudgeTrace = null; }

            DraftRules.NudgeTrace = pos => posCounts[pos]++;
            try { offered = rules.Offers(seed + 3000, 2, keywordGroup.Hero, kwEarlyDeck); }
            finally { DraftRules.NudgeTrace = null; }
            kwNudgeHits += offered.Count(MatchesKeywordGroup);
            kwBaseHits += baseline.Offers(seed + 3000, 2, keywordGroup.Hero, kwEarlyDeck).Count(MatchesKeywordGroup);
        }
        int totalOfferCards = Samples * rules.OfferSize;
        Check(tribeNudgeHits > tribeBaseHits + 30, $"narrow tribe synergy lift ({tribeNudgeHits} vs {tribeBaseHits})");
        Check(kwNudgeHits > kwBaseHits + 20, $"keyword synergy lift ({kwNudgeHits} vs {kwBaseHits})");
        Check(tribeNudgeHits * 2 < totalOfferCards && kwNudgeHits * 2 < totalOfferCards, "synergy nudge leaves majority non-synergy cards");
        Check(earlyFires > lateFires + 25, $"early taper fires more than late ({earlyFires} vs {lateFires})");
        int totalPos = posCounts.Sum();
        Check(totalPos > 150 && posCounts.All(c => c * 5 > totalPos), $"nudged slot position symmetric ({string.Join("/", posCounts)})");

        // Broad CardType.MINION alone does NOT nudge.
        var minionOnlyGroup = rules.LegendaryGroups.OrderBy(g => g.Legendary, StringComparer.Ordinal)
            .First(g => g.Hero != null && g.Synergy.Races.Count == 0 && g.Synergy.Keywords.Count == 0 && g.Synergy.CardType == CardType.MINION);
        var minionEarlyDeck = new[] { minionOnlyGroup.Legendary }.Concat(minionOnlyGroup.Cards).ToArray();
        int minionOnlyFires = 0;
        DraftRules.NudgeTrace = _ => minionOnlyFires++;
        try {
            for (int seed = 0; seed < 100; seed++) rules.Offers(seed + 4000, 2, minionOnlyGroup.Hero, minionEarlyDeck);
        } finally { DraftRules.NudgeTrace = null; }
        Check(minionOnlyFires == 0, "broad CardType.MINION alone never triggers synergy nudge");

        // Emergent deck threshold: 1 stray tribe card does not fire; 2 cards of that tribe DO fire and lift that tribe.
        var heroClass = LocalDecks.HeroClass(minionOnlyGroup.Hero);
        var emergentSeedCard = rules.Pool.First(c => LocalDecks.IsAllowedInDeck(c, heroClass) && c.Rarity == Rarity.COMMON
            && DraftRules.CardRaces(c).Count() == 1
            && rules.Pool.Count(other => LocalDecks.IsAllowedInDeck(other, heroClass) && other.Rarity == Rarity.COMMON
                && DraftRules.CardRaces(other).Contains(DraftRules.CardRaces(c).First())) >= 5);
        var emergentRace = DraftRules.CardRaces(emergentSeedCard).First();
        bool IsEmergentRace(string id) => DraftRules.CardRaces(Cards.FromId(id)).Contains(emergentRace);
        var oneTribeDeck = minionEarlyDeck.Concat(new[] { emergentSeedCard.Id }).ToArray();
        var twoTribeDeck = minionEarlyDeck.Concat(new[] { emergentSeedCard.Id, emergentSeedCard.Id }).ToArray();
        int oneFires = 0, twoFires = 0, twoNudgeHits = 0, twoBaseHits = 0;
        for (int seed = 0; seed < 200; seed++) {
            DraftRules.NudgeTrace = _ => oneFires++;
            try { rules.Offers(seed + 5000, 3, minionOnlyGroup.Hero, oneTribeDeck); }
            finally { DraftRules.NudgeTrace = null; }
            DraftRules.NudgeTrace = _ => twoFires++;
            IReadOnlyList<string> offered;
            try { offered = rules.Offers(seed + 6000, 4, minionOnlyGroup.Hero, twoTribeDeck); }
            finally { DraftRules.NudgeTrace = null; }
            twoNudgeHits += offered.Count(IsEmergentRace);
            twoBaseHits += baseline.Offers(seed + 6000, 4, minionOnlyGroup.Hero, twoTribeDeck).Count(IsEmergentRace);
        }
        Check(oneFires == 0, "1 stray tribe card stays below emergent threshold");
        Check(twoFires >= 35 && twoNudgeHits > twoBaseHits + 15, $"2 tribe cards activate emergent nudge (fires={twoFires}, hits={twoNudgeHits} vs {twoBaseHits})");

        SynergyCopyDecay(narrowTribeGroup.Hero, tribeEarlyDeck, vanillaFillers);

        // Rarity invariance: every 3-card offer stays within one rarity bucket (FREE counts as COMMON).
        Rarity Bucket(Rarity r) => r == Rarity.FREE ? Rarity.COMMON : r;
        for (int seed = 0; seed < 5; seed++) {
            string hero = rules.HeroOffers(seed + 9000)[0];
            string leg = rules.Offers(seed + 9000, 1, hero, Array.Empty<string>())[0];
            var deck = new List<string> { leg };
            deck.AddRange(rules.PackageFor(leg));
            for (int slot = 2; slot <= rules.MaxSlot; slot++) {
                var offer = rules.Offers(seed + 9000, slot, hero, deck);
                var rarities = offer.Select(id => Bucket(Cards.FromId(id).Rarity)).Distinct().ToArray();
                Check(rarities.Length == 1 && rarities[0] != Rarity.LEGENDARY, $"slot {slot} keeps uniform non-legendary rarity");
                deck.Add(offer[0]);
            }
        }

        Console.WriteLine($"PASS Arena synergy nudge: tribe {tribeBaseHits}->{tribeNudgeHits}/{totalOfferCards}, keyword {kwBaseHits}->{kwNudgeHits}/{totalOfferCards}, taper {earlyFires}->{lateFires}/{Samples}, pos {string.Join("/", posCounts)}, emergent {oneFires}->{twoFires}");
    }

    private static void KeywordMatching(Card vanilla)
    {
        var roamFree = Cards.FromId("MEND_307");
        var alternateReality = Cards.FromId("TIME_707");
        var archdruid = Cards.FromId("EDR_491");
        var bribe = Cards.FromId("JAIL_861");
        foreach (string keyword in new[] { "Choose One", "Choose" }) {
            Check(!DraftRules.HasKeyword(roamFree, roamFree.Text, keyword), $"MEND_307 does not match {keyword}");
            Check(DraftRules.HasKeyword(alternateReality, "", keyword), $"TIME_707 matches {keyword} through its ref tag");
            Check(DraftRules.HasKeyword(alternateReality, alternateReality.Text, keyword), $"TIME_707 matches {keyword} with printed text");
            Check(DraftRules.HasKeyword(bribe, bribe.Text, keyword), $"JAIL_861 matches the printed {keyword} keyword");
        }
        Check(DraftRules.HasKeyword(archdruid, archdruid.Text, "Deathrattle"), "EDR_491 matches Deathrattle");
        Check(DraftRules.HasKeyword(vanilla, "<b>Choose\nOne</b>", "Choose"), "formatted Choose One fallback normalizes line breaks");
        Check(DraftRules.HasKeyword(vanilla, "<b>Divine\nShields</b>", "Divine Shield"), "text fallback normalizes multiword plurals");
        Check(DraftRules.HasKeyword(vanilla, "Trigger their <b>Deathrattles</b>.", "Deathrattle")
            && DraftRules.HasKeyword(vanilla, "Repeat their <b>Battlecries</b>.", "Battlecry")
            && DraftRules.HasKeyword(vanilla, "Draw two <b>Secrets</b>.", "Secret")
            && !DraftRules.HasKeyword(vanilla, "Keep them secretly hidden.", "Secret"),
            "text fallback matches whole singular or plural keywords");

        var chooseSynergy = new LegendaryGroupSynergy(Array.Empty<Race>(), new[] { "Choose", "One" }, null, ArenaDraftCurve.Midrange);
        Check(DraftBot.SynergyScore(roamFree, chooseSynergy) == 0 && DraftBot.SynergyScore(alternateReality, chooseSynergy) == 0.85,
            "DraftBot scores Choose One refs and ignores prose-only mentions");
    }

    private static void AmalgamNudge(DraftRules rules, Card[] fillers)
    {
        var group = rules.GroupFor("CORE_DRG_256");
        Check(group != null && group.Synergy.Races.SequenceEqual(new[] { Race.MECHANICAL })
            && group.Synergy.Keywords.Count == 0 && group.Synergy.CardType == CardType.MINION,
            "Dragonbane anchors a Mech-only offer nudge");
        var amalgam = Cards.FromId("DINO_435");
        Check(amalgam.IsRace(Race.MECHANICAL) && !DraftRules.CardRaces(amalgam).Any(), "DINO_435 has no specific draft tribe");
        // A pool of exactly three cards keeps the Amalgam in the candidate bucket at every rolled rarity.
        var pool = new[] { amalgam }.Concat(fillers.Take(rules.OfferSize - 1)).ToArray();
        var miniRules = DraftRules.WithPool(pool, DraftRules.CurrentVersion);
        var baseline = DraftRules.WithPool(pool, DraftRules.CurrentVersion, synergyNudge: false);
        var package = new[] { group.Legendary }.Concat(group.Cards).ToArray();
        // Both seeds pass the chance roll for their respective deck and slot.
        var (offer, nudged) = TraceOffer(miniRules, 81, 2, group.Hero, package);
        Check(nudged == null && offer.SequenceEqual(baseline.Offers(81, 2, group.Hero, package)),
            "DINO_435 cannot nudge a Mech-only offer, and an empty subset uses the plain draw");
        var kindredDeck = package.Concat(Enumerable.Repeat(amalgam.Id, 2)).ToArray();
        Check(TraceOffer(miniRules, 10, 4, group.Hero, kindredDeck).Nudged == amalgam.Id,
            "DINO_435 can still nudge an offer through emergent Kindred");
    }

    private static void SynergyCopyDecay(string hero, string[] package, Card[] fillers)
    {
        var vapor = Cards.FromId("CORE_WC_042");
        var magma = Cards.FromId("TLC_224");
        Check(package.Contains(vapor.Id) && !package.Contains(magma.Id), "Siamat package contains exactly one of the tested Elementals");
        var miniRules = DraftRules.WithPool(new[] { vapor, magma }.Concat(fillers), DraftRules.CurrentVersion);
        string filler = fillers[0].Id;
        var noPackageCopy = package.Select(id => id == vapor.Id ? filler : id);
        var deckZero = noPackageCopy.Concat(new[] { filler, filler }).ToArray();
        var deckOne = package.Concat(new[] { filler, filler }).ToArray();
        var deckTwo = package.Concat(new[] { vapor.Id, filler }).ToArray();

        double VaporShare(string[] deck)
        {
            int vaporHits = 0, magmaHits = 0;
            for (int seed = 7000; seed < 8000; seed++) {
                var nudged = TraceOffer(miniRules, seed, 4, hero, deck).Nudged;
                if (nudged == vapor.Id) vaporHits++;
                if (nudged == magma.Id) magmaHits++;
            }
            Check(vaporHits + magmaHits > 250, "controlled decay pool has enough nudged samples");
            return vaporHits / (double)(vaporHits + magmaHits);
        }

        double zero = VaporShare(deckZero), one = VaporShare(deckOne), two = VaporShare(deckTwo);
        Check(zero > one + 0.08 && one > two + 0.06 && two > 0,
            $"package and later copies decay selection share ({zero:P1}, {one:P1}, {two:P1})");

        var floorRules = DraftRules.WithPool(new[] { vapor }.Concat(fillers), DraftRules.CurrentVersion);
        var floorDeck = package.Concat(Enumerable.Repeat(vapor.Id, 25)).ToArray();
        // With this deck at slot 27, seed 201 rolls 14 and seed 13 rolls 15.
        Check(TraceOffer(floorRules, 201, 27, hero, floorDeck).Nudged == vapor.Id,
            "slot 27 accepts roll 14 and the heavily repeated sole match keeps a positive weight");
        Check(TraceOffer(floorRules, 13, 27, hero, floorDeck).Nudged == null, "slot 27 rejects roll 15");
        Console.WriteLine($"PASS Arena synergy copy decay: 0 copies {zero:P1}, package copy {one:P1}, 2 copies {two:P1}");
    }

    private static (IReadOnlyList<string> Offer, string Nudged) TraceOffer(DraftRules rules, int seed, int slot, string hero, string[] deck)
    {
        int position = -1;
        DraftRules.NudgeTrace = index => position = index;
        try {
            var offer = rules.Offers(seed, slot, hero, deck);
            return (offer, position < 0 ? null : offer[position]);
        }
        finally { DraftRules.NudgeTrace = null; }
    }
}
