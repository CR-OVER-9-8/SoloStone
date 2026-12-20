using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// A run mode (Dungeon Run first; later Monster Hunt, Rumble Run, Dalaran Heist, Tombs of Terror) as authored data:
// data/runs/<id>-v1.json. Pure model and strict parser, no client or engine types, so the CI suite `runs` builds it.
// Retail served all of this from its servers; every list here is authored from public sources (each entry names one).
public enum RunRewardKind { Loot, PassiveTreasure, ActiveTreasure }

// The first chapter uses client.scenario. Later chapters have their own missions, but share
// the adventure's save keys. Only the stable chapter id is stored in the profile.
public sealed class RunChapter
{
    public string Id { get; }
    public int Scenario { get; }

    internal RunChapter(string id, int scenario) { Id = id; Scenario = scenario; }
}

internal enum RunTarget { None, Chooser, ChapterBook, DungeonCrawl, BonusChallenge }

public sealed class RunClientIds
{
    // The client's own ids for the adventure: its Dungeon Crawl display reads the run from the server save key.
    public int Adventure, Mode, Scenario, Wing, ServerKey, ClientKey, Board, BossCardBack;
    public IReadOnlyList<int> ExtraWings = Array.Empty<int>();

    public IEnumerable<int> AllWings()
    {
        yield return Wing;
        if (ExtraWings != null)
            foreach (int wing in ExtraWings) yield return wing;
    }
}

public sealed class RunRound
{
    public int Number;
    // Offered after winning this round, in order (the client shows a pending treasure before pending loot).
    public IReadOnlyList<RunRewardKind> Rewards;
    public int BossStartingMana;
}

public sealed class RunClassStart
{
    public string Class;
    // Optional hero override for guest-hero modes (e.g. Darius Crowley GILA_600h). Null uses the player's chosen hero.
    public string Hero;
    public IReadOnlyList<string> Deck;
    public IReadOnlyList<string> StartingBoard = Array.Empty<string>();

    public IEnumerable<string> AllCards()
    {
        if (Hero != null) yield return Hero;
        foreach (string id in Deck) yield return id;
        if (StartingBoard != null)
            foreach (string id in StartingBoard) yield return id;
    }
}

public sealed class RunBoss
{
    // Family: the forms of one boss (Dungeon Run's later-round bosses are separate hero cards, e.g. Blackseed at 40 Health
    // with Evolvomancy and at 60 with Greater Evolution). A run fights at most one boss of a family. Defaults to the id.
    public string Id, Family, Hero, HeroPower, Source;
    public IReadOnlyList<int> Rounds;
    // How often the boss comes up against the others of its round: the chance is weight / the round's total (default 4;
    // the Treasure Vault, a rare bonus encounter, has 1).
    public int Weight;
    // Empty = any class; non-empty = only offered to runs of those classes.
    public IReadOnlyList<string> Classes = Array.Empty<string>();
    public bool MirrorsPlayerDeck;
    public string StartingWeapon;
    public string TreasureDrop;
    public IReadOnlyList<string> Deck;
    public IReadOnlyList<string> Board;
    // Cards the player gets in hand after the mulligans in this fight (The Darkness's Luminous Candles).
    public IReadOnlyList<string> PlayerHand;

    public bool MatchesClass(string heroClass) =>
        Classes == null || Classes.Count == 0 || Classes.Contains(heroClass, StringComparer.Ordinal);

    public IEnumerable<string> AllCards()
    {
        yield return Hero;
        yield return HeroPower;
        if (StartingWeapon != null) yield return StartingWeapon;
        if (TreasureDrop != null) yield return TreasureDrop;
        foreach (string id in Deck) yield return id;
        foreach (string id in Board) yield return id;
        foreach (string id in PlayerHand) yield return id;
    }
}

public sealed class RunBonusChallenge
{
    public int Scenario, Wing, BossHealth, BossStartingMana, PlayerStartingHealth, Board, BossCardBack;
    public string HeroClass, Hero, HeroPower, BossHero, BossHeroPower, BossWeapon, Source;
    public bool PlayerFirst = true, BossCoin;
    public IReadOnlyList<string> PlayerDeck = Array.Empty<string>();
    public IReadOnlyList<string> BossDeck = Array.Empty<string>();
    public IReadOnlyList<string> BossBoard = Array.Empty<string>();
    public IReadOnlyList<string> PlayerHand = Array.Empty<string>();
    public IReadOnlyList<string> PlayerBoard = Array.Empty<string>();

