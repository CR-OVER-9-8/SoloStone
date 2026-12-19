using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild.Dragons
{
    internal static class DrgDruidCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null) => register(dbfId, id, configure);

            Register(55262, "DRG_051", card => DragonsModules.ConfigureSidequest(card, 10, RecruitMinion,
                new Trigger(TriggerType.AFTER_PLAY_CARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = SelfCondition.IsMinion,
                    SingleTask = new CustomTask(CountMinionPayment)
                }));

            ChooseOneOptions.Overrides["DRG_311"] = new[] { "DRG_311b", "DRG_311a" };
            Register(55039, "DRG_311", card => card.Power = new Power());
            Register(55040, "DRG_311a", card =>
                DragonsModules.ConfigureSummonSpell(card, new SummonTask("DRG_311t", SummonSide.SPELL)));
            Register(55041, "DRG_311b", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new AddEnchantmentTask("DRG_311e", EntityType.TARGET) };
            });
            Register(55820, "DRG_311e", card => DragonsModules.ConfigureEnchant(card, false, Effects.Health_N(2), Effects.TauntEff));
            Register(56371, "DRG_311t");
            Register(55038, "DRG_312", card => card.Power = new Power { PowerTask = new SummonTask("DRG_311t") });
            Register(55037, "DRG_313", card => card.Power = new Power { PowerTask = new DiscoverTask(DiscoverType.DRAGON) });
            Register(55036, "DRG_314", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(TreantDiscount),
                PowerTask = new DrawTask(2)
            });

            Register(55035, "DRG_315", card => card.Power = new Power { PowerTask = new CustomTask(Embiggen) });
            Register(55043, "DRG_315e", card => DragonsModules.ConfigureEnchant(card, false, Effects.AttackHealth_N(2)));
            Register(55044, "DRG_315e2", card => DragonsModules.ConfigureEnchant(card, Effects.AddCost(1)));

            Register(55033, "DRG_317", card => DragonsModules.ConfigureSidequest(card, 2, AddClaws,
                new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(attacker => attacker == attacker.Controller.Hero),
                    SingleTask = new CustomTask(CountHeroAttack)
                }));

            Register(55031, "DRG_319", card => card.Power = new Power { PowerTask = new CustomTask(EmpowerTreants) });
            Register(55343, "DRG_319e4", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.BOARD, "DRG_319e5") { Condition = new SelfCondition(IsLiveTreant) }
            });
            Register(55345, "DRG_319e5", card => DragonsModules.ConfigureEnchant(card, false, Effects.AttackHealth_N(1)));

            Register(55030, "DRG_320", card => card.Power = new Power { PowerTask = new AddCardTo("DRG_320t", EntityType.DECK, 7) });
            Register(55778, "DRG_320t", card =>
            {
                card.Tags[GameTag.CASTSWHENDRAWN] = 1;
                card.Power = new Power
                {
                    PowerTask = new CustomTask(SummonRandomDragon),
                    TopdeckTask = new CustomTask(CastDreamPortal)
                };
            });
        }

        // QuestRules installs the listener in SecretZone and removes it when the sidequest completes.
        private static void CountMinionPayment(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is Spell quest && game.CurrentEventData?.EventSource is Minion minion)
            {
                int spent = game.HistoryFacts.Query.Payments().LastOrDefault(payment =>
                    payment.ControllerId == c.Id && payment.EntityId == minion.Id
                    && payment.ActionKind == HistoryPaymentKind.Play)?.Mana ?? 0;
                QuestRules.Advance(quest, spent);
            }
        }

        private static void RecruitMinion(Spell quest)
        {
            var c = quest.Controller;
            if (c.BoardZone.IsFull) return;
            var minions = c.DeckZone.OfType<Minion>().ToArray();
            if (minions.Length == 0) return;
            var minion = minions.Length == 1 ? minions[0] : minions[c.Game.Random.Next(minions.Length)];
            if (minions.Length > 1) c.Game.OnRandomHappened(true);
            c.DeckZone.Remove(minion);
            Generic.SummonBlock(c.Game, minion, -1, quest);
        }

        private static bool IsLiveTreant(IPlayable entity) =>
            entity is Minion minion && !minion.IsDead && !minion.Untouchable && DragonsModules.IsTreant(minion);

        private static int TreantDiscount(IPlayable card) => 2 * card.Controller.BoardZone.CountInteractable(IsLiveTreant);

        private static void Embiggen(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            foreach (var minion in c.DeckZone.OfType<Minion>())
            {
                Generic.AddEnchantmentBlock(game, Cards.FromId("DRG_315e"), (IPlayable)source, minion);
                if (minion.Cost < 10)
                    Generic.AddEnchantmentBlock(game, Cards.FromId("DRG_315e2"), (IPlayable)source, minion);
            }
        }

        private static void CountHeroAttack(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is Spell quest) QuestRules.Advance(quest);
        }

        private static void AddClaws(Spell quest)
        {
            for (int i = 0; i < 3; i++)
                DragonsModules.AddCardToHand(quest.Controller, quest, Cards.FromId("CS2_005"));
        }

        private static void EmpowerTreants(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack) =>
            Generic.AddEnchantmentBlock(game, Cards.FromId("DRG_319e4"), (IPlayable)source, c);

        private static void SummonRandomDragon(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (c.BoardZone.IsFull) return;
            var dragons = Cards.RandomPool(game, PoolDestination.Summon, source, c).All
                .Where(card => card.Type == CardType.MINION && card.IsRace(Race.DRAGON)).ToArray();
            if (dragons.Length == 0) return;
            var dragon = dragons.Length == 1 ? dragons[0] : dragons[game.Random.Next(dragons.Length)];
            if (dragons.Length > 1) game.OnRandomHappened(true);
            Generic.SummonBlock(game, (Minion)Entity.FromCard(c, dragon), -1, source);
        }

        private static void CastDreamPortal(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            new PlayTask(PlayType.SPELL).Process(game, c, source, null,
                new TaskStack { Playables = new[] { (IPlayable)source } });
            Generic.Draw(c);
        }
    }
}
