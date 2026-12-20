using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets
{
    internal static class AvianaElunesChosen
    {
        internal const int DbfId = 115264;
        internal static void Configure(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
            // Rule: third subsequent owner start grants a permanent player-bound set-cost aura, surviving Aviana's death.
            card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                Generic.AddEnchantmentBlock(g, Cards.FromId("EDR_895t"), (IPlayable)s, c, 3)) };
        }

        internal static void ConfigureCycle(Card card)
        {
            card.Implemented = true;
            card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_START) {
                SingleTask = new CustomTask((g, c, s, t, stack) => {
                    int phases = --s[GameTag.TAG_SCRIPT_DATA_NUM_1];
                    if (g.History)
                    {
                        if (phases > 0)
                            g.PowerHistory.SubSpell("EDRFX_AvianaElunesChosen_StartOfTurn:6b2745d0d7be75d4fb05c9e8b027b64a", s.Id)?.Dispose();
                        else
                        {
                            g.PowerHistory.SubSpell("EDRFX_AvianaElunesChosen_StartOfTurnComplete:71c92f8ae7b32244d942c0f1e104b9d2", s.Id)?.Dispose();
                            g.PowerHistory.SubSpell("EDRFX_AvianaElunesChosen_DeckBuff_Super:6a0464848eeb521409f349a1f6b4e12b", c.Hero.Id)?.Dispose();
                            g.PowerHistory.SubSpell("EDRFX_AvianaElunesChosen_BuffImpactAE_Super:cae407d588e0c444aa23fd6163a1c4ed", c.Hero.Id)?.Dispose();
                        }
                    }
                    if (phases > 0) return;
                    Generic.AddEnchantmentBlock(g, Cards.FromId("EDR_895e"), (IPlayable)s, c);
                    ((Enchantment)s).Remove();
                })
            } };
        }

        internal static void ConfigureFullMoon(Card card)
        {
            card.Implemented = true;
            card.Power = new Power { Aura = new Aura(AuraType.HAND, Effects.SetCost(1)) };
        }
    }
}