    public IEnumerable<string> AllCards()
    {
        yield return Hero;
        yield return HeroPower;
        yield return BossHero;
        yield return BossHeroPower;
        if (BossWeapon != null) yield return BossWeapon;
        foreach (string id in PlayerDeck) yield return id;
        foreach (string id in BossDeck) yield return id;
        foreach (string id in BossBoard) yield return id;
        foreach (string id in PlayerHand) yield return id;
        foreach (string id in PlayerBoard) yield return id;
    }
}

public sealed class RunBucket
{
    public string Id, Class, Title, Source;
    // Include this card when the player does not have it. Taking the bucket enables its higher draft weight.
    public string GuaranteedCard;
    public int ChosenWeight;
    // The cards the bundle offers: the source's list minus Excluded.
    public IReadOnlyList<string> Cards;
    // Cards the bundle leaves out. Kept in the file so the list still matches its source.
    public IReadOnlyList<string> Excluded;
    // "pool": "class" (Dungeon Run's Mage, Priest and Warlock "Unique" bundles): the bundle draws from the listed cards and
    // every deckable Wild collectible card of the class (RunClassCards: playable Hero cards in, hero portraits, hero skins
    // and Classic VAN_ cards out), three different cards the run deck does not hold yet.
    public bool ClassPool;
}

// A cosmetic the run mode grants once (retail Dungeon Run: the Candle King card back for a run won with every class).
public sealed class RunCardBackReward
{
    public string When = "allClasses";
    public int CardBack;
    public string Source;
}

public sealed class RunDefinition
{
    // An authored switch, read once with the catalog. It never changes card registration or save validation.
    public bool Enabled { get; private set; } = true;
    public IReadOnlyList<RunChapter> Chapters { get; private set; } = Array.Empty<RunChapter>();
    public bool RequiresFullAdmission { get; private set; }
    public const string Schema = "solostone.run/1";
    // The classes a run can be played with (CardClass names).
    public static readonly IReadOnlyList<string> KnownClasses = new[] {
        "DRUID", "HUNTER", "MAGE", "PALADIN", "PRIEST", "ROGUE", "SHAMAN", "WARLOCK", "WARRIOR", "DEMONHUNTER", "DEATHKNIGHT" };

    public string Id, Name, Source;
    public int Version;
    public RunClientIds Client;
    public int BaseHealth, HealthPerWin;
    // Fight rules (Dungeon Run: the player always goes first, the boss gets no Coin).
    public bool PlayerFirst, BossCoin;
    public IReadOnlyList<RunRound> Rounds;
    public IReadOnlyList<RunClassStart> Classes;
    public IReadOnlyList<RunBoss> Bosses;
    public IReadOnlyList<RunBucket> Buckets;
    public IReadOnlyList<string> PassiveTreasures, ActiveTreasures;
    public IReadOnlyList<string> RepeatablePassives;
    // Passive treasures that double the starting Health at the start of each fight (Potion of Vitality); the run screen
    // shows the Health a fight starts with.
    public IReadOnlyList<string> DoubleStartingHealth;
    public IReadOnlyList<RunCardBackReward> CardBackRewards;

    public string ResourceName => "SoloStone.Runs." + Id + "-v" + Version + ".json";
    internal void RequireEnabled()
    {
        if (!Enabled) throw new InvalidOperationException(Id + " is paused.");
    }

    internal IEnumerable<int> AllWings() =>
        BonusChallenge == null ? Client.AllWings() : Client.AllWings().Append(BonusChallenge.Wing).Distinct();

    internal IEnumerable<int> Scenarios() =>
        Chapters.Count == 0 ? new[] { Client.Scenario } : Chapters.Select(c => c.Scenario);

    internal RunChapter ChapterFor(int scenario) => Chapters.FirstOrDefault(c => c.Scenario == scenario);

    internal int ScenarioFor(string chapterId)
    {
        if (Chapters.Count == 0 && chapterId == null) return Client.Scenario;
        return Chapters.FirstOrDefault(c => c.Id == chapterId)?.Scenario
            ?? throw new InvalidOperationException(Id + ": unknown or missing chapter.");
    }

    // Recompute on entry from this adventure's save. An unseen end banner belongs to its crawl too.
    internal RunTarget Entry(RunState saved, bool bonusChallenge = false)
    {
        if (!Enabled) return RunTarget.None;
        if (bonusChallenge) return BonusChallenge == null ? RunTarget.None : RunTarget.BonusChallenge;
        if (Chapters.Count == 0) return RunTarget.DungeonCrawl;
        return saved?.OnDisplay == true && saved.Definition == Id && saved.DefinitionVersion == Version
            && Chapters.Any(c => c.Id == saved.ChapterId) ? RunTarget.DungeonCrawl : RunTarget.ChapterBook;
    }

