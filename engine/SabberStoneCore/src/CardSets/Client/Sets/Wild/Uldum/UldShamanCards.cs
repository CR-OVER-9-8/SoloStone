using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    internal static class UldShamanCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Add(int dbf, string id, Power power, Action<Card> configure = null)
            {
                register(dbf, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    card.Power = power;
                    configure?.Invoke(card);
                });
            }

            Add(53967, "ULD_158", new Power { PowerTask = new DamageTask(1, EntityType.OP_MINIONS) },
                card =>
                {
                    card.Overload = 1;
                    card.HasOverload = true;
                });

            Add(53972, "ULD_169", new Power
            {
                Aura = new AdaptiveCostEffect(p => p.Controller.BoardZone.CountInteractable()
                                                  + p.Controller.Opponent.BoardZone.CountInteractable())
            });

            Add(53973, "ULD_170", new Power
            {
                PowerTask = ComplexTask.Create(
                    new ConditionTask(EntityType.SOURCE, SelfCondition.IsControllingLackey),
                    new FlagTask(true, new DamageTask(3, EntityType.TARGET)))
            },
                card =>
                {
                    card.SetPlayRequirements(new Dictionary<PlayReq, int> { [PlayReq.REQ_TARGET_IF_AVAILABLE] = 0 });
                    card.TargetingAvailabilityPredicate = (c, _) => HasLackey(c.Hero);
                    card.PoweredUpWhen(HasLackey);
                });

            Add(53978, "ULD_171", new Power
            {
                PowerTask = ComplexTask.Create(
                    new IncludeTask(EntityType.MINIONS),
                    new FilterStackTask(new SelfCondition(m => m.Card.IsRace(Race.TOTEM))),
                    new AddEnchantmentTask("ULD_171e", EntityType.STACK))
            });
            Add(53980, "ULD_171e", new Power { Enchant = new Enchant(Effects.Attack_N(2)) });

            Add(53985, "ULD_172", new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var murlocs = Cards.RandomPool(g, PoolDestination.Transform, s, c).All
                        .Where(card => card.Type == CardType.MINION && card.IsRace(Race.MURLOC)).ToArray();
                    if (murlocs.Length == 0)
                        return;
                    var minions = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable).ToArray();
                    foreach (Minion m in minions)
                        new TransformTask(murlocs[g.Random.Next(murlocs.Length)].Id, EntityType.TARGET, clearNativeKeywords: true)
                            .Process(g, m.Controller, s, m, stack);
                    g.OnRandomHappened(true);
                })
            });

            Add(53990, "ULD_173", new Power
            {
                Aura = new Aura(AuraType.BOARD_EXCEPT_SOURCE, "ULD_173e")
                {
                    Restless = true,
                    Condition = new SelfCondition(p => p.Controller.OverloadLocked > 0 || p.Controller.OverloadOwed > 0)
                }
            });
            Add(55710, "ULD_173e", new Power { Enchant = new Enchant(Effects.Attack_N(2)) });

            Add(54009, "ULD_276", new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new AddLackeyTask(1)
                }
            });

            Add(53661, "ULD_413", new Power
            {
                PowerTask = ComplexTask.Create(
                    new IncludeTask(EntityType.MINIONS),
                    new FilterStackTask(new SelfCondition(m => m.Card.IsRace(Race.TOTEM))),
                    new SummonCopyTask(EntityType.STACK))
            });
        }

        private static bool HasLackey(IPlayable p) => SelfCondition.IsControllingLackey.Eval(p);
    }
}
