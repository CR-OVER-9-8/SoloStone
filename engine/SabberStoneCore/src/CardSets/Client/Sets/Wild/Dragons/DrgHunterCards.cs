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

namespace SabberStoneCore.CardSets.Client.Sets.Wild.Dragons
{
    internal static class DrgHunterCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null) => register(dbfId, id, configure);

            Register(54922, "DRG_006", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.PoweredUpWhen(LegacyPoweredUpRules.HoldingDragon);
                card.Power = new Power { PowerTask = new CustomTask(CorrosiveBreath) };
            });
            Register(54923, "DRG_007", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.SELF, "DRG_007e") { Condition = new SelfCondition(ControlsDragon), Restless = true }
            });
            Register(54931, "DRG_007e", card => DragonsModules.ConfigureEnchant(card, Effects.Immune));
            Register(54926, "DRG_010", card => card.Power = new Power { PowerTask = new CustomTask(DrawRushMinion) });
            Register(55640, "DRG_095", card => card.Power = new Power { PowerTask = new CustomTask(SetEnemyMinionHealth) });
            Register(55641, "DRG_095e", card => DragonsModules.ConfigureEnchant(card, Effects.SetMaxHealth(1)));

            Register(55288, "DRG_251", card => DragonsModules.ConfigureSidequest(card, 3, SummonGryphon,
                new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(IsRushMinion),
                    SingleTask = new CustomTask(AdvanceSidequest)
                }));
            Register(55821, "DRG_251t");

            Register(55291, "DRG_252", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.INSPIRE)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(CastSecretFromDeck)
                }
            });
            Register(55292, "DRG_253", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.CONTROLLER, new Effect(GameTag.STEADY_SHOT_CAN_TARGET, EffectOperator.SET, 1))
            });
            Register(55294, "DRG_254", card => card.Power = new Power { PowerTask = new DiscoverTask(DiscoverType.DRAGON) });

            Register(55301, "DRG_255", card => DragonsModules.ConfigureSidequest(card, 3, SummonLeperGnomes,
                new Trigger(TriggerType.INSPIRE)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(AdvanceSidequest)
                }));
            Register(57937, "DRG_255t2", card => card.Power = new Power
            {
                DeathrattleTask = new DamageTask(2, EntityType.OP_HERO)
            });
            Register(55303, "DRG_256", Dragonbane.Configure);
        }

        private static void CorrosiveBreath(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            bool holdingDragon = LegacyPoweredUpRules.HoldingDragon((IPlayable)source);
            new DamageTask(3, EntityType.TARGET, spellDmg: true).Process(game, c, source, target, stack);
            if (holdingDragon)
                new DamageTask(3, EntityType.OP_HERO, spellDmg: true).Process(game, c, source, target, stack);
        }

        private static bool ControlsDragon(IPlayable source) =>
            source.Controller.BoardZone.AnyInteractable(minion => !minion.IsDead && minion.IsRace(Race.DRAGON));

        private static bool IsRushMinion(IPlayable entity) => entity is Minion minion && minion.IsRush;

        private static void DrawRushMinion(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var minions = c.DeckZone.OfType<Minion>().Where(IsRushMinion).ToArray();
            if (minions.Length == 0) return;
            var minion = minions.Length == 1 ? minions[0] : minions[game.Random.Next(minions.Length)];
            if (minions.Length > 1) game.OnRandomHappened(true);
            Generic.Draw(c, minion);
        }

        private static void SetEnemyMinionHealth(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var enchantment = Cards.FromId("DRG_095e");
            foreach (var minion in c.Opponent.BoardZone.Interactable.Where(minion => !minion.IsDead).ToArray())
                Generic.AddEnchantmentBlock(game, enchantment, (IPlayable)source, minion);
        }

        // QuestRules activates these triggers on installation in SecretZone.
        private static void AdvanceSidequest(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is Spell quest) QuestRules.Advance(quest);
        }

        private static void SummonGryphon(Spell quest) =>
            DragonsModules.SummonMinion(quest.Game, quest.Controller, quest, "DRG_251t");

        private static void SummonLeperGnomes(Spell quest) =>
            DragonsModules.SummonMinion(quest.Game, quest.Controller, quest, "DRG_255t2", 3);

        private static void CastSecretFromDeck(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (c.SecretZone.IsFull) return;
            var secrets = c.DeckZone.OfType<Spell>()
                .Where(spell => spell.IsSecret && !c.SecretZone.HasSameCard(spell.Card)).ToArray();
            if (secrets.Length == 0) return;
            var secret = secrets.Length == 1 ? secrets[0] : secrets[game.Random.Next(secrets.Length)];
            if (secrets.Length > 1) game.OnRandomHappened(true);
            ComplexTask.PlaceSecretFromDeck(secret);
        }
    }
}
