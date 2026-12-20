using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild.Dragons
{
    internal static class DrgPaladinCards
    {
        private static bool InSecretZone(IPlayable source) => source.Zone.Type == Zone.SECRET;

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null) => register(dbfId, id, configure);

            Register(54924, "DRG_008", card => DragonsModules.ConfigureSidequest(card, 5, RighteousCauseReward,
                new Trigger(TriggerType.AFTER_SUMMON)
                {
                    OwnerCondition = new SelfCondition(InSecretZone),
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(RighteousCause)
                }));
            Register(55554, "DRG_008e", card => DragonsModules.ConfigureEnchant(card, false, Effects.AttackHealth_N(1)));

            Register(55048, "DRG_226", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 } });
                card.Power = new Power { PowerTask = new HealTask(8, EntityType.TARGET) };
            });
            Register(55056, "DRG_229", card => card.Power = new Power { PowerTask = new DiscoverTask(DiscoverType.DRAGON) });

            Register(55067, "DRG_231", card =>
            {
                card.PoweredUpWhen(DragonsModules.DeckHasNoNeutralCards);
                card.Power = new Power { PowerTask = new CustomTask(LightforgedCrusader) };
            });
            Register(55068, "DRG_232", card =>
            {
                card.PoweredUpWhen(DragonsModules.DeckHasNoNeutralCards);
                card.Power = new Power { PowerTask = new CustomTask(LightforgedZealot) };
            });
            Register(57936, "DRG_232t", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new HealTask(2, EntityType.HERO)
                }
            });

            Register(55069, "DRG_233", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.PoweredUpWhen(LegacyPoweredUpRules.HoldingDragon);
                card.Power = new Power { PowerTask = new CustomTask(SandBreath) };
            });
            Register(55070, "DRG_233e", card => DragonsModules.ConfigureEnchant(card, false, Effects.Attack_N(1), Effects.Health_N(2)));

            Register(55072, "DRG_235", card => card.Power = new Power { DeathrattleTask = new CustomTask(PassTalritha) });
            Register(60710, "DRG_235d");
            Register(55073, "DRG_235e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(3)),
                DeathrattleTask = new CustomTask(PassTalritha)
            });

            Register(55342, "DRG_258", card =>
            {
                card.ConsumesHistory = true;
                DragonsModules.ConfigureSidequest(card, 1, SanctuaryReward, new Trigger(TriggerType.TURN_START)
                {
                    OwnerCondition = new SelfCondition(InSecretZone),
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(Sanctuary)
                });
            });
            Register(57723, "DRG_258t");

            Register(54919, "DRG_309", card => card.Power = new Power { PowerTask = new ManaCrystalSetTask(10) });
        }

        private static void RighteousCause(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (target is Minion && target.Controller == c) QuestRules.Advance((Spell)source);
        }

        private static void RighteousCauseReward(Spell quest)
        {
            var buff = Cards.FromId("DRG_008e");
            foreach (var minion in quest.Controller.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                Generic.AddEnchantmentBlock(quest.Game, buff, quest, minion);
        }

        private static void LightforgedCrusader(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!DragonsModules.DeckHasNoNeutralCards((IPlayable)source)) return;

            var cards = RandomCardTask.GetCardList(source, cardClass: CardClass.PALADIN, controller: c);
            for (int i = 0; i < 5 && cards.Count > 0 && !c.HandZone.IsFull; i++)
            {
                DragonsModules.AddCardToHand(c, source, cards[game.Random.Next(cards.Count)]);
                game.OnRandomHappened(true);
            }
        }

        private static void LightforgedZealot(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (DragonsModules.DeckHasNoNeutralCards((IPlayable)source))
                new WeaponTask("DRG_232t").Process(game, c, source, target, stack);
        }

        private static void SandBreath(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (target is not Minion minion) return;
            bool dragon = LegacyPoweredUpRules.HoldingDragon((IPlayable)source);
            Generic.AddEnchantmentBlock(game, Cards.FromId("DRG_233e"), (IPlayable)source, minion);
            if (dragon) minion.HasDivineShield = true;
        }

        private static void PassTalritha(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var dragons = c.HandZone.OfType<Minion>().Where(m => m.IsRace(Race.DRAGON)).ToArray();
            if (dragons.Length == 0) return;

            int index = dragons.Length == 1 ? 0 : game.Random.Next(dragons.Length);
            if (dragons.Length > 1) game.OnRandomHappened(true);
            Generic.AddEnchantmentBlock(game, Cards.FromId("DRG_235e"), (IPlayable)source, dragons[index]);
        }

        private static void Sanctuary(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var query = game.HistoryFacts.Query;
            bool tookDamage = query.Damage(query.SincePreviousTurnEnded(c.Id))
                .Any(hit => hit.Turn < game.Turn && hit.VictimType == CardType.HERO && hit.VictimControllerId == c.Id);
            if (!tookDamage)
                QuestRules.Advance((Spell)source);
        }

        private static void SanctuaryReward(Spell quest) =>
            DragonsModules.SummonMinion(quest.Game, quest.Controller, quest, "DRG_258t");
    }
}
