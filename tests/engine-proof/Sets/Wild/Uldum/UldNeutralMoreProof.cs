using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class UldNeutralMoreProof
{
    private static void Expect(bool value, string message) => Core2026Proof.Check(value, message);

    internal static void Run()
    {
        UldumProof.Case("ULD_180", (g, p, id) =>
        {
            var body = (Minion)Play(g, p, id);
            End(g);
            var copy = g.CloneExact(history: true);
            End(g); End(copy);
            Expect(body.IsExhausted == copy.Player1.BoardZone.Single().IsExhausted, "seeded sleep");
        });
        UldumProof.Case("ULD_198", (g, p, id) =>
        {
            Play(g, p, id); End(g); End(g);
            Expect(!p.BoardZone.Any() && p.DeckZone.Concat(p.HandZone).Count(x => x.Card.Id == id) == 1, "shuffle before draw");
        });
        UldumProof.Case("ULD_282", (g, p, id) =>
        {
            Kill(g, (Minion)Play(g, p, id));
            Expect(p.HandZone.Single() is Minion && p.HandZone.Single().Cost == 1, "one-cost pool");
        });
        UldumProof.Case("ULD_289", (g, p, id) =>
        {
            Play(g, p, id);
            foreach (var owner in new[] { p, p.Opponent })
                Expect(owner.HandZone.Single().Card.IsRace(Race.MURLOC), "Murloc");
        });
        UldumProof.Case("ULD_702", (g, p, id) =>
        {
            Play(g, p, id); End(g);
            var summoned = Summon(p.Opponent, "CS2_182");
            var played = Play(g, p.Opponent, "CS2_120");
            Expect(summoned[GameTag.REBORN] == 0 && played[GameTag.REBORN] == 1, "play vs summon");
            var sprite = (Minion)Play(g, p.Opponent, "EDR_469");
            Expect(sprite.Untouchable && sprite[GameTag.REBORN] == 0, "Machine skips Dormant");
        });
        UldumProof.Case("ULD_703", (g, p, id) =>
        {
            Play(g, p, id); Summon(p, id);
            End(g); End(g);
            Expect(p.Opponent.Hero.Damage == 0, "two inactive");
            Summon(p, id); End(g);
            Expect(p.Opponent.Hero.Damage == 15, "three individual hits");
        });
        UldumProof.Case("ULD_706", (g, p, id) =>
        {
            Add(p, "CS2_182"); Add(p, "CS2_120"); Add(p.Opponent, "EX1_015");
            Kill(g, (Minion)Play(g, p, id));
            Expect(p.BoardZone.Single().Card.Id == "CS2_120" && p.Opponent.BoardZone.Single().Card.Id == "EX1_015" &&
                p.Opponent.HandZone.Count == 0, "lowest on each side");
        });
        UldumProof.Case("ULD_712", (g, p, id) =>
        {
            Play(g, p, id);
            Expect(p.BoardZone.Last().Card.Id == "ULD_430t" && p.BoardZone.Last()[GameTag.RUSH] == 1, "Locust");
        });
    }
}
