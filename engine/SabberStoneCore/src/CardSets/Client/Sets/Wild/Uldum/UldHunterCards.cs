using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Conditions;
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
    internal static class UldHunterCards
    {
        private static bool IsControllingSecret(IPlayable p) => SelfCondition.IsControllingSecret.Eval(p);

        private static bool IsNoDupeInDeck(IPlayable p) => SelfCondition.IsNoDupeInDeck.Eval(p);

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

            Register(53917, "ULD_151", card => card.Power = new Power { PowerTask = new CustomTask(CopyRandomBeast) });
            Register(53919, "ULD_152", PressurePlate.Configure);
            Register(53922, "ULD_154", card =>
            {
                card.PoweredUpWhen(IsControllingSecret);
                card.Power = new Power { PowerTask = ComplexTask.Create(
                    new ConditionTask(EntityType.SOURCE, SelfCondition.IsControllingSecret),
                    ComplexTask.True(new SummonTask("ULD_154t", 2))) };
            });
            Register(53923, "ULD_154t");
            Register(53926, "ULD_156", card =>
            {
                card.PoweredUpWhen(IsNoDupeInDeck);
                card.Power = new Power { PowerTask = ComplexTask.Create(
                    new ConditionTask(EntityType.SOURCE, SelfCondition.IsNoDupeInDeck),
                    ComplexTask.True(new SummonTask("ULD_156t3"))) };
            });
            Register(57918, "ULD_156t3");
            Register(53435, "ULD_212", card => card.Power = new Power { PowerTask = new CustomTask(SummonOpponentHandMinion) });
            Register(53609, "ULD_410", card => card.Power = new Power { PowerTask = new CustomTask(DiscountRandomBeast) });
            Register(55168, "ULD_410e", card => card.Power = new Power { Enchant = new Enchant(Effects.ReduceCost(5)) });
            Register(53861, "ULD_429", card => card.Power = new Power { PowerTask = new CustomTask(HuntersPack) });
            Register(53860, "ULD_430", card => card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                TriggerSource = TriggerSource.HERO,
                SingleTask = new SummonTask("ULD_430t") } });
            Register(53921, "ULD_430t");
            Register(54424, "ULD_713", card =>
            {
                card.Power = new Power { PowerTask = new SummonTask("ULD_430t", 7) };
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { [PlayReq.REQ_NUM_MINION_SLOTS] = 1 });
            });
        }

        private static void CopyRandomBeast(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var beasts = c.HandZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.BEAST)).ToArray();
            if (beasts.Length == 0 || c.HandZone.IsFull) return;
            var chosen = beasts[g.Random.Next(beasts.Length)];
            g.OnRandomHappened(true);
            Generic.Copy(c, s, chosen, Zone.HAND);
        }

        private static void SummonOpponentHandMinion(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.Opponent.BoardZone.IsFull) return;
            var minions = c.Opponent.HandZone.OfType<Minion>().ToArray();
            if (minions.Length == 0) return;
            var chosen = minions[g.Random.Next(minions.Length)];
            g.OnRandomHappened(true);
            c.Opponent.HandZone.Remove(chosen);
            var pulled = chosen;
            Generic.SummonBlock(g, pulled, -1, s);
            g.DeathProcessingAndAuraUpdate();
            if (pulled.Zone != c.Opponent.BoardZone || pulled.IsDead || pulled.Untouchable ||
                ((Minion)s).IsDead) return;
            new AttackTask(EntityType.SOURCE, EntityType.TARGET).Process(g, c, s, pulled);
        }

        private static void DiscountRandomBeast(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var beasts = c.HandZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.BEAST)).ToArray();
            if (beasts.Length == 0) return;
            var chosen = beasts[g.Random.Next(beasts.Length)];
            g.OnRandomHappened(true);
            Generic.AddEnchantmentBlock(g, Cards.FromId("ULD_410e"), (IPlayable)s, chosen);
        }

        private static void HuntersPack(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var ctx = new EffectContext(g, c.Id, s.Id, stack: stack);
            foreach (var filter in new[] { HunterBeast(), HunterSecret(), HunterWeapon() })
            {
                if (c.HandZone.IsFull) return;
                var chosen = ctx.PickRandomCard(filter, recipeDbfId: 53861);
                if (chosen == null) continue;
                Generic.DrawCard(c, chosen);
            }
        }

        internal static OfflinePoolFilter HunterBeast() => new OfflinePoolFilter(
            classMode: PoolClassMode.Exact, exactClass: CardClass.HUNTER, type: CardType.MINION, race: Race.BEAST);
        internal static OfflinePoolFilter HunterSecret() => new OfflinePoolFilter(
            classMode: PoolClassMode.Exact, exactClass: CardClass.HUNTER, type: CardType.SPELL, keyword: GameTag.SECRET);
        internal static OfflinePoolFilter HunterWeapon() => new OfflinePoolFilter(
            classMode: PoolClassMode.Exact, exactClass: CardClass.HUNTER, type: CardType.WEAPON);
    }
}

namespace SabberStoneCore.CardSets.Client
{
    internal static class UldHunterPools
    {
        [OfflinePool("ULD_429", 53861)]
        internal static PoolRequirement[] Packs() => new[] {
            new PoolRequirement("hunter-beast", Sets.Wild.UldHunterCards.HunterBeast(), new[] { "HUNTER" }),
            new PoolRequirement("hunter-secret", Sets.Wild.UldHunterCards.HunterSecret(), new[] { "HUNTER" }),
            new PoolRequirement("hunter-weapon", Sets.Wild.UldHunterCards.HunterWeapon(), new[] { "HUNTER" })
        };
    }
}