    // The client's own step into the selected adventure (AdventureConfig.ChangeSubSceneToSelectedAdventure, which the
    // Adventure Chooser takes) picks a subscene from client data and never reads the save. Null: that subscene is where
    // Entry goes (a chapter book, the bonus challenge, an ordinary crawl, a mode this definition does not own). Otherwise
    // SoloStone goes itself: DungeonCrawl for a chapter run on display, None for an adventure that cannot be opened.
    internal RunTarget? ClientEntryOverride(int selectedMode, bool bonusChallengeMode, RunState saved)
    {
        if (!Enabled) return RunTarget.None;
        if (bonusChallengeMode ? BonusChallenge == null : selectedMode != Client.Mode) return null;
        return Chapters.Count > 0 && Entry(saved, bonusChallengeMode) == RunTarget.DungeonCrawl ? RunTarget.DungeonCrawl : (RunTarget?)null;
    }

    internal bool CanPlay(int scenario, RunState saved, IReadOnlyCollection<string> cleared)
    {
        if (!Enabled) return false;
        if (Chapters.Count == 0) return scenario == Client.Scenario;
        if (saved?.OnDisplay == true)
            return saved.Status == RunStatus.Active && Entry(saved) == RunTarget.DungeonCrawl && scenario == ScenarioFor(saved.ChapterId);
        foreach (RunChapter chapter in Chapters)
        {
            if (chapter.Scenario == scenario) return true;
            if (cleared == null || !cleared.Contains(chapter.Id)) return false;
        }
        return false;
    }

    public RunRound Round(int number) => Rounds[number - 1];
    public RunClassStart ClassStart(string cls) => Classes.FirstOrDefault(c => c.Class == cls);
    public RunBoss Boss(string id) => Bosses.FirstOrDefault(b => b.Id == id);
    public RunBucket Bucket(string id) => Buckets.FirstOrDefault(b => b.Id == id);

    // The card backs earned once a run was won with every class of the mode; runWins: run wins per class.
    public IReadOnlyDictionary<string, IReadOnlyList<string>> PassiveTreasuresByClass { get; private set; }
    public IReadOnlyDictionary<string, IReadOnlyList<string>> ActiveTreasuresByClass { get; private set; }
    public IReadOnlyList<string> LockedTreasures { get; private set; }
    public RunBonusChallenge BonusChallenge { get; private set; }
    public IReadOnlyList<string> ExtraCards { get; private set; }

    public IReadOnlyList<string> PassiveTreasuresFor(string heroClass) =>
        PassiveTreasuresByClass != null && heroClass != null && PassiveTreasuresByClass.TryGetValue(heroClass, out IReadOnlyList<string> pool)
            ? pool : PassiveTreasures;

    public IReadOnlyList<string> ActiveTreasuresFor(string heroClass) =>
        ActiveTreasuresByClass != null && heroClass != null && ActiveTreasuresByClass.TryGetValue(heroClass, out IReadOnlyList<string> pool)
            ? pool : ActiveTreasures;

    public bool IsBonusUnlocked(Func<string, int> runWins) =>
        BonusChallenge != null && Classes.All(c => runWins(c.Class) > 0);

    public IEnumerable<int> EarnedCardBacks(Func<string, int> runWins) =>
        Classes.All(c => runWins(c.Class) > 0)
            ? CardBackRewards.Where(r => r.When == "allClasses").Select(r => r.CardBack)
            : Enumerable.Empty<int>();

    public IEnumerable<int> EarnedBonusCardBacks(bool bonusDefeated) =>
        bonusDefeated
            ? CardBackRewards.Where(r => r.When == "bonusChallenge").Select(r => r.CardBack)
            : Enumerable.Empty<int>();

