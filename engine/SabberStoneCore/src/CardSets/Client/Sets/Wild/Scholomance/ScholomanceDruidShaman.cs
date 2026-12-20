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
    /// <summary>
    /// Non-Spellburst Scholomance Academy Druid and Shaman cards. Registered by <see cref="WildModules"/> as Wild
    /// effect modules: they stay out of the Standard stress corpus and the AI's card frequency tables.
    /// </summary>
    internal static class ScholomanceDruidShaman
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

            // ---------------------------------------------------------------- Druid

            // [SCH_333] Nature Studies (1) — Discover a spell. Your next one costs (1) less.
            Register(59163, "SCH_333", card => SetPower(card, ComplexTask.Create(
                new CustomTask((g, c, s, t, stack) =>
                {
                    var actor = Enchantment.GetInstance(c, (IPlayable)s, c, Cards.FromId("SCH_333e"));
                    CostRules.AddNextCardRule(c, cardType: CardType.SPELL, enchantmentId: actor.Id, reduction: 1);
                }),
                new DiscoverTask(CardType.SPELL))));
            Register(60329, "SCH_333e", card =>
            {
                // The actor only anchors the one-use cost rule; the discount is consumed at payment time
                // (CommitPayment), before Counterspell can invalidate the queued triggers.
                card.Power = new Power();
            });

            // [SCH_427] Lightning Bloom (0) — Refresh 2 Mana Crystals. Overload: (2).
            Register(60016, "SCH_427", card =>
            {
                card.HasOverload = true;
                card.Overload = 2;
                SetPower(card, new CustomTask(RefreshTwoMana));
            });

            // [SCH_606] Partner Assignment (1) — Add a random 2-Cost and 3-Cost Beast to your hand.
            Register(59456, "SCH_606", card => SetPower(card, new CustomTask(PartnerAssignment)));

            // [SCH_612] Runic Carvings (6) — Choose One - Summon four 2/2 Treant Totems; or Overload (2) to
            // summon them with Rush.
            Register(59542, "SCH_612", card =>
            {
                NeedsBoardSpace(card);
                // The client export pins an Overload tag on the parent it never uses; only Alarm the Forest overloads.
                card.HasOverload = false;
            });
            Register(59543, "SCH_612a", card =>
            {
                NeedsBoardSpace(card);
                SetPower(card, SummonTreantTotems(rush: false));
            });
            Register(59544, "SCH_612b", card =>
            {
                NeedsBoardSpace(card);
                // The export pins the Overload tag at 1; the printed text says (2).
                card.HasOverload = true;
                card.Overload = 2;
                SetPower(card, SummonTreantTotems(rush: true));
            });
            Register(59552, "SCH_612t");

            // [SCH_613] Groundskeeper (4) — Taunt. Battlecry: If you're holding a spell that costs (5) or more,
            // restore 5 Health.
            Register(59553, "SCH_613", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    [PlayReq.REQ_TARGET_IF_AVAILABLE] = 0,
                    [PlayReq.REQ_FRIENDLY_TARGET] = 0
                });
                card.TargetingAvailabilityPredicate = (controller, _) => HoldingExpensiveSpell(controller);
                SetPower(card, ComplexTask.Conditional(
                    new SelfCondition(source => HoldingExpensiveSpell(source.Controller)),
                    new HealTask(5, EntityType.TARGET)));
            });

            // [SCH_616] Twilight Runner (5) — Stealth. Whenever this attacks, draw 2 cards.
            Register(59614, "SCH_616", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new DrawTask(2)
                }
            });

            // ---------------------------------------------------------------- Shaman

            // [SCH_271] Molten Blast (3) — Deal 2 damage. Summon that many 1/1 Elementals.
            Register(59214, "SCH_271", card => TargetedPower(card, new CustomTask(MoltenBlast)));
            Register(59699, "SCH_271t");

            // [SCH_301] Rune Dagger (2) 1/3 — After your hero attacks, gain Spell Damage +1 this turn.
            Register(58790, "SCH_301", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new AddEnchantmentTask("SCH_301e", EntityType.CONTROLLER)
                }
            });
            Register(59950, "SCH_301e", RunicPower);

            // [SCH_507] Instructor Fireheart (3) — Battlecry: Discover a spell that costs (1) or more. If you
            // play it this turn, repeat this effect.
            Register(59164, "SCH_507", card => SetPower(card, FireheartDiscover));
            Register(63599, "SCH_507e", HotStreak);

            // [SCH_535] Tidal Wave (8) — Lifesteal. Deal 3 damage to all minions.
            Register(59694, "SCH_535", card =>
            {
                card.Tags[GameTag.LIFESTEAL] = 1;
                // One collected damage wave: the Lifesteal heals as a single event (Lightwarden grows once),
                // while ALLMINIONS keeps the Untouchable filtering and the grouped history.
                SetPower(card, new DamageTask(3, EntityType.ALLMINIONS, true));
            });

            // [SCH_615] Totem Goliath (5) — Deathrattle: Summon all four basic Totems. Overload: (1).
            Register(59558, "SCH_615", card =>
            {
                card.HasOverload = true;
                card.Overload = 1;
                card.Power = new Power
                {
                    DeathrattleTask = ComplexTask.Create(
                        new SummonTask("CS2_050"), new SummonTask("CS2_051"),
                        new SummonTask("CS2_052"), new SummonTask("NEW1_009"))
                };
            });
        }

        // ---- powers ----

        private static void RefreshTwoMana(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) =>
            c.UsedMana = Math.Max(0, c.UsedMana - 2);
        private static void MoltenBlast(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is ICharacter target)) return;
            // TakeDamage reports the full resolved hit — spell damage scaled, overkill uncapped, zero through
            // Divine Shield — while the armor lane is added back for hero targets.
            int armorBefore = target is Hero heroTarget ? heroTarget.Armor : 0;
            int dealt = Generic.DamageCharFunc((IPlayable)s, target, 2, true);
            if (target is Hero heroAfter) dealt += Math.Max(0, armorBefore - heroAfter.Armor);
            for (int i = 0; i < dealt && !c.BoardZone.IsFull; i++)
                new SummonTask("SCH_271t").Process(in g, in c, in s, null, in stack);
        }

        private static void PartnerAssignment(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = Cards.RandomPool(g, PoolDestination.Hand, s);
            foreach (int cost in new[] { 2, 3 })
            {
                if (!pool.TryMinionsOfCost(cost, out var bucket)) continue;
                var candidates = pool.WithoutSource(bucket.Where(card => card.IsRace(Race.BEAST)).ToList(), s);
                if (candidates.Count == 0 || c.HandZone.IsFull) continue;
                var pick = candidates[PickIndex(g, candidates.Count)];
                Generic.AddHandPhase.Invoke(c, Entity.FromCard(c, pick,
                    new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
            }
        }

        private static CustomTask SummonTreantTotems(bool rush) => new CustomTask((g, c, s, t, stack) =>
        {
            if (rush)
            {
                var branches = ((IPlayable)s).ChooseOnePlayables;
                Generic.OverloadBlock(c, branches != null ? branches[1] : (IPlayable)s, g.History);
            }
            // Fandral plays both branches: four plain Treant Totems, then four Rush ones as far as the board allows.
            for (int i = 0; i < 4 && !c.BoardZone.IsFull; i++)
            {
                var before = rush ? new HashSet<int>(c.BoardZone.Interactable.Select(m => m.Id)) : null;
                var totem = (Minion)Entity.FromCard(c, Cards.FromId("SCH_612t"),
                    new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, totem, -1, s);
                // Rush is granted after board entry via IsRush so attack readiness updates immediately (they can
                // attack enemy minions this turn) and any extra Khadgar copies created during SummonBlock get it too.
                if (rush)
                    foreach (var m in c.BoardZone.Interactable)
                        if (!before.Contains(m.Id) && m.Card.IsSameCardAs(totem.Card))
                            ScorchingRavager.GrantRush(m);
            }
        });

        // ---- enchantments ----

        private static void RunicPower(Card card)
        {
            card.Tags[GameTag.TAG_ONE_TURN_EFFECT] = 1;
            card.Power = new Power
            {
                Aura = new Aura(AuraType.CONTROLLER, new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 1)),
                Trigger = new Trigger(TriggerType.TURN_END) { SingleTask = RemoveEnchantmentTask.Task }
            };
        }

        private static void HotStreak(Card card)
        {
            card.Tags[GameTag.TAG_ONE_TURN_EFFECT] = 1;
            card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var mark = (Enchantment)s;
                        if (t == null || mark.ScriptTag1 != t.Id || mark.ScriptTag2 != g.Turn) return;
                        mark.Remove();
                        // The repeat runs for the controller playing the marked spell; the mark's creator
                        // binding is only the hero it was armed for.
                        IEntity fireSource = c.Hero;
                        FireheartDiscover.Process(in g, in c, in fireSource, null, in stack);
                    })
                }
            };
        }

        // ---- Fireheart ----

        /// <summary>Discover a spell costing (1) or more, then mark the pick as Hot Streak! for this turn.</summary>
        private static readonly ISimpleTask FireheartDiscover =
            new DiscoverTask(CardType.SPELL, CardClass.INVALID, (GameTag.COST, RelaSign.GEQ, 1),
                ChoiceAction.HAND,
                new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is IPlayable picked)
                        // The mark belongs to the Discovering controller's hero, not to Fireheart: a stolen
                        // Fireheart must not hand the repeat to the thief's side.
                        Generic.AddEnchantmentBlock(g, Cards.FromId("SCH_507e"), c.Hero, c,
                            picked.Id, g.Turn);
                }));

        // ---- helpers ----

        private static void SetPower(Card card, ISimpleTask task) => card.Power = new Power { PowerTask = task };

        private static void TargetedPower(Card card, ISimpleTask task)
        {
            card.SetPlayRequirements(new Dictionary<PlayReq, int> { [PlayReq.REQ_TARGET_TO_PLAY] = 0 });
            SetPower(card, task);
        }

        private static void NeedsBoardSpace(Card card) =>
            card.SetPlayRequirements(new Dictionary<PlayReq, int> { [PlayReq.REQ_NUM_MINION_SLOTS] = 1 });

        private static bool HoldingExpensiveSpell(Controller controller) =>
            controller.HandZone.Any(p => p is Spell && p.Cost >= 5);

        private static int PickIndex(Game game, int count)
        {
            if (count == 1) return 0;
            game.OnRandomHappened(true);
            return game.Random.Next(count);
        }
    }
}
