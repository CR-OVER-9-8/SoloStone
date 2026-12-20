using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;
using static StandardSetsProof;

internal static class Unpinned_CaliaMenethilProof
{
    internal static void Run() => Unpinned_CostMemory();
    // Owner-approved working assumptions: docs/design/costmemory.md.
    private static void Unpinned_CostMemory() => StandardSetsProof.Case("CORE_CATA_002", (g, p, id) => {
        var low = Summon(p, "CS2_120"); Kill(g, low);
        var high = (Minion)Add(p, "CS2_200"); high.Cost = 0;
        Core2026Proof.Check(g.Process(PlayCardTask.Any(p, high)), "discounted high printed-Cost minion play");
        high.AttackDamage = 20; Kill(g, high);
        Play(g, p, id);
        var result = p.BoardZone.Single(m => m.Card.Id == "CS2_200");
        Core2026Proof.Check(result.Id != high.Id && result.AttackDamage == result.Card.ATK
            && result.Health == result.Card.Health && result.Cost == result.Card.Cost,
            "death Cost ranking after hand reset and fresh resurrection");
        ParkBoard(p);
        var jailbird = (Minion)Add(p, "JAIL_453");
        Generic.AddEnchantmentBlock(g, Cards.FromId("JAIL_453e"), p.Hero, jailbird, 20);
        p.UsedMana = 0;
        Core2026Proof.Check(g.Process(PlayCardTask.Any(p, jailbird)) && jailbird.Cost == 0,
            "Jailbird intrinsic Prepare reductions survive forward play");
        Kill(g, jailbird);
        Core2026Proof.Check(g.HistoryFacts.Query.Deaths().Last().CostAtDeath == 0,
            "Jailbird exception retained at death, below normal three-Cost death");
        ParkBoard(p);
        // Printed-Cost ties rank together even when their live costs differ: the earlier Cost-0 play, an
        // undamaged 6 and a 3-Cost-discounted 6 all sit at printed 6, and the seeded oracle runs over
        // every printed-cost tie candidate, never over the live CostAtDeath.
        var another = Summon(p, "CS2_200"); Kill(g, another);
        var tied = Summon(p, "CS2_213"); tied.Cost = 3; Kill(g, tied);
        var deaths = g.HistoryFacts.Query.Deaths().Where(f => f.ControllerId == p.Id).ToArray();
        int maxPrinted = deaths.Max(f => f.Definition.Materialize().Cost);
        var candidates = deaths.Where(f => f.Definition.Materialize().Cost == maxPrinted).ToArray();
        Core2026Proof.Check(candidates.Length == 3 && candidates.All(f => f.Definition.Materialize().Cost == 6)
            && candidates.Any(f => f.EntityId == another.Id) && candidates.Any(f => f.EntityId == tied.Id)
            && candidates.First(f => f.EntityId == another.Id).CostAtDeath == 6
            && candidates.First(f => f.EntityId == tied.Id).CostAtDeath == 3,
            "printed-cost ties span three deaths; the two fresh ties carry different live costs");
        var random = g.Random.Clone(); string expected = candidates[random.Next(candidates.Length)].Definition.Materialize().Id;
        Play(g, p, id);
        Core2026Proof.Check(p.BoardZone.Any(m => m.Card.Id == expected), "seeded selection across printed-cost ties ignores live discounts");
        ParkBoard(p);
        // Retail (Prepared Soothsayer 7-Cost over spawned 6-Cost, Reska 20-Cost): ranking uses the printed
        // Cost of the dead form, so an Ironbark (printed 8) discounted to 0 outranks the earlier live-6 deaths.
        var expensive = Summon(p, "CS2_232");
        expensive.Cost = 0;
        Kill(g, expensive);
        Play(g, p, id);
        var printed = p.BoardZone.Single(m => m.Card.Id == "CS2_232");
        Core2026Proof.Check(printed.Id != expensive.Id && printed.Cost == 8,
            "discounted printed-8 death outranks lower-printed-cost deaths at full live Cost");
    });
}