    // NpcWorldJson.Parser must be installed (plugin: EmbeddedJson.Parse; tests: MiniJSON).
    public static RunDefinition Parse(string text)
    {
        var root = NpcWorldJson.Object(NpcWorldJson.Parse(text));
        if (NpcWorldJson.Text(root, "schema") != Schema) throw new InvalidDataException("Run definition schema must be " + Schema);
        var definition = new RunDefinition {
            Id = Slug(NpcWorldJson.Text(root, "id"), "id"),
            Enabled = NpcWorldJson.Boolean(root, "enabled", true),
            RequiresFullAdmission = NpcWorldJson.Boolean(root, "requiresFullAdmission", false),
            Version = Positive(NpcWorldJson.Integer(root, "version"), "version"),
            Name = NonEmpty(NpcWorldJson.Text(root, "name"), "name"),
            Source = NonEmpty(NpcWorldJson.Text(root, "source"), "source"),
        };
        var client = NpcWorldJson.Object(root.TryGetValue("client", out object clientValue) ? clientValue : null);
        var extraWings = NpcWorldJson.List(client, "extraWings", false).Cast<object>()
            .Select(w => Positive(w is long l && l >= int.MinValue && l <= int.MaxValue ? (int)l : throw new InvalidDataException("Expected integer in client.extraWings"), "client.extraWings"))
            .ToList();
        int mainWing = Positive(NpcWorldJson.Integer(client, "wing"), "client.wing");
        if (extraWings.Contains(mainWing) || extraWings.Distinct().Count() != extraWings.Count)
            throw new InvalidDataException("client.extraWings: duplicate wing id.");
        definition.Client = new RunClientIds {
            Adventure = Positive(NpcWorldJson.Integer(client, "adventure"), "client.adventure"),
            Mode = Positive(NpcWorldJson.Integer(client, "mode"), "client.mode"),
            Scenario = Positive(NpcWorldJson.Integer(client, "scenario"), "client.scenario"),
            Wing = mainWing,
            ExtraWings = extraWings,
            ServerKey = Positive(NpcWorldJson.Integer(client, "serverKey"), "client.serverKey"),
            ClientKey = Positive(NpcWorldJson.Integer(client, "clientKey"), "client.clientKey"),
            Board = Positive(NpcWorldJson.Integer(client, "board"), "client.board"),
            BossCardBack = NonNegative(client.ContainsKey("bossCardBack") ? NpcWorldJson.Integer(client, "bossCardBack") : 0, "client.bossCardBack"),
        };
        var health = NpcWorldJson.Object(root.TryGetValue("playerHealth", out object healthValue) ? healthValue : null);
        definition.BaseHealth = Positive(NpcWorldJson.Integer(health, "base"), "playerHealth.base");
        definition.HealthPerWin = NonNegative(NpcWorldJson.Integer(health, "perWin"), "playerHealth.perWin");
        var fight = NpcWorldJson.Object(root.TryGetValue("fight", out object fightValue) ? fightValue : null);
        definition.PlayerFirst = NpcWorldJson.Boolean(fight, "playerFirst");
        definition.BossCoin = NpcWorldJson.Boolean(fight, "bossCoin");

        var rounds = new List<RunRound>();
        foreach (object item in NpcWorldJson.List(root, "rounds"))
        {
            var row = NpcWorldJson.Object(item);
            int number = NpcWorldJson.Integer(row, "round");
            if (number != rounds.Count + 1) throw new InvalidDataException("rounds must be numbered 1, 2, 3... in order; got " + number);
            rounds.Add(new RunRound {
                Number = number,
                Rewards = NpcWorldJson.Strings(row, "rewards", true).Select(RewardKind).ToList(),
                BossStartingMana = NonNegative(NpcWorldJson.Integer(row, "bossStartingMana", 0), "rounds.bossStartingMana"),
            });
        }
        if (rounds.Count == 0) throw new InvalidDataException("A run needs at least one round.");
        if (rounds[rounds.Count - 1].Rewards.Count != 0) throw new InvalidDataException("The last round ends the run: it offers no rewards.");
        definition.Rounds = rounds;

        var classes = new List<RunClassStart>();
        foreach (object item in NpcWorldJson.List(root, "classes"))
        {
            var row = NpcWorldJson.Object(item);
            string cls = NpcWorldJson.Text(row, "class");
            if (!KnownClasses.Contains(cls)) throw new InvalidDataException("Unknown class: " + cls);
            if (classes.Any(c => c.Class == cls)) throw new InvalidDataException("Duplicate class: " + cls);
            string hero = NpcWorldJson.Text(row, "hero", false);
            classes.Add(new RunClassStart {
                Class = cls,
                Hero = hero == null ? null : CardId(hero, "classes." + cls + ".hero"),
                Deck = CardIds(NpcWorldJson.Strings(row, "deck", true), "classes." + cls + ".deck", false),
                StartingBoard = CardIds(NpcWorldJson.Strings(row, "startingBoard"), "classes." + cls + ".startingBoard", true),
            });
        }
        if (classes.Count == 0) throw new InvalidDataException("A run needs at least one class.");
        definition.Classes = classes;

        var bosses = new List<RunBoss>();
        foreach (object item in NpcWorldJson.List(root, "bosses"))
        {
            var row = NpcWorldJson.Object(item);
            string id = Slug(NpcWorldJson.Text(row, "id"), "bosses.id");
            if (bosses.Any(b => b.Id == id)) throw new InvalidDataException("Duplicate boss: " + id);
            var bossRounds = NpcWorldJson.List(row, "rounds").Cast<object>().Select(r => RoundNumber(r, rounds.Count, id)).Distinct().ToList();
            if (bossRounds.Count == 0) throw new InvalidDataException(id + ": a boss needs at least one round.");
            string family = NpcWorldJson.Text(row, "family", false);
            var bossClasses = Unique(NpcWorldJson.Strings(row, "classes"), id + ".classes");
            string badBossClass = bossClasses.FirstOrDefault(c => classes.All(k => k.Class != c));
            if (badBossClass != null) throw new InvalidDataException(id + ": unknown class " + badBossClass);
            string weapon = NpcWorldJson.Text(row, "startingWeapon", false);
            string drop = NpcWorldJson.Text(row, "treasureDrop", false);
            bosses.Add(new RunBoss {
                Id = id,
                Family = family == null ? id : Slug(family, id + ".family"),
                Hero = CardId(NpcWorldJson.Text(row, "hero"), id + ".hero"),
                HeroPower = CardId(NpcWorldJson.Text(row, "heroPower"), id + ".heroPower"),
                Source = NonEmpty(NpcWorldJson.Text(row, "source"), id + ".source"),
                Rounds = bossRounds,
                Weight = DraftWeight(NpcWorldJson.Integer(row, "weight", DefaultWeight), id + ".weight"),
                Classes = bossClasses,
                MirrorsPlayerDeck = NpcWorldJson.Boolean(row, "mirrorsPlayerDeck", false),
                StartingWeapon = weapon == null ? null : CardId(weapon, id + ".startingWeapon"),
                TreasureDrop = drop == null ? null : CardId(drop, id + ".treasureDrop"),
                // An empty deck is a boss without one (Treasure Vault); its hero's rules keep it from drawing.
                Deck = Counted(NpcWorldJson.List(row, "deck"), id + ".deck", true),
                Board = CardIds(NpcWorldJson.Strings(row, "board"), id + ".board", true),
                PlayerHand = CardIds(NpcWorldJson.Strings(row, "playerHand"), id + ".playerHand", true),
            });
        }
        definition.Bosses = bosses;

        var buckets = new List<RunBucket>();
        foreach (object item in NpcWorldJson.List(root, "buckets", false))
        {
            var row = NpcWorldJson.Object(item);
            string id = Slug(NpcWorldJson.Text(row, "id"), "buckets.id");
            if (buckets.Any(b => b.Id == id)) throw new InvalidDataException("Duplicate bucket: " + id);
            string cls = NpcWorldJson.Text(row, "class");
            if (classes.All(c => c.Class != cls)) throw new InvalidDataException(id + ": bucket class is not a run class: " + cls);
            var bucket = new RunBucket {
                Id = id, Class = cls,
                Title = CardId(NpcWorldJson.Text(row, "title"), id + ".title"),
                Source = NonEmpty(NpcWorldJson.Text(row, "source"), id + ".source"),
                Cards = BucketCards(CardIds(NpcWorldJson.Strings(row, "cards", true), id + ".cards", false),
                    CardIds(NpcWorldJson.Strings(row, "excluded"), id + ".excluded", true), id, out var excluded),
                Excluded = excluded,
                ClassPool = BucketPool(NpcWorldJson.Text(row, "pool", false), id),
                GuaranteedCard = NpcWorldJson.Text(row, "guaranteedCard", false),
                ChosenWeight = DraftWeight(NpcWorldJson.Integer(row, "chosenWeight", DefaultWeight), id + ".chosenWeight"),
            };
            if (bucket.GuaranteedCard != null && (bucket.ClassPool || !bucket.Cards.Contains(bucket.GuaranteedCard)
                || bucket.Cards.All(card => card == bucket.GuaranteedCard)))
                throw new InvalidDataException(id + ".guaranteedCard requires a listed bucket containing that card and other cards.");
            buckets.Add(bucket);
        }
        definition.Buckets = buckets;

        var treasures = root.TryGetValue("treasures", out object treasureValue) && treasureValue != null
            ? NpcWorldJson.Object(treasureValue) : new Dictionary<string, object>();
        definition.PassiveTreasures = Unique(CardIds(NpcWorldJson.Strings(treasures, "passive"), "treasures.passive", true), "treasures.passive");
        definition.ActiveTreasures = Unique(CardIds(NpcWorldJson.Strings(treasures, "active"), "treasures.active", true), "treasures.active");
        definition.RepeatablePassives = Unique(CardIds(NpcWorldJson.Strings(treasures, "repeatablePassives"), "treasures.repeatablePassives", true), "treasures.repeatablePassives");
        string notRepeatable = definition.RepeatablePassives.FirstOrDefault(id => !definition.PassiveTreasures.Contains(id));
        if (notRepeatable != null) throw new InvalidDataException("treasures.repeatablePassives: " + notRepeatable + " is not a passive treasure.");
        definition.DoubleStartingHealth = Unique(CardIds(NpcWorldJson.Strings(treasures, "doubleStartingHealth"), "treasures.doubleStartingHealth", true), "treasures.doubleStartingHealth");
        string notPassive = definition.DoubleStartingHealth.FirstOrDefault(id => !definition.PassiveTreasures.Contains(id));
        if (notPassive != null) throw new InvalidDataException("treasures.doubleStartingHealth: " + notPassive + " is not a passive treasure.");
        definition.PassiveTreasuresByClass = ParseTreasuresByClass(treasures, "passiveByClass", definition.PassiveTreasures, classes);
        definition.ActiveTreasuresByClass = ParseTreasuresByClass(treasures, "activeByClass", definition.ActiveTreasures, classes);
        definition.LockedTreasures = Unique(CardIds(NpcWorldJson.Strings(treasures, "locked"), "treasures.locked", true), "treasures.locked");
        string unknownLocked = definition.LockedTreasures.FirstOrDefault(id =>
            !definition.PassiveTreasures.Contains(id) && !definition.ActiveTreasures.Contains(id));
        if (unknownLocked != null) throw new InvalidDataException("treasures.locked: " + unknownLocked + " is not in passive or active treasures.");
        foreach (RunBoss boss in bosses)
            if (boss.TreasureDrop != null && !definition.PassiveTreasures.Contains(boss.TreasureDrop) && !definition.ActiveTreasures.Contains(boss.TreasureDrop))
                throw new InvalidDataException("boss " + boss.Id + ": treasureDrop " + boss.TreasureDrop + " is not in passive or active treasures.");
        definition.BonusChallenge = ParseBonusChallenge(root, client);
        if (root.ContainsKey("chapters"))
        {
            var chapters = new List<RunChapter>();
            foreach (object item in NpcWorldJson.List(root, "chapters"))
            {
                var row = NpcWorldJson.Object(item);
                string id = Slug(NpcWorldJson.Text(row, "id"), "chapters.id");
                int scenario = Positive(NpcWorldJson.Integer(row, "scenario"), "chapters.scenario");
                if (chapters.Any(c => c.Id == id || c.Scenario == scenario) || definition.BonusChallenge?.Scenario == scenario)
                    throw new InvalidDataException("chapters: duplicate chapter id or scenario: " + id + "/" + scenario);
                chapters.Add(new RunChapter(id, scenario));
            }
            if (chapters.Count == 0 || chapters[0].Scenario != definition.Client.Scenario)
                throw new InvalidDataException("chapters: the first chapter must use client.scenario.");
            definition.Chapters = chapters.AsReadOnly();
        }
        definition.ExtraCards = Unique(CardIds(NpcWorldJson.Strings(root, "extraCards"), "extraCards", true), "extraCards");

        var cardBacks = new List<RunCardBackReward>();
        foreach (object item in NpcWorldJson.List(root, "cardBackRewards", false))
        {
            var row = NpcWorldJson.Object(item);
            string when = NpcWorldJson.Text(row, "when");
            if (when != "allClasses" && when != "bonusChallenge")
                throw new InvalidDataException("cardBackRewards.when must be \"allClasses\" or \"bonusChallenge\": " + when);
            if (when == "bonusChallenge" && definition.BonusChallenge == null)
                throw new InvalidDataException("cardBackRewards: \"bonusChallenge\" requires bonusChallenge.");
            int back = Positive(NpcWorldJson.Integer(row, "cardBack"), "cardBackRewards.cardBack");
            if (cardBacks.Any(r => r.CardBack == back)) throw new InvalidDataException("cardBackRewards: card back " + back + " is listed twice.");
            cardBacks.Add(new RunCardBackReward { When = when, CardBack = back, Source = NonEmpty(NpcWorldJson.Text(row, "source"), "cardBackRewards.source") });
        }
        definition.CardBackRewards = cardBacks;
        return definition;
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> ParseTreasuresByClass(IDictionary<string, object> treasures,
        string key, IReadOnlyList<string> allTreasures, IReadOnlyList<RunClassStart> classes)
    {
        if (!treasures.TryGetValue(key, out object value) || value == null) return null;
        var map = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, object> entry in NpcWorldJson.Object(value))
        {
            if (classes.All(c => c.Class != entry.Key))
                throw new InvalidDataException("treasures." + key + ": unknown run class " + entry.Key);
            IReadOnlyList<string> ids = Unique(CardIds(NpcWorldJson.Array(entry.Value).Cast<object>()
                .Select(v => v as string ?? throw new InvalidDataException("Expected string in treasures." + key + "." + entry.Key)),
                "treasures." + key + "." + entry.Key, true), "treasures." + key + "." + entry.Key);
            string unlisted = ids.FirstOrDefault(id => !allTreasures.Contains(id));
            if (unlisted != null)
                throw new InvalidDataException("treasures." + key + "." + entry.Key + ": " + unlisted + " is not in the treasure pool.");
            map[entry.Key] = ids;
        }
        return map;
    }

