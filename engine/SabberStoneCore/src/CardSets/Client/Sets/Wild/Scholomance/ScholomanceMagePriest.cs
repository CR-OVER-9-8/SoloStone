using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// Non-Spellburst Scholomance Academy Mage and Priest cards scripted as Wild effect modules.
    /// </summary>
    internal static class ScholomanceMagePriestCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null)
            {
                register(dbfId, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }

            // Mage
            Register(59013, "SCH_310"); // Lab Partner: Spell Damage +1 comes from the card's own tags.

            Register(59540, "SCH_348", card =>
            {
                card.SetPlayRequirements(new System.Collections.Generic.Dictionary<PlayReq, int>
                {
                    [PlayReq.REQ_TARGET_TO_PLAY] = 0,
                    [PlayReq.REQ_MINION_TARGET] = 0
                });
                card.Power = new Power { PowerTask = new CustomTask(Combustion) };
            });

            Register(59639, "SCH_353", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                    new DrawTask(1 + SpellDamageRules.Bonus((IPlayable)s)).Process(g, c, s, t, stack))
            });

            Register(58770, "SCH_400", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new AddEnchantmentTask("SCH_400e2", EntityType.SOURCE)
                }
            });
            Register(61093, "SCH_400e2", card => card.Power = new Power
            {
                Enchant = new Enchant(new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 1))
            });

            // Priest
            Register(59623, "SCH_126", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(ReplaceWithFailedStudent)
                }
            });
            Register(61092, "SCH_126t");

            Register(59572, "SCH_136", card =>
            {
                card.SetPlayRequirements(new System.Collections.Generic.Dictionary<PlayReq, int>
                {
                    [PlayReq.REQ_TARGET_TO_PLAY] = 0,
                    [PlayReq.REQ_MINION_TARGET] = 0
                });
                card.Power = new Power
                {
                    PowerTask = ComplexTask.Create(
                        new AddEnchantmentTask("SCH_136e", EntityType.TARGET),
                        new AddEnchantmentTask("SCH_136e2", EntityType.TARGET))
                };
            });
            Register(59573, "SCH_136e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(2))
            });
            Register(60986, "SCH_136e2", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    EitherTurn = true,
                    SingleTask = new CustomTask(RestoreFeastHealth)
                }
            });

            Register(59579, "SCH_137");

            Register(59585, "SCH_140", card =>
            {
                card.ConsumesHistory = true;
                card.Power = new Power
                {
                    Aura = new AdaptiveCostEffect(p => OwnTurnHeroHealthChanges(p.Controller))
                };
            });

            Register(59643, "SCH_159", card => card.Power = new Power { PowerTask = new CustomTask(BorrowOpponentHand) });
            Register(59644, "SCH_159e", card =>
            {
                EscrowRules.RegisterReturn(card, UnwindIlluciaBatch);
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_END) { SingleTask = new CustomTask(HandBorrowEnds) }
                };
            });
            Register(79991, "SCH_159e2", card =>
            {
                EscrowRules.Mark(card); // pure bookkeeping: batch id + restore order, even with History off
                card.Power = new Power();
            });

            Register(58974, "SCH_233", card => card.Power = new Power
            {
                // The discount enchantment is attached after the Discover resolves: attachments made
                // during the play itself would be cleaned up when the play commits.
                PowerTask = new DiscoverTask(DiscoverType.DRAGON,
                    new AddEnchantmentTask("SCH_233e", EntityType.CONTROLLER))
            });
            Register(60188, "SCH_233e", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1))
                {
                    Condition = new Conditions.SelfCondition(p => p.Card.IsRace(Race.DRAGON))
                },
                Trigger = new Trigger(TriggerType.PLAY_CARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new Conditions.SelfCondition(p => p.Card.IsRace(Race.DRAGON)),
                    SingleTask = RemoveEnchantmentTask.Task
                }
            });

            Register(59221, "SCH_512", card =>
            {
                // Delegate to the CORE configuration so Wild and CORE behave identically, including
                // the Herald Soldier tier preservation (#192).
                Initiation.Configure(card);
            });

            Register(59222, "SCH_513", card =>
            {
                card.ConsumesHistory = true;
                card.SetPlayRequirements(new System.Collections.Generic.Dictionary<PlayReq, int>
                {
                    [PlayReq.REQ_TARGET_IF_AVAILABLE] = 0,
                    [PlayReq.REQ_MINION_TARGET] = 0
                });
                // Only asks for a minion target on turns the player's hero Health changed; on
                // other turns it plays cleanly as an untargeted Battlecry.
                card.TargetingAvailabilityPredicate = (c, _) => HeroHealthChangedThisTurn(c);
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion && HeroHealthChangedThisTurn(s.Controller))
                            new DestroyTask(EntityType.TARGET).Process(g, c, s, t, stack);
                    })
                };
            });
        }

        // Combustion: deal 4 (+ Spell Damage) to a minion; whatever damage overkills its pre-damage
        // Health is carried to both of its neighbors. A Divine Shield pops and blocks the primary
        // damage, but the excess over the target's Health still splashes; an Immune target carries nothing.
        private static void Combustion(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion victim)) return;
            var source = (IPlayable)s;
            int amount = SpellDamageRules.Amount(source, 4);
            bool immune = victim.IsImmune;
            int healthBefore = victim.Health;
            var neighbors = victim.Controller.BoardZone.Interactable
                .Where(m => m != victim && Math.Abs(m.ZonePosition - victim.ZonePosition) == 1).ToArray();
            Generic.DamageCharFunc(source, victim, amount, false);
            int excess = immune ? 0 : Math.Max(0, amount - healthBefore);
            if (excess <= 0) return;
            foreach (var neighbor in neighbors)
                Generic.DamageCharFunc(source, neighbor, excess, false);
        }

        // Disciplinarian Gandling: the played minion (Gandling itself included) is destroyed and a
        // 4/4 Failed Student takes its place. Dormant or otherwise Untouchable minions are left alone.
        private static void ReplaceWithFailedStudent(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion played) || played.Zone?.Type != Zone.PLAY) return;
            if (played.Untouchable) return; // covers Dormant (Untouchable => Card.Untouchable || IsDormant)
            played.Destroy();
            g.DeathProcessingAndAuraUpdate();
            if (c.BoardZone.IsFull) return;
            new SummonTask("SCH_126t").Process(g, c, s, t, stack);
        }

        // Power Word: Feast's end-of-turn part: restore the buffed minion to full Health; the +2/+2 stays.
        private static void RestoreFeastHealth(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(((Enchantment)s).Target is Minion minion) || minion.Zone?.Type != Zone.PLAY) return;
            new HealFullTask(EntityType.TARGET).Process(g, c, s, minion, stack);
            ((Enchantment)s).Remove();
        }

        // Flesh Giant: costs (1) less for each time its owner's hero Health changed on that owner's turns.
        // Health paid for costs does not count.
        private static int OwnTurnHeroHealthChanges(Controller controller)
        {
            var history = controller.Game.HistoryFacts.Query;
            return history.HealthChanges().Count(f => f.ControllerId == controller.Id
                && f.ActiveControllerId == controller.Id
                && f.Reason != HistoryHealthChangeReason.Payment);
        }

        // Mindrender Illucia: the real hand is escrowed (each card marked with the cast's batch id
        // and restore order) and a copy of the opponent's hand is borrowed until the end of the turn.
        private static void BorrowOpponentHand(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var source = (IPlayable)s;
            int batch = EscrowRules.NewBatch(c, Cards.FromId("SCH_159e"), source);
            if (batch == 0) return;
            var originals = c.HandZone.ToArray();
            using var mutation = c.HandZone.BeginCardStateMutation();
            for (int i = 0; i < originals.Length; i++)
            {
                Generic.AddEnchantmentBlock(g, Cards.FromId("SCH_159e2"), source,
                    originals[i], num1: batch, num2: i);
                c.SetasideZone.Add(c.HandZone.DetachForEscrow(originals[i]));
            }
            foreach (var theirs in c.Opponent.HandZone.ToArray())
            {
                if (c.HandZone.IsFull) break;
                Generic.Copy(c, source, theirs, Zone.HAND);
            }
        }

        // The borrowed cards are destroyed and the escrowed originals return in their old order.
        // Each cast arms its own return marker; the batches unwind newest-first (LIFO), and every
        // marker fires at most once, so a doubled end-of-turn trigger never wipes the restored hand.
        private static void HandBorrowEnds(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) =>
            EscrowRules.UnwindNewestFirst(g, c, (Enchantment)s);

        private static void UnwindIlluciaBatch(Game g, Controller c, Enchantment exit)
        {
            foreach (var borrowed in c.HandZone.ToArray())
                c.GraveyardZone.Add(c.HandZone.Remove(borrowed));
            foreach (var pair in EscrowRules.Batch(c, Cards.FromId("SCH_159e2"), exit.Id))
            {
                pair.Mark.Remove();
                if (c.HandZone.IsFull) continue;
                Generic.AddHandPhase(c, c.SetasideZone.Remove(pair.Playable));
            }
        }

        private static bool HeroHealthChangedThisTurn(Controller controller)
        {
            var history = controller.Game.HistoryFacts.Query;
            return history.HeroHealthChanged(controller.Id, history.ThisTurn);
        }
    }
}
