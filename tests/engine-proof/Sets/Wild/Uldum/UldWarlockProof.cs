using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Sets.Wild;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class UldWarlockProof
{
    private static void Expect(bool value, string message) => Core2026Proof.Check(value, message);

    private static void PlayDiscoveredLackey(int seed, string id)
    {
        var g = WildSetsProof.CreateGame(seed, SabberStoneCore.Config.GenerationFormat.Wild);
        var p = g.Player1;
        var yeti = Summon(p, "CS2_182");
        Play(g, p, "ULD_160");
        CoreCostProof.Answer(g, p.Choice.Choices.Single(i => g.IdEntityDic[i].Card.Id == id));
        PlayEntity(g, p, p.HandZone.Single(), id == "ULD_616" ? yeti : null);
        switch (id)
        {
            case "ULD_616":
                Expect(yeti.HasTaunt && yeti.Health == 7, "Titanic Lackey grants +2 Health and Taunt");
                break;
            case "DAL_613":
                Expect(p.BoardZone.Count == 3 && p.BoardZone.Any(m => m.Card.Cost == 2), "Faceless Lackey summons a 2-drop");
                break;
            case "DRG_052":
                Expect(p.Choice?.Choices.Count == 3 && p.Choice.Choices.All(i => g.IdEntityDic[i].Card.IsRace(Race.DRAGON)),
                    "Draconic Lackey offers Dragons");
                int dragon = p.Choice.Choices.First();
                CoreCostProof.Answer(g, dragon);
                Expect(p.HandZone.Single().Id == dragon, "selected Dragon enters hand");
                break;
        }
    }

    internal static void Run()
    {
        // An expansion may already supply one of the shared tokens.
        var existing = new Dictionary<int, string> { [55378] = "DRG_052" };
        SharedLackeys.Apply((dbf, id, _) => existing.Add(dbf, id), existing);
        Expect(existing.Count == 4 && existing[55378] == "DRG_052", "preserve the expansion's Draconic Lackey");
        PlayDiscoveredLackey(1, "ULD_616");
        PlayDiscoveredLackey(1, "DAL_613");
        PlayDiscoveredLackey(2, "DRG_052");
        UldumProof.Case("ULD_160", (g, p, id) =>
        {
            Play(g, p, "ULD_309");
            Play(g, p, id);
            Expect(p.Choice.Choices.Count == 3, "three options");
            CoreCostProof.Answer(g, p.Choice.Choices.First());
            Expect(p.HandZone.Single().Card[GameTag.MARK_OF_EVIL] == 1, "selected Lackey");
            Expect(g.HistoryFacts.Query.Discoveries().Count() == 1 && p.HandZone.Single().Cost == 0,
                "Sinister Deal triggers Dwarven Archaeologist once");
        });
        UldumProof.Case("ULD_161", (g, p, id) =>
        {
            var body = (Minion)Play(g, p, id);
            End(g); End(g);
            Attack(g, body, p.Opponent.Hero);
            Expect(p.Hero.Damage == 3, "self damage");
        });
        UldumProof.Case("ULD_162", (g, p, id) =>
        {
            var lackey = Summon(p, "DAL_614");
            Play(g, p, id, lackey);
            Expect(lackey.Zone == p.GraveyardZone && p.BoardZone.Any(m => m.Card.Id == "ULD_162t"), "sacrifice");
        });
        UldumProof.Case("ULD_163", (g, p, id) =>
        {
            Add(p, "CS2_120"); Add(p, "CS2_182");
            var body = (Minion)Play(g, p, id);
            Expect(p.HandZone.Single().Card.Id == "CS2_120", "discard highest");
            var restored = Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools);
            Kill(restored, restored.Player1.BoardZone.Single());
            Kill(g, body);
            foreach (var owner in new[] { p, restored.Player1 })
                Expect(owner.HandZone.Count(x => x.Card.Id == "CS2_182") == 2, "payload restored");
        });
        UldumProof.Case("ULD_165", (g, p, id) =>
        {
            var victim = Summon(p.Opponent, "CS2_182");
            victim.Damage = 2; Play(g, p, id, victim);
            Expect(p.Hero.Damage == 3 && victim.Zone == p.Opponent.GraveyardZone, "current health");
        });
        UldumProof.Case("ULD_167", (g, p, id) =>
        {
            Play(g, p, id); Play(g, p, "EX1_319");
            Expect(p.BoardZone.Count == 3 && p.BoardZone.Any(m => m.Card.Cost == 3), "self damage summon");
        });
        UldumProof.Case("ULD_168", (g, p, id) =>
        {
            var first = Summon(p, "DAL_614");
            Kill(g, (Minion)Play(g, p, id));
            var later = Summon(p, "DAL_614");
            Expect(first.AttackDamage == 4 && later.Health == 4, "persistent Lackeys");
            var stolen = Summon(p, "DAL_614");
            later.Damage = 2;
            End(g);
            foreach (var game in new[] { g.CloneExact(history: false), g })
            {
                var healthy = game.Player1.BoardZone[0];
                var wounded = game.Player1.BoardZone[1];
                Play(game, game.Player2, "EX1_332", healthy);
                Play(game, game.Player2, "EX1_332", wounded);
                Expect(healthy.IsSilenced && healthy.AttackDamage == 4 && healthy.Health == 4, "silenced Lackey stays 4/4");
                Expect(wounded.IsSilenced && wounded.AttackDamage == 4 && wounded.BaseHealth == 4 && wounded.Health == 2,
                    "silenced Lackey keeps damage");
                foreach (var target in new[] { healthy, (Minion)game.IdEntityDic[stolen.Id] })
                {
                    Play(game, game.Player2, "CS1_113", target);
                    Expect(target.Zone == game.Player2.BoardZone && target.AttackDamage == 1 && target.Health == 1,
                        "Mind Control restores printed Lackey stats");
                }
            }
        });
        foreach (bool separate in new[] { false, true })
        {
            UldumProof.Case("ULD_140", (g, p, id) =>
            {
                var quest = (Spell)Play(g, p, id);
                QuestRules.Advance(quest, quest.QuestTotalProgress);
                if (separate) Add(p, "CS2_182");
                p.Opponent.DeckZone.PutOnTop(Entity.FromCard(p.Opponent, Cards.FromId("CATA_489")));
                Play(g, p, "ULD_229");
                Expect(g.Process(HeroPowerTask.Any(p)), "Tome draws Arcane Flow after Mischief Maker");
                var flow = p.HandZone.Where(x => x.Card.Shatter?.ParentId == "CATA_489").ToArray();
                Expect(flow.Length == (separate ? 2 : 1) && flow.All(x => x.Cost == 0),
                    "Tome makes both separated halves and the recombined spell free");
            });
        }
        UldumProof.Case("ULD_324", (g, p, id) =>
        {
            var victim = Summon(p.Opponent, "CS2_182");
            Play(g, p, id, victim);
            Expect(victim.Zone == p.Opponent.GraveyardZone && p.DeckZone.Count(x => x.Card.Id == "ULD_324t") == 3, "three Imps");
        });
        UldumProof.Case("ULD_717", (g, p, id) =>
        {
            Summon(p, "ULD_174"); Summon(p, "CS2_120");
            for (int i = 0; i < 3; i++) Summon(p.Opponent, "CS2_182");
            Play(g, p, id);
            Expect(p.BoardZone.Single().Card.Id == "ULD_174t" && p.Opponent.BoardZone.Count == 1, "deathrattle not sacrificed");
        });
    }
}