    private static RunBonusChallenge ParseBonusChallenge(IDictionary<string, object> root, IDictionary<string, object> client)
    {
        if (!root.TryGetValue("bonusChallenge", out object value) || value == null) return null;
        var row = NpcWorldJson.Object(value);
        int defaultBoard = Positive(NpcWorldJson.Integer(client, "board"), "client.board");
        int defaultBack = NonNegative(client.ContainsKey("bossCardBack") ? NpcWorldJson.Integer(client, "bossCardBack") : 0, "client.bossCardBack");
        string weapon = NpcWorldJson.Text(row, "bossWeapon", false);
        string heroClass = NpcWorldJson.Text(row, "heroClass", false);
        if (heroClass != null && !KnownClasses.Contains(heroClass))
            throw new InvalidDataException("bonusChallenge.heroClass: unknown class " + heroClass);
        return new RunBonusChallenge {
            Scenario = Positive(NpcWorldJson.Integer(row, "scenario"), "bonusChallenge.scenario"),
            Wing = Positive(NpcWorldJson.Integer(row, "wing"), "bonusChallenge.wing"),
            HeroClass = heroClass,
            Hero = CardId(NpcWorldJson.Text(row, "hero"), "bonusChallenge.hero"),
            HeroPower = CardId(NpcWorldJson.Text(row, "heroPower"), "bonusChallenge.heroPower"),
            PlayerStartingHealth = NonNegative(NpcWorldJson.Integer(row, "playerHealth", 0), "bonusChallenge.playerHealth"),
            PlayerDeck = Counted(NpcWorldJson.List(row, "playerDeck"), "bonusChallenge.playerDeck"),
            PlayerHand = CardIds(NpcWorldJson.Strings(row, "playerHand"), "bonusChallenge.playerHand", true),
            PlayerBoard = CardIds(NpcWorldJson.Strings(row, "playerBoard"), "bonusChallenge.playerBoard", true),
            BossHero = CardId(NpcWorldJson.Text(row, "bossHero"), "bonusChallenge.bossHero"),
            BossHeroPower = CardId(NpcWorldJson.Text(row, "bossHeroPower"), "bonusChallenge.bossHeroPower"),
            BossHealth = NonNegative(NpcWorldJson.Integer(row, "bossHealth", 0), "bonusChallenge.bossHealth"),
            BossStartingMana = NonNegative(NpcWorldJson.Integer(row, "bossStartingMana", 0), "bonusChallenge.bossStartingMana"),
            BossDeck = Counted(NpcWorldJson.List(row, "bossDeck"), "bonusChallenge.bossDeck", true),
            BossBoard = CardIds(NpcWorldJson.Strings(row, "bossBoard"), "bonusChallenge.bossBoard", true),
            BossWeapon = weapon == null ? null : CardId(weapon, "bonusChallenge.bossWeapon"),
            PlayerFirst = NpcWorldJson.Boolean(row, "playerFirst", true),
            BossCoin = NpcWorldJson.Boolean(row, "bossCoin", false),
            Board = Positive(NpcWorldJson.Integer(row, "board", defaultBoard), "bonusChallenge.board"),
            BossCardBack = NonNegative(NpcWorldJson.Integer(row, "bossCardBack", defaultBack), "bonusChallenge.bossCardBack"),
            Source = NonEmpty(NpcWorldJson.Text(row, "source"), "bonusChallenge.source"),
        };
    }

