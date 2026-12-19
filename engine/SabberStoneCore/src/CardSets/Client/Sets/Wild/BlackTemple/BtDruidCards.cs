using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild.BlackTemple
{
    /// <summary>
    /// Ashes of Outland (BT) Druid cards for Wild Wave 7 (the non-legendary prints; the legendaries land
    /// with a later phase). Ironbark and Bogbeam fold their seven-crystal discount into one adaptive cost
    /// aura so the hand price and the powered-up glow agree; Germination rides the shared summon-copy task
    /// and enchants the summoned copy through the task stack.
    /// </summary>
    internal static class BtDruidCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null)
            {
                register(dbfId, id, card => {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }

            // Imprisoned Satyr — Dormant for 2 turns; when this awakens, reduce the Cost of a random minion in your hand by (5).
            Register(56676, "BT_127", card => card.Dormant = new DormantDefinition(2, null, onAwaken: new CustomTask(DiscountRandomHandMinion)));
            Register(58993, "BT_127e", card => BlackTempleCards.ConfigureEnchant(card, Effects.ReduceCost(5)));

            // Fungal Fortunes — Draw 3 cards. Discard any minions drawn.
            Register(56677, "BT_128", card => card.Power = new Power { PowerTask = new CustomTask(DrawAndDiscardMinions) });

            // Germination — Summon a copy of a friendly minion. Give the copy Taunt.
            Register(56678, "BT_129", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 },
                    { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_NUM_MINION_SLOTS, 1 }
                });
                card.Power = new Power { PowerTask = ComplexTask.Create(
                    new SummonCopyTask(EntityType.TARGET, addToStack: true),
                    new AddEnchantmentTask("BT_129e", EntityType.STACK)) };
            });
            Register(56679, "BT_129e", card => BlackTempleCards.ConfigureEnchant(card, Effects.TauntEff));

            // Overgrowth — Gain two empty Mana Crystals (Excess Mana at the cap, like Wild Growth).
            Register(56680, "BT_130", card => card.Power = new Power {
                PowerTask = ComplexTask.Create(ComplexTask.ExcessManaCheck, new ManaCrystalEmptyTask(2))
            });

            // Ironbark — Give a minion +1/+3 and Taunt. Costs (0) if you have at least 7 Mana Crystals.
            Register(56684, "BT_132", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.PoweredUpWhen(HasSevenMana);
                card.Power = new Power {
                    PowerTask = new AddEnchantmentTask("BT_132e", EntityType.TARGET),
                    Aura = new AdaptiveCostEffect(p => p.Controller.BaseMana >= 7 ? p.Card.Cost : 0)
                };
            });
            Register(57976, "BT_132e", card => BlackTempleCards.ConfigureEnchant(card, false,
                Effects.Attack_N(1), Effects.Health_N(3), Effects.TauntEff));

            // Marsh Hydra — Rush; after this attacks, add a random 8-Cost minion to your hand.
            Register(56685, "BT_133", card => card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                TriggerSource = TriggerSource.SELF,
                SingleTask = new CustomTask((g, c, s, t, stack) => {
                    var pool = Cards.RandomPool(g, PoolDestination.Hand, s, c);
                    if (!pool.TryMinionsOfCost(8, out var bucket)) return;
                    var choices = pool.WithoutSource(bucket, s);
                    if (choices.Count == 0) return;
                    var reward = Entity.FromCard(c, choices.Choose(g.Random));
                    g.OnRandomHappened(true);
                    reward[GameTag.DISPLAYED_CREATOR] = s.Id;
                    Generic.AddHandPhase.Invoke(c, reward);
                })
            } });

            // Bogbeam — Deal 3 damage to a minion. Costs (0) if you have at least 7 Mana Crystals.
            Register(56686, "BT_134", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.PoweredUpWhen(HasSevenMana);
                card.Power = new Power {
                    PowerTask = new DamageTask(3, EntityType.TARGET, spellDmg: true),
                    Aura = new AdaptiveCostEffect(p => p.Controller.BaseMana >= 7 ? p.Card.Cost : 0)
                };
            });

            // Glowfly Swarm — Summon a 2/2 Glowfly for each spell in your hand (the spell itself has left hand).
            Register(56687, "BT_135", card => BlackTempleCards.ConfigureSummonSpell(card, new CustomTask((g, c, s, t, stack) => {
                int glowflies = c.HandZone.Count(e => e is Spell);
                if (glowflies > 0)
                    new SummonTask("BT_135t", glowflies).Process(g, c, s, t, stack);
            })));
            Register(56688, "BT_135t");
        }

        // Imprisoned Satyr's awakening: one random minion card in hand takes the (5) discount.
        private static void DiscountRandomHandMinion(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var minions = c.HandZone.OfType<Minion>().ToArray();
            if (minions.Length == 0) return;
            var chosen = minions.Length == 1 ? minions[0] : minions[game.Random.Next(minions.Length)];
            if (minions.Length > 1) game.OnRandomHappened(true);
            Generic.AddEnchantmentBlock(game, Cards.FromId("BT_127e"), (IPlayable)source, chosen);
        }

        // Fungal Fortunes draws one card at a time so every drawn minion is discarded as it arrives.
        private static void DrawAndDiscardMinions(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            for (int i = 0; i < 3; i++)
            {
                IPlayable drawn = Generic.Draw(c);
                if (drawn == null)
                {
                    if (game.State == State.COMPLETE) break;
                    continue;
                }
                if (drawn is Minion && drawn.Zone == c.HandZone)
                    Generic.DiscardBlock.Invoke(c, drawn);
            }
        }

        // Ironbark/Bogbeam powered-up glow: at least seven Mana Crystals (named recipe — lambdas throw at startup).
        private static bool HasSevenMana(IPlayable source) => source.Controller.BaseMana >= 7;
    }
}