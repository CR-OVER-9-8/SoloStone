using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.SimpleTasks;
namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class IntertwinedFate
    {
        [StandardCard("TIME_432", 120477)]
        internal static void Configure(Card card)
        {
            card.Implemented = true; card.ExcludeFromLegacyRandomPools = true;
            card.Power = new Power { PowerTask = new DecisionSpellTask("b18/intertwined-fate/v1",
                new DiscoverThenContinueTask(DiscoverEntitySource.Deck, DiscoverEntityAction.CopyToHand),
                new DiscoverThenContinueTask(DiscoverEntitySource.EnemyDeck, DiscoverEntityAction.CopyToHand)) };
        }
    }
}