    private static RunRewardKind RewardKind(string text)
    {
        switch (text)
        {
            case "loot": return RunRewardKind.Loot;
            case "passiveTreasure": return RunRewardKind.PassiveTreasure;
            case "activeTreasure": return RunRewardKind.ActiveTreasure;
            default: throw new InvalidDataException("Unknown reward kind: " + text);
        }
    }

    private static int RoundNumber(object value, int rounds, string owner)
    {
        if (!(value is long) && !(value is int)) throw new InvalidDataException(owner + ": rounds must be integers.");
        long number = Convert.ToInt64(value);
        if (number < 1 || number > rounds) throw new InvalidDataException(owner + ": round " + number + " is outside 1.." + rounds);
        return (int)number;
    }

    private static IReadOnlyList<string> Counted(System.Collections.IList rows, string owner, bool allowEmpty = false)
    {
        var ids = new List<string>();
        foreach (object item in rows)
        {
            var row = NpcWorldJson.Object(item);
            string id = CardId(NpcWorldJson.Text(row, "id"), owner);
            int count = NpcWorldJson.Integer(row, "count");
            if (count < 1 || count > 30) throw new InvalidDataException(owner + ": count of " + id + " must be 1..30");
            if (ids.Contains(id)) throw new InvalidDataException(owner + ": " + id + " is listed twice; use count.");
            for (int i = 0; i < count; i++) ids.Add(id);
        }
        if (ids.Count == 0 && !allowEmpty) throw new InvalidDataException(owner + " is empty.");
        return ids;
    }

