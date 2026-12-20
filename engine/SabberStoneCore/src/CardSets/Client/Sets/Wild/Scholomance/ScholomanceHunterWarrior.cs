using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// Non-Spellburst Scholomance Academy Hunter and Warrior cards. Registered by <see cref="WildModules"/> as Wild
    /// effect modules: they stay out of the Standard stress corpus and the AI's card frequency tables.
    /// </summary>
    internal static class ScholomanceHunterWarrior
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

            // ---------------------------------------------------------------- Hunter

            // [SCH_133] Wolpertinger (1) 1/1 — Battlecry: Summon a copy of this.
            Register(59170, "SCH_133", card => SetPower(card,
                new SummonCopyTask(EntityType.SOURCE, side: SummonSide.RIGHT)));

            // [SCH_244] Teacher's Pet (5) 4/5 Taunt — Deathrattle: Summon a random 3-Cost Beast.
            Register(59026, "SCH_244", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask(TeachersPet)
            });
            Register(60183, "SCH_300e", StudiesDiscount(new SelfCondition(p => p is Minion && p.Card.Deathrattle)));

            // [SCH_300] Carrion Studies (1) — Discover a Deathrattle minion. Your next one costs (1) less.
            Register(58782, "SCH_300", card => SetPower(card,
                ComplexTask.Create(new AddEnchantmentTask("SCH_300e", EntityType.CONTROLLER),
                    new DiscoverTask(CardType.MINION, CardClass.INVALID, (GameTag.DEATHRATTLE, RelaSign.GEQ, 1)))));

            // [SCH_340] Bloated Python (3) 1/2 — Deathrattle: Summon a 4/4 Hapless Handler.
            Register(59188, "SCH_340", card => card.Power = new Power
            {
                DeathrattleTask = new SummonTask("SCH_340t", SummonSide.DEATHRATTLE)
            });
            Register(61173, "SCH_340t");

            // [SCH_539] Professor Slate (3) 3/4 — Your spells are Poisonous. HasPoisonousSpells answers the
            // damage path, so no aura wiring is needed here.
            Register(60004, "SCH_539");

            // [SCH_604] Overwhelm (1) — Deal 2 damage to a minion. Deal one more damage for each Beast you control.
            Register(59449, "SCH_604", card => MinionTargetedPower(card, new CustomTask(Overwhelm)));

            // [SCH_607] Shan'do Wildclaw (3) 3/3 — Choose One - Transform into a copy of a friendly Beast;
            // or Give Beasts in your deck +1/+1.
            Register(59457, "SCH_607");
            Register(59896, "SCH_607a", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    [PlayReq.REQ_TARGET_IF_AVAILABLE] = 0,
                    [PlayReq.REQ_MINION_TARGET] = 0,
                    [PlayReq.REQ_FRIENDLY_TARGET] = 0,
                    [PlayReq.REQ_TARGET_WITH_RACE] = (int)Race.BEAST
                });
                SetPower(card, new TransformCopyTask());
            });
            Register(59898, "SCH_607b", card => SetPower(card,
                ComplexTask.Create(new IncludeTask(EntityType.DECK),
                    new FilterStackTask(SelfCondition.IsRace(Race.BEAST)),
                    new AddEnchantmentTask("SCH_607e", EntityType.STACK))));
            Register(59695, "SCH_607e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(1))
            });

            // [SCH_610] Guardian Animals (7) — Summon two Beasts that cost (5) or less from your deck.
            // Give them Rush.
            Register(59539, "SCH_610", card =>
            {
                NeedsBoardSpace(card);
                SetPower(card, new CustomTask(GuardianAnimals));
            });

            // [SCH_617] Adorable Infestation (1) — Give a minion +1/+1. Summon a 1/1 Cub. Add a Cub to your hand.
            Register(59705, "SCH_617", card => MinionTargetedPower(card, new CustomTask(AdorableInfestation)));
            Register(59708, "SCH_617e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(1))
            });
            Register(59706, "SCH_617t");

            // ---------------------------------------------------------------- Warrior

            // [SCH_237] Athletic Studies (1) — Discover a Rush minion. Your next one costs (1) less.
            Register(58978, "SCH_237", card => SetPower(card,
                ComplexTask.Create(new AddEnchantmentTask("SCH_237e", EntityType.CONTROLLER),
                    new DiscoverTask(CardType.MINION, CardClass.INVALID, (GameTag.RUSH, RelaSign.GEQ, 1)))));
            Register(60176, "SCH_237e", StudiesDiscount(new SelfCondition(p => p is Minion && p.Card.Rush)));

            // [SCH_317] Playmaker (3) 4/3 — After you play a Rush minion, summon a copy with 1 Health remaining.
            Register(59101, "SCH_317", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = SelfCondition.HasRush,
                    SingleTask = new CustomTask(Playmaker)
                }
            });

            // [SCH_337] Troublemaker (8) 6/8 — At the end of your turn, summon two 3/3 Ruffians that attack
            // random enemies.
            Register(59175, "SCH_337", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    SingleTask = new CustomTask(Troublemaker)
                }
            });
            Register(59949, "SCH_337t");

            // [SCH_525] In Formation! (2) — Add 2 random Taunt minions to your hand.
            Register(59410, "SCH_525", card => SetPower(card, new CustomTask(InFormation)));

            // [SCH_621] Rattlegore (9) 9/9 — Deathrattle: Resummon this with -1/-1.
            Register(59947, "SCH_621", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask(Rattlegore)
            });
        }

        /// <summary>True while the controller has an on-board, unsilenced Professor Slate: their spells hit Poisonous.</summary>
        internal static bool HasPoisonousSpells(Controller controller) =>
            controller.BoardZone.AnyInteractable(m => !m.IsSilenced && m.Card.IsSameCardAs(Cards.FromId("SCH_539")));

        // ---- powers ----

        private static void TeachersPet(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = Cards.RandomPool(g, PoolDestination.Summon, s);
            if (!pool.TryMinionsOfCost(3, out var bucket)) return;
            var candidates = pool.WithoutSource(bucket.Where(card => card.IsRace(Race.BEAST)).ToList(), s);
            if (candidates.Count == 0) return;
            var pick = candidates[PickIndex(g, candidates.Count)];
            new SummonTask(SummonSide.DEATHRATTLE, pick).Process(in g, in c, in s, null, in stack);
        }

        private static void Overwhelm(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is ICharacter target)) return;
            int beasts = c.BoardZone.CountInteractable(m => m.Card.IsRace(Race.BEAST));
            Generic.DamageCharFunc((IPlayable)s, target, 2 + beasts, true);
        }

        private static void GuardianAnimals(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            // The eligible set is re-queried per summon: an inline after-summon reaction (draw, recall) can
            // change the deck between the two summons, so a cached list would go stale.
            for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
            {
                var beasts = c.DeckZone.Where(p => p is Minion m && m.Card.IsRace(Race.BEAST) && m.Cost <= 5).ToArray();
                if (beasts.Length == 0) break;
                var pick = beasts[PickIndex(g, beasts.Length)];
                c.DeckZone.Remove(pick);
                pick[GameTag.RUSH] = 1;
                Generic.SummonBlock(g, (Minion)pick, -1, s);
            }
        }

        private static void Playmaker(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion played) || played.Zone?.Type != Zone.PLAY || c.BoardZone.IsFull) return;
            // The copy arrives at 1 remaining Health: clip it in the setaside so summon listeners
            // (Khadgar, Steward of Darkshire, ...) already see a 1-Health minion on board entry.
            var copy = (Minion)Generic.Copy(c, s, played, Zone.SETASIDE);
            copy.Damage = Math.Max(0, copy.BaseHealth - 1);
            Generic.SummonBlock(g, copy, -1, s);
        }

        private static void AdorableInfestation(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            new AddEnchantmentTask("SCH_617e", EntityType.TARGET).Process(in g, in c, in s, in t, in stack);
            if (!c.BoardZone.IsFull)
                new SummonTask("SCH_617t", SummonSide.SPELL).Process(in g, in c, in s, null, in stack);
            // The Cub always lands in the hand, even when a full board skipped the summon: a SummonTask
            // returning STOP must not abort the add-to-hand step.
            new AddCardTo("SCH_617t", EntityType.HAND).Process(in g, in c, in s, null, in stack);
        }

        private static void Troublemaker(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var ruffians = new List<Minion>();
            for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
            {
                var ruffian = (Minion)Entity.FromCard(c, Cards.FromId("SCH_337t"),
                    new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, ruffian, -1, s);
                ruffians.Add(ruffian);
            }
            // All summoned first, then each attacks (Nagrand Slam ruling). The forced attacks ignore Taunt:
            // every interactable enemy minion plus the enemy hero is a valid target.
            foreach (var ruffian in ruffians)
            {
                if (ruffian.Zone?.Type != Zone.PLAY || ruffian.IsDead || ruffian.ToBeDestroyed) continue;
                var enemies = new List<ICharacter>(c.Opponent.BoardZone.Interactable) { c.Opponent.Hero };
                if (enemies.Count == 0) continue;
                var target = enemies[PickIndex(g, enemies.Count)];
                Generic.AttackBlock.Invoke(c, ruffian, target, true, false);
            }
        }

        private static void InFormation(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = Cards.RandomPool(g, PoolDestination.Hand, s);
            var candidates = pool.WithoutSource(
                pool.All.Where(card => card.Type == CardType.MINION && card.Taunt).ToList(), s);
            for (int i = 0; i < 2 && candidates.Count > 0; i++)
            {
                if (c.HandZone.IsFull) return;
                var pick = candidates[PickIndex(g, candidates.Count)];
                Generic.AddHandPhase.Invoke(c, Entity.FromCard(c, pick,
                    new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
            }
        }

        private static void Rattlegore(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Minion me) || c.BoardZone.IsFull) return;
            // The printed stage lives in TAG_SCRIPT_DATA_NUM_1: 0 is the initial 9/9, stage 1 ends the chain
            // even if buffed. Stats on the dying body (buffs, Aldor) never carry over.
            int stage = me[GameTag.TAG_SCRIPT_DATA_NUM_1];
            if (stage == 1) return;
            int next = stage == 0 ? 8 : stage - 1;
            // Clone the Card definition with reduced base stats + stage tag so Silence keeps the reduced stage's
            // base stats (never reverting to 9/9) and ordinary copies (e.g. Mirage Caller) carry the stage.
            var stageCard = me.Card.WithBaseStats(next, next, GameTag.TAG_SCRIPT_DATA_NUM_1, next);
            var back = (Minion)Entity.FromCard(c, stageCard,
                new EntityData
                {
                    [GameTag.DISPLAYED_CREATOR] = me.Id,
                    [GameTag.TAG_SCRIPT_DATA_NUM_1] = next
                });
            Generic.SummonBlock(g, back, EffectContext.DeathrattlePosition(c, s), s);
        }

        // ---- enchantments ----

        private static Action<Card> StudiesDiscount(SelfCondition condition) => card =>
        {
            card.Power = new Power
            {
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1)) { Condition = condition },
                Trigger = new Trigger(TriggerType.PLAY_CARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = condition,
                    SingleTask = RemoveEnchantmentTask.Task
                }
            };
        };

        // ---- helpers ----

        private static void SetPower(Card card, ISimpleTask task) => card.Power = new Power { PowerTask = task };

        private static void MinionTargetedPower(Card card, ISimpleTask task)
        {
            card.SetPlayRequirements(new Dictionary<PlayReq, int>
            {
                [PlayReq.REQ_TARGET_TO_PLAY] = 0,
                [PlayReq.REQ_MINION_TARGET] = 0
            });
            SetPower(card, task);
        }

        private static void NeedsBoardSpace(Card card) =>
            card.SetPlayRequirements(new Dictionary<PlayReq, int> { [PlayReq.REQ_NUM_MINION_SLOTS] = 1 });

        private static int PickIndex(Game game, int count)
        {
            if (count == 1) return 0;
            game.OnRandomHappened(true);
            return game.Random.Next(count);
        }
    }
}
