using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class UldPaladinProof
{
    private static void Expect(bool value, string message) => Core2026Proof.Check(value, message);

    internal static void Run()
    {
        UldumProof.Case("ULD_143", (g, p, id) =>
        {
            var body = Summon(p, "CS2_182");
            Play(g, p, id, body);
            Expect(body.Health == 9 && body.AttackDamage == 8 && body.HasTaunt && body[GameTag.DIVINE_SHIELD] == 1, "blessing");
        });
        UldumProof.Case("ULD_145", (g, p, id) =>
        {
            var body = (Minion)Play(g, p, id);
            Play(g, p, "ULD_719");
            Expect(body.AttackDamage == body.Card[GameTag.ATK] + 3, "three summons");
        });
        UldumProof.Case("ULD_207", (g, p, id) =>
        {
            Kill(g, (Minion)Play(g, p, id));
            Expect(p.BoardZone.Single().HasLifeSteal && p.BoardZone.Single().Health == 1, "second life");
        });
        UldumProof.Case("ULD_438", (g, p, id) =>
        {
            p.DeckZone.Add(Entity.FromCard(p, Cards.FromId("CS2_171")));
            Kill(g, (Minion)Play(g, p, id));
            Expect(p.HandZone.Single().Card.Id == "CS2_171", "one eligible draw");
        });
        UldumProof.Case("ULD_439", (g, p, id) =>
        {
            Play(g, p, id);
            Expect(p.HandZone.Count == 2 && p.HandZone.All(x => x.Card.Id == "ULD_439t"), "Sandwasps");
        });
        UldumProof.Case("ULD_500", (g, p, id) =>
        {
            Play(g, p, id);
            Expect(p.Choice == null, "duplicates suppress Discover");
            while (p.DeckZone.Count > 1) p.SetasideZone.Add(p.DeckZone.Remove(0));
            Play(g, p, id);
            Expect(p.Choice.Choices.Count == 3, "powers");
            var chosen = p.Choice.Choices.First();
            var restored = Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools);
            var clone = g.CloneExact(history: true);
            foreach (var game in new[] { g, clone, restored })
            {
                var owner = game.Player1;
                CoreCostProof.Answer(game, chosen);
                Expect(owner.Hero.HeroPower.Id != chosen && owner.Hero.HeroPower.Card.Id == g.IdEntityDic[chosen].Card.Id,
                    "equip the selected power without reusing the Discover actor");
                Expect(owner.SetasideZone.Any(x => x.Id == chosen) && owner.Choice == null, "retire Finley's offer");
                Expect(game.HistoryFacts.Query.Discoveries().Count() == 1, "only active Finley discovers");
            }
            Expect(HsSim.Canonical.State(g) == HsSim.Canonical.State(restored)
                && HsSim.Canonical.State(g) == HsSim.Canonical.State(clone), "Finley resumes the same choice");
        });
        UldumProof.Case("ULD_716", (g, p, id) =>
        {
            p.DeckZone.Add(Entity.FromCard(p, Cards.FromId("EX1_506")));
            Play(g, p, id);
            Expect(p.BoardZone.Single().Card.Id == "EX1_506", "recruit without Battlecry");
        });
        UldumProof.Case("ULD_728", (g, p, id) =>
        {
            var body = Summon(p.Opponent, "CS2_182");
            body.Damage = 2;
            Play(g, p, id, body);
            Expect(body.Health == 1 && body.AttackDamage == 1 && body.Damage == 0, "set damaged body");
        });
    }
}
