using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class EternalFirebolt
    {
        internal const int DbfId = 121188;
        internal static void Configure(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
            card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
            card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                if (!(t is Minion minion)) return;
                var ctx = new EffectContext(g, c.Id, s.Id, t.Id, stack);
                ctx.Damage(t.Id, 3, spellDamage: true);
                if (minion.Health <= 0 || minion.ToBeDestroyed)
                {
                    // One timer returns the original. Each additional lethal cast needs its own card.
                    bool extra = c.AppliedEnchantments?.Any(e => e.Card.Id == "END_025e" && e.Creator == s) == true;
                    Generic.AddEnchantmentBlock(g, Cards.FromId("END_025e"), (IPlayable)s, c,
                        capturedCard: extra ? s.Card : null);
                }
            }) };
        }

        internal static void ConfigureReturn(Card card)
        {
            card.Implemented = true;
            card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_END) {
                SingleTask = new CustomTask((g, c, s, t, stack) => {
                    var timer = (Enchantment)s;
                    var spell = timer.Creator;
                    if (timer.CapturedCard != null && !c.HandZone.IsFull)
                        Generic.AddHandPhase(c, Entity.FromCard(c, timer.CapturedCard, creator: spell));
                    else if (spell.Zone == c.GraveyardZone && !c.HandZone.IsFull) {
                        c.GraveyardZone.Remove(spell);
                        Generic.AddHandPhase(c, spell);
                    }
                    timer.Remove();
                })
            } };
        }
    }
}
