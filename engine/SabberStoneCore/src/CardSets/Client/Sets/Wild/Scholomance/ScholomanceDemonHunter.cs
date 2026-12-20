using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.EffectSystem;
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
    /// Non-Spellburst Scholomance Academy Demon Hunter cards scripted as Wild effect modules,
    /// sharing the Soul Fragment package with the Rogue and Warlock modules.
    /// </summary>
    internal static class ScholomanceDemonHunterCards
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

            // Demon Hunter
            Register(59089, "SCH_252", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                    ScholomanceRogueWarlockCards.ShuffleSoulFragments(g, c, s, 2))
            });

            Register(59092, "SCH_253", card => card.Power = new Power { PowerTask = new CustomTask(CycleOfHatred) });
            Register(60279, "SCH_253t");

            Register(59230, "SCH_276", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    Condition = new Conditions.SelfCondition(p => p.Game.CurrentEventData?.EventTarget is Minion),
                    SingleTask = new SilenceTask(EntityType.EVENT_TARGET)
                }
            });

            Register(59233, "SCH_279", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    Condition = new Conditions.SelfCondition(p => p.Game.CurrentEventData?.EventTarget is Minion),
                    SingleTask = new CustomTask(TrueaimCrescent)
                }
            });

            Register(60143, "SCH_354", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END) { SingleTask = new CustomTask(VoidSiphon) }
            });
            Register(60144, "SCH_354e", card => card.Power = new Power { Enchant = new Enchant(Effects.AttackHealth_N(-1)) });
            Register(63525, "SCH_354ea", card => card.Power = new Power { Enchant = new Enchant(Effects.Attack_N(-1)) });
            Register(63526, "SCH_354eb", card => card.Power = new Power { Enchant = new Enchant(Effects.Health_N(-1)) });
            Register(60145, "SCH_354e2", card => card.Power = new Power { Enchant = new Enchant(Effects.AttackHealth_N(1)) });
            Register(63523, "SCH_354e2a", card => card.Power = new Power { Enchant = new Enchant(Effects.Attack_N(1)) });
            Register(63524, "SCH_354e2b", card => card.Power = new Power { Enchant = new Enchant(Effects.Health_N(1)) });

            Register(60151, "SCH_355", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (ScholomanceRogueWarlockCards.DestroySoulFragment(c))
                        new DamageTask(3, EntityType.ALLMINIONS_NOSOURCE, spellDmg: true).Process(g, c, s, t, stack);
                })
            });

            Register(60153, "SCH_356", card => card.Power = new Power { PowerTask = new CustomTask(Glide) });

            Register(59606, "SCH_422", card => card.Power = new Power
            {
                PowerTask = ComplexTask.Create(
                    new IncludeTask(EntityType.DECK),
                    new FilterStackTask(new Conditions.SelfCondition(p => p.Card[GameTag.OUTCAST] > 0)),
                    new RandomTask(1, EntityType.STACK),
                    new DrawStackTask())
            });

            Register(60003, "SCH_538", card => card.Power = new Power
            {
                Aura = new MultiAura(
                    new Aura(AuraType.BOARD_EXCEPT_SOURCE, new Effect(GameTag.IMMUNE_WHILE_ATTACKING, EffectOperator.ADD, 1)),
                    new Aura(AuraType.HERO, new Effect(GameTag.IMMUNE_WHILE_ATTACKING, EffectOperator.ADD, 1)))
            });
            Register(60358, "SCH_538e", card => card.Power = new Power
            {
                Enchant = new Enchant(new Effect(GameTag.IMMUNE_WHILE_ATTACKING, EffectOperator.ADD, 1))
            });

            // The Outcast gate is a top-level recipe step: a human player only gets the interactive
            // pick when the Outcast is active, and the answer resumes the same registered frame.
            Register(59395, "SCH_603", card => card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("wild/SCH_603/v1",
                    new ConditionTask(EntityType.SOURCE,
                        new Conditions.SelfCondition(p => OutcastRules.PlayedFromEdge(p))),
                    new FlagTask(false, EffectContext.Task(_ => TaskState.STOP)),
                    new DiscoverThenContinueTask(DiscoverEntitySource.EnemyHand, count: 3),
                    new CustomTask(ShuffleChosenIntoOpponentDeck))
            });

            Register(59720, "SCH_618", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DEATH)
                {
                    TriggerActivation = TriggerActivation.HAND,
                    TriggerSource = TriggerSource.MINIONS,
                    SingleTask = new AddEnchantmentTask("SCH_618e", EntityType.SOURCE)
                }
            });
            Register(60357, "SCH_618e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(1))
            });

            Register(59732, "SCH_704", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (ScholomanceRogueWarlockCards.DestroySoulFragment(c))
                        new AddEnchantmentTask("SCH_704e", EntityType.HERO).Process(g, c, s, t, stack);
                })
            });
            Register(59734, "SCH_704e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.Attack_N(5)) { IsOneTurnEffect = true }
            });

            Register(59753, "SCH_705", card => card.Power = new Power
            {
                PowerTask = ComplexTask.Create(
                    new ConditionTask(EntityType.SOURCE,
                        new Conditions.SelfCondition(p => OutcastRules.PlayedFromEdge(p))),
                    new FlagTask(true, new SummonTask("SCH_705t", 2)))
            });
            Register(59754, "SCH_705t");
        }

        // Cycle of Hatred: one damage wave over the minions that were on the boards when it resolved,
        // then a Spirit for each of them that the wave itself killed, limited by the board space.
        // The count happens right after the wave, before any kill trigger or death processing:
        // only minions the wave's damage itself brought to 0 Health count, so an external destroy
        // riding on the same damage (e.g. Acidmaw) never spawns a Spirit.
        private static void CycleOfHatred(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var struck = c.BoardZone.Interactable
                .Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => !m.IsDead && !m.ToBeDestroyed)
                .ToArray();
            new DamageTask(3, EntityType.ALLMINIONS, spellDmg: true).Process(g, c, s, t, stack);
            int killed = struck.Count(m => m.Health <= 0);
            g.DeathProcessingAndAuraUpdate();
            for (int i = 0; i < killed; i++)
            {
                if (c.BoardZone.IsFull) return;
                new SummonTask("SCH_253t").Process(g, c, s, t, stack);
            }
        }

        // Trueaim Crescent: after the hero attacks a minion, every friendly interactable minion that
        // was on the board joins in, in OrderOfPlay (not board position), including 0-Attack minions —
        // until the defender dies or leaves play. Each swing rechecks both ends.
        private static void TrueaimCrescent(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(g.CurrentEventData?.EventTarget is Minion defender)) return;
            var attackers = c.BoardZone.Interactable.OrderBy(m => m.OrderOfPlay).ToArray();
            foreach (var attacker in attackers)
            {
                if (defender.Zone != c.Opponent.BoardZone || defender.IsDead || defender.ToBeDestroyed) break;
                if (attacker.Zone != c.BoardZone || attacker.IsDead || attacker.ToBeDestroyed || attacker.Untouchable) continue;
                if (Generic.AttackBlock(attacker.Controller, attacker, defender, true, false))
                    attacker.Controller.NumOptionsPlayedThisTurn--;
            }
        }

        // Ancient Void Hound: each enemy interactable minion gives up 1 Attack (when it has any)
        // and 1 Health permanently, and the Hound keeps what it took.
        private static void VoidSiphon(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var source = (IPlayable)s;
            foreach (var minion in c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead && !m.ToBeDestroyed).ToArray())
            {
                bool withAttack = minion.AttackDamage > 0;
                Generic.AddEnchantmentBlock(g, Cards.FromId(withAttack ? "SCH_354e" : "SCH_354eb"), source, minion);
                Generic.AddEnchantmentBlock(g, Cards.FromId(withAttack ? "SCH_354e2" : "SCH_354e2b"), source, source);
                // No damage is dealt, so a victim left at 0 Health is marked here.
                HealthLossRules.MarkIfDepleted(minion);
            }
            g.DeathProcessingAndAuraUpdate();
        }

        // Glide: the hand goes back into the deck and four cards are drawn; the Outcast half
        // makes the opponent do the same.
        private static void Glide(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            RedrawHand(g, c, (IPlayable)s, t, stack);
            if (OutcastRules.PlayedFromEdge((IPlayable)s)) RedrawHand(g, c.Opponent, (IPlayable)s, t, stack);
        }

        private static void RedrawHand(Game g, Controller c, IPlayable s, IPlayable t, TaskStack stack)
        {
            using (c.HandZone.BeginCardStateMutation())
            {
                foreach (var playable in c.HandZone.GetAll().ToArray())
                {
                    var removed = c.HandZone.Remove(playable);
                    // A hand-to-deck move is a fresh entry: handbuffs and other play-state wash off
                    // (MoveToDeck precedent), and a full deck sends the card to the graveyard.
                    removed.Reset();
                    if (!Generic.ShuffleIntoDeck(c, s, removed))
                        c.GraveyardZone.Add(removed);
                }
            }
            // The whole deck is re-randomized, so an existing order (Lorekeeper Polkelt) is broken.
            c.DeckZone.Shuffle();
            new DrawTask(4).Process(g, c, s, t, stack);
        }

        // Star Student Stelina: the picked opponent hand card (the Discover resolve delivers the real
        // hand entity) is shuffled into their deck as a fresh entry — handbuffs wash off; a full deck
        // sends it to the graveyard instead.
        private static void ShuffleChosenIntoOpponentDeck(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var chosen = stack.Playables?.LastOrDefault();
            if (chosen == null || chosen.Zone != c.Opponent.HandZone) return;
            var moved = c.Opponent.HandZone.Remove(chosen);
            moved.Reset();
            if (!Generic.ShuffleIntoDeck(c.Opponent, (IPlayable)s, moved))
                c.Opponent.GraveyardZone.Add(moved);
        }
    }
}
