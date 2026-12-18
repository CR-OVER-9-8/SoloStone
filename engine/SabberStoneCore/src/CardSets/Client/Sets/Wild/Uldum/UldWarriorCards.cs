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
    internal static class UldWarriorCards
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

            Add(54274, "ULD_195", new Power { PowerTask = new DiscoverTask(DiscoverType.TAUNT) });
            Add(53407, "ULD_206");
            Add(53791, "ULD_253", new Power { PowerTask = new SummonCopyTask(EntityType.SOURCE) });
            Add(53796, "ULD_256", new Power { PowerTask = BuffTaunts("ULD_256e") });
            Add(54490, "ULD_256e", new Power { Enchant = new Enchant(Effects.AttackHealth_N(2)) });
            Add(53800, "ULD_258", new Power { Trigger = new Trigger(TriggerType.TURN_END) {
                TriggerSource = TriggerSource.FRIENDLY, SingleTask = BuffTaunts("ULD_258e")
            } });
            Add(53801, "ULD_258e", new Power { Enchant = new Enchant(Effects.AttackHealth_N(2)) });
            Add(54386, "ULD_707", new Power { PowerTask = ComplexTask.Create(
                new IncludeTask(EntityType.ALLMINIONS), new FilterStackTask(SelfCondition.IsDamaged),
                new DestroyTask(EntityType.STACK)) });
            Add(54389, "ULD_708", new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                TriggerSource = TriggerSource.HERO, SingleTask = new AddLackeyTask(1)
            } });
            Add(54390, "ULD_709", new Power { Trigger = new Trigger(TriggerType.ATTACK) {
                TriggerSource = TriggerSource.HERO, SingleTask = new ArmorTask(5)
            } });
            Add(54492, "ULD_720", new Power { PowerTask = new SummonCopyTask(EntityType.TARGET) },
                PlayReq.REQ_TARGET_IF_AVAILABLE, PlayReq.REQ_FRIENDLY_TARGET, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_DAMAGED_TARGET);
        }

        private static ISimpleTask BuffTaunts(string enchantment) => ComplexTask.Create(
            new IncludeTask(EntityType.HAND), new FilterStackTask(SelfCondition.HasTaunt),
            new AddEnchantmentTask(enchantment, EntityType.STACK));
    }
}
