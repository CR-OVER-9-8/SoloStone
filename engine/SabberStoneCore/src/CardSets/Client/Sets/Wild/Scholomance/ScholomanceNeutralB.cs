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
    /// <summary>Scholomance Academy Neutral/Dual-Class (set 1443), Wild. Clean-room scripts from the card text.</summary>
    internal static class ScholomanceNeutralBCards
    {
        internal static readonly string[] CollectibleIds = new[] {
            "SCH_352", "SCH_425", "SCH_428", "SCH_509", "SCH_521",
            "SCH_522", "SCH_530", "SCH_537", "SCH_605", "SCH_623", "SCH_707",
            "SCH_708", "SCH_709", "SCH_710", "SCH_711", "SCH_713",
            "SCH_714", "SCH_717"
        };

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

            void TargetMinion(Card card, params PlayReq[] extra)
            {
                var requirements = new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                };
                foreach (PlayReq requirement in extra) requirements.Add(requirement, 0);
                card.SetPlayRequirements(requirements);
            }

            // Potion of Illusion: Add 1/1 copies of your minions to your hand. They cost (1).
            // Copies keep board order; the 1/1 stats come from the enchantment, the cost from the copy itself.
            Register(59621, "SCH_352", card => card.Power = new Power {
                PowerTask = new CustomTask((Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => {
                    Card oneOne = Cards.FromId("SCH_352e");
                    foreach (Minion minion in c.BoardZone.Interactable)
                    {
                        if (c.HandZone.IsFull) break;
                        Generic.Copy(in c, in s, minion, Zone.HAND, deathrattle: false, copy => {
                            ((Minion)copy).Damage = 0;
                            Generic.AddEnchantmentBlock(g, oneOne, (IPlayable)s, copy);
                            copy.Cost = 1;
                        });
                    }
                })
            });
            Register(59846, "SCH_352e", card => card.Power = new Power {
                Enchant = new Enchant(Effects.SetAttackHealth(1))
            });

            // Doctor Krastinov: Rush. Whenever this attacks, give your weapon +1/+1.
            Register(59690, "SCH_425", card => card.Power = new Power {
                Trigger = new Trigger(TriggerType.ATTACK) {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new AddEnchantmentTask("SCH_425e", EntityType.WEAPON)
                }
            });
            Register(62279, "SCH_425e", card => card.Power = new Power {
                Enchant = new Enchant(Effects.Attack_N(1), new Effect(GameTag.DURABILITY, EffectOperator.ADD, 1))
            });

            // Lorekeeper Polkelt: Battlecry: Reorder your deck from the highest Cost card to the lowest Cost card.
            // Draw takes the last entry, so ascending order leaves the highest Cost on top; equal-cost ties
            // are randomized once up front. SetEntity reorders in place without zone-trigger churn.
            Register(60278, "SCH_428", card => card.Power = new Power {
                PowerTask = new CustomTask((Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => {
                    List<IPlayable> deck = c.DeckZone.ToList();
                    if (deck.Count < 2) return;
                    if (deck.GroupBy(playable => playable.Cost).Any(group => group.Count() > 1))
                    {
                        deck.Shuffle(g.Random);
                        g.OnRandomHappened(true);
                    }
                    IPlayable[] ordered = deck.OrderBy(playable => playable.Cost).ToArray();
                    for (int i = 0; i < ordered.Length; i++) c.DeckZone.SetEntity(i, ordered[i]);
                })
            });

            // Brain Freeze: Freeze a minion. Combo: Also deal 3 damage to it.
            Register(59207, "SCH_509", card => {
                TargetMinion(card);
                ISimpleTask freeze = ComplexTask.Freeze(EntityType.TARGET);
                card.Power = new Power {
                    PowerTask = freeze,
                    ComboTask = ComplexTask.Create(freeze, new DamageTask(3, EntityType.TARGET, spellDmg: true))
                };
            });

            // Coerce: Destroy a damaged minion. Combo: Destroy any minion.
            // The engine's play requirements carry no damaged-unless-combo rule, so the targeting predicate
            // unlocks undamaged minions once a card was played earlier this turn.
            Register(59402, "SCH_521", card => {
                TargetMinion(card);
                card.SourceTargetingPredicate = (IPlayable source, ICharacter victim) =>
                    source.Controller.IsComboActive || victim.Damage > 0;
                card.Power = new Power {
                    PowerTask = new DestroyTask(EntityType.TARGET),
                    ComboTask = new DestroyTask(EntityType.TARGET)
                };
            });

            // Steeldancer: Battlecry: Summon a random minion with Cost equal to your weapon's Attack.
            // No weapon (or a full board) leaves the Battlecry a no-op.
            Register(59403, "SCH_522", card => card.Power = new Power {
                PowerTask = new CustomTask((Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => {
                    if (c.BoardZone.IsFull || c.Hero.Weapon == null) return;
                    int attack = c.Hero.Weapon.AttackDamage;
                    ComplexTask.SummonRandomMinion(GameTag.COST, attack).Process(in g, in c, in s, in t, in stack);
                })
            });

            // Sorcerous Substitute: Battlecry: If you have Spell Damage, summon a copy of this.
            Register(59576, "SCH_530", card => card.Power = new Power {
                PowerTask = ComplexTask.Conditional(
                    new SelfCondition(playable => playable.Controller.CurrentSpellPower > 0),
                    new SummonCopyTask(EntityType.SOURCE))
            });

            // Trick Totem: At the end of your turn, cast a random spell that costs (3) or less.
            Register(59703, "SCH_537", card => card.Power = new Power {
                Trigger = new Trigger(TriggerType.TURN_END) {
                    SingleTask = new CustomTask((Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => {
                        new CastRandomSpellTask(candidate => !candidate.IsQuest && candidate.Cost <= 3)
                            .Process(in g, in c, in s, in t, in stack);
                    })
                }
            });

            // Cutting Class: Draw 2 cards. Costs (1) less per Attack of your weapon.
            Register(60023, "SCH_623", card => card.Power = new Power {
                PowerTask = new DrawTask(2),
                Aura = new AdaptiveCostEffect(playable => playable.Controller.Hero.Weapon?.AttackDamage ?? 0)
            });

            // Fishy Flyer: Rush. Deathrattle: Add a 4/3 Ghost with Rush to your hand.
            Register(59911, "SCH_707", card => card.Power = new Power {
                DeathrattleTask = new AddCardTo("SCH_707t", EntityType.HAND)
            });
            Register(59912, "SCH_707t");

            // Sneaky Delinquent: Stealth. Deathrattle: Add a 3/1 Ghost with Stealth to your hand.
            Register(59914, "SCH_708", card => card.Power = new Power {
                DeathrattleTask = new AddCardTo("SCH_708t", EntityType.HAND)
            });
            Register(59915, "SCH_708t");

            // Smug Senior: Taunt. Deathrattle: Add a 5/7 Ghost with Taunt to your hand.
            Register(59916, "SCH_709", card => card.Power = new Power {
                DeathrattleTask = new AddCardTo("SCH_709t", EntityType.HAND)
            });
            Register(59917, "SCH_709t");

            // Ogremancer: Whenever your opponent casts a spell, summon a 2/2 Skeleton with Taunt.
            Register(59918, "SCH_710", card => card.Power = new Power {
                Trigger = new Trigger(TriggerType.CAST_SPELL) {
                    TriggerSource = TriggerSource.ENEMY,
                    SingleTask = new SummonTask("SCH_710t")
                }
            });
            Register(59919, "SCH_710t");

            // Plagued Protodrake: Deathrattle: Summon a random 7-Cost minion.
            Register(59948, "SCH_711", card => card.Power = new Power {
                DeathrattleTask = ComplexTask.SummonRandomMinion(GameTag.COST, 7)
            });

            // Cult Neophyte: Battlecry: Your opponent's spells cost (1) more next turn.
            // The spell tax and its turn-end expiry live in the shared CORE module (SCH_713e).
            Register(60043, "SCH_713", Sets.CultNeophyte.Configure);

            // Educated Elekk: Whenever a spell is played, this minion remembers it.
            // Deathrattle: Shuffle the spells into your deck.
            // Remembered spell definitions live in PayloadRules (key 1, Copy | Silence): they survive
            // Minion.Reset() when Elekk enters GRAVEYARD, copy when Elekk is copied, clear on Silence,
            // work identically for Feign Death / Play Dead (ActivateDeathrattleTask), and remain
            // deterministic when Game.History == false.
            Register(60090, "SCH_714", card => card.Power = new Power {
                Trigger = new Trigger(TriggerType.PLAY_CARD) {
                    TriggerSource = TriggerSource.ALL,
                    Condition = SelfCondition.IsSpell,
                    SingleTask = new CustomTask((Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => {
                        if (t is Spell) PayloadRules.StoreCard(s, 1, t.Card);
                    })
                },
                DeathrattleTask = new CustomTask((Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => {
                    if (s is not Minion elekk) return;
                    foreach (IPlayable entry in PayloadRules.Entries(elekk, 1))
                        Generic.ShuffleIntoDeck(c, s, Entity.FromCard(c, entry.Card));
                })
            });
            Register(62299, "SCH_714e", card => card.Power = new Power());

            // Keymaster Alabaster: Whenever your opponent draws a card, add a copy to your hand that costs (1).
            // The draw trigger and the cost-(1) hand copy live in the shared CORE module.
            Register(61174, "SCH_717", Sets.KeymasterAlabaster.Configure);

            // Lake Thresher: Also damages the minions next to whomever this attacks.
            // The cleave pairing is the shared CORE module.
            Register(59452, "SCH_605", Sets.LakeThresher.Configure);
        }
    }
}
