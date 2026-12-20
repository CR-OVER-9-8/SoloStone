using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class CaliaMenethil
    {
        internal const int DbfId = 126888;
        internal static void Configure(Card card)
        {
            card.Implemented = true; card.ExcludeFromLegacyRandomPools = true; card.ConsumesHistory = true;
            card.Power = new Power { PowerTask = new CustomTask((g,c,s,t,stack) => {
                if (c.BoardZone.IsFull) return;
                var deaths = g.HistoryFacts.Query.Deaths().Where(f => f.ControllerId == c.Id).ToArray();
                if (deaths.Length == 0) return;
                // Retail (Prepared Soothsayer, Reska, Evolve): dead minions rank by the printed Cost of the
                // form that died, not by the discounted live Cost it carried; CostAtDeath stays live for the
                // other readers (Ulfar, cost memory). Ranking reads the frozen definition's Cost directly
                // and materializes only the winning death.
                int cost = deaths.Max(f => f.Definition.ReadDefinition().Cost);
                var tied = deaths.Where(f => f.Definition.ReadDefinition().Cost == cost).ToArray();
                var death = tied[g.Random.Next(tied.Length)];
                var definition = death.Definition.Materialize();
                var minion = (Minion)Entity.FromCard(c, definition);
                HeraldRules.PreserveTier(death, minion);
                Generic.SummonBlock(g, minion, -1, s);
            }) };
        }
    }
}
