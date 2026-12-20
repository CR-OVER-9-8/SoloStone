using HsSim;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class QuestOpeningProof
{
    private static Game Opening(int first, bool shuffle, params string[] quests)
    {
        // Game reverses an unshuffled deck. Put quests below ordinary draws, in zone enumeration order.
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30 - quests.Length)
            .Concat(quests.Reverse().Select(Cards.FromId)).ToList();
        var g = new Game(new GameConfig { RandomSeed = 37, StartPlayer = first, Shuffle = shuffle,
            SkipMulligan = false, History = true, Logging = false, FormatType = FormatType.FT_WILD,
            Player1HeroClass = CardClass.PALADIN, Player2HeroClass = CardClass.PALADIN,
            Player1Deck = deck.ToList(), Player2Deck = deck.ToList() });
        g.StartGame();
        return g;
    }

    private static void Mulligan(Game g, bool keep)
    {
        foreach (var p in new[] { g.Player1, g.Player2 })
        {
            var choices = p.Choice.Choices.Where(id => keep || !g.IdEntityDic[id].Card.IsQuest).ToList();
            Core2026Proof.Check(g.Process(ChooseTask.Mulligan(p, choices)), "quest mulligan accepted");
        }
        g.MainBegin();
    }

    private static void OpeningAndMulligan(int first, bool keep)
    {
        var g = Opening(first, false, "TLC_426");
        foreach (var p in new[] { g.Player1, g.Player2 })
        {
            Core2026Proof.Check(p.HandZone.Count == (p == g.FirstPlayer ? 3 : 5), "quest occupies normal opening slot, coin separate");
            Core2026Proof.Check(p.HandZone.Count(c => c.Card.Id == "TLC_426") == 1 && !p.DeckZone.Any(c => c.Card.IsQuest),
                "modern quest reserved for both player positions");
            Core2026Proof.Check(p.SecretZone.ModernQuests.Count == 0, "opening quest not installed");
        }
        var bytes = g.SaveSnapshot();
        var clone = g.CloneExact(history: true); var restored = Game.LoadSnapshot(bytes);
        Core2026Proof.Check(Canonical.State(g) == Canonical.State(clone) && bytes.SequenceEqual(restored.SaveSnapshot()),
            "opening clone and snapshot equal");
        Mulligan(clone, keep);
        Core2026Proof.Check(g.Player1.Choice != null && g.Player2.Choice != null, "clone mulligan independent");
        Mulligan(restored, keep); Mulligan(g, keep);
        Core2026Proof.Check(Canonical.State(g) == Canonical.State(clone) && Canonical.State(g) == Canonical.State(restored)
            && Canonical.History(g) == Canonical.History(restored)
            && g.Random.CaptureState().Equals(restored.Random.CaptureState()), "opening resume state/history/RNG equal");
        foreach (var p in new[] { g.Player1, g.Player2 })
        {
            Core2026Proof.Check(p.HandZone.Any(c => c.Card.IsQuest) == keep, "quest keep/replace honored without reinsertion");
            Core2026Proof.Check(p.DeckZone.Any(c => c.Card.IsQuest) != keep, "replaced quest returns to deck");
        }
        if (keep)
        {
            foreach (var branch in new[] { g, clone, restored })
            {
                var p = branch.CurrentPlayer;
                PlayEntity(branch, p, p.HandZone.Single(c => c.Card.IsQuest));
                Summon(p, "EX1_506");
                Core2026Proof.Check(p.SecretZone.ModernQuests.Single().QuestProgress == 1, "kept quest activates normally after resume");
            }
            Core2026Proof.Check(Canonical.State(g) == Canonical.State(restored), "resumed opening quest progress equal");
        }
    }

    private static void MultiQuestOpening()
    {
        foreach (int first in new[] { 1, 2 })
        foreach (int count in new[] { 2, 5 })
        {
            var deck = new[] { "SW_028", "TLC_426", "SW_031", "UNG_942", "SW_322" }.Take(count);
            var expected = deck.OrderBy(id => id.StartsWith("SW_")).ToArray();
            var g = Opening(first, false, deck.Prepend("TLC_EVENT_400").ToArray());
            foreach (var p in new[] { g.Player1, g.Player2 })
            {
                int slots = p == g.FirstPlayer ? 3 : 4;
                var opening = expected.Concat(Enumerable.Repeat("CS2_182", slots)).Take(slots);
                Core2026Proof.Check(p.Choice.Choices.Take(slots).Select(id => g.IdEntityDic[id].Card.Id).SequenceEqual(opening)
                    && p.HandZone.Take(slots).Select(c => c.Card.Id).SequenceEqual(opening),
                    "quests precede questlines and ordinary cards in both mulligans");
                Core2026Proof.Check(p.DeckZone.Any(c => c.Card.Id == "TLC_EVENT_400")
                    && expected.Skip(slots).All(id => p.DeckZone.Any(c => c.Card.Id == id))
                    && p.DeckZone.Count == 30 - slots, "sidequest and overflow remain in deck");
            }
        }
    }

    private static void LegacyEquivalence()
    {
        QuestDefinition.TryGet(Cards.FromId("TLC_426").AssetId, out var definition);
        foreach (int first in new[] { 1, 2 })
        foreach (bool shuffle in new[] { false, true })
        {
            var modernRegistry = Opening(first, shuffle);
            Game legacyRegistry;
            QuestDefinition.Unregister(definition.DbfId);
            try { legacyRegistry = Opening(first, shuffle); }
            finally { QuestDefinition.Register(definition); }
            Core2026Proof.Check(Canonical.State(modernRegistry) == Canonical.State(legacyRegistry)
                && Canonical.History(modernRegistry) == Canonical.History(legacyRegistry)
                && modernRegistry.Random.CaptureState().Equals(legacyRegistry.Random.CaptureState()),
                "no-modern-quest deck preserves legacy opening draw/history/RNG");
            foreach (var p in new[] { modernRegistry.Player1, modernRegistry.Player2 })
                Core2026Proof.Check(p.HandZone.Count(c => c.Card.Id == "CS2_182") == (p == modernRegistry.FirstPlayer ? 3 : 4),
                    "no quest reserves no extra card");
        }
    }

    private static void NoDrawBossOpening()
    {
        foreach (int first in new[] { 1, 2 })
        {
            var ordinary = Cards.FromId("CS2_182");
            var g = new Game(new GameConfig { RandomSeed = 37, StartPlayer = first, Shuffle = false,
                SkipMulligan = false, SkipCoin = true, FormatType = FormatType.FT_WILD,
                Player1HeroClass = CardClass.PALADIN, Player2HeroCard = Cards.FromId("LOOTA_BOSS_22h"),
                Player1Deck = Enumerable.Repeat(ordinary, 30).ToList(),
                Player2Deck = Enumerable.Repeat(ordinary, 29).Append(Cards.FromId("TLC_426")).ToList() });
            g.StartGame();

            Core2026Proof.Check(SabberStoneCore.Actions.BossRules.DrawsNothing(g.Player2) && g.Player2.HandZone.IsEmpty
                && g.Player2.DeckZone.Count == 30 && g.Player2.DeckZone.Any(c => c.Card.Id == "TLC_426"),
                "Tad keeps the quest and all ordinary cards in his deck in either opening seat");
            Core2026Proof.Check(g.Player1.HandZone.Count == (first == 1 ? 3 : 4) && g.Player1.HandZone.All(c => c.Card == ordinary),
                "Tad's opponent gets the full ordinary opening hand in either seat");
        }
    }

    internal static void Run()
    {
        foreach (int first in new[] { 1, 2 }) foreach (bool keep in new[] { true, false }) OpeningAndMulligan(first, keep);
        MultiQuestOpening();
        NoDrawBossOpening();
        LegacyEquivalence();
        Console.WriteLine("PASS quest opening: both positions, keep/replace, multiple quests and questlines, no-draw boss, legacy parity, clone/snapshot");
    }
}
