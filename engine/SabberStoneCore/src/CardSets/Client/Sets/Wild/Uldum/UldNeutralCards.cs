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
    internal static class UldNeutralCards
    {
        private static bool HasQuest(IPlayable source) =>
            source.Controller.SecretZone.Quest != null || source.Controller.SecretZone.ModernQuests.Count > 0;

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void CardModule(int dbf, string id, Power power = null, Action<Card> configure = null)
            {
                register(dbf, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    if (power != null) card.Power = power;
                    configure?.Invoke(card);
                });
            }

            CardModule(53947, "ULD_157", new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
            {
                if (HasQuest((IPlayable)s)) Generic.Draw(c);
            }) }, card => card.PoweredUpWhen(HasQuest));
            CardModule(54077, "ULD_174", new Power { DeathrattleTask = new SummonTask("ULD_174t", SummonSide.DEATHRATTLE) });
            CardModule(54570, "ULD_174t");
            CardModule(54147, "ULD_177", new Power { DeathrattleTask = new DrawTask(8) });
            CardModule(54148, "ULD_178", configure: Siamat.Configure);
            CardModule(54153, "ULD_179", new Power { Aura = new Aura(AuraType.BOARD, "ULD_179e") {
                Condition = SelfCondition.HasTaunt, Restless = true
            } });
            CardModule(54808, "ULD_179e", new Power { Enchant = new Enchant(Effects.Attack_N(2)) });
            CardModule(54256, "ULD_182", new Power { Trigger = new Trigger(TriggerType.TURN_END) {
                TriggerSource = TriggerSource.FRIENDLY,
                SingleTask = ComplexTask.Create(new RandomTask(1, EntityType.MINIONS_NOSOURCE), new DamageTask(1, EntityType.STACK))
            } });
            CardModule(54257, "ULD_183", new Power { DeathrattleTask = ComplexTask.Create(
                new IncludeTask(EntityType.HAND), new FilterStackTask(SelfCondition.IsMinion),
                new AddEnchantmentTask("ULD_183e", EntityType.STACK)) });
            CardModule(54258, "ULD_183e", new Power { Enchant = new Enchant(Effects.AttackHealth_N(3)) });
            CardModule(54259, "ULD_184", new Power { DeathrattleTask = new DamageTask(3, EntityType.OP_HERO) });
            CardModule(54260, "ULD_185", new Power { Aura = new EnrageEffect(AuraType.SELF, "ULD_185e") });
            CardModule(54811, "ULD_185e", new Power { Enchant = new Enchant(Effects.Attack_N(2)) });
            CardModule(54264, "ULD_188", new Power { PowerTask = new DiscoverTask(tagValueCriteria: (GameTag.COST, RelaSign.EQ, 4)) });
            CardModule(54265, "ULD_189", new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                Generic.AddEnchantmentBlock(g, Cards.FromId("ULD_189e"), (Minion)s, s, ((Minion)s).Health)) });
            CardModule(54266, "ULD_189e", new Power { Enchant = new Enchant(Effects.Health_N(0)) { UseScriptTag = true } });
            CardModule(54267, "ULD_190", new Power { PowerTask = new DamageTask(5, EntityType.TARGET) },
                card => card.SetPlayRequirements(new Dictionary<PlayReq, int> { [PlayReq.REQ_TARGET_IF_AVAILABLE] = 0 }));
            CardModule(54269, "ULD_191", configure: BeamingSidekick.Configure);
            CardModule(54272, "ULD_193");
            CardModule(54273, "ULD_194");
            CardModule(54276, "ULD_196", new Power { PowerTask = ComplexTask.Create(new IncludeAdjacentTask(EntityType.SOURCE),
                new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var m in stack.Playables.OfType<Minion>().Where(m => m.Damage > 0))
                        m.TakeHeal((IPlayable)s, m.Damage);
                })) });
            CardModule(54278, "ULD_197", new Power { PowerTask = new AddEnchantmentTask("ULD_197e", EntityType.OP_MINIONS) });
            CardModule(54279, "ULD_197e", new Power { Enchant = new Enchant(Effects.Attack_N(-2)) { IsOneTurnEffect = true } });
            CardModule(53402, "ULD_205");
            CardModule(53409, "ULD_208", new Power { DeathrattleTask = new HealTask(3, EntityType.HERO) });
            CardModule(53438, "ULD_214", new Power { Aura = new Aura(AuraType.OP_HAND, "ULD_214e") });
            CardModule(54809, "ULD_214e", new Power { Enchant = new Enchant(Effects.ReduceCost(1)) });
            CardModule(53439, "ULD_215", new Power { Trigger = new Trigger(TriggerType.TURN_END) {
                TriggerSource = TriggerSource.FRIENDLY, SingleTask = new SummonTask("ULD_215t", SummonSide.RIGHT)
            } });
            CardModule(54494, "ULD_215t");
            CardModule(53788, "ULD_250", new Power { DeathrattleTask = new AddCardTo("ULD_215t", EntityType.HAND, 2) });
            CardModule(53970, "ULD_271", configure: InjuredTolvir.Configure);
            CardModule(54000, "ULD_274");
            CardModule(54002, "ULD_275");
            CardModule(54204, "ULD_290", new Power { Trigger = new Trigger(TriggerType.PLAY_MINION) {
                TriggerSource = TriggerSource.FRIENDLY,
                SingleTask = ComplexTask.Create(new IncludeTask(EntityType.HAND), new FilterStackTask(SelfCondition.IsMinion),
                    new RandomTask(1, EntityType.STACK), new AddEnchantmentTask("ULD_290e", EntityType.STACK))
            } });
            CardModule(54731, "ULD_290e", new Power { Enchant = new Enchant(Effects.AttackHealth_N(1)) });
            CardModule(54433, "ULD_450");
            CardModule(54488, "ULD_719", new Power { PowerTask = new SummonTask("ULD_719", 2) });
            CardModule(54495, "ULD_721");
            CardModule(54730, "ULD_723");
        }
    }
}
