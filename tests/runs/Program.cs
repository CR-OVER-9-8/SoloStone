using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using EngineCard = SabberStoneCore.Model.Card;
using EngineCards = SabberStoneCore.Model.Cards;
using EngineGame = SabberStoneCore.Model.Game;

// Run modes (plugin/Runs): the shipped definitions (every id real, boss Hero Powers match their heroes, start decks legal,
// coverage report of what blocks the rest), and the run rules on a fixture whose every entry is playable.
internal static class Program
{
    private static int checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + message);
        checks++;
    }

    private static void Throws<T>(Action action, string message) where T : Exception
    {
        try { action(); }
        catch (T) { checks++; return; }
        throw new InvalidOperationException("FAIL (no " + typeof(T).Name + "): " + message);
    }

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine(new[] { AppContext.BaseDirectory }.Concat(parts).ToArray()));

    private static EngineCard Find(string id)
    {
        try { return EngineCards.FromId(id); }
        catch (KeyNotFoundException) { return null; }
    }

    // A shipped definition as the behaviour checks need it. "enabled" is the authored pause switch: a maintainer sets it to
    // false to pause a shipped adventure in a release, so checks of what an adventure does force it on rather than
    // depend on the file's value. The file still has to parse as it is.
    private static RunDefinition Shipped(params string[] parts)
    {
        string text = Read(parts);
        RunDefinition.Parse(text);
        var json = System.Text.Json.Nodes.JsonNode.Parse(text);
        json["enabled"] = true;
        return RunDefinition.Parse(json.ToJsonString());
    }

    private static bool Playable(string id) { EngineCard card = Find(id); return card != null && card.Implemented; }
    private static bool Labelled(string id) => Find(id) != null;

    private static int Main(string[] args)
    {
        NpcWorldJson.Parser = text => MiniJSON.Json.Deserialize(text);
        var shipped = ShippedDefinitions();
        RewardTable(shipped);
        DungeonRunDraft(shipped.Single(d => d.Id == "loot"));
        CurrentPrintings(shipped);
        FixtureRules();
        ClassPoolBundles();
        SaveDataProjection();
        BossWeights();
        MonsterHuntFrameworkRules();
        ChapterRouting(shipped);
        ChooserRouting(shipped);
        ParserRejects();
        Console.WriteLine("PASS runs (" + checks + " checks)");
        return 0;
    }

    private static List<RunDefinition> ShippedDefinitions()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "data", "runs");
        // data/runs also holds the run reward table (rewards-v1.json, checked by RewardTable below): it is not a definition.
        var files = Directory.GetFiles(folder, "*.json").Where(f => Path.GetFileName(f) != "rewards-v1.json")
            .OrderBy(f => f, StringComparer.Ordinal).ToList();
        Check(files.Count > 0, "data/runs has run definitions");
        var definitions = new List<RunDefinition>();
        foreach (string file in files)
        {
            RunDefinition definition = Shipped("data", "runs", Path.GetFileName(file));
            definitions.Add(definition);
            Check(Path.GetFileName(file) == definition.Id + "-v" + definition.Version + ".json", file + ": file name is <id>-v<version>.json");
            if (definition.Id == "loot") Check(definition.Client.BossCardBack == 119, "loot: bosses use the Candle King card back (119)");

            var ids = definition.Classes.SelectMany(c => c.AllCards())
                .Concat(definition.Bosses.SelectMany(b => b.AllCards()))
                .Concat(definition.Buckets.SelectMany(b => b.Cards.Concat(new[] { b.Title })))
                .Concat(definition.BonusChallenge?.AllCards() ?? Enumerable.Empty<string>())
                .Concat(definition.ExtraCards ?? Enumerable.Empty<string>())
                .Concat(definition.PassiveTreasures).Concat(definition.ActiveTreasures).Distinct().ToList();
            var unknown = ids.Where(id => Find(id) == null).ToList();
            Check(unknown.Count == 0, definition.Id + ": unknown card ids " + string.Join(", ", unknown));

            foreach (RunClassStart start in definition.Classes)
            {
                if (start.Hero != null) Check(Find(start.Hero).Type == CardType.HERO, definition.Id + " " + start.Class + ": guest hero " + start.Hero + " is a hero card");
                else
                {
                    CardClass cls = (CardClass)Enum.Parse(typeof(CardClass), start.Class);
                    var illegal = start.Deck.Where(id => Find(id).Class != cls && Find(id).Class != CardClass.NEUTRAL).ToList();
                    Check(illegal.Count == 0, definition.Id + " " + start.Class + ": start deck has other-class cards " + string.Join(", ", illegal));
                }
                Check(start.Deck.Distinct().Count() == start.Deck.Count, definition.Id + " " + start.Class + ": start deck has one copy of each card");
            }
            foreach (RunBoss boss in definition.Bosses)
            {
                EngineCard hero = Find(boss.Hero);
                Check(hero.Type == CardType.HERO, boss.Id + ": " + boss.Hero + " is a hero card");
                EngineCard power = EngineCards.FromAssetId(hero[GameTag.HERO_POWER]);
                Check(power != null && power.Id == boss.HeroPower, boss.Id + ": heroPower " + boss.HeroPower + " is the hero's own (" + power?.Id + ")");
                Check(boss.Source.StartsWith("https://hearthstone.wiki.gg/wiki/", StringComparison.Ordinal), boss.Id + ": names its wiki source");
            }
            foreach (RunBucket bucket in definition.Buckets)
                Check(bucket.Source.StartsWith("https://hearthstone.wiki.gg/wiki/", StringComparison.Ordinal), bucket.Id + ": names its wiki source");

            RunAdmission admission = RunAdmission.Evaluate(definition, Playable, Labelled, RunClassCards.ClassCards);
            Check(admission.IsReady == (admission.Problems().Count == 0), definition.Id + ": readiness agrees with its problems");
            foreach (RunBucket bucket in definition.Buckets.Where(b => b.ClassPool))
            {
                IReadOnlyList<string> pool = admission.Pool(bucket);
                Check(pool.Count > bucket.Cards.Count && bucket.Cards.All(pool.Contains)
                    && pool.Except(bucket.Cards).All(id => Playable(id)), bucket.Id + ": a class pool adds the class's playable cards to its list");
                var portraits = pool.Where(id => id.StartsWith("HERO_", StringComparison.Ordinal) || Find(id).Set == CardSet.HERO_SKINS).ToList();
                Check(portraits.Count == 0, bucket.Id + ": a class pool excludes base heroes and hero skins (" + string.Join(", ", portraits) + ")");
                var classic = pool.Where(id => id.StartsWith("VAN_", StringComparison.Ordinal)).ToList();
                Check(classic.Count == 0, bucket.Id + ": a class pool excludes Classic VAN_ cards (" + string.Join(", ", classic) + ")");
            }
            foreach (string line in admission.Report()) Console.WriteLine(line);
            if (!admission.IsReady)
                Throws<InvalidOperationException>(() => new RunEngine(admission).Start(definition.Classes[0].Class, "HERO_08", 1),
                    definition.Id + ": a run that is not ready cannot start");
        }

        RunDefinition loot = Shipped("data", "runs", "loot-v1.json");
        Check(loot.Client.Scenario == 2663 && loot.Client.ServerKey == 24 && loot.Client.ClientKey == 42, "loot: client ids");
        Check(loot.Classes.Count == 9 && loot.Classes.All(c => c.Deck.Count == 10), "loot: nine classes with ten-card start decks");
        Check(loot.Rounds.Count == 8 && loot.Round(8).BossStartingMana == 2, "loot: eight rounds, the final boss starts with 2 mana");
        // Potion of Vitality doubles the starting Health at the start of each fight; the run screen shows the doubled value.
        Check(loot.DoubleStartingHealth.SequenceEqual(new[] { "LOOTA_800" }), "loot: Potion of Vitality doubles the starting Health");
        // Treasure Coffers (Treasure Vault) add one of the active treasures; the engine keeps its own copy of the list.
        Check(SabberStoneCore.CardSets.Client.Adventures.DungeonRunCards.ActiveTreasures.SequenceEqual(loot.ActiveTreasures),
            "loot: the engine's Treasure Coffer list is the content's active treasures");
        Check(loot.Boss("treasure-vault").Deck.Count == 0 && loot.Boss("treasure-vault").Board.Count == 7, "loot: Treasure Vault has no deck and seven Coffers");
        // Retail's reward for a run won with all nine classes: the Candle King card back (client card back 119).
        Check(loot.CardBackRewards.Count == 1 && loot.CardBackRewards[0].CardBack == 119, "loot: the Candle King card back for every class");
        var eightClasses = loot.Classes.Skip(1).Select(c => c.Class).ToList();
        Check(!loot.EarnedCardBacks(cls => eightClasses.Contains(cls) ? 3 : 0).Any()
            && loot.EarnedCardBacks(cls => 1).SequenceEqual(new[] { 119 }), "loot: the card back needs a run won with each of the nine classes");
        foreach (RunClassStart start in loot.Classes)
        {
            var buckets = loot.Buckets.Where(b => b.Class == start.Class).ToList();
            string prefix = "LOOTA_" + start.Class.Substring(0, 1) + start.Class.Substring(1).ToLowerInvariant() + "_";
            Check(buckets.Count == 12 && buckets.Select(b => b.Title).Distinct().Count() == 12 && buckets.All(b => b.Title.StartsWith(prefix, StringComparison.Ordinal)),
                "loot " + start.Class + ": twelve buckets, each with its own title card");
            Check(buckets.All(b => b.Cards.Distinct().Count() == b.Cards.Count && b.Cards.Count >= 3), "loot " + start.Class + ": bucket lists name each card once");
            Check(buckets.Count(b => b.ClassPool) == (new[] { "MAGE", "PRIEST", "WARLOCK" }.Contains(start.Class) ? 1 : 0),
                "loot " + start.Class + ": only the Mage, Priest and Warlock Unique buckets draw from the whole class");
        }

        // Developer builds play an incomplete run: each round without an admitted boss fights an admitted one, and offers
        // with nothing admitted are skipped. Public builds refuse (checked above for every definition that is not ready).
        RunAdmission lootAdmission = RunAdmission.Evaluate(loot, Playable, Labelled, RunClassCards.ClassCards);
        var magePool = lootAdmission.Pool(loot.Bucket("mage-unique"));
        Check(!magePool.Contains("BE_257"), "Mage Unique excludes unreleased Thaw From Ice");
        Check(new[] { "KAR_009", "EDR_804", "BE_EVENT_101" }.All(magePool.Contains),
            "Mage Unique includes historical, active Standard and active extra cards");
        foreach (var extra in new[] { "BE_036", "BE_EVENT_100", "BE_EVENT_101", "BE_EVENT_102" }.Select(EngineCards.FromId))
            Check(RunClassCards.ClassCards(extra.Class.ToString()).Contains(extra.Id), extra.Id + " remains eligible for its class");
        // #481: class-pool buckets never offer the retail-banned groups (quests, Fabled, Old Gods, three-rune) nor
        // the conditional groups (Imbue, Herald including Herald-group Colossals, C'Thun followers, Galakrond, Invoke):
        // a bucket deck is not built around their mechanics. The sweep is the regression test; the named cards document
        // each group (all implemented, so the checks never pass vacuously). Sidequests and standalone Colossals stay offered.
        foreach (string heroClass in new[] { "MAGE", "PRIEST", "WARLOCK" })
        {
            var pool = RunClassCards.ClassCards(heroClass).ToList();
            foreach (string id in new[] { "TIME_852", "TIME_890", "TIME_005", "EDR_449", "CATA_722", "CATA_530", "CATA_561",
                    "CATA_785", "TLC_460", "TLC_446", "OG_303", "OG_096", "OG_302", "DRG_202", "DRG_246" }
                .Where(id => EngineCards.FromId(id).Class.ToString() == heroClass && Playable(id)))
                Check(!pool.Contains(id), heroClass + " class pool excludes " + id);
            Check(!pool.Any(id => SabberStoneCore.Model.GenerationBans.Banned(EngineCards.FromId(id))),
                heroClass + " class pool holds no banned-group card");
        }
        // Galakrond hero cards and Invoke cards are Wild class cards: every class pool leaves them out.
        Check(new[] { "DRG_600", "DRG_610", "DRG_620", "DRG_650", "DRG_660" }.Select(EngineCards.FromId)
            .Where(gal => Playable(gal.Id)).All(gal => !RunClassCards.ClassCards(gal.Class.ToString()).Contains(gal.Id)),
            "Galakrond hero cards stay out of class pools");
        Check(new[] { "DRG_019", "DRG_021", "DRG_218", "DRG_246", "DRG_248" }.Where(Playable).All(id =>
            !RunClassCards.ClassCards(EngineCards.FromId(id).Class.ToString()).Contains(id)), "Invoke cards stay out of class pools");
        // Standalone Colossal minions stay eligible in class pools (Herald-group Colossals stay excluded via Herald).
        Check(new[] { "TSC_026", "TSC_937", "TSC_660" }.Where(Playable).All(id =>
            RunClassCards.ClassCards(EngineCards.FromId(id).Class.ToString()).Contains(id)), "standalone Colossal bodies stay eligible in class pools");
        Check(!RunClassCards.ClassCards("WARLOCK").Contains("CATA_726"), "Herald-group Colossal stays excluded from class pools");
        var zephrysBuckets = loot.Buckets.Where(b => b.Cards.Contains("ULD_003")).OrderBy(b => b.Id, StringComparer.Ordinal).ToList();
        Check(zephrysBuckets.Select(b => b.Id).SequenceEqual(new[] { "mage-unique", "priest-unique", "warlock-unique" })
            && zephrysBuckets.All(b => b.ClassPool && lootAdmission.Buckets.Contains(b.Id) && lootAdmission.Pool(b).Contains("ULD_003")),
            "loot: Zephrys the Great can roll in the Mage, Priest and Warlock Unique bundles");
        // Playable Hero cards (Death Knights) remain eligible in Unique class pools while base hero portraits (HERO_07/08/09) stay out.
        Check(!lootAdmission.Pool(loot.Bucket("mage-unique")).Contains("HERO_08") && lootAdmission.Pool(loot.Bucket("mage-unique")).Contains("ICC_833")
            && !lootAdmission.Pool(loot.Bucket("priest-unique")).Contains("HERO_09") && lootAdmission.Pool(loot.Bucket("priest-unique")).Contains("ICC_830")
            && !lootAdmission.Pool(loot.Bucket("warlock-unique")).Contains("HERO_07") && lootAdmission.Pool(loot.Bucket("warlock-unique")).Contains("ICC_831"),
            "loot: Unique class pools exclude HERO_07/08/09 portraits and keep playable Death Knight Hero cards");
        var vitality = new RunEngine(lootAdmission, allowIncomplete: true).Start("PRIEST", "HERO_09", 5);
        int plain = new RunEngine(lootAdmission, allowIncomplete: true).FightStartHealth(vitality);
        vitality.Passives.Add("LOOTA_800");
        Check(plain == 15 && new RunEngine(lootAdmission, allowIncomplete: true).FightStartHealth(vitality) == 30,
            "loot: with Potion of Vitality the run screen shows the doubled starting Health (30, not 15)");
        // A ready run plays to its end for every class: eight bosses, a bundle of the class's admitted buckets after each of
        // the first seven, the four treasures.
        if (lootAdmission.IsReady)
            foreach (RunClassStart start in loot.Classes)
            {
                var engine = new RunEngine(lootAdmission);
                RunState state = engine.Start(start.Class, "HERO_08", 7);
                int bundles = 0, bosses = 0;
                while (state.Status == RunStatus.Active)
                {
                    if (state.Offer == null)
                    {
                        Check(lootAdmission.Bosses.Contains(state.NextBoss) && loot.Boss(state.NextBoss).Rounds.Contains(state.Round),
                            "loot " + start.Class + ": an admitted boss of round " + state.Round);
                        engine.ResolveFight(state, RunFightResult.Won);
                        bosses++;
                        continue;
                    }
                    if (state.Offer.Kind == RunRewardKind.Loot)
                    {
                        foreach (RunOption option in state.Offer.Options)
                        {
                            RunBucket bucket = loot.Buckets.Single(b => b.Title == option.Title);
                            Check(bucket.Class == start.Class && lootAdmission.Buckets.Contains(bucket.Id) && option.Cards.Count == 3
                                && option.Cards.All(lootAdmission.Pool(bucket).Contains), "loot " + start.Class + ": a bundle of an admitted class bucket");
                        }
                        bundles++;
                    }
                    engine.Choose(state, bundles % 3);
                }
                Check(state.Status == RunStatus.Won && bosses == 8 && bundles == 7 && state.Deck.Count == 10 + 7 * 3 + 2 && state.Passives.Count == 2,
                    "loot " + start.Class + ": a whole run (" + state.Status + ", " + bosses + " bosses, deck " + state.Deck.Count + ")");
            }
        if (!lootAdmission.IsReady && lootAdmission.Bosses.Count > 0)
        {
            var dev = new RunEngine(lootAdmission, allowIncomplete: true);
            RunState devRun = dev.Start("MAGE", "HERO_08", 1);
            for (int round = 1; round <= 3; round++)
            {
                Check(lootAdmission.Bosses.Contains(devRun.NextBoss) && devRun.Round == round, "dev run round " + round + ": an admitted boss");
                dev.ResolveFight(devRun, RunFightResult.Won);
                while (devRun.Offer != null) dev.Choose(devRun, 0);
            }
            Check(devRun.Status == RunStatus.Active && devRun.BossesDefeated == 3, "an incomplete run keeps going in developer builds");
        }

        RunDefinition gil = Shipped("data", "runs", "gil-v1.json");
        Check(gil.Client.Adventure == 423 && gil.Client.Scenario == 2706 && gil.Client.ServerKey == 31 && gil.Client.ClientKey == 43
            && gil.Client.Board == 64 && gil.Client.BossCardBack == 131
            && gil.Client.AllWings().SequenceEqual(new[] { 1646, 1647, 1648, 1649, 1650 }), "gil: client ids and wings");
        Check(gil.BaseHealth == 10 && gil.HealthPerWin == 5 && gil.Rounds.Count == 8 && gil.Round(8).BossStartingMana == 2,
            "gil: Monster Hunt starts at 10 Health (+5/win) for 8 rounds");
        Check(gil.Classes.Count == 4 && gil.ClassStart("WARRIOR").Hero == "GILA_600h"
            && gil.ClassStart("WARRIOR").StartingBoard.SequenceEqual(new[] { "GILA_601" })
            && gil.Classes.All(c => c.Deck.Count == 10 && c.Hero != null), "gil: 4 Monster Hunt guest heroes");
        Check(gil.Bosses.Count == 46 && gil.Buckets.Count == 44 && gil.LockedTreasures.Count == 9,
            "gil: 46 bosses, 44 buckets, and 9 locked boss-drop treasures");
        Check(gil.Boss("face-collector").MirrorsPlayerDeck
            && gil.Boss("captain-shivers").StartingWeapon == "LOOT_542"
            && gil.Boss("the-scarecrow").StartingWeapon == "GILA_BOSS_33t",
            "gil: Face Collector mirror deck plus Shivers and Scarecrow starting weapons");
        Check(gil.BonusChallenge != null && gil.BonusChallenge.Scenario == 2821 && gil.BonusChallenge.Wing == 1650
            && gil.BonusChallenge.BossHero == "GILA_BOSS_61h" && gil.BonusChallenge.BossHealth == 100
            && gil.BonusChallenge.PlayerStartingHealth == 30 && gil.BonusChallenge.PlayerHand.Count == 3,
            "gil: Hagatha bonus challenge configured");
        Check(gil.CardBackRewards.Count == 1 && gil.CardBackRewards[0].When == "bonusChallenge" && gil.CardBackRewards[0].CardBack == 131
            && !gil.IsBonusUnlocked(cls => cls == "WARRIOR" ? 0 : 1) && gil.IsBonusUnlocked(cls => 1)
            && !gil.EarnedCardBacks(cls => 1).Any() && gil.EarnedBonusCardBacks(true).SequenceEqual(new[] { 131 }),
            "gil: card back 131 is granted by winning the Hagatha bonus challenge");
        RunAdmission gilAdmission = RunAdmission.Evaluate(gil, Playable, Labelled, RunClassCards.ClassCards);
        Check(gil.RequiresFullAdmission && gilAdmission.IsReady && gilAdmission.Blocked.Count == 0,
            "gil: the shipped cards and labels satisfy full admission");
        foreach (string missing in new[] { gil.Bosses[0].Hero, gil.Buckets[0].Title, gil.PassiveTreasures[0], gil.ActiveTreasures[0],
            "GILA_BOSS_52h2", "GILA_BOSS_52p2", "OG_047", "KAR_710" })
            Check(!RunAdmission.Evaluate(gil, id => id != missing, id => id != missing).IsReady,
                "gil: full admission requires " + missing);
        var noBosses = RunAdmission.Evaluate(gil, id => !gil.Bosses.Any(b => b.Hero == id), _ => true);
        var developer = new RunEngine(noBosses, allowIncomplete: true);
        Check(developer.PreviewFirstBoss(1) == null, "gil: the developer lobby can project a run without a preview boss");
        Throws<InvalidOperationException>(() => developer.Start("MAGE", null, 1), "gil: play still fails without an eligible boss");
        MonsterHuntRoundOne(gilAdmission);
        MonsterHuntRoundsTwoAndThree(gilAdmission);
        MonsterHuntCampaign(gilAdmission);
        return definitions;
    }

    private static void MonsterHuntRoundOne(RunAdmission admission)
    {
        var gil = admission.Definition;
        var engine = new RunEngine(admission);
        string[] bosses = { "a-mangy-wolf", "gobbles", "rottooth" };
        Check(bosses.All(admission.Bosses.Contains), "gil: all three shared Round 1 bosses are admitted");
        foreach (var hunter in gil.Classes)
        {
            foreach (string boss in bosses)
            {
                int seed = Enumerable.Range(0, 100).First(value => engine.PreviewFirstBoss(value, hunter.Class) == boss);
                var run = engine.Start(hunter.Class, null, seed);
                var encounter = engine.NextEncounter(run);
                var spec = encounter.ToSpec(gil);
                Check(encounter.Boss.Id == boss && spec.PlayerHero == hunter.Hero
                    && spec.PlayerDeck.SequenceEqual(hunter.Deck.Select(RunEncounterSpec.CurrentPrinting))
                    && spec.PlayerStartingHealth == 10 && spec.MissionId == 2706 && spec.BoardId == 64 && spec.NpcCardBack == 131
                    && spec.NpcDeck.SequenceEqual(gil.Boss(boss).Deck.Select(RunEncounterSpec.CurrentPrinting)) &&
                    (spec.PlayerBoard ?? Array.Empty<string>()).SequenceEqual(hunter.StartingBoard.Select(RunEncounterSpec.CurrentPrinting)),
                    "gil: Round 1 preview matches the native encounter for " + hunter.Class + " vs " + boss);
                engine.ResolveFight(run, RunFightResult.Won);
                Check(run.BossesDefeated == 1 && run.Offer.Kind == RunRewardKind.PassiveTreasure &&
                    run.Offer.Options.Count == 3 && run.Offer.Options.All(option =>
                        gil.PassiveTreasuresFor(hunter.Class).Contains(option.Cards.Single())),
                    "gil: a Round 1 win offers three eligible passive treasures");
                engine.Choose(run, 0);
                Check(run.Passives.Count == 1 && run.Offer.Kind == RunRewardKind.Loot && run.Offer.Options.Count == 3,
                    "gil: the first passive is saved and followed by a loot offer");
                engine.Choose(run, 0);
                int expectedHealth = run.Passives.Any(gil.DoubleStartingHealth.Contains) ? 30 : 15;
                Check(run.Offer == null && run.Round == 2 && run.Deck.Count == 13 && engine.FightStartHealth(run) == expectedHealth,
                    "gil: choosing the first bundle completes the reward sequence");
            }
        }
    }

    private static void MonsterHuntRoundsTwoAndThree(RunAdmission admission)
    {
        var gil = admission.Definition;
        var engine = new RunEngine(admission, allowIncomplete: true);
        var band = gil.Bosses.Where(boss => boss.Rounds.Contains(2) || boss.Rounds.Contains(3)).ToArray();
        Check(band.Length == 12 && band.All(boss => admission.Bosses.Contains(boss.Id)),
            "gil: all twelve Rounds 2–3 bosses and their complete decks are admitted");
        var drops = band.Where(boss => boss.TreasureDrop != null).Select(boss => boss.TreasureDrop).ToHashSet();
        Check(drops.Count == 4 && drops.All(gil.LockedTreasures.Contains), "gil: four signature rewards start locked");

        foreach (var hunter in gil.Classes)
        {
            foreach (var boss in band)
            {
                foreach (int round in boss.Rounds.Where(round => round == 2 || round == 3))
                {
                    var run = Enumerable.Range(0, 256).Select(seed => Reach(hunter.Class, round, seed))
                        .First(state => state.NextBoss == boss.Id);
                    var encounter = engine.NextEncounter(run).ToSpec(gil);
                    int baseHealth = 10 + 5 * (round - 1);
                    Check(encounter.NpcHero == boss.Hero && encounter.NpcDeck.SequenceEqual(boss.Deck.Select(RunEncounterSpec.CurrentPrinting))
                        && encounter.PlayerStartingHealth == baseHealth
                        && engine.FightStartHealth(run) == (baseHealth << run.Passives.Count(gil.DoubleStartingHealth.Contains)),
                        $"gil: {hunter.Class} fights {boss.Id} with its authored deck in Round {round}");
                }
            }
        }

        var observed = new HashSet<string>();
        foreach (int seed in Enumerable.Range(0, 512))
        {
            var run = Reach("MAGE", 3, seed);
            var boss = gil.Boss(run.NextBoss);
            Check(!run.UnlockedTreasures.Any(drops.Contains), "gil: none of the four rewards can unlock before Round 3");
            engine.ResolveFight(run, RunFightResult.Won);
            Check(run.Round == 4 && gil.Boss(run.NextBoss).Rounds.Contains(4)
                && run.Offer.Kind == RunRewardKind.ActiveTreasure && run.Offer.Options.Count == 3,
                "gil: Round 3 victory transitions to the active reward and the admitted Round 4 boss");
            Check(run.UnlockedTreasures.Where(drops.Contains).SequenceEqual(
                boss.TreasureDrop == null ? Array.Empty<string>() : new[] { boss.TreasureDrop }),
                "gil: a signature reward unlocks only for defeating its owner");
            var signature = run.Offer.Options.Select(option => option.Cards.Single()).Where(drops.Contains).ToArray();
            Check(signature.All(run.UnlockedTreasures.Contains), "gil: other bosses' signature cards cannot appear in the offer");
            foreach (var reward in signature) observed.Add(reward);
            engine.Choose(run, 0);
            Check(run.Offer.Kind == RunRewardKind.Loot && run.Deck.Count == 17, "gil: Round 3 active pick precedes its loot");
            engine.Choose(run, 0);
            Check(run.Offer == null && run.Deck.Count == 20 && engine.NextEncounter(run).Boss.Rounds.Contains(4),
                "gil: both Round 3 offers settle before the Round 4 fight");
            if (observed.SetEquals(drops)) break;
        }
        Check(observed.SetEquals(drops), "gil: every unlocked signature reward can appear in the next active offer");

        RunState Reach(string hunter, int round, int seed)
        {
            var run = engine.Start(hunter, null, seed);
            while (run.Round < round)
            {
                engine.ResolveFight(run, RunFightResult.Won);
                while (run.Offer != null) engine.Choose(run, 0);
            }
            return run;
        }
    }

    private static void MonsterHuntCampaign(RunAdmission admission)
    {
        var gil = admission.Definition;
        var engine = new RunEngine(admission);
        var regular = gil.Bosses.Where(boss => boss.Rounds.Any(round => round <= 7)).ToArray();
        Check(regular.Length == 42 && regular.All(boss => admission.Bosses.Contains(boss.Id)),
            "gil: all 42 regular bosses have complete playable decks");
        Check(admission.Bosses.Count == 46 && admission.BonusChallengeAdmitted,
            "gil: all four Nemeses and the Hagatha challenge are admitted");
        var seen = new HashSet<string>();
        var drops = regular.Where(boss => boss.TreasureDrop != null).Select(boss => boss.TreasureDrop).ToHashSet();
        var offeredDrops = new HashSet<string>();
        var offeredBuckets = new HashSet<string>();
        var bucketByTitle = gil.Buckets.ToDictionary(bucket => bucket.Title);
        foreach (var hunter in gil.Classes)
        {
            foreach (int seed in Enumerable.Range(0, 512))
            {
                var run = engine.Start(hunter.Class, null, seed);
                for (int round = 1; round <= 7; round++)
                {
                    var fight = engine.NextEncounter(run);
                    var spec = fight.ToSpec(gil);
                    Check(fight.Boss.Rounds.Contains(round) && fight.Boss.MatchesClass(hunter.Class)
                        && spec.PlayerBossesDefeated == round - 1, "gil: the developer run respects regular boss eligibility");
                    if (fight.Boss.MirrorsPlayerDeck)
                        Check(spec.NpcDeck.SequenceEqual(run.Deck.Select(RunEncounterSpec.CurrentPrinting)),
                            "gil: Face Collector mirrors the current deck, including reward picks");
                    if (fight.Boss.Id == "the-scarecrow")
                        Check(spec.NpcStartingWeapon == "GILA_BOSS_33t", "gil: The Scarecrow begins with Scythe equipped");
                    seen.Add(fight.Boss.Id);
                    engine.ResolveFight(run, RunFightResult.Won);
                    if (fight.Boss.TreasureDrop != null)
                        Check(run.UnlockedTreasures.Contains(fight.Boss.TreasureDrop), "gil: beating a signature boss unlocks its treasure");
                    while (run.Offer != null)
                    {
                        Check(run.Offer.Options.Count == 3, "gil: every reward offers three options");
                        if (run.Offer.Kind == RunRewardKind.Loot)
                        {
                            Check(run.Offer.Options.Select(option => option.Title).Distinct().Count() == 3,
                                "gil: a loot offer shows three distinct buckets");
                            foreach (var option in run.Offer.Options)
                            {
                                var bucket = bucketByTitle[option.Title];
                                Check(bucket.Class == hunter.Class && admission.Buckets.Contains(bucket.Id) &&
                                    option.Cards.Count == 3 && option.Cards.All(bucket.Cards.Contains),
                                    "gil: loot contains three cards from the hunter's authored bucket");
                                offeredBuckets.Add(bucket.Id);
                            }
                        }
                        else if (run.Offer.Kind == RunRewardKind.PassiveTreasure)
                            Check(run.Offer.Options.All(o => gil.PassiveTreasuresFor(hunter.Class).Contains(o.Cards.Single()) &&
                                !run.Passives.Contains(o.Cards.Single())), "gil: passive offers are class eligible and unowned");
                        if (run.Offer.Kind == RunRewardKind.ActiveTreasure)
                            foreach (string id in run.Offer.Options.Select(option => option.Cards.Single()))
                            {
                                Check(gil.ActiveTreasuresFor(hunter.Class).Contains(id) && !run.Deck.Contains(id),
                                    "gil: active offers are class eligible and unowned");
                                if (drops.Contains(id))
                                {
                                    Check(run.UnlockedTreasures.Contains(id), "gil: a boss's signature treasure cannot be offered before unlock");
                                    offeredDrops.Add(id);
                                }
                            }
                        engine.Choose(run, 0);
                    }
                }
                var finale = gil.Boss(run.NextBoss);
                Check(run.Status == RunStatus.Active && run.Round == 8 && run.BossesDefeated == 7
                    && finale.Rounds.SequenceEqual(new[] { 8 }) && finale.MatchesClass(hunter.Class),
                    "gil: seven accounted wins reach the correct hunter-specific Round 8 preview");
                var finalFight = engine.NextEncounter(run);
                Check(finalFight.Boss == finale && (finale.Id != "captain-shivers"
                    || finalFight.ToSpec(gil).NpcStartingWeapon == "LOOT_542"),
                    "gil: the selected Nemesis starts with its authored loadout");
                engine.ResolveFight(run, RunFightResult.Won);
                Check(run.Status == RunStatus.Won && run.BossesDefeated == 8 && run.Offer == null,
                    "gil: defeating the Nemesis completes the eight-boss run");
            }
        }
        Check(seen.SetEquals(regular.Select(boss => boss.Id)), "gil: deterministic trajectories visit all 42 regular bosses");
        Check(offeredBuckets.SetEquals(gil.Buckets.Select(bucket => bucket.Id)), "gil: deterministic trajectories offer all 44 loot buckets");
        Check(offeredDrops.SetEquals(drops), "gil: unlocked signatures missing from offers: " + string.Join(", ", drops.Except(offeredDrops)));
    }

    private static string Describe(RunState s) =>
        string.Join("|", s.Status, s.Step, s.Round, s.NextBoss, s.LostTo, string.Join(",", s.Deck), string.Join(",", s.Passives),
            string.Join(",", s.BossesFought), string.Join(",", s.PendingRewards), string.Join(",", s.ChosenBuckets),
            s.Offer == null ? "-" : s.Offer.Kind + ":" + string.Join(";", s.Offer.Options.Select(o => o.BucketId + "/" + o.Title + "=" + string.Join(",", o.Cards))));

    private static void DungeonRunDraft(RunDefinition loot)
    {
        const string cthun = "OG_280", potion = "LOOTA_800";
        var engine = new RunEngine(RunAdmission.Evaluate(loot, Playable, Labelled, RunClassCards.ClassCards));
        var cults = loot.Buckets.Where(b => b.GuaranteedCard != null).ToList();
        Check(cults.Select(b => b.Class).SequenceEqual(new[] { "DRUID", "PRIEST", "ROGUE", "WARLOCK" })
            && cults.All(b => b.GuaranteedCard == cthun && b.ChosenWeight == 5 && engine.Admission.Buckets.Contains(b.Id)),
            "only the four Cult buckets guarantee C'Thun and get a post-pick weight");

        void WinToLoot(RunState state)
        {
            engine.ResolveFight(state, RunFightResult.Won);
            while (state.Offer.Kind != RunRewardKind.Loot) engine.Choose(state, 0);
            Check(state.Offer.Options.Select(o => o.BucketId).Distinct().Count() == 3, "three different bucket options");
        }

        foreach (RunBucket cult in cults)
        {
            bool sawAfterPassing = false, tookCult = false;
            for (long seed = 0; seed < 100; seed++)
            {
                var state = engine.Start(cult.Class, "HERO_08", seed);
                WinToLoot(state);
                int pick = state.Offer.Options.FindIndex(o => o.BucketId == cult.Id);
                if (pick < 0) continue;
                var cards = state.Offer.Options[pick].Cards;
                Check(cards.Count == 3 && cards.Count(id => id == cthun) == 1, cult.Id + " shows exactly one guaranteed C'Thun");
                var picked = state.Clone();
                engine.Choose(picked, pick);
                Check(picked.ChosenBuckets.Contains(cult.Id) && picked.Deck.Contains(cthun), "taking Cult commits the weight and cards");
                tookCult = true;
                engine.Choose(state, (pick + 1) % 3);
                Check(!state.ChosenBuckets.Contains(cult.Id) && !state.Deck.Contains(cthun), "passing Cult does not commit its weight or cards");
                WinToLoot(state);
                var offeredAgain = state.Offer.Options.Find(o => o.BucketId == cult.Id);
                if (offeredAgain == null) continue;
                Check(offeredAgain.Cards.Count(id => id == cthun) == 1, "passing Cult leaves the C'Thun guarantee in place");
                sawAfterPassing = true;
            }
            Check(tookCult && sawAfterPassing, "the seed sample exercises an initial and a declined Cult offer for " + cult.Class);
        }

        RunBucket druidCult = cults[0];
        RunState sample = engine.Start(druidCult.Class, "HERO_06", 42);
        sample.Deck.Add(cthun); // Own C'Thun, e.g. via a fight addition, without having taken Cult.
        int baseline = 0, boosted = 0;
        bool sawAnother = false, sawWithout = false;
        for (long seed = 0; seed < 2000; seed++)
        {
            var before = sample.Clone();
            before.Seed = seed;
            var after = before.Clone();
            after.ChosenBuckets.Add(druidCult.Id);
            WinToLoot(before);
            WinToLoot(after);
            if (before.Offer.Options.Any(o => o.BucketId == druidCult.Id)) baseline++;
            var weighted = after.Offer.Options.Find(o => o.BucketId == druidCult.Id);
            if (weighted == null) continue;
            boosted++;
            sawAnother |= weighted.Cards.Contains(cthun);
            sawWithout |= !weighted.Cards.Contains(cthun);
        }
        Check(baseline >= 440 && baseline <= 560 && boosted >= 540 && boosted <= 660 && boosted > baseline + 40,
            "Cult weight is modest and only choice-driven (" + baseline + " then " + boosted + " in 2000 seeds)");
        Check(sawAnother && sawWithout, "later Cult offers can naturally contain another C'Thun");

        RunState twoPotions = null;
        for (long seed = 0; seed < 200 && twoPotions == null; seed++)
        {
            var run = engine.Start("MAGE", "HERO_08", seed);
            while (run.Round < 8)
            {
                engine.ResolveFight(run, RunFightResult.Won);
                if (run.Offer.Kind == RunRewardKind.PassiveTreasure)
                {
                    var options = run.Offer.Options.Select(o => o.Cards.Single()).ToList();
                    Check(options.Count == 3 && options.Distinct().Count() == 3, "passive screens have three distinct treasures");
                    int pick = options.IndexOf(potion);
                    if (pick < 0) break;
                    engine.Choose(run, pick);
                }
                while (run.Offer != null) engine.Choose(run, 0);
            }
            if (run.Round == 8) twoPotions = run;
        }
        Check(twoPotions != null && twoPotions.Passives.SequenceEqual(new[] { potion, potion }), "Potion can be taken from both passive offers");
        RunEncounter encounter = engine.NextEncounter(twoPotions);
        var display = RunSaveData.Project(loot, twoPotions, null, engine.FightStartHealth(twoPotions),
            id => Find(id).AssetId, cls => (int)Enum.Parse(typeof(CardClass), cls), id => Find(id)[GameTag.HEALTH]);
        Check(encounter.PlayerHealth == 50 && encounter.Passives.SequenceEqual(new[] { potion, potion })
            && display[RunSaveData.HeroHealth].Single() == 200
            && display[RunSaveData.DeckCardList].Count(id => id == Find(potion).AssetId) == 2,
            "both Potions reach the final fight loadout and are projected with 200 Health");
    }

    // Plays a whole run, always winning and taking the given option; returns the state after each transition.
    private static List<string> PlayToWin(RunEngine engine, long seed, int pick)
    {
        var trace = new List<string>();
        RunState state = engine.Start("MAGE", "HERO_08", seed);
        trace.Add(Describe(state));
        while (state.Status == RunStatus.Active)
        {
            if (state.Offer != null) engine.Choose(state, Math.Min(pick, state.Offer.Options.Count - 1));
            else engine.ResolveFight(state, RunFightResult.Won);
            trace.Add(Describe(state));
        }
        return trace;
    }

    // #564: a fight's deck entities play each stored card's current printing, so a card on the board carries the same
    // numbers the decklists and buckets show after a Core 2026 rebalance (new numbers under a new client id).
    private static void CurrentPrintings(List<RunDefinition> shipped)
    {
        const string original = "CFM_753", core = "CORE_CFM_753";
        Check(RunEncounterSpec.CurrentPrinting(original) == core && Playable(core),
            "current printing: Grimestreet Outfitter maps to CORE_CFM_753");
        Check(RunEncounterSpec.CurrentPrinting("CS2_182") == "CS2_182" && RunEncounterSpec.CurrentPrinting(null) == null,
            "current printing: an unrebalanced card and a null stay themselves");
        Check(SabberStoneCore.CardSets.Client.RebalancedCore2026.ByOriginalId.Count >= 40,
            "current printing: the whole rebalance registry is live");

        var gil = shipped.Single(definition => definition.Id == "gil");
        var deck = Enumerable.Repeat(original, 6).ToArray();
        var board = new[] { original };
        var encounter = new RunEncounter {
            Hero = "HERO_04", Deck = deck, PlayerBoard = board, Passives = Array.Empty<string>(), Round = 1,
            Boss = new RunBoss { Hero = "HERO_04", Deck = deck, Board = board, PlayerHand = board },
        };
        var bonus = new RunBonusChallenge {
            Hero = "HERO_04", PlayerDeck = deck, PlayerBoard = board, PlayerHand = board,
            BossHero = "HERO_04", BossDeck = deck, BossBoard = board,
        };
        CheckStagedOutfitters(encounter.ToSpec(gil), "normal fight");
        CheckStagedOutfitters(bonus.ToBonusSpec(gil), "bonus fight");

        void CheckStagedOutfitters(EncounterSpec spec, string label)
        {
            var game = new EngineGame(new GameConfig {
                Player1HeroCard = Find(spec.PlayerHero), Player2HeroCard = Find(spec.NpcHero),
                Player1Deck = spec.PlayerDeck.Select(Find).ToList(), Player2Deck = spec.NpcDeck.Select(Find).ToList(),
                Player1StartingBoard = spec.PlayerBoard, Player2StartingBoard = spec.NpcBoard,
                Player1StartingHand = spec.PlayerHand, StartPlayer = 1, SkipMulligan = true, SkipCoin = true, Shuffle = false,
            });
            game.StartGame();

            void CheckZone(IEnumerable<IPlayable> entities, int count, string zone)
            {
                var cards = entities.ToArray();
                Check(cards.Length == count && cards.All(card => card is Minion minion &&
                        minion.Card.Id == core && minion.AttackDamage == 2 && minion.Health == 2),
                    $"{label}: {zone} stages {count} Grimestreet Outfitters as 2/2 Core minions");
            }
            CheckZone(game.Player1.BoardZone, 1, "player board");
            CheckZone(game.Player2.BoardZone, 1, "boss board");
            CheckZone(game.Player1.HandZone, 5, "player hand");
            CheckZone(game.Player2.HandZone, 4, "boss hand");
            CheckZone(game.Player1.DeckZone, 2, "player deck");
            CheckZone(game.Player2.DeckZone, 2, "boss deck");
        }

        // Every card a shipped run can bring to a fight maps onto a card the engine plays, and the encounter spec stages
        // the mapped ids (ToSpec's own assertions above compare against these mappings).
        foreach (RunDefinition definition in shipped)
        {
            var ids = new List<string>();
            foreach (var cls in definition.Classes)
            {
                ids.AddRange(cls.Deck);
                if (cls.StartingBoard != null) ids.AddRange(cls.StartingBoard);
            }
            foreach (var bucket in definition.Buckets) ids.AddRange(bucket.Cards);
            foreach (var boss in definition.Bosses)
            {
                ids.AddRange(boss.Deck);
                ids.AddRange(boss.Board);
                ids.AddRange(boss.PlayerHand);
                if (boss.StartingWeapon != null) ids.Add(boss.StartingWeapon);
            }
            Check(ids.Select(RunEncounterSpec.CurrentPrinting).All(id => Playable(id)),
                definition.Id + ": every fight card plays its current printing");
        }
    }

    private static void FixtureRules()
    {
        RunDefinition definition = RunDefinition.Parse(Read("fixtures", "complete-run.json"));
        RunAdmission admission = RunAdmission.Evaluate(definition, Playable, Labelled);
        Check(admission.IsReady, "fixture is ready: " + string.Join("; ", admission.Report()));
        var engine = new RunEngine(admission);

        // "Add it to your Dungeon Deck": cards a won fight added join the run deck; a tie keeps the deck as it was.
        RunState added = engine.Start("MAGE", "HERO_08", 7);
        int deckBefore = added.Deck.Count;
        engine.ResolveFight(added, RunFightResult.Tied, new[] { "CS2_120" });
        Check(added.Deck.Count == deckBefore, "a tied fight adds nothing to the run deck");
        engine.ResolveFight(added, RunFightResult.Won, new[] { "CS2_120", "CS2_182", "unknown-run-deck-addition" });
        Check(!added.Deck.Contains("unknown-run-deck-addition"), "unadmitted fight-generated cards do not persist");
        Check(added.Deck.Count == deckBefore + 2 && added.Deck.Skip(deckBefore).SequenceEqual(new[] { "CS2_120", "CS2_182" }),
            "a won fight's Dungeon Deck additions join the run deck");

        // A whole won run: health, boss rounds, final-boss mana, hero power upgrade, the reward schedule, deck growth.
        RunState state = engine.Start("MAGE", "HERO_08", 42);
        Check(state.Deck.SequenceEqual(definition.ClassStart("MAGE").Deck), "a run starts with the class start deck");
        var offered = new List<string>();
        for (int round = 1; round <= 8; round++)
        {
            RunEncounter encounter = engine.NextEncounter(state);
            Check(encounter.Round == round && encounter.PlayerHealth == 15 + 5 * (round - 1), "round " + round + ": player health " + encounter.PlayerHealth);
            Check(encounter.Boss.Rounds.Contains(round), "round " + round + ": the boss belongs to the round");
            Check(encounter.BossStartingMana == (round == 8 ? 2 : 0), "round " + round + ": boss starting mana");
            EncounterSpec spec = encounter.ToSpec(definition);
            Check(spec.PlayerHero == "HERO_08" && spec.PlayerDeck.SequenceEqual(state.Deck.Select(RunEncounterSpec.CurrentPrinting)) && spec.PlayerStartingHealth == encounter.PlayerHealth
                && (spec.PlayerLoadout ?? new string[0]).SequenceEqual(state.Passives.Select(RunEncounterSpec.CurrentPrinting)) && spec.NpcHero == encounter.Boss.Hero
                && spec.NpcDeck.SequenceEqual(encounter.Boss.Deck.Select(RunEncounterSpec.CurrentPrinting)) && spec.NpcStartingMana == encounter.BossStartingMana
                && !spec.NpcCoin && spec.FirstPlayer == 1 && spec.MissionId == 2663 && spec.BoardId == 61,
                "round " + round + ": the fight is staged from the run (deck, Health, passives, boss, fight rules, mission, board)");
            Check((spec.NpcBoard ?? new string[0]).SequenceEqual(encounter.Boss.Board.Select(RunEncounterSpec.CurrentPrinting))
                && (spec.PlayerHand ?? new string[0]).SequenceEqual(encounter.Boss.PlayerHand.Select(RunEncounterSpec.CurrentPrinting))
                && (round != 8 || spec.PlayerHand?.SequenceEqual(new[] { "CS2_024" }) == true),
                "round " + round + ": the boss's starting board and the player's starting hand come from the boss");
            engine.ResolveFight(state, RunFightResult.Won);
            var kinds = new List<string>();
            while (state.Offer != null)
            {
                RunOffer offer = state.Offer;
                kinds.Add(offer.Kind.ToString());
                Check(offer.Options.Count == RunAdmission.OfferSize, "round " + round + ": an offer shows three options");
                if (offer.Kind == RunRewardKind.Loot)
                {
                    Check(offer.Options.Select(o => o.Title).Distinct().Count() == 3, "loot: three different buckets");
                    foreach (RunOption option in offer.Options)
                    {
                        RunBucket bucket = definition.Buckets.Single(b => b.Title == option.Title);
                        Check(bucket.Class == "MAGE" && option.Cards.Count == 3 && option.Cards.All(admission.Pool(bucket).Contains),
                            "loot: a bundle is three cards of one class bucket");
                    }
                }
                else
                {
                    Check(offer.Options.All(o => o.Title == null && o.Cards.Count == 1), "treasure: one card, no title");
                    Check(offer.Options.Select(o => o.Cards[0]).Distinct().Count() == 3, "treasure: three different treasures");
                    var owned = offer.Kind == RunRewardKind.PassiveTreasure ? state.Passives : state.Deck;
                    Check(offer.Options.All(o => !owned.Contains(o.Cards[0])), "treasure: never one the run already has");
                }
                Throws<InvalidOperationException>(() => engine.ResolveFight(state, RunFightResult.Won), "no fight while a reward is offered");
                Throws<InvalidOperationException>(() => engine.NextEncounter(state), "no encounter while a reward is offered");
                Throws<ArgumentOutOfRangeException>(() => engine.Choose(state, 3), "a choice outside the three options");
                engine.Choose(state, 0);
            }
            offered.Add(round + ":" + string.Join(",", kinds));
        }
        Check(string.Join(" ", offered) == "1:PassiveTreasure,Loot 2:Loot 3:ActiveTreasure,Loot 4:Loot 5:PassiveTreasure,Loot 6:Loot 7:ActiveTreasure,Loot 8:",
            "the reward schedule follows the rounds: " + string.Join(" ", offered));
        Check(state.Status == RunStatus.Won && state.NextBoss == null && state.BossesDefeated == 8, "eight wins win the run");
        Check(state.Deck.Count == 10 + 7 * 3 + 2 && state.Passives.Count == 2, "the deck grew by 7 bundles and 2 treasures: " + state.Deck.Count);
        Check(state.BossesFought.Distinct().Count() == 8, "no boss is fought twice in a won run");
        Throws<InvalidOperationException>(() => engine.ResolveFight(state, RunFightResult.Won), "a finished run takes no fight");
        Throws<InvalidOperationException>(() => engine.Choose(state, 0), "a finished run takes no choice");
        engine.MarkRunEndSeen(state);
        Check(state.RunEndSeen, "the run-end screen is remembered");

        // Same seed and choices: the same run; another seed: another run.
        Check(PlayToWin(engine, 7, 1).SequenceEqual(PlayToWin(engine, 7, 1)), "a run replays exactly from its seed");
        Check(!PlayToWin(engine, 7, 1).SequenceEqual(PlayToWin(engine, 8, 1)), "another seed gives another run");
        Check(PlayToWin(engine, 7, 0).Last() != PlayToWin(engine, 7, 2).Last(), "choices change the run");

        // Forms of one boss (a family) never meet in one run, and both forms do get fought across runs.
        var seenForms = new HashSet<string>();
        for (long seed = 1; seed <= 40; seed++)
        {
            RunState run = engine.Start("MAGE", "HERO_08", seed);
            while (run.Status == RunStatus.Active)
            {
                if (run.Offer != null) engine.Choose(run, 0); else engine.ResolveFight(run, RunFightResult.Won);
            }
            var families = run.BossesFought.Select(id => definition.Boss(id).Family).ToList();
            Check(families.Distinct().Count() == families.Count, "seed " + seed + ": one boss per family: " + string.Join(",", run.BossesFought));
            seenForms.UnionWith(run.BossesFought.Where(id => definition.Boss(id).Family == "priest"));
        }
        Check(seenForms.SetEquals(new[] { "priest-a", "priest-b" }), "both forms of the priest family appear across runs");

        // A loss ends the run on that boss.
        RunState lost = engine.Start("WARRIOR", "HERO_01", 3);
        string boss = lost.NextBoss;
        engine.ResolveFight(lost, RunFightResult.Lost);
        Check(lost.Status == RunStatus.Lost && lost.LostTo == boss && lost.NextBoss == null && lost.Offer == null, "a loss ends the run");
        Throws<InvalidOperationException>(() => engine.NextEncounter(lost), "a lost run has no next fight");
        Throws<InvalidOperationException>(() => engine.MarkRunEndSeen(engine.Start("MAGE", "HERO_08", 3)), "an active run has no run-end screen");

        // A tie faces another boss of the same round; an interrupted fight faces the same boss again, drawing nothing.
        RunState tied = engine.Start("MAGE", "HERO_08", 5);
        string first = tied.NextBoss;
        engine.ResolveFight(tied, RunFightResult.Tied);
        Check(tied.Round == 1 && tied.NextBoss != first && definition.Boss(tied.NextBoss).Rounds.Contains(1)
            && engine.NextEncounter(tied).PlayerHealth == 15, "a tie replays round 1 against its other boss");
        engine.ResolveFight(tied, RunFightResult.Tied);
        Check(tied.Round == 1 && tied.NextBoss == first, "a second tie, every round-1 boss fought: back to the first");
        string before = Describe(tied);
        engine.ResolveFight(tied, RunFightResult.Interrupted);
        Check(Describe(tied) == before, "an interrupted fight changes nothing: same boss, same health, same deck");

        RunState retired = engine.Start("MAGE", "HERO_08", 9);
        engine.Retire(retired);
        Check(retired.Status == RunStatus.Retired && retired.NextBoss == null, "a retired run is over");
        RunState copy = state.Clone();
        Check(Describe(copy) == Describe(state) && !ReferenceEquals(copy.Deck, state.Deck), "Clone copies every list");

        Throws<ArgumentException>(() => engine.Start("PRIEST", "HERO_09", 1), "a class the run does not offer");
        Throws<ArgumentNullException>(() => engine.ResolveFight(null, RunFightResult.Won), "no state");
        var otherVersion = engine.Start("MAGE", "HERO_08", 1);
        otherVersion.DefinitionVersion = 2;
        Throws<InvalidOperationException>(() => engine.ResolveFight(otherVersion, RunFightResult.Won), "a run saved by another definition version");
    }

    // The run as the client's Dungeon Crawl display reads it, and the client's writes as run operations.
    private static void SaveDataProjection()
    {
        RunDefinition definition = RunDefinition.Parse(Read("fixtures", "complete-run.json"));
        var engine = new RunEngine(RunAdmission.Evaluate(definition, Playable, Labelled));
        int Dbf(string id) => EngineCards.FromId(id).AssetId;
        int ClassId(string cls) => (int)Enum.Parse(typeof(CardClass), cls);
        int Health(string id) => EngineCards.FromId(id)[GameTag.HEALTH];
        IReadOnlyDictionary<int, long[]> Project(RunState state, params RunClassWinCount[] wins) =>
            RunSaveData.Project(definition, state, wins, state == null ? 0 : engine.PlayerHealth(state), Dbf, ClassId, Health);
        long One(IReadOnlyDictionary<int, long[]> values, int subkey) => values[subkey].Single();

        var none = Project(null, new RunClassWinCount { Class = "MAGE", Bosses = 8, Runs = 1 });
        Check(One(none, RunSaveData.IsRunActive) == 0 && One(none, RunSaveData.ChosenLoot) == 0 && none[RunSaveData.DeckCardList].Length == 0
            && One(none, 98) == 8 && One(none, 99) == 1 && none[84].Length == 0, "no run: inactive, empty deck, the class crowns");
        Check(RunSaveData.Owned().All(none.ContainsKey), "every owned subkey is sent, empty when unused (so stale values clear)");

        // Pre-run Round 1 boss preview: matches Start(cls, hero, seed).NextBoss and fills NextBossFight + NextBossHealth.
        for (long seed = 1; seed <= 12; seed++)
            Check(engine.PreviewFirstBoss(seed) == engine.Start("MAGE", "HERO_08", seed).NextBoss,
                "PreviewFirstBoss matches the Round 1 boss Start rolls for the same seed");
        string previewId = engine.PreviewFirstBoss(42);
        RunBoss previewBoss = definition.Boss(previewId);
        var preview = RunSaveData.Project(definition, null, null, 0, Dbf, ClassId, Health, previewId);
        Check(One(preview, RunSaveData.IsRunActive) == 0 && One(preview, RunSaveData.IsRunRetired) == 0
            && One(preview, RunSaveData.NextBossFight) == Dbf(previewBoss.Hero) && One(preview, RunSaveData.NextBossHealth) == Health(previewBoss.Hero),
            "no run with preview: inactive, shows the upcoming Round 1 boss and its Health");

        RunState retired = engine.Start("WARRIOR", "HERO_01", 44);
        engine.Retire(retired);
        var afterRetire = RunSaveData.Project(definition, retired, null, 0, Dbf, ClassId, Health, previewId);
        Check(One(afterRetire, RunSaveData.IsRunActive) == 0 && One(afterRetire, RunSaveData.IsRunRetired) == 0
            && One(afterRetire, RunSaveData.NextBossFight) == Dbf(previewBoss.Hero) && One(afterRetire, RunSaveData.NextBossHealth) == Health(previewBoss.Hero),
            "retired run: starts over immediately with the next run's Round 1 boss preview");

        RunState run = engine.Start("MAGE", "HERO_08", 42);
        var start = Project(run);
        RunBoss boss = definition.Boss(run.NextBoss);
        Check(One(start, RunSaveData.IsRunActive) == 1 && One(start, RunSaveData.DeckClass) == (int)CardClass.MAGE
            && One(start, RunSaveData.HeroCardDbId) == Dbf("HERO_08") && One(start, RunSaveData.ScenarioId) == 2663,
            "an active run: class, hero and mission");
        Check(start[RunSaveData.DeckCardList].SequenceEqual(run.Deck.Select(id => (long)Dbf(id))) && One(start, RunSaveData.HeroHealth) == 15,
            "the run deck and the player's Health");
        Check(One(start, RunSaveData.NextBossFight) == Dbf(boss.Hero) && One(start, RunSaveData.NextBossHealth) == Health(boss.Hero)
            && start[RunSaveData.LootOptionA].Length == 0 && start[RunSaveData.TreasureOption].Length == 0, "the next boss, no offer");

        engine.ResolveFight(run, RunFightResult.Won);
        var treasure = Project(run);
        Check(treasure[RunSaveData.TreasureOption].Length == 3 && One(treasure, RunSaveData.NextBossFight) == Dbf(definition.Boss(run.NextBoss).Hero)
            && treasure[RunSaveData.BossesDefeated].Single() == Dbf(boss.Hero) && One(treasure, RunSaveData.HeroHealth) == 20,
            "after a win: the treasure offer with the next boss already chosen, the defeated boss, more Health");
        engine.Choose(run, 0);
        var loot = Project(run);
        Check(run.Passives.Count == 1 && loot[RunSaveData.DeckCardList].SequenceEqual(run.Deck.Concat(run.Passives).Select(id => (long)Dbf(id))),
            "the deck list shows the chosen passive treasure with the cards");
        RunOption first = run.Offer.Options[0];
        Check(loot[RunSaveData.LootOptionA].SequenceEqual(new long[] { Dbf(first.Title) }.Concat(first.Cards.Select(id => (long)Dbf(id))))
            && loot[RunSaveData.LootOptionC].Length == 4 && loot[RunSaveData.TreasureOption].Length == 0, "loot bundles: [title card, cards]");
        engine.Choose(run, 2);
        engine.ResolveFight(run, RunFightResult.Lost);
        var lost = Project(run);
        Check(One(lost, RunSaveData.IsRunActive) == 0 && One(lost, RunSaveData.BossLostTo) == Dbf(definition.Boss(run.LostTo).Hero)
            && One(lost, RunSaveData.SeenRunComplete) == 0 && One(lost, RunSaveData.HeroHealth) == 20,
            "a lost run: the boss it lost to, end screen unseen, the Health of the fight it lost");
        engine.MarkRunEndSeen(run);
        var after = Project(run);
        Check(One(after, RunSaveData.IsRunActive) == 0 && after[RunSaveData.DeckCardList].Length == 0 && after[RunSaveData.BossLostTo].Length == 0,
            "once its end screen was seen, an ended run shows as no run (the display starts over)");

        RunState won = engine.Start("WARRIOR", "HERO_01", 43);
        while (won.Status == RunStatus.Active)
        {
            if (won.Offer != null) engine.Choose(won, 0);
            else engine.ResolveFight(won, RunFightResult.Won);
        }
        Check(One(Project(won), RunSaveData.HeroHealth) == 15 + 5 * 7, "a won run's end screen shows the Health of its final fight");

        RunWrite Write(int subkey, params long[] values) => RunSaveData.Interpret(subkey, values);
        Check(Write(101, 2).Kind == RunWriteKind.ChooseLoot && Write(101, 2).Index == 1, "the client's loot choice is 1-based");
        Check(Write(102, 1).Kind == RunWriteKind.ChooseTreasure && Write(102, 1).Index == 0, "the client's treasure choice");
        Check(Write(168, 1).Kind == RunWriteKind.RunEndSeen && Write(662, 1).Kind == RunWriteKind.Retire, "run-end seen and retire");
        foreach (long badIndex in new[] { -1L, (long)int.MaxValue + 1, (long)uint.MaxValue + 2, long.MaxValue })
            Check(Write(101, badIndex).Kind == RunWriteKind.Ignore && Write(102, badIndex).Kind == RunWriteKind.Ignore,
                "loot and treasure indices outside int range are ignored");
        Check(Write(101, 0).Kind == RunWriteKind.Ignore && Write(236, 5).Kind == RunWriteKind.Ignore, "anything else is not a run operation");
    }

    // The end-of-run reward table (data/runs/rewards-v1.json, issue #27): the shipped curve itself, and the parser's
    // rejection of a table that could farm a boss-less run or drift out of order. The payout contract runs too (RunCatalog
    // checks it at load in the plugin): every shipped round has a row, and no row — scaled by any pace a save can carry —
    // pays over what a receipt can hold.
    private static void RewardTable(IReadOnlyList<RunDefinition> shipped)
    {
        RunRewardTable table = RunRewardTable.Parse(Read("data", "runs", "rewards-v1.json"));
        RunRewardTable embedded = RunRewardTable.Rewards(1);
        Check(embedded.Version == 1, "rewards: the embedded table loads as version 1");
        Check(table.MaxBosses == 8, "rewards: a row per boss 0..8");
        table.Pay(0, out int zeroGold, out int zeroDust, out int zeroPacks);
        Check(zeroGold == 0 && zeroDust == 0 && zeroPacks == 0, "rewards: a run that defeated no boss pays nothing");
        // The shipped curve: gold/dust strictly rise per boss and packs never fall.
        int gold = 0, dust = 0, packs = 0;
        (int Hero, int Pet) previousXp = (0, 0);
        int[] heroWins = { 30, 45, 60, 80, 100, 125, 150, 200 };
        int[] petWins = { 15, 25, 35, 50, 65, 80, 100, 140 };
        for (int bosses = 1; bosses <= 8; bosses++)
        {
            table.Pay(bosses, out int rowGold, out int rowDust, out int rowPacks);
            Check(rowGold > gold && rowDust > dust && rowPacks >= packs, "rewards: row " + bosses + " rises over row " + (bosses - 1));
            gold = rowGold; dust = rowDust; packs = rowPacks;
            var win = table.FightXp(bosses, RunFightResult.Won);
            var half = ((win.Hero + 1) / 2, (win.Pet + 1) / 2);
            Check(win == (heroWins[bosses - 1], petWins[bosses - 1]) && win == embedded.FightXp(bosses, RunFightResult.Won)
                && win.Hero > previousXp.Hero && win.Pet > previousXp.Pet, "fight XP: shipped and embedded win curve at round " + bosses);
            Check(table.FightXp(bosses, RunFightResult.Lost) == half && table.FightXp(bosses, RunFightResult.Tied) == half
                && table.FightXp(bosses, RunFightResult.Lost, conceded: true) == (0, 0)
                && table.FightXp(bosses, RunFightResult.Interrupted) == (0, 0), "fight XP: outcome multipliers at round " + bosses);
            previousXp = win;
        }
        Check(gold == 280 && dust == 128 && packs == 3, "rewards: a full clear pays 280 gold, 128 dust, 3 packs");
        table.Pay(7, out int sevenGold, out int sevenDust, out int sevenPacks);
        Check(GrindTiers.Relaxed6x.Gold(sevenGold) == 1248 && GrindTiers.Relaxed6x.Dust(sevenDust) == 576 && sevenPacks == 2,
            "rewards: seven bosses pay 1248 gold, 576 dust, 2 packs on Dad-gamer");
        Throws<InvalidOperationException>(() => RunRewardTable.Rewards(2), "rewards: an unknown table version");
        Throws<InvalidOperationException>(() => table.Pay(9, out _, out _, out _), "rewards: no row past the last boss");
        Throws<InvalidOperationException>(() => table.FightXp(0, RunFightResult.Won), "fight XP: no round zero");
        Throws<InvalidOperationException>(() => table.FightXp(9, RunFightResult.Won), "fight XP: no round after eight");
        string json = Read("data", "runs", "rewards-v1.json");
        void Rejects(string from, string to, string why)
        {
            Check(json.Contains(from), "rewards case applies: " + why);
            Throws<InvalidDataException>(() => RunRewardTable.Parse(json.Replace(from, to)), why);
        }
        Rejects("\"version\": 1", "\"version\": 2", "an unknown version");
        Rejects("{\"bosses\": 0, \"gold\": 0, \"dust\": 0, \"packs\": 0}", "{\"bosses\": 0, \"gold\": 5, \"dust\": 0, \"packs\": 0}", "a paying zero row");
        Rejects("{\"bosses\": 2, \"gold\": 36", "{\"bosses\": 3, \"gold\": 36", "rows out of order");
        Rejects("{\"bosses\": 1, \"gold\": 16", "{\"bosses\": 1, \"gold\": -16", "a negative amount");
        Rejects("{\"bosses\": 1, \"gold\": 16, \"dust\": 8, \"packs\": 0}", "{\"bosses\": 1, \"gold\": 16, \"dust\": 8}", "a missing field");
        Rejects("\"rewards\": [", "\"rewards\": [1, ", "a row that is not an object");
        Rejects("\"round\": 2", "\"round\": 1", "duplicate XP round");
        Rejects("\"round\": 2", "\"round\": 3", "skipped XP round");
        Rejects("\"heroXp\": 45", "\"heroXp\": 30", "Hero XP must increase");
        Rejects("\"petXp\": 25", "\"petXp\": 14", "Pet XP must increase");
        Rejects("\"petXp\": 15", "\"petXp\": -15", "negative Pet XP");
        Rejects("\"heroXp\": 200", "\"heroXp\": 10000001", "Hero XP over the table bound");
        Rejects(", \"petXp\": 15", "", "missing Pet XP");
        Throws<InvalidDataException>(() => RunRewardTable.Parse(json.Replace(",\n    {\"round\": 8, \"heroXp\": 200, \"petXp\": 140}", ""))
            .CheckCoverage(8), "fight XP: missing round eight fails coverage");
        Throws<InvalidDataException>(() => RunRewardTable.Parse("{\"version\": 1, \"rewards\": []}"), "rewards: a table with no paying row");
        table.CheckPayoutBounds(GrindTiers.All, RunRewardTable.MaximumRowAmount);
        foreach (RunDefinition definition in shipped) table.CheckCoverage(definition.Rounds.Count);
        Throws<InvalidDataException>(() => table.CheckCoverage(table.MaxBosses + 1), "rewards: a shipped round past the table's rows");
        Throws<InvalidDataException>(() => RunRewardTable.Parse(json.Replace($"\"gold\": {gold}", "\"gold\": 10000000"))
            .CheckPayoutBounds(GrindTiers.All, RunRewardTable.MaximumRowAmount), "rewards: a row no receipt could hold at the fastest pace");
    }

    // A class-pool bucket (Dungeon Run's Unique bundles): three different cards from its list and the class's cards, none of
    // them already in the run deck; without a class source it draws from its list alone.
    private static void ClassPoolBundles()
    {
        string fixture = Read("fixtures", "complete-run.json").Replace(
            "\"title\": \"LOOTA_Mage_22\", \"source\": \"fixture\",", "\"title\": \"LOOTA_Mage_22\", \"source\": \"fixture\", \"pool\": \"class\",");
        RunDefinition definition = RunDefinition.Parse(fixture);
        RunBucket unique = definition.Bucket("mage-friends");
        Check(unique.ClassPool && definition.Buckets.Count(b => b.ClassPool) == 1, "fixture: one class-pool bucket");
        var mage = new[] { "CS2_023", "CS2_026", "CS2_027", "CS2_022", "EX1_279", "NOT_A_CARD" };
        RunAdmission admission = RunAdmission.Evaluate(definition, Playable, Labelled, cls => cls == "MAGE" ? mage : new string[0]);
        Check(admission.Buckets.Contains(unique.Id) && admission.Pool(unique).Count == unique.Cards.Count + 5
            && !admission.Pool(unique).Contains("NOT_A_CARD"), "class pool: the list plus the class's playable cards");
        Check(RunAdmission.Evaluate(definition, Playable, Labelled).Pool(unique).SequenceEqual(unique.Cards), "class pool: no class source, the list alone");
        int seen = 0;
        bool freshSeen = false;
        for (long seed = 1; seed <= 40; seed++)
        {
            var engine = new RunEngine(admission);
            RunState state = engine.Start("MAGE", "HERO_08", seed);
            while (state.Status == RunStatus.Active)
            {
                if (state.Offer == null) { engine.ResolveFight(state, RunFightResult.Won); continue; }
                foreach (RunOption option in state.Offer.Options.Where(o => o.Title == unique.Title))
                {
                    seen++;
                    bool fresh = admission.Pool(unique).Count(id => !state.Deck.Contains(id)) >= 3;
                    Check(option.Cards.All(admission.Pool(unique).Contains), "class pool: cards from the pool");
                    // Once the deck holds all but two of the pool, the bundle draws from the whole pool with replacement.
                    Check(!fresh || option.Cards.Distinct().Count() == 3 && option.Cards.All(id => !state.Deck.Contains(id)),
                        "class pool: three different cards the deck lacks");
                    freshSeen |= fresh;
                }
                int pick = state.Offer.Options.FindIndex(o => o.Title == unique.Title);
                engine.Choose(state, Math.Max(0, pick));
            }
        }
        Check(seen > 0 && freshSeen, "class pool: the bucket was offered");
    }

    // A boss's weight sets how often it comes up against the others of its round; equal weights draw uniformly.
    private static void BossWeights()
    {
        string fixture = Read("fixtures", "complete-run.json");
        const string anchor = "\"id\": \"rogue-a\"";
        Check(fixture.Contains(anchor), "weights: the fixture has rogue-a");
        RunDefinition rare = RunDefinition.Parse(fixture.Replace(anchor, anchor + ", \"weight\": 1"));
        Check(rare.Boss("rogue-a").Weight == 1 && rare.Boss("shaman-a").Weight == RunDefinition.DefaultWeight, "weights: parsed, default 4");
        int Count(RunDefinition definition)
        {
            var engine = new RunEngine(RunAdmission.Evaluate(definition, Playable, Labelled));
            return Enumerable.Range(0, 2000).Count(seed => engine.Start("MAGE", "HERO_08", seed).NextBoss == "rogue-a");
        }
        int uniform = Count(RunDefinition.Parse(fixture)), weighted = Count(rare);
        // Round 1 has two bosses: 1/2 uniformly, 1/5 with weights 1 and 4.
        Check(uniform > 850 && uniform < 1150, "weights: equal weights pick about half each (" + uniform + "/2000)");
        Check(weighted > 300 && weighted < 500, "weights: weight 1 against 4 comes up about a fifth of the time (" + weighted + "/2000)");
        var loot = RunDefinition.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", "runs", "loot-v1.json")));
        Check(loot.Boss("treasure-vault").Weight == 1 && loot.Bosses.Where(b => b.Id != "treasure-vault").All(b => b.Weight == RunDefinition.DefaultWeight),
            "loot: the Treasure Vault is rare (weight 1), every other boss weight 4");
    }

    private static void MonsterHuntFrameworkRules()
    {
        const string json = @"{
  ""schema"": ""solostone.run/1"",
  ""id"": ""mh-fixture"",
  ""version"": 1,
  ""name"": ""Monster Hunt Fixture"",
  ""source"": ""https://hearthstone.wiki.gg/wiki/Monster_Hunt"",
  ""client"": { ""adventure"": 9901, ""mode"": 5, ""scenario"": 9902, ""wing"": 9910, ""extraWings"": [9911, 9912], ""serverKey"": 9920, ""clientKey"": 9921, ""board"": 64, ""bossCardBack"": 131 },
  ""playerHealth"": { ""base"": 10, ""perWin"": 5 },
  ""fight"": { ""playerFirst"": true, ""bossCoin"": false },
  ""rounds"": [
    { ""round"": 1, ""rewards"": [""passiveTreasure"", ""activeTreasure""] },
    { ""round"": 2, ""rewards"": [], ""bossStartingMana"": 2 }
  ],
  ""classes"": [
    { ""class"": ""WARRIOR"", ""hero"": ""BOT_238"", ""startingBoard"": [""CS2_182""], ""deck"": [""CS2_106"", ""CS2_108"", ""CS2_120""] },
    { ""class"": ""MAGE"", ""deck"": [""CS2_024"", ""CS2_029"", ""CS2_182""] }
  ],
  ""bosses"": [
    { ""id"": ""mirror-w"", ""classes"": [""WARRIOR""], ""mirrorsPlayerDeck"": true, ""startingWeapon"": ""CS2_106"", ""treasureDrop"": ""CS2_023"", ""hero"": ""HERO_02"", ""heroPower"": ""CS2_049"", ""rounds"": [1], ""source"": ""fixture"", ""deck"": [] },
    { ""id"": ""w-r1-plain"", ""classes"": [""WARRIOR""], ""hero"": ""HERO_02"", ""heroPower"": ""CS2_049"", ""rounds"": [1], ""source"": ""fixture"", ""deck"": [{ ""id"": ""CS2_120"", ""count"": 2 }] },
    { ""id"": ""mage-r1"", ""classes"": [""MAGE""], ""hero"": ""HERO_04"", ""heroPower"": ""CS2_101"", ""rounds"": [1], ""source"": ""fixture"", ""deck"": [{ ""id"": ""CS2_182"", ""count"": 2 }] },
    { ""id"": ""w-r2"", ""classes"": [""WARRIOR""], ""hero"": ""HERO_01"", ""heroPower"": ""CS2_102"", ""rounds"": [2], ""source"": ""fixture"", ""deck"": [{ ""id"": ""CS2_120"", ""count"": 2 }] },
    { ""id"": ""m-r2"", ""classes"": [""MAGE""], ""hero"": ""HERO_08"", ""heroPower"": ""CS2_034"", ""rounds"": [2], ""source"": ""fixture"", ""deck"": [{ ""id"": ""CS2_182"", ""count"": 2 }] }
  ],
  ""buckets"": [],
  ""treasures"": {
    ""passive"": [""CS2_120"", ""CS2_121"", ""CS2_122"", ""CS2_168""],
    ""passiveByClass"": { ""WARRIOR"": [""CS2_120"", ""CS2_121"", ""CS2_122""], ""MAGE"": [""CS2_168"", ""CS2_121"", ""CS2_122""] },
    ""active"": [""CS2_023"", ""CS2_024"", ""CS2_025"", ""CS2_029""],
    ""activeByClass"": { ""WARRIOR"": [""CS2_023"", ""CS2_024"", ""CS2_025"", ""CS2_029""], ""MAGE"": [""CS2_024"", ""CS2_025"", ""CS2_029""] },
    ""doubleStartingHealth"": [],
    ""locked"": [""CS2_023""]
  },
  ""bonusChallenge"": {
    ""scenario"": 9903, ""wing"": 9912, ""heroClass"": ""WARRIOR"", ""hero"": ""HERO_01"", ""heroPower"": ""CS2_102"", ""playerHealth"": 30,
    ""playerDeck"": [{ ""id"": ""CS2_106"", ""count"": 2 }], ""playerHand"": [""CS2_108""], ""playerBoard"": [""CS2_182""],
    ""bossHero"": ""HERO_07"", ""bossHeroPower"": ""CS2_056"", ""bossHealth"": 100, ""bossStartingMana"": 2,
    ""bossDeck"": [{ ""id"": ""CS2_120"", ""count"": 2 }], ""bossWeapon"": ""CS2_106"", ""source"": ""fixture""
  },
  ""extraCards"": [""CS2_182""],
  ""cardBackRewards"": [
    { ""when"": ""bonusChallenge"", ""cardBack"": 131, ""source"": ""fixture"" }
  ]
}";
        RunDefinition def = RunDefinition.Parse(json);
        Check(def.Client.AllWings().SequenceEqual(new[] { 9910, 9911, 9912 }), "mh fixture: ExtraWings included in AllWings()");
        RunAdmission admission = RunAdmission.Evaluate(def, Playable, Labelled, RunClassCards.ClassCards);
        Check(admission.IsReady && admission.BonusChallengeAdmitted, "mh fixture: ready with bonus challenge");
        var engine = new RunEngine(admission);

        // Class boss filtering + Guest hero override + starting board + mirror deck + starting weapon.
        RunState run = Enumerable.Range(1, 30).Select(s => engine.Start("WARRIOR", "HERO_01", s)).First(r => r.NextBoss == "mirror-w");
        Check(run.Hero == "BOT_238" && run.NextBoss == "mirror-w", "mh fixture: Guest hero override and Warrior R1 boss");
        RunEncounter enc = engine.NextEncounter(run);
        Check(enc.PlayerBoard.SequenceEqual(new[] { "CS2_182" }) && enc.Boss.Deck.SequenceEqual(run.Deck),
            "mh fixture: StartingBoard and MirrorsPlayerDeck populate encounter");
        EncounterSpec spec = enc.ToSpec(def);
        Check(spec.PlayerBoard.SequenceEqual(new[] { "CS2_182" }) && spec.NpcStartingWeapon == "CS2_106"
            && spec.NpcDeck.SequenceEqual(run.Deck.Select(RunEncounterSpec.CurrentPrinting)),
            "mh fixture: ToSpec forwards PlayerBoard and NpcStartingWeapon");

        // Before mirror-w is defeated, locked CS2_023 never appears in ActiveTreasure offers.
        bool seenBeforeUnlock = false;
        for (int s = 1; s <= 20; s++)
        {
            RunState plainRun = engine.Start("WARRIOR", "HERO_01", s);
            if (plainRun.NextBoss != "w-r1-plain") continue;
            engine.ResolveFight(plainRun, RunFightResult.Won);
            engine.Choose(plainRun, 0);
            if (plainRun.Offer.Options.Any(o => o.Cards[0] == "CS2_023")) seenBeforeUnlock = true;
        }
        Check(!seenBeforeUnlock, "mh fixture: locked CS2_023 stays excluded until unlocked");

        // Winning mirror-w unlocks boss TreasureDrop so locked treasure becomes offerable.
        engine.ResolveFight(run, RunFightResult.Won);
        Check(run.UnlockedTreasures.Contains("CS2_023"), "mh fixture: winning mirror-w unlocks CS2_023");
        Check(run.Offer != null && run.Offer.Kind == RunRewardKind.PassiveTreasure
            && run.Offer.Options.Select(o => o.Cards[0]).All(def.PassiveTreasuresFor("WARRIOR").Contains),
            "mh fixture: PassiveTreasuresFor filters by class");
        engine.Choose(run, 0);
        Check(run.Offer != null && run.Offer.Kind == RunRewardKind.ActiveTreasure, "mh fixture: active treasure offer shown");
        bool seenAfterUnlock = false;
        for (int s = 1; s <= 30; s++)
        {
            RunState unlockedRun = engine.Start("WARRIOR", "HERO_01", s);
            if (unlockedRun.NextBoss != "mirror-w") continue;
            engine.ResolveFight(unlockedRun, RunFightResult.Won);
            engine.Choose(unlockedRun, 0);
            if (unlockedRun.Offer.Options.Any(o => o.Cards[0] == "CS2_023")) { seenAfterUnlock = true; break; }
        }
        Check(seenAfterUnlock, "mh fixture: unlocked treasure CS2_023 enters ActiveTreasure offer pool");
        engine.Choose(run, 0);
        Check(run.NextBoss == "w-r2", "mh fixture: Warrior R2 boss picked");
        string passive = run.Passives[0];
        engine.ResolveFight(run, RunFightResult.Tied, null, new[] { passive });
        Check(run.Passives.Contains(passive), "mh fixture: tie does not apply passiveRemovals");
        engine.ResolveFight(run, RunFightResult.Won, null, new[] { passive });
        Check(!run.Passives.Contains(passive) && run.Status == RunStatus.Won, "mh fixture: win applies passiveRemovals");

        // BonusChallenge ToBonusSpec + EarnedBonusCardBacks
        EncounterSpec bonusSpec = def.BonusChallenge.ToBonusSpec(def);
        Check(bonusSpec.MissionId == 9903 && bonusSpec.NpcStartingHealth == 100 && bonusSpec.PlayerStartingHealth == 30
            && bonusSpec.NpcStartingWeapon == "CS2_106" && bonusSpec.PlayerBoard.SequenceEqual(new[] { "CS2_182" }),
            "mh fixture: ToBonusSpec carries hero/boss HP, board, and weapon");
    }

    private static void ChapterRouting(List<RunDefinition> shipped)
    {
        var dungeon = shipped.Single(d => d.Id == "loot");
        var hunt = shipped.Single(d => d.Id == "gil");
        Check(dungeon.Entry(null) == RunTarget.DungeonCrawl && hunt.Entry(null) == RunTarget.DungeonCrawl
            && hunt.Entry(null, true) == RunTarget.BonusChallenge && dungeon.Entry(null, true) == RunTarget.None,
            "ordinary crawls and the bonus challenge keep their entry points");
        string json = Read("fixtures", "chapter-test-v1.json");
        var book = RunDefinition.Parse(json);
        Check(book.Scenarios().SequenceEqual(new[] { 9801, 9802 }) && book.Entry(null) == RunTarget.ChapterBook,
            "a book opens on its chapter list and owns each mission");
        Check(book.CanPlay(9801, null, null) && !book.CanPlay(9802, null, null) && !book.CanPlay(0, null, null)
            && book.CanPlay(9802, null, new[] { "first" }), "only known and unlocked chapters can start");
        var engine = new RunEngine(RunAdmission.Evaluate(book, Playable, Labelled));
        var saved = engine.Start("MAGE", "HERO_08", 17, chapterId: "second").Clone();
        var values = RunSaveData.Project(book, saved, null, 15, _ => 1, _ => 1, _ => 30);
        Check(book.Entry(saved) == RunTarget.DungeonCrawl && book.CanPlay(9802, saved, new[] { "first" })
            && !book.CanPlay(9801, saved, new[] { "first" }) && values[RunSaveData.ScenarioId].Single() == 9802
            && engine.NextEncounter(saved).ToSpec(book).MissionId == 9802, "resume, save projection and staging agree on chapter two");
        var foreign = saved.Clone();
        foreign.Definition = dungeon.Id;
        Check(book.Entry(foreign) == RunTarget.ChapterBook && !book.CanPlay(9802, foreign, null),
            "switching adventures ignores the previous crawl");
        var unknown = saved.Clone();
        unknown.ChapterId = "future";
        Throws<InvalidOperationException>(() => engine.NextEncounter(unknown), "an unknown chapter cannot stage the default mission");
        var off = RunDefinition.Parse(json.Replace("\"enabled\": true", "\"enabled\": false"));
        var blocked = new RunEngine(RunAdmission.Evaluate(off, Playable, Labelled), allowIncomplete: true);
        Throws<InvalidOperationException>(() => blocked.Start("MAGE", "HERO_08", 17, chapterId: "first"), "developer admission cannot bypass a pause");
        Throws<InvalidOperationException>(() => blocked.NextEncounter(saved), "a paused adventure cannot stage an old run");
        Check(RunSaveData.Project(off, saved, null, 15, _ => 1, _ => 1, _ => 30).Values.All(v => v.Length == 0),
            "a stale projection cannot expose paused progress");
        engine.Retire(saved);
        Check(book.Entry(saved) == RunTarget.ChapterBook, "retire returns to the chapter list");
        Throws<InvalidDataException>(() => RunDefinition.Parse(json.Replace("second", "first")), "duplicate chapter id");
        Throws<InvalidDataException>(() => RunDefinition.Parse(json.Replace("9802", "9801")), "duplicate chapter mission");
        Throws<InvalidDataException>(() => RunDefinition.Parse(json.Replace("9802", "0")), "invalid chapter mission");
        Throws<InvalidDataException>(() => RunDefinition.Parse(json.Replace("\"first\", \"scenario\": 9801", "\"first\", \"scenario\": 9803")),
            "a book cannot orphan its default mission");
        Throws<InvalidDataException>(() => RunDefinition.Parse(json.Replace("\"enabled\": true", "\"enabled\": 1")), "non-boolean switch");
    }

    // Review #534: the Adventure Chooser enters through the client's own step (ChangeSubSceneToSelectedAdventure), which
    // must go where Entry goes. Null leaves the step to the client; the plugin's prefix acts on any other answer.
    private static void ChooserRouting(List<RunDefinition> shipped)
    {
        string json = Read("fixtures", "chapter-test-v1.json");
        var book = RunDefinition.Parse(json);
        int mode = book.Client.Mode;
        Check(book.ClientEntryOverride(mode, false, null) == null, "chooser: a book without a run opens on the client's chapter list");
        var engine = new RunEngine(RunAdmission.Evaluate(book, Playable, Labelled));
        var active = engine.Start("MAGE", "HERO_08", 17, chapterId: "second").Clone();
        Check(book.Entry(active) == RunTarget.DungeonCrawl && book.ClientEntryOverride(mode, false, active) == RunTarget.DungeonCrawl,
            "chooser: a book with chapter two under way opens on the run, as Entry does");
        Check(book.ClientEntryOverride(mode + 1, false, active) == null && book.ClientEntryOverride(mode, true, active) == null,
            "chooser: a mode the book does not own stays the client's");
        var unseen = active.Clone();
        unseen.Status = RunStatus.Lost;
        unseen.RunEndSeen = false;
        Check(book.ClientEntryOverride(mode, false, unseen) == RunTarget.DungeonCrawl, "chooser: an unseen end banner opens on its run");
        var seen = unseen.Clone();
        seen.RunEndSeen = true;
        Check(book.ClientEntryOverride(mode, false, seen) == null, "chooser: a seen end banner leaves the chapter list");
        var retired = active.Clone();
        engine.Retire(retired);
        Check(book.ClientEntryOverride(mode, false, retired) == null, "chooser: a retired run leaves the chapter list");
        var foreign = active.Clone();
        foreign.Definition = "loot";
        Check(book.ClientEntryOverride(mode, false, foreign) == null, "chooser: another adventure's run never opens this book's crawl");
        var off = RunDefinition.Parse(json.Replace("\"enabled\": true", "\"enabled\": false"));
        Check(off.ClientEntryOverride(mode, false, null) == RunTarget.None && off.ClientEntryOverride(mode, false, active) == RunTarget.None
            && off.ClientEntryOverride(mode, true, null) == RunTarget.None, "chooser: a paused adventure cannot be entered");
        // Shipped crawls (Dungeon Run, Monster Hunt and its bonus challenge) keep the client's own step; a paused one is refused.
        Check(shipped.Any(d => d.BonusChallenge != null && d.Chapters.Count == 0)
            && shipped.Where(d => d.Chapters.Count == 0).All(d => d.ClientEntryOverride(d.Client.Mode, false, null) == (d.Enabled ? (RunTarget?)null : RunTarget.None)
                && d.ClientEntryOverride(d.Client.Mode, true, null) == (d.Enabled ? (RunTarget?)null : RunTarget.None)),
            "chooser: ordinary crawls and the bonus challenge keep the client's own step");
        // The client may still show the book; the mission checks refuse every chapter but the run's own.
        Check(book.CanPlay(9802, active, new[] { "first" }) && !book.CanPlay(9801, active, new[] { "first" })
            && !book.CanPlay(9801, unseen, new[] { "first" }) && !book.CanPlay(9802, unseen, new[] { "first" }),
            "chooser: a chapter other than the run's own cannot start while the run is on display");
    }

    private static void ParserRejects()
    {
        string fixture = Read("fixtures", "complete-run.json");
        void Rejects(string from, string to, string why)
        {
            Check(fixture.Contains(from), "parser case applies: " + why);
            Throws<InvalidDataException>(() => RunDefinition.Parse(fixture.Replace(from, to)), why);
        }
        Rejects("\"solostone.run/1\"", "\"solostone.run/2\"", "an unknown schema");
        Rejects("{ \"round\": 2,", "{ \"round\": 3,", "rounds out of order");
        Rejects("{ \"round\": 8, \"rewards\": []", "{ \"round\": 8, \"rewards\": [\"loot\"]", "the last round offers rewards");
        Rejects("\"rewards\": [\"loot\"] }", "\"rewards\": [\"gold\"] }", "an unknown reward kind");
        Rejects("\"id\": \"rogue-a\"", "\"id\": \"shaman-a\"", "a duplicate boss id");
        Rejects("\"rounds\": [7], \"source\": \"fixture\"", "\"rounds\": [9], \"source\": \"fixture\"", "a boss round past the last round");
        Rejects("\"class\": \"WARRIOR\", \"title\": \"LOOTA_Warrior_07\"", "\"class\": \"PRIEST\", \"title\": \"LOOTA_Warrior_07\"", "a bucket of a class the run lacks");
        Rejects("\"CS2_182\", \"CS2_120\", \"CS2_171\"", "\"CS2_182\", \"CS2_182\", \"CS2_171\"", "a treasure listed twice");
        Rejects("[{ \"id\": \"CS2_171\", \"count\": 2 }, { \"id\": \"CS2_120\", \"count\": 2 }]",
            "[{ \"id\": \"CS2_171\", \"count\": 2 }, { \"id\": \"CS2_171\", \"count\": 2 }]", "a deck card listed twice");
        Rejects("\"hero\": \"HERO_05\"", "\"hero\": \"HERO 05\"", "an invalid card id");
        Rejects("\"id\": \"druid-a\"", "\"id\": \"Druid_A\"", "an invalid entry id");
        Rejects("\"family\": \"priest\", \"hero\": \"HERO_09\"", "\"family\": \"Priest Family\", \"hero\": \"HERO_09\"", "an invalid family");
        Rejects("{ \"class\": \"WARRIOR\", \"deck\"", "{ \"class\": \"WIZARD\", \"deck\"", "an unknown class");
        Rejects("\"title\": \"LOOTA_Mage_22\", \"source\": \"fixture\",", "\"title\": \"LOOTA_Mage_22\", \"source\": \"fixture\", \"pool\": \"all\",",
            "an unknown bucket pool");
        Rejects("\"id\": \"rogue-a\"", "\"id\": \"rogue-a\", \"weight\": 0", "a boss weight below 1");
        Rejects("\"title\": \"LOOTA_Mage_22\", \"source\": \"fixture\",", "\"title\": \"LOOTA_Mage_22\", \"source\": \"fixture\", \"excluded\": [\"ULD_003\"],",
            "an excluded card that is not in the bundle's list");
        Rejects("\"title\": \"LOOTA_Mage_22\",", "\"title\": \"LOOTA_Mage_22\", \"guaranteedCard\": \"ULD_003\",",
            "a guaranteed card outside its bucket");
        Rejects("\"title\": \"LOOTA_Mage_22\",", "\"title\": \"LOOTA_Mage_22\", \"chosenWeight\": 0,",
            "a chosen bucket weight below 1");
        Rejects("\"passive\": [", "\"repeatablePassives\": [\"CS2_022\"], \"passive\": [",
            "a repeatable passive outside the passive pool");
        Rejects("\"when\": \"allClasses\"", "\"when\": \"anyClass\"", "an unknown card back condition");
        Rejects("\"cardBack\": 119,", "\"cardBack\": 0,", "a card back id that is not positive");
        Rejects("{ \"when\": \"allClasses\", \"cardBack\": 119, \"source\": \"fixture\" }",
            "{ \"when\": \"allClasses\", \"cardBack\": 119, \"source\": \"fixture\" }, { \"when\": \"allClasses\", \"cardBack\": 119, \"source\": \"fixture\" }",
            "a card back listed twice");
        int rewardsAt = fixture.IndexOf("\"cardBackRewards\"", StringComparison.Ordinal);
        int cut = rewardsAt < 0 ? -1 : fixture.LastIndexOf(',', rewardsAt);
        Check(cut > 0 && RunDefinition.Parse(fixture.Substring(0, cut) + "}").CardBackRewards.Count == 0, "parser: cardBackRewards is optional");
        Rejects("\"when\": \"allClasses\"", "\"when\": \"bonusChallenge\"", "bonusChallenge card back requires bonusChallenge block");
        Rejects("\"wing\": 1644,", "\"wing\": 1644, \"extraWings\": [1644],", "extraWings duplicating main wing");
        Rejects("\"passive\": [\"CS2_182\"", "\"locked\": [\"NOT_IN_POOL\"], \"passive\": [\"CS2_182\"", "locked treasure missing from pools");
        Rejects("\"passive\": [\"CS2_182\"", "\"passiveByClass\": { \"UNKNOWN\": [] }, \"passive\": [\"CS2_182\"", "passiveByClass unknown class");
    }
}
