using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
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
    /// <summary>Scholomance Academy Paladin (set 1443), Wild. Clean-room scripts from the card text.</summary>
    internal static class ScholomancePaladinCards
    {
        internal static readonly string[] CollectibleIds = new[] {
            "SCH_135", "SCH_138", "SCH_139", "SCH_149", "SCH_247",
            "SCH_250", "SCH_302", "SCH_524", "SCH_526", "SCH_533", "SCH_712"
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

            // Turalyon, the Tenured: Rush. Whenever this attacks a minion, set the defender's Attack and Health to 3.
            // TriggerType.ATTACK is dispatched on attack declaration, before combat damage.
            Register(59569, "SCH_135", card => card.Power = new Power {
                Trigger = new Trigger(TriggerType.ATTACK) {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => {
                        if (g.CurrentEventData?.EventTarget is Minion defender)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("SCH_135e"), (IPlayable)s, defender);
                    })
                }
            });
            Register(59900, "SCH_135e", card => card.Power = new Power {
                Enchant = new Enchant(Effects.SetAttackHealth(3))
            });

            // Blessing of Authority: Give a minion +8/+8. It can't attack heroes this turn.
            Register(59583, "SCH_138", card => {
                TargetMinion(card);
                card.Power = new Power { PowerTask = ComplexTask.Create(
                    new AddEnchantmentTask("SCH_138e", EntityType.TARGET),
                    new AddEnchantmentTask("SCH_138e2", EntityType.TARGET)) };
            });
            Register(59901, "SCH_138e", card => card.Power = new Power {
                Enchant = new Enchant(Effects.AttackHealth_N(8))
            });
            Register(60248, "SCH_138e2", card => card.Power = new Power {
                Enchant = new Enchant(new Effect(GameTag.CANNOT_ATTACK_HEROES, EffectOperator.SET, 1)) {
                    IsOneTurnEffect = true
                }
            });

            // Devout Pupil: Divine Shield, Taunt. Costs (1) less for each spell you've cast on friendly characters this game.
            Register(59584, "SCH_139", card => {
                card.ConsumesHistory = true;
                card.Power = new Power { Aura = new AdaptiveCostEffect(SpellsCastOnFriendlyCharacters) };
            });

            // Argent Braggart: Battlecry: Set this minion's Attack and Health to the highest in the battlefield.
            // The Braggart itself counts: a handbuffed 3/3 beside a 1/1 stays 3/3 instead of shrinking to 1/1.
            Register(59616, "SCH_149", card => card.Power = new Power {
                PowerTask = new CustomTask((Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => {
                    Minion[] board = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable).ToArray();
                    int attack = board.Max(m => m.AttackDamage);
                    int health = board.Max(m => m.Health);
                    Generic.AddEnchantmentBlock(g, Cards.FromId("SCH_149e"), (IPlayable)s, (IPlayable)s, attack, health);
                })
            });
            Register(59903, "SCH_149e", card => card.Power = new Power {
                Enchant = new Enchant(Effects.SetAttackHealth(0)) { UseScriptTag = true }
            });

            // First Day of School: Add 2 random 1-Cost minions to your hand.
            Register(59038, "SCH_247", card => card.Power = new Power {
                PowerTask = new CustomTask((Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => {
                    Card[] candidates = Cards.RandomPool(g, PoolDestination.Hand, (IPlayable)s).All
                        .Where(card => card.Type == CardType.MINION && card.Cost == 1).ToArray();
                    if (candidates.Length == 0) return;
                    for (int i = 0; i < 2 && !c.HandZone.IsFull; i++)
                    {
                        g.OnRandomHappened(true);
                        Generic.DrawCard(c, candidates.Choose(g.Random));
                    }
                })
            });

            // Wave of Apathy: Set the Attack of all enemy minions to 1 until your next turn.
            // Store the applied base-Attack delta (biased positive in TAG_SCRIPT_DATA_NUM_1) so expiry
            // undoes only Wave's layer — preserving prior/later Attack buffs, Crystal Core SET auras,
            // 0-Attack restoration, history-less/CloneExact/SaveSnapshot, and copies of debuffed minions.
            const int WaveDeltaBias = 10000;
            Register(59083, "SCH_250", card => card.Power = new Power {
                PowerTask = new CustomTask((Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => {
                    Card waveEnch = Cards.FromId("SCH_250e");
                    foreach (Minion m in c.Opponent.BoardZone.Interactable.ToArray())
                    {
                        int baseAtk = m._modifiedATK ?? m.Card.ATK;
                        int setAuraAtk = 0;
                        foreach (IAura aura in g.Auras)
                            if (aura is Aura a) setAuraAtk += a.SetAuraContribution(m.Id, GameTag.ATK);
                        int delta = 1 - (baseAtk + setAuraAtk);
                        m._modifiedATK = AttributeArithmetic.Apply(baseAtk, EffectOperator.ADD, delta);
                        if (g.History)
                            g.PowerHistory.Add(PowerHistoryBuilder.TagChange(m.Id, GameTag.ATK, m[GameTag.ATK]));
                        Generic.AddEnchantmentBlock(g, waveEnch, (IPlayable)s, m, num1: delta + WaveDeltaBias);
                    }
                })
            });
            Register(59084, "SCH_250e", card => card.Power = new Power {
                Trigger = Trigger.WithPreservedControllerOnCopy(new Trigger(TriggerType.TURN_START) {
                    SingleTask = new CustomTask((Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => {
                        if (s is not Enchantment e) return;
                        int delta = e.ScriptTag1 - WaveDeltaBias;
                        if (e.Target is Character ch && ch._modifiedATK.HasValue)
                        {
                            ch._modifiedATK = AttributeArithmetic.Apply(ch._modifiedATK.Value, EffectOperator.SUB, delta);
                            if (g.History)
                                g.PowerHistory.Add(PowerHistoryBuilder.TagChange(ch.Id, GameTag.ATK, ch[GameTag.ATK]));
                        }
                        e.Remove();
                    })
                })
            });

            // Gift of Luminance: Give a minion Divine Shield, then summon a 1/1 copy of it.
            Register(58791, "SCH_302", card => {
                TargetMinion(card);
                card.Power = new Power {
                    PowerTask = new CustomTask((Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => {
                        if (t is not Minion minion) return;
                        minion.HasDivineShield = true;
                        if (c.BoardZone.IsFull) return;
                        Generic.Copy(c, s, minion, Zone.PLAY, deathrattle: false, copy => {
                            ((Minion)copy).Damage = 0;
                            Generic.AddEnchantmentBlock(g, Cards.FromId("SCH_302e"), (IPlayable)s, copy);
                        }, preserveBoardMinionState: true);
                    })
                };
            });
            Register(59904, "SCH_302e", card => card.Power = new Power {
                Enchant = new Enchant(Effects.SetAttackHealth(1))
            });

            // Shield of Honor: Give a damaged minion +3 Attack and Divine Shield.
            Register(59409, "SCH_524", card => {
                TargetMinion(card, PlayReq.REQ_DAMAGED_TARGET);
                card.Power = new Power { PowerTask = new AddEnchantmentTask("SCH_524e", EntityType.TARGET) };
            });
            Register(61083, "SCH_524e", card => card.Power = new Power {
                Enchant = new Enchant(Effects.Attack_N(3), new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1))
            });

            // Lord Barov: Battlecry: Set the Health of all other minions to 1. Deathrattle: Deal 1 damage to all minions.
            Register(59411, "SCH_526", card => card.Power = new Power {
                PowerTask = new CustomTask((Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => {
                    var peasant = Cards.FromId("SCH_526e");
                    foreach (Minion minion in c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable))
                        if (minion != s)
                            Generic.AddEnchantmentBlock(g, peasant, (IPlayable)s, minion);
                }),
                DeathrattleTask = new DamageTask(1, EntityType.ALLMINIONS)
            });
            Register(60005, "SCH_526e", card => card.Power = new Power {
                Enchant = new Enchant(Effects.SetMaxHealth(1))
            });

            // Commencement: Summon a minion from your deck. Give it Taunt and Divine Shield.
            // A full board or a minion-less deck stops the recruit and the follow-up enchantment with it.
            Register(59602, "SCH_533", card => card.Power = new Power {
                PowerTask = ComplexTask.Create(
                    new RecruitTask(1, addToStack: true),
                    new AddEnchantmentTask("SCH_533e", EntityType.STACK))
            });
            Register(59603, "SCH_533e", card => card.Power = new Power {
                Enchant = new Enchant(Effects.TauntEff, new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1))
            });

            // Judicious Junior: Lifesteal (printed keyword).
            Register(59963, "SCH_712");
        }

        /// <summary>Spells the subject's owner cast this game whose play target was one of their own characters.
        /// Target allegiance is resolved at cast time from ControlChangedFacts, so stealing the target minion
        /// later never revokes an already-earned discount.</summary>
        private static int SpellsCastOnFriendlyCharacters(IPlayable subject)
        {
            int ownerId = subject.Controller.Id;
            var plays = subject.Game.HistoryFacts.Query.Plays()
                .Where(play => play.CardType == CardType.SPELL && play.ControllerId == ownerId)
                .Select(play => play.PlayId).ToHashSet();
            if (plays.Count == 0) return 0;
            var controlChanges = subject.Game.HistoryFacts.Query.ControlChanges()
                .GroupBy(change => change.EntityId).ToDictionary(g => g.Key, g => g.ToArray());
            int count = 0;
            foreach (PlayerActionFact action in subject.Game.HistoryFacts.Query.PlayerActions())
            {
                if (action.Kind != HistoryPlayerActionKind.PlayCard || !plays.Contains(action.RelatedPlayId)) continue;
                if (!subject.Game.IdEntityDic.TryGetValue(action.TargetId, out IPlayable target) || target is not ICharacter) continue;
                if (controlChanges.TryGetValue(action.TargetId, out ControlChangedFact[] changes))
                {
                    // The earliest change records who owned the minion before any control switch.
                    ControlChangedFact lastBefore = changes.LastOrDefault(change => change.Sequence < action.Sequence);
                    int ownerAtCast = lastBefore?.ToControllerId ?? changes[0].FromControllerId;
                    if (ownerAtCast != ownerId) continue;
                }
                else if (target.Controller.Id != ownerId) continue;
                count++;
            }
            return count;
        }
    }
}
