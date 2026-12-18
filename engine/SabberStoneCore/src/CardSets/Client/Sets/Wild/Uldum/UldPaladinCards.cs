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
    internal static class UldPaladinCards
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

            Add(53827, "ULD_143", new Power { PowerTask = new AddEnchantmentTask("ULD_143e", EntityType.TARGET) },
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            Add(53828, "ULD_143e", new Power { Enchant = new Enchant(Effects.Attack_N(4), Effects.Health_N(4),
                Effects.TauntEff, new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1)) });
            Add(53832, "ULD_145", new Power { Trigger = new Trigger(TriggerType.SUMMON) {
                TriggerSource = TriggerSource.MINIONS_EXCEPT_SELF, SingleTask = new AddEnchantmentTask("ULD_145e", EntityType.SOURCE)
            } });
            Add(53833, "ULD_145e", new Power { Enchant = new Enchant(Effects.Attack_N(1)) });
            Add(53408, "ULD_207");
            Add(54037, "ULD_438", new Power { DeathrattleTask = ComplexTask.DrawFromDeck(2,
                new SelfCondition(p => p is Minion m && m.Health == 1)) });
            Add(54038, "ULD_439", new Power { PowerTask = new AddCardTo("ULD_439t", EntityType.HAND, 2) });
            Add(54039, "ULD_439t");
            register(53379, "ULD_500", card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.PoweredUpWhen(Highlander);
                card.Power = new Power { PowerTask = new DecisionBattlecryTask("client/ULD_500/v1",
                    new DiscoverThenContinueTask(FinleyOffers, DiscoverRealRules.PrepareDiscover),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        // The native panel owns the offered entity. Equip a fresh power so
                        // the enlarged Discover actor can retire when the panel closes.
                        var chosen = stack.Playables.FirstOrDefault();
                        if (chosen != null) new ReplaceHeroPower(chosen.Card).Process(g, c, s, null);
                    })) };
            });
            Add(54427, "ULD_716", new Power { PowerTask = new RecruitTask(7, SelfCondition.IsRace(Race.MURLOC)) },
                PlayReq.REQ_NUM_MINION_SLOTS);
            Add(54806, "ULD_728", new Power { PowerTask = new AddEnchantmentTask("ULD_728e", EntityType.TARGET) },
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            Add(57747, "ULD_728e", new Power { Enchant = new Enchant(Effects.SetAttackHealth(1)) });
        }

        private static bool Highlander(IPlayable source) => SelfCondition.IsNoDupeInDeck.Eval(source);

        private static Card[] FinleyOffers(Game g, Controller c, IEntity s, TaskStack stack)
        {
            if (!Highlander((IPlayable)s)) return Array.Empty<Card>();
            var options = new[] { "AT_132_DRUID", "AT_132_HUNTER", "AT_132_MAGE", "AT_132_PALADIN",
                "AT_132_PRIEST", "AT_132_SHAMAN", "AT_132_ROGUE", "AT_132_WARLOCK", "AT_132_WARRIOR",
                "HERO_10bp2", "HERO_11bp2" }.Select(id => Cards.FromId(id))
                .Where(power => power != null && !power.IsSameCardAs(c.Hero.HeroPower.Card)).ToArray();
            return DiscoverTask.GetChoices(new[] { options }, 3, g.Random);
        }
    }
}
