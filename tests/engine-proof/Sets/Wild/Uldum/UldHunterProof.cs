using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class UldHunterProof
{
    internal static void Run()
    {
        UldumProof.Case("ULD_151", (g, p, id) =>
        {
            Play(g, p, id);
            Core2026Proof.Check(p.HandZone.Count == 0, "no Beast");
            var beast = Add(p, "CS2_120");
            Play(g, p, id);
            Core2026Proof.Check(p.HandZone.Count == 2 && p.HandZone.Last() != beast &&
                p.HandZone.Last().Card.Id == "CS2_120", "separate Beast copy");
        });
        UldumProof.Case("ULD_152", (g, p, id) =>
        {
            Play(g, p, id);
            End(g);
            Play(g, p.Opponent, "CS2_023");
            Core2026Proof.Check(p.SecretZone.Count == 1, "no victim");
            var victim = Summon(p.Opponent, "CS2_120");
            Play(g, p.Opponent, "CS2_023");
            Core2026Proof.Check(p.SecretZone.Count == 0 && victim.Zone == p.Opponent.GraveyardZone, "after cast");
        });
        UldumProof.Case("ULD_154", (g, p, id) =>
        {
            Play(g, p, "ULD_131"); Play(g, p, id);
            Core2026Proof.Check(p.BoardZone.Count == 1, "Quest is not a Secret");
            Play(g, p, "ULD_152"); Play(g, p, id);
            Core2026Proof.Check(p.BoardZone.Count(m => m.Card.Id == "ULD_154t") == 2, "Hyena pair");
        });
        UldumProof.Case("ULD_156", (g, p, id) =>
        {
            Play(g, p, id);
            Core2026Proof.Check(p.BoardZone.Count == 1, "duplicates suppress Brann");
            while (p.DeckZone.Count > 1) p.SetasideZone.Add(p.DeckZone.Remove(0));
            Play(g, p, id);
            Core2026Proof.Check(p.BoardZone.Last().Card.Id == "ULD_156t3" && p.BoardZone.Last().HasCharge, "Krush");
        });
        UldumProof.Case("ULD_212", (g, p, id) =>
        {
            var victim = Add(p.Opponent, "EX1_015");
            var attacker = (Minion)Play(g, p, id);
            Core2026Proof.Check(victim.Zone == p.Opponent.GraveyardZone && attacker.Damage == 1 &&
                p.Opponent.HandZone.Count == 0, "actual hand entity attacked without Battlecry");
        });
        UldumProof.Case("ULD_410", (g, p, id) =>
        {
            var beast = Add(p, "CS2_120");
            var yeti = Add(p, "CS2_182");
            Play(g, p, id);
            Core2026Proof.Check(beast.Cost == 0 && yeti.Cost == 4, "Beast discount floor");
        });
        UldumProof.Case("ULD_429", (g, p, id) =>
        {
            Play(g, p, id);
            var pack = p.HandZone.ToArray();
            Core2026Proof.Check(pack.Length == 3 && pack.All(x => CardClassRules.IsClassCard(x.Card, CardClass.HUNTER))
                && pack[0].Card.IsRace(Race.BEAST) && pack[1].Card[GameTag.SECRET] == 1 &&
                pack[2] is Weapon, "Hunter pack order and class");
        });
        UldumProof.Case("ULD_430", (g, p, id) =>
        {
            Play(g, p, id);
            for (int i = 1; i <= 3; i++)
            {
                Core2026Proof.Check(g.Process(HeroAttackTask.Any(p, p.Opponent.Hero)), "Spear attack");
                Core2026Proof.Check(p.BoardZone.Count == i && p.BoardZone.Last().Card.Id == "ULD_430t", "Locust including last swing");
                if (i < 3) { End(g); End(g); }
            }
        });
        UldumProof.Case("ULD_713", (g, p, id) =>
        {
            Summon(p, "CS2_182");
            Play(g, p, id);
            Core2026Proof.Check(p.BoardZone.Count == 7 && p.BoardZone.Skip(1).All(m =>
                m.Card.Id == "ULD_430t" && m[GameTag.RUSH] == 1), "fill remaining spaces");
            p.UsedMana = 0;
            var blocked = Add(p, id);
            Core2026Proof.Check(!p.Options().Any(t => t.Source == blocked), "blocked on full board");
        });
    }
}
