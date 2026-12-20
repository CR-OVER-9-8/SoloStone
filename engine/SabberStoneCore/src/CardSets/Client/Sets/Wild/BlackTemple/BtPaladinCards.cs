using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild.BlackTemple
{
    /// <summary>
    /// Ashes of Outland (BT) Paladin cards for Wild Wave 7 (the non-legendary prints; Murgur Murgurgle and
    /// Lady Liadrin land with a later phase). The Librams discount through one private controller tag so the
    /// reduction survives clones, snapshots and returns-to-hand; Aldor Attendant/Truthseeker feed it.
    /// </summary>
    internal static class BtPaladinCards
    {
        // Private controller tag: total Libram cost reduction granted this game (Aldor Attendant +1, Aldor Truthseeker +2).
        // >= 1000 keeps it out of published history; 34800 is CannonRules.FiresThisGame's precedent, 34801 is free.
        private const GameTag LibramDiscount = (GameTag)34801;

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

            // Imprisoned Sungill — Dormant for 2 turns; when this awakens, summon two 1/1 Murlocs.
            Register(56392, "BT_009", card => card.Dormant = new DormantDefinition(2, null, onAwaken: new SummonTask("BT_009t", 2)));
            Register(57920, "BT_009t");

            // Libram of Justice — equip a 1/4 weapon; change the Health of all enemy minions to 1.
            Register(56394, "BT_011", card => card.Power = new Power {
                PowerTask = new CustomTask(EquipAndJudge),
                Aura = new AdaptiveCostEffect(p => p.Controller[LibramDiscount])
            });
            Register(56405, "BT_011e", card => BlackTempleCards.ConfigureEnchant(card, Effects.SetMaxHealth(1)));
            Register(57738, "BT_011t");

            // Underlight Angling Rod — after your hero attacks, add a random Murloc to your hand.
            Register(56443, "BT_018", card => card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                TriggerSource = TriggerSource.HERO,
                SingleTask = ComplexTask.Create(new RandomCardTask(CardType.MINION, CardClass.INVALID, Race.MURLOC),
                    new AddStackTo(EntityType.HAND))
            } });

            // Aldor Attendant — Battlecry: reduce the Cost of your Librams by (1) this game.
            Register(56445, "BT_020", card => card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => c[LibramDiscount] += 1) });
            Register(57473, "BT_020e");

            // Libram of Hope — restore 8 Health; summon an 8/8 Guardian with Taunt and Divine Shield.
            Register(56554, "BT_024", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power {
                    PowerTask = ComplexTask.Create(new HealTask(8, EntityType.TARGET), new SummonTask("BT_024t")),
                    Aura = new AdaptiveCostEffect(p => p.Controller[LibramDiscount])
                };
            });
            Register(57471, "BT_024t");

            // Libram of Wisdom — give a minion +1/+1 and a Deathrattle that adds this spell to your hand.
            Register(56555, "BT_025", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power {
                    PowerTask = new AddEnchantmentTask("BT_025e", EntityType.TARGET),
                    Aura = new AdaptiveCostEffect(p => p.Controller[LibramDiscount])
                };
            });
            Register(57472, "BT_025e", card => card.Power = new Power {
                Enchant = new Enchant(Effects.Attack_N(1), Effects.Health_N(1)),
                DeathrattleTask = new CustomTask((game, c, source, target, stack) =>
                {
                    using (game.History ? game.PowerHistory.CardSubSpell("BT_025", c.Hero.Id) : null)
                        new AddCardTo("BT_025", EntityType.HAND).Process(game, c, source, target, stack);
                })
            });

            // Aldor Truthseeker — Taunt; Battlecry: reduce the Cost of your Librams by (2) this game.
            Register(56556, "BT_026", card => card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => c[LibramDiscount] += 2) });
            Register(57737, "BT_026e");

            // Hand of A'dal — give a minion +2/+1; draw a card. BT_292e lives in the CORE module.
            Register(57546, "BT_292", HandOfAdal.Configure);
        }

        private static void EquipAndJudge(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            new WeaponTask("BT_011t").Process(game, c, source, null, stack);
            var judge = Cards.FromId("BT_011e");
            foreach (var minion in c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                Generic.AddEnchantmentBlock(game, judge, (IPlayable)source, minion);
        }
    }
}
