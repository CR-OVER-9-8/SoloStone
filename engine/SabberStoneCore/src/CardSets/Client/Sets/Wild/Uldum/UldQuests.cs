using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    internal static class UldQuests
    {
        internal const int OssirianTear = 53499;

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbf, string id, Power power, params PlayReq[] requirements)
            {
                register(dbf, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    card.Power = power;
                    if (dbf == OssirianTear) card.Tags[GameTag.CHOOSE_BOTH] = 1;
                    if (requirements.Length != 0)
                        card.SetPlayRequirements(requirements.ToDictionary(r => r, r => r == PlayReq.REQ_NUM_MINION_SLOTS ? 1 : 0));
                });
            }

            void Quest(int dbf, string id, int goal, TriggerType type, Func<IPlayable, bool> condition = null,
                TriggerSource who = TriggerSource.FRIENDLY, string suffix = "p", bool progressEffectFirst = false)
            {
                register(dbf, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    QuestDefinition.Register(new QuestDefinition(dbf, goal, QuestRewardKind.HeroPower, id + suffix,
                        progressEffectFirst: progressEffectFirst));
                    card.Power = new Power { Trigger = new Trigger(type) {
                        TriggerSource = who,
                        Condition = condition == null ? null : new SelfCondition(p => condition(p)),
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                            QuestRules.Advance((Spell)s, type == TriggerType.HEAL ? g.CurrentEventData.EventNumber : 1))
                    } };
                });
            }

            Quest(53496, "ULD_131", 4, TriggerType.TURN_END, p => p.Controller.RemainingMana > 0, progressEffectFirst: true);
            Register(OssirianTear, "ULD_131p", new Power {
                Aura = new Aura(AuraType.CONTROLLER, new Effect(GameTag.CHOOSE_BOTH, EffectOperator.ADD, 1))
            });

            Quest(53924, "ULD_155", 20, TriggerType.SUMMON);
            Register(53925, "ULD_155p", new Power { PowerTask = new AddEnchantmentTask("ULD_155e", EntityType.MINIONS) });
            Register(54622, "ULD_155e", new Power { Enchant = new Enchant(Effects.Attack_N(2)) });

            Quest(53945, "ULD_433", 10, TriggerType.AFTER_CAST, p => p.Card.AssetId != 53945, progressEffectFirst: true);
            Register(53946, "ULD_433p", new Power { PowerTask = ComplexTask.Create(
                new RandomCardTask(CardType.SPELL, CardClass.MAGE),
                new AddEnchantmentTask("ULD_433e", EntityType.STACK), new AddStackTo(EntityType.HAND)) });
            Register(54036, "ULD_433e", new Power { Enchant = new Enchant(Effects.ReduceCost(2)) });

            Quest(53907, "ULD_431", 5, TriggerType.PLAY_MINION, p => p[GameTag.REBORN] > 0);
            Register(53908, "ULD_431p", new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
            {
                if (t is Minion && !c.BoardZone.IsFull)
                    Generic.Copy(c, s, t, Zone.PLAY, preserveBoardMinionState: true,
                        initialize: copy => Generic.AddEnchantmentBlock(g, Cards.FromId("ULD_431e"), (IPlayable)s, copy));
            }) },
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_FRIENDLY_TARGET, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_NUM_MINION_SLOTS);
            Register(57806, "ULD_431e", new Power { Enchant = new Enchant(Effects.SetAttackHealth(2)) });

            Quest(54749, "ULD_724", 15, TriggerType.HEAL, p => p.Game.CurrentEventData?.EventNumber > 0,
                TriggerSource.FRIENDLY_EVENT_SOURCE);
            Register(54750, "ULD_724p", new Power { PowerTask = ComplexTask.Create(
                new HealTask(3, EntityType.TARGET), new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is Minion) new AddEnchantmentTask("ULD_724e", EntityType.TARGET).Process(g, c, s, t, stack);
                })) }, PlayReq.REQ_TARGET_TO_PLAY);
            Register(55240, "ULD_724e", new Power { Enchant = new Enchant(Effects.AttackHealth_N(3)) });

            Quest(54311, "ULD_326", 4, TriggerType.ZONE, p => p.Zone == p.Controller.HandZone &&
                CardClassRules.IsFromAnotherClass(p.Card, p.Controller.HeroClass));
            Register(54312, "ULD_326p", new Power { PowerTask = new WeaponTask("ULD_326t") });
            Register(54318, "ULD_326t", new Power { Aura = new Aura(AuraType.HERO,
                new Effect(GameTag.IMMUNE_WHILE_ATTACKING, EffectOperator.ADD, 1)) });

            Quest(54369, "ULD_291", 6, TriggerType.PLAY_CARD, p => p.Card[GameTag.BATTLECRY] > 0);
            Register(54370, "ULD_291p", new Power { PowerTask = new AddEnchantmentTask("ULD_291pe", EntityType.CONTROLLER) });
            Register(54374, "ULD_291pe", new Power {
                Aura = new Aura(AuraType.CONTROLLER, new Effect(GameTag.EXTRA_BATTLECRIES_BASE, EffectOperator.ADD, 1)),
                Trigger = new Trigger(TriggerType.TURN_END) { SingleTask = RemoveEnchantmentTask.Task }
            });

            Quest(53739, "ULD_140", 20, TriggerType.DRAW);
            Register(53740, "ULD_140p", new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
            {
                // Apply the price to the drawn card before Shatter replaces it in hand.
                using var entry = c.HandZone.DeferCardStateEntry();
                var drawn = Generic.Draw(c);
                if (drawn?.Zone == c.HandZone)
                    Generic.AddEnchantmentBlock(g, Cards.FromId("ULD_140e"), (IPlayable)s, drawn);
            }) });
            Register(54432, "ULD_140e", new Power { Enchant = new Enchant(Effects.SetCost(0)) });

            Quest(54391, "ULD_711", 5, TriggerType.AFTER_ATTACK, who: TriggerSource.HERO, suffix: "p3", progressEffectFirst: true);
            Register(54416, "ULD_711p3", new Power {
                PowerTask = new SummonTask("ULD_711t"),
                Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) => ((HeroPower)s).IsExhausted = false)
                }
            }, PlayReq.REQ_NUM_MINION_SLOTS);
            Register(54491, "ULD_711t", new Power());
        }
    }
}
