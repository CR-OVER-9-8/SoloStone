using System;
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
using static SabberStoneCore.CardSets.Client.Adventures.MonsterHunt.MonsterHuntRounds2To3;
using static SabberStoneCore.CardSets.Client.Adventures.MonsterHunt.MonsterHuntTreasures;

namespace SabberStoneCore.CardSets.Client.Adventures.MonsterHunt
{
    internal static class MonsterHuntRounds4To5
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            register(48601, "GILA_BOSS_42h", Empty);
            register(48603, "GILA_BOSS_42p", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                int armor = c.Hero.Armor;
                c.Hero.Armor = 0;
                if (armor == 0) return;
                var target = MonsterHuntActiveTreasures.Pick(g, BoardMinions(c));
                if (target != null) target.TakeDamage((IPlayable)s, armor);
            })));

            register(48301, "GILA_BOSS_30h", Empty);
            register(48302, "GILA_BOSS_30p", card => PassiveAura(card, AuraType.CONTROLLER, GameTag.SPELLS_COST_HEALTH));

            register(48600, "GILA_BOSS_41h", Empty);
            register(48597, "GILA_BOSS_41p", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                // Retail randomizes which minion attacks next, not only each attack's target.
                foreach (var attacker in BoardMinions(c).Shuffle(g.Random))
                {
                    if (g.State == State.COMPLETE) break;
                    if (attacker.Zone != attacker.Controller.BoardZone || attacker.ToBeDestroyed || attacker.AttackDamage <= 0) continue;
                    var target = MonsterHuntActiveTreasures.Pick(g, attacker.Controller.Opponent.BoardZone.Interactable.Where(m => !m.ToBeDestroyed));
                    if (target != null) MonsterHuntActiveTreasures.ForceAttack(attacker, target);
                }
            })));
            register(48598, "GILA_BOSS_41t", card => Targeted(card, new CustomTask((g, c, s, t, stack) => {
                var hit = new DamageTask(1, EntityType.TARGET, spellDmg: true);
                for (int strike = 0; strike < 5 && !t.ToBeDestroyed && t.Zone.Type == Zone.PLAY; strike++)
                    hit.Process(g, c, s, t);
            })));

            register(48328, "GILA_BOSS_35h", Empty);
            register(48327, "GILA_BOSS_35p", card => Targeted(card, new AddEnchantmentTask("GILA_BOSS_35e2", EntityType.TARGET), friendly: true));
            register(49266, "GILA_BOSS_35e2", card => Enchant(card, Effects.Lifesteal));

            register(48875, "GILA_BOSS_52h", Empty);
            register(48874, "GILA_BOSS_52h2", Empty);
            register(48873, "GILA_BOSS_52p", card => {
                Targeted(card, new CustomTask((g, c, s, t, stack) => {
                    if (t is Minion minion && !minion.HasStealth)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("GILA_BOSS_52e2"), (IPlayable)s, minion);
                }), friendly: true);
                BossRules.MarkStandingTrigger(card);
                card.Power.Trigger = new Trigger(TriggerType.TURN_START) {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) => BossRules.TransformCrookedPete(c))
                };
            });
            register(49503, "GILA_BOSS_52e2", card => {
                Empty(card);
                card.Power = Power.OneTurnStealthEnchantmentPower;
            });
            register(48872, "GILA_BOSS_52p2", card => Effect(card, new AddEnchantmentTask("GILA_BOSS_52e", EntityType.MINIONS)));
            register(48871, "GILA_BOSS_52e", card => Enchant(card, Effects.Attack_N(1)));

            register(48868, "GILA_BOSS_51h", Empty);
            register(48869, "GILA_BOSS_51p", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                int count = c.Opponent.BoardZone.Interactable.Count(m => !m.ToBeDestroyed);
                if (count > 0) c.Opponent.Hero.TakeDamage((IPlayable)s, count);
            })));

            register(48945, "GILA_BOSS_58h", Empty);
            register(48946, "GILA_BOSS_58p", card => Targeted(card, new CustomTask((g, c, s, t, stack) => {
                var minion = (Minion)t;
                var owner = minion.Controller;
                owner.BoardZone.Remove(minion);
                minion.Reset();
                if (Generic.ShuffleFromBoardIntoDeck(owner, s, minion))
                    Generic.AddEnchantmentBlock(g, Cards.FromId("GILA_BOSS_58e"), (IPlayable)s, minion);
                else owner.GraveyardZone.Add(minion);
            })));
            register(50620, "GILA_BOSS_58e", card => Enchant(card, Effects.AddCost(-4)));

            register(48324, "GILA_BOSS_34h", Empty);
            register(48323, "GILA_BOSS_34p", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                var hero = c.Opponent.Hero;
                hero.Damage += hero.Health / 2;
            })));

            register(48182, "GILA_BOSS_25h", Empty);
            register(48180, "GILA_BOSS_25p", card => Effect(card, ComplexTask.PutSecretFromDeck));

            register(49682, "GILA_BOSS_68h", Empty);
            register(49683, "GILA_BOSS_68p", card => Targeted(card, ComplexTask.Create(
                new DamageTask(2, EntityType.TARGET),
                new CustomTask((g, c, s, t, stack) => {
                    if (!t.ToBeDestroyed && t.Zone.Type == Zone.PLAY)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("GILA_BOSS_68e"), (IPlayable)s, t);
                }))));
            register(49685, "GILA_BOSS_68e", card => Enchant(card, new Effect(GameTag.POISONOUS, EffectOperator.ADD, 1)));
            register(49686, "GILA_BOSS_68t", card => {
                Empty(card);
                card.Power.Trigger = new Trigger(TriggerType.TAKE_DAMAGE) {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) => {
                        var target = MonsterHuntActiveTreasures.Pick(g, c.Opponent.BoardZone.Interactable.Where(m => !m.ToBeDestroyed));
                        if (target != null) target.TakeDamage((IPlayable)s, 1);
                    })
                };
            });

            register(49353, "GILA_BOSS_67h", Empty);
            register(49352, "GILA_BOSS_67p", card => {
                DeathContextRules.ObserveDeathNeighbours(card);
                Passive(card, TriggerType.DEATH, TriggerSource.ALL_MINIONS, new CustomTask((g, c, s, t, stack) => {
                    foreach (var neighbour in DeathContextRules.DeathNeighbours(t))
                        Generic.AddEnchantmentBlock(g, Cards.FromId("GILA_BOSS_67e"), (IPlayable)s, neighbour);
                }));
            });
            register(49351, "GILA_BOSS_67e", card => Enchant(card, Effects.Attack_N(1)));

            register(48996, "GILA_BOSS_63h", Empty);
            register(49000, "GILA_BOSS_63p", card => Passive(card, TriggerType.CAST_SPELL, TriggerSource.ENEMY,
                new CustomTask((g, c, s, t, stack) => DrawMatching(c, candidate => candidate is Spell))));

            register(48738, "GILA_BOSS_47h", Empty);
            register(48736, "GILA_BOSS_47p", card => PassiveAura(card, AuraType.CONTROLLERS, GameTag.EXTRA_BATTLECRIES_BASE));

            register(48596, "GILA_BOSS_40h", Empty);
            register(48595, "GILA_BOSS_40p", card => Targeted(card, new CustomTask((g, c, s, t, stack) =>
                Generic.Copy(c, s, t, Zone.HAND, initialize: copy => Generic.AddEnchantmentBlock(
                    g, Cards.FromId("GILA_BOSS_40e"), (IPlayable)s, copy)))));
            register(49350, "GILA_BOSS_40e", card => Enchant(card, Effects.SetAttackHealth(2).Append(Effects.SetCost(2)).ToArray()));

            register(48997, "GILA_BOSS_64h", Empty);
            register(49001, "GILA_BOSS_64p", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                int own = ShuffleHand(c, s), enemy = ShuffleHand(c.Opponent, s);
                new DrawTask(own).Process(g, c, s, null);
                new DrawTask(enemy).Process(g, c.Opponent, s, null);
            })));

            register(48995, "GILA_BOSS_62h", Empty);
            register(48999, "GILA_BOSS_62p", card => Effect(card, new CustomTask((g, c, s, t, stack) => {
                var minions = BoardMinions(c);
                if (minions.Length == 0) return;
                int lowest = minions.Min(m => m.AttackDamage);
                MonsterHuntActiveTreasures.Pick(g, minions.Where(m => m.AttackDamage == lowest)).Destroy();
            })));

            register(48820, "GILA_BOSS_99t2", card => Effect(card, ComplexTask.Create(new DrawTask(2), new ArmorTask(8))));
        }

        private static void PassiveAura(Card card, AuraType type, GameTag tag)
        {
            Empty(card);
            PassiveHeroPowerRules.Mark(card);
            card.Power.Aura = new Aura(type, new Effect(tag, EffectOperator.SET, 1));
        }

        private static int ShuffleHand(Controller player, IEntity source)
        {
            int moved = 0;
            foreach (var card in player.HandZone.ToArray())
            {
                if (player.DeckZone.IsFull) break;
                player.HandZone.Remove(card);
                foreach (var enchantment in card.AppliedEnchantments?.ToArray() ?? Array.Empty<Enchantment>()) enchantment.Remove();
                card.Reset();
                if (Generic.ShuffleIntoDeck(player, source, card)) moved++;
                else player.GraveyardZone.Add(card);
            }
            if (moved > 0) player.DeckZone.Shuffle();
            return moved;
        }
    }
}
