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
    internal static class UldDruidCards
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

            register(53545, "ULD_133", CrystalMerchant.Configure);
            Add(53551, "ULD_134", new Power { PowerTask = new CustomTask(Bees) },
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_NUM_MINION_SLOTS);
            Add(55329, "ULD_134t");
            Add(53576, "ULD_135", new Power(), PlayReq.REQ_TARGET_TO_PLAY);
            Add(53578, "ULD_135a", new Power { PowerTask = new SummonTask("ULD_135at") }, PlayReq.REQ_NUM_MINION_SLOTS);
            Add(53577, "ULD_135at");
            Add(53579, "ULD_135b", new Power { PowerTask = new HealTask(12, EntityType.TARGET) }, PlayReq.REQ_TARGET_TO_PLAY);
            Add(53596, "ULD_136", new Power { PowerTask = new DiscoverTask(tagValueCriteria: (GameTag.CHOOSE_ONE, RelaSign.EQ, 1)) });
            register(53613, "ULD_137", card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.PoweredUpWhen(HoldsLargeSpell);
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (HoldsLargeSpell((IPlayable)s)) new SummonTask("ULD_137t", 2).Process(g, c, s, t, stack);
                }) };
            });
            Add(54541, "ULD_137t");
            register(53615, "ULD_138", card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.ConsumesHistory = true;
                card.Power = new Power { Aura = new AdaptiveCostEffect(p => 0, EffectOperator.SET,
                    new SelfCondition(p => p.Game.HistoryFacts.Query.PlayerCastsThisTurn(p.Controller.Id)
                        .Any(cast => p.Game.HistoryFacts.Query.LatestPlay(cast.EntityId)?.PaidCost >= 5))) };
            });
            register(53620, "ULD_139", card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.PoweredUpWhen(Highlander);
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!Highlander((IPlayable)s)) return;
                    foreach (var held in c.HandZone.ToArray())
                    {
                        if (c.HandZone.IsFull) break;
                        Generic.Copy(c, s, held, Zone.HAND);
                    }
                }) };
            });
            Add(54489, "ULD_292", new Power());
            Add(54581, "ULD_292a", new Power { PowerTask = new AddEnchantmentTask("ULD_292ae", EntityType.SOURCE) });
            Add(54583, "ULD_292ae", new Power { Enchant = new Enchant(Effects.AttackHealth_N(2)) });
            Add(54582, "ULD_292b", new Power { PowerTask = new SummonCopyTask(EntityType.SOURCE) });
        }

        private static bool HoldsLargeSpell(IPlayable p) => p.Controller.HandZone.Any(x => x is Spell && x.Cost >= 5);
        private static bool Highlander(IPlayable p) => SelfCondition.IsNoDupeInDeck.Eval(p);

        private static void Bees(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion victim)) return;
            var swarm = new List<Minion>();
            while (swarm.Count < 4 && !c.BoardZone.IsFull)
            {
                var bee = (Minion)Entity.FromCard(c, Cards.FromId("ULD_134t"));
                swarm.Add(bee);
                Generic.SummonBlock(g, bee, -1, s);
            }
            foreach (var bee in swarm)
            {
                if (victim.IsDead || victim.Zone?.Type != Zone.PLAY || victim.Untouchable || g.State == State.COMPLETE) break;
                if (bee.IsDead || bee.Zone != c.BoardZone) continue;
                new AttackTask(EntityType.SOURCE, EntityType.TARGET).Process(g, c, bee, victim);
                g.DeathProcessingAndAuraUpdate();
            }
        }
    }
}