    private static IReadOnlyList<string> CardIds(IEnumerable<string> ids, string owner, bool allowEmpty)
    {
        var list = ids.Select(id => CardId(id, owner)).ToList();
        if (!allowEmpty && list.Count == 0) throw new InvalidDataException(owner + " is empty.");
        return list;
    }

    private static IReadOnlyList<string> Unique(IReadOnlyList<string> ids, string owner)
    {
        string twice = ids.GroupBy(id => id).Where(g => g.Count() > 1).Select(g => g.Key).FirstOrDefault();
        if (twice != null) throw new InvalidDataException(owner + ": " + twice + " is listed twice.");
        return ids;
    }

    private static string CardId(string id, string owner)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 64 || id.Any(c => !(char.IsLetterOrDigit(c) || c == '_')))
            throw new InvalidDataException(owner + ": invalid card id '" + id + "'");
        return id;
    }

    private static string Slug(string id, string owner)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 64 || id.Any(c => !(char.IsLower(c) || char.IsDigit(c) || c == '-')))
            throw new InvalidDataException(owner + ": ids are lower-case letters, digits and '-': '" + id + "'");
        return id;
    }

    public const int DefaultWeight = 4;

    private static int DraftWeight(int weight, string owner)
    {
        if (weight < 1 || weight > 100) throw new InvalidDataException(owner + " must be 1..100: " + weight);
        return weight;
    }

    private static IReadOnlyList<string> BucketCards(IReadOnlyList<string> listed, IReadOnlyList<string> excluded, string owner,
        out IReadOnlyList<string> kept)
    {
        string stray = excluded.FirstOrDefault(id => !listed.Contains(id));
        if (stray != null) throw new InvalidDataException(owner + ".excluded: " + stray + " is not in its cards.");
        var cards = listed.Where(id => !excluded.Contains(id)).ToList();
        if (cards.Count == 0) throw new InvalidDataException(owner + ": every card is excluded.");
        kept = Unique(excluded, owner + ".excluded");
        return cards;
    }

    private static bool BucketPool(string pool, string owner)
    {
        if (pool == null || pool == "listed") return false;
        if (pool == "class") return true;
        throw new InvalidDataException(owner + ".pool must be \"listed\" or \"class\": " + pool);
    }

    private static string NonEmpty(string text, string owner)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException(owner + " is empty.");
        return text;
    }

    private static int Positive(int value, string owner)
    {
        if (value < 1) throw new InvalidDataException(owner + " must be positive.");
        return value;
    }

    private static int NonNegative(int value, string owner)
    {
        if (value < 0) throw new InvalidDataException(owner + " must not be negative.");
        return value;
    }
}
