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
    internal static class UldMageCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Add(int dbf, string id, Power power = null, params PlayReq[] requirements)
            {
                register(dbf, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    if (power != null) card.Power = power;
                    if (requirements.Length != 0)
                        card.SetPlayRequirements(requirements.ToDictionary(r => r, r => r == PlayReq.REQ_NUM_MINION_SLOTS ? 1 : 0));
                });
            }

            Add(53442, "ULD_216", new Power { PowerTask = new CustomTask(PuzzleBox) });
            Add(53771, "ULD_236", new Power { PowerTask = new DecisionBattlecryTask("client/ULD_236/v1",
                new DiscoverThenContinueTask(DiscoverEntitySource.DeckSpells, DiscoverEntityAction.CopyToCast),
                new CustomTask((g, c, s, t, stack) =>
                {
                    var choice = stack.Playables?.FirstOrDefault();
                    if (choice != null) AutoPlayRules.Play(choice, s);
                })) });
            register(53778, "ULD_238", card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.PoweredUpWhen(Highlander);
                card.Power = new Power { PowerTask = new CustomTask(Reno) };
            });
            Add(53823, "ULD_239", new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                TriggerSource = TriggerSource.OP_MINIONS,
                Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget == p.Controller.Opponent.Hero),
                SingleTask = ComplexTask.Secret(new DamageTask(3, EntityType.OP_MINIONS, true))
            } });
            Add(53822, "ULD_240", new Power { Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD) {
                TriggerSource = TriggerSource.FRIENDLY, Condition = SelfCondition.IsSecret,
                SingleTask = new DamageTask(2, EntityType.OP_MINIONS)
            } });
            register(54493, "ULD_293", card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.PoweredUpWhen(HasSecret);
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { [PlayReq.REQ_TARGET_IF_AVAILABLE] = 0 });
                card.TargetingAvailabilityPredicate = (c, _) => HasSecret(c.Hero);
                card.Power = new Power { PowerTask = ComplexTask.Create(
                    new ConditionTask(EntityType.SOURCE, SelfCondition.IsControllingSecret),
                    ComplexTask.True(new DamageTask(6, EntityType.TARGET))) };
            });
            Add(54408, "ULD_329", new Power { Trigger = new Trigger(TriggerType.AFTER_CAST) {
                TriggerSource = TriggerSource.FRIENDLY, SingleTask = ComplexTask.Create(
                    new RandomCardTask(CardType.MINION, CardClass.MAGE), new AddStackTo(EntityType.HAND))
            } });
            Add(53974, "ULD_435", new Power { PowerTask = ComplexTask.Create(
                new IncludeTask(EntityType.HAND), new FilterStackTask(SelfCondition.IsSpell),
                new AddEnchantmentTask("ULD_435e", EntityType.STACK)) });
            Add(54413, "ULD_435e", new Power { Enchant = new Enchant(Effects.SetCost(5)) });
            Add(54772, "ULD_726", new Power { PowerTask = ComplexTask.Create(
                new IncludeTask(EntityType.DECK), new FilterStackTask(SelfCondition.IsSecret),
                new RandomTask(1, EntityType.STACK), new DrawStackTask(),
                new FilterStackTask(new SelfCondition(p => p.Zone == p.Controller.HandZone)),
                new AddEnchantmentTask("ULD_726e", EntityType.STACK)) });
            Add(55206, "ULD_726e", new Power { Enchant = new Enchant(Effects.SetCost(0)) });
        }

        private static bool HasSecret(IPlayable p) => SelfCondition.IsControllingSecret.Eval(p);
        private static bool Highlander(IPlayable p) => SelfCondition.IsNoDupeInDeck.Eval(p);

        private static void Reno(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!Highlander((IPlayable)s)) return;
            for (int i = 0; i < 10 && g.State != State.COMPLETE; i++)
            {
                var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                if (enemies.Length == 0) break;
                g.OnRandomHappened(true);
                enemies[g.Random.Next(enemies.Length)].TakeDamage((IPlayable)s, 1);
            }
        }

        private static void PuzzleBox(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = Cards.RandomPool(g, PoolDestination.Other, s, c);
            var spells = pool.WithoutSource(pool.All.Where(x => x.Type == CardType.SPELL && x.Implemented &&
                !x.HideStat && !x.IsQuest && !x.IsSameCardAs(s.Card)).ToArray(), s);
            if (spells.Count == 0) return;
            for (int i = 0; i < 10 && g.State != State.COMPLETE; i++)
            {
                g.OnRandomHappened(true);
                var spell = Entity.FromCard(c, spells[g.Random.Next(spells.Count)]);
                AutoPlayRules.Play(spell, s);
                g.DeathProcessingAndAuraUpdate();
            }
        }
    }
}
