using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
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
    internal static class UldPriestCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void CardModule(int dbf, string id, Power power, Action<Card> configure = null)
                => register(dbf, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    card.Power = power;
                    configure?.Invoke(card);
                });

            // ULD_262 High Priest Amet - whenever another friendly minion is
            // summoned, set its Health to Amet's current Health.
            CardModule(53929, "ULD_262", new Power
            {
                Trigger = new Trigger(TriggerType.SUMMON)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s == t || !(s is Minion) || !(t is Minion summoned) || summoned.Untouchable)
                            return;
                        Generic.AddEnchantmentBlock(g, Cards.FromId("ULD_262e"), (IPlayable)s, t, ((Minion)s).Health);
                    })
                }
            });
            CardModule(55242, "ULD_262e", new Power
            {
                Enchant = Enchants.Enchants.SetHealthScriptTag
            });

            // ULD_265 Embalming Ritual - give a minion Reborn.
            CardModule(53932, "ULD_265", new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is Minion minion)
                    {
                        minion[GameTag.HAS_BEEN_REBORN] = 0;
                        minion[GameTag.REBORN] = 1;
                    }
                })
            }, card => card.SetPlayRequirements(new Dictionary<PlayReq, int>
            {
                { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
            }));

            // ULD_266 Grandmummy - printed Reborn; Deathrattle gives a random
            // friendly minion +1/+1 via ULD_266e.
            CardModule(53933, "ULD_266", new Power
            {
                DeathrattleTask = ComplexTask.Create(
                    new RandomTask(1, EntityType.MINIONS),
                    new AddEnchantmentTask("ULD_266e", EntityType.STACK))
            });
            CardModule(54003, "ULD_266e", new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(1))
            });

            // ULD_268 Psychopomp - Battlecry: summon a random friendly minion
            // that died this game and give it Reborn.
            CardModule(53935, "ULD_268", new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.BoardZone.IsFull) return;
                    var dead = g.HistoryFacts.Query.FriendlyDeaths(c.Id)
                        .ToArray();
                    if (dead.Length == 0)
                        return;
                    var chosen = dead[g.Random.Next(dead.Length)];
                    g.OnRandomHappened(true);
                    var m = ComplexTask.SummonRecordedDeath(c, s, chosen);
                    if (m.Zone?.Type == Zone.PLAY)
                        m[GameTag.REBORN] = 1;
                })
            }, card => card.ConsumesHistory = true);

            // ULD_269 Wretched Reclaimer - Battlecry: destroy a friendly minion,
            // then return it to life with full Health.
            CardModule(53942, "ULD_269", new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(t is Minion target) || target.Zone?.Type != Zone.PLAY || target.IsDead)
                        return;
                    DeathContextRules.RecordDestroy(target, s);
                    target.Destroy();
                    g.DeathProcessingAndAuraUpdate();
                    var death = g.HistoryFacts.Query.FriendlyDeaths(c.Id).LastOrDefault(f => f.EntityId == target.Id);
                    if (death != null && !c.BoardZone.IsFull)
                        ComplexTask.SummonRecordedDeath(c, s, death);
                })
            }, card => card.SetPlayRequirements(new Dictionary<PlayReq, int>
            {
                { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 },
                { PlayReq.REQ_FRIENDLY_TARGET, 0 }
            }));

            // ULD_270 Sandhoof Waterbearer - at the end of your turn, restore 5
            // Health to a damaged friendly character.
            CardModule(53969, "ULD_270", new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = ComplexTask.Create(
                        new IncludeTask(EntityType.FRIENDS),
                        new FilterStackTask(SelfCondition.IsDamaged),
                        new RandomTask(1, EntityType.STACK),
                        new HealTask(5, EntityType.STACK))
                }
            });

            // ULD_272 Holy Ripple - deal 1 damage to all enemy characters, then
            // restore 1 Health to all friendly characters.
            CardModule(53971, "ULD_272", new Power
            {
                PowerTask = ComplexTask.Create(
                    new DamageTask(1, EntityType.ENEMIES, true),
                    new HealTask(1, EntityType.FRIENDS))
            });

            // ULD_714 Penance - deal 3 damage to a target minion; lifesteal.
            CardModule(54425, "ULD_714", new Power
            {
                PowerTask = new DamageTask(3, EntityType.TARGET, true)
            }, card =>
            {
                card.SetPrintedLifesteal(true);
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
            });

            // ULD_718 Plague of Death - silence all minions, then destroy them.
            CardModule(54431, "ULD_718", new Power
            {
                PowerTask = ComplexTask.Create(
                    new SilenceTask(EntityType.ALLMINIONS),
                    new DestroyTask(EntityType.ALLMINIONS))
            });
        }
    }
}
