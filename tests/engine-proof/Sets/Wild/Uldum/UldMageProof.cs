using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class UldMageProof
{
    private static void Expect(bool value, string message) => Core2026Proof.Check(value, message);

    internal static void Run()
    {
        TransformSilence();
        UldumProof.Case("ULD_216", (g, p, id) =>
        {
            var replay = Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools);
            Play(g, p, id);
            Play(replay, replay.Player1, id);
            var casts = g.HistoryFacts.Query.Casts().Where(f => f.CasterKind == HistoryCastKind.Effect).ToArray();
            Expect(p.Choice == null && (casts.Length >= 10 || g.State == State.COMPLETE), "child casts without pending decisions");
            Expect(HsSim.Canonical.State(g) == HsSim.Canonical.State(replay)
                && g.SaveSnapshot().SequenceEqual(replay.SaveSnapshot()), "Puzzle Box replay including RNG and cast history");
        });
        UldumProof.Case("ULD_236", (g, p, id) =>
        {
            var enemy = Summon(p.Opponent, "CS2_182");
            var stateful = g.CloneExact(history: true);
            var mage = stateful.Player1;
            Play(stateful, mage, "ULD_286", stateful.IdEntityDic[enemy.Id] as Minion);
            Play(stateful, mage, id);
            CoreCostProof.Answer(stateful, mage.Choice.Choices.Single());
            Expect(mage.BoardZone.Any(m => m.Card.Id == "CS2_182")
                && mage.DeckZone.Count(x => x.Card.Id == "ULD_286t" && PayloadRules.Entries(x, 1).Any()) == 3,
                "Pilgrim casts a Shadow copy and leaves the originals intact");
            var cast = stateful.HistoryFacts.Query.Casts().Single(f => f.CasterKind == HistoryCastKind.Effect
                && f.Outcome == HistoryCastOutcome.Started);
            var shadowCopy = stateful.IdEntityDic[cast.EntityId];
            var deckShadow = mage.DeckZone.First(x => x.Card.Id == "ULD_286t");
            Expect(shadowCopy[GameTag.TAG_SCRIPT_DATA_NUM_1] == deckShadow[GameTag.TAG_SCRIPT_DATA_NUM_1],
                "Pilgrim's Shadow copy keeps its frozen public name");
            var quest = (Spell)Play(g, p, "TLC_460");
            var original = Entity.FromCard(p, Cards.FromId("CS2_025"));
            p.DeckZone.Add(original);
            Play(g, p, id);
            if (p.Choice != null) CoreCostProof.Answer(g, p.Choice.Choices.First());
            Expect(quest.QuestProgress == 1 && g.HistoryFacts.Query.Discoveries().Count() == 1, "Pilgrim discovers once");
            Expect(original.Zone == p.DeckZone && enemy.Damage == 1, $"copy original={original.Zone?.Type} damage={enemy.Damage}");
        });
        UldumProof.Case("ULD_236", (g, p, id) =>
        {
            var deck = p.DeckZone.ToArray();
            Expect(deck.Length > 0 && deck.All(card => card is Minion), "minion-only fixture");
            Play(g, p, id);
            Expect(p.Choice == null && p.DeckZone.SequenceEqual(deck), "Pilgrim leaves minion-only deck intact");
            while (!p.DeckZone.IsEmpty) p.SetasideZone.Add(p.DeckZone.Draw());
            Play(g, p, id);
            Expect(p.Choice == null && p.DeckZone.IsEmpty && p.Hero.Damage == 0
                && p.BoardZone.Count == 2 && !g.HistoryFacts.Query.Discoveries().Any(),
                "Pilgrim resolves on empty deck without drawing or Discovering");
        });
        UldumProof.Case("ULD_238", (g, p, id) =>
        {
            var enemy = Summon(p.Opponent, "CS2_182");
            Play(g, p, id);
            Expect(enemy.Damage == 0, "inactive");
            while (p.DeckZone.Count > 1) p.SetasideZone.Add(p.DeckZone.Remove(0));
            Play(g, p, id);
            Expect(enemy.Zone == p.Opponent.GraveyardZone && p.Opponent.Hero.Damage == 0, "stop at empty board");
        });
        UldumProof.Case("ULD_239", (g, p, id) =>
        {
            var enemy = Summon(p.Opponent, "CS2_182");
            Play(g, p, id);
            End(g);
            Attack(g, enemy, p.Hero);
            Expect(enemy.Damage == 3 && p.Hero.Damage == 4 && p.SecretZone.Count == 0, "after attack");
        });
        UldumProof.Case("ULD_240", (g, p, id) =>
        {
            var enemy = Summon(p.Opponent, "CS2_182");
            Play(g, p, id); Play(g, p, "ULD_239");
            Expect(enemy.Damage == 2, "played Secret");
        });
        UldumProof.Case("ULD_293", (g, p, id) =>
        {
            Play(g, p, id); Play(g, p, "ULD_239"); Play(g, p, id, p.Opponent.Hero);
            Expect(p.Opponent.Hero.Damage == 6, "conditional targeting");
        });
        UldumProof.Case("ULD_329", (g, p, id) =>
        {
            Play(g, p, id); Play(g, p, "CS2_029", p.Opponent.Hero);
            var reward = p.HandZone.Single();
            Expect(reward is Minion && CardClassRules.IsClassCard(reward.Card, CardClass.MAGE), "Mage minion");
        });
        UldumProof.Case("ULD_435", (g, p, id) =>
        {
            var cheap = Add(p, "CS2_023");
            var expensive = Add(p, "ULD_216");
            Play(g, p, id);
            Expect(cheap.Cost == 5 && expensive.Cost == 5 && Add(p, "CS2_023").Cost == 3, "held spells only");
        });
        UldumProof.Case("ULD_726", (g, p, id) =>
        {
            Play(g, p, id);
            Expect(p.HandZone.Count == 0, "no Secret");
            p.DeckZone.Add(Entity.FromCard(p, Cards.FromId("ULD_239")));
            Play(g, p, id);
            Expect(p.HandZone.Single().Cost == 0, "free Secret");
        });
    }

    private static void TransformSilence()
    {
        foreach (bool legacy in new[] { true, false })
        {
            var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
            var game = new Game(new GameConfig {
                RandomSeed = 1, StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = true,
                Player1Deck = deck.ToList(), Player2Deck = deck.ToList(),
                Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.WARRIOR,
                FormatType = FormatType.FT_WILD, PoolFormat = GenerationFormat.Wild, LegacyPoolReplay = legacy
            });
            game.StartGame();
            var p = game.Player1;
            foreach (var (spell, form) in new[] { ("CS2_022", "CS2_tk1"), ("CORE_EX1_246", "hexfrog") })
            {
                var target = Summon(p.Opponent, "CS2_182");
                target.Silence();
                Play(game, p, spell, target);
                Expect(target.Card.Id == form && target.IsSilenced == legacy, spell + " preserves Silence only in schema 2");
            }
        }
    }
}
