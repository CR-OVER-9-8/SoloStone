using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class HijackedSecuritybot
    {
        internal const int DbfId = 127688;
        // Printed Prepare (tag 4354) is the PrepareRules hand action; the Battlecry buffs the other friendly minions.
        internal static void Configure(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
            card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                var recipients = c.BoardZone.Interactable.Where(m => m != s).ToArray();
                if (recipients.Length == 0) return;
                if (g.History) g.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, s.Id, "", -1, 0,
                    effectIndex: 0, triggerKeyword: 4533));
                using (g.History ? g.PowerHistory.SubSpell(
                    "ReuseFX_Mech_BuffImpact_Gears_Sparks_Super:d1b9562bdb2e2dc429b4eece6c0d95a1", 0) : null)
                    foreach (var minion in recipients)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("JAIL_457e"), (IPlayable)s, minion);
                if (g.History) g.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
            }) };
        }

        internal static void ConfigureBuff(Card card)
        {
            card.Implemented = true;
            card.Power = new Power { Enchant = new Enchant(Effects.Attack_N(1), Effects.Health_N(1)) };
        }
    }
}
