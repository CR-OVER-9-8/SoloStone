using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild.Dragons
{
    /// <summary>
    /// Descent of Dragons (DRG, Set 1347) and Galakrond's Awakening (YOD, Set 1403) Wild wave card modules.
    /// Registered via WildModules so they never enter StandardSets or legacy random pools.
    /// </summary>
    internal static class DragonsModules
    {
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

            GalakrondCards.Apply(Register);
            DrgWarriorCards.Apply(Register);
            DrgRogueCards.Apply(Register);
            DrgWarlockCards.Apply(Register);
            DrgShamanCards.Apply(Register);
            DrgPriestCards.Apply(Register);
            DrgDruidCards.Apply(Register);
            DrgHunterCards.Apply(Register);
            DrgMageCards.Apply(Register);
            DrgPaladinCards.Apply(Register);
            DrgNeutralCardsA.Apply(Register);
            DrgNeutralCardsB.Apply(Register);
            YodClassCards.Apply(Register);
            YodNeutralCards.Apply(Register);
        }

        internal static void ConfigureEnchant(Card card, IEffect effect, bool oneTurn = false) =>
            card.Power = new Power { Enchant = new Enchant(effect) { IsOneTurnEffect = oneTurn } };

        internal static void ConfigureEnchant(Card card, bool oneTurn, params IEffect[] effects) =>
            card.Power = new Power { Enchant = new Enchant(effects) { IsOneTurnEffect = oneTurn } };

        internal static void ConfigureSummonSpell(Card card, ISimpleTask task)
        {
            card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
            card.Power = new Power { PowerTask = task };
        }

        internal static void ConfigureSidequest(Card card, int requiredProgress, Action<Spell> reward, Trigger trigger)
        {
            QuestDefinition.Register(new QuestDefinition(card.AssetId, requiredProgress, QuestRewardKind.CardToHand, card.Id));
            QuestRules.RegisterCustomReward(card.AssetId, reward);
            card.Power = new Power { Trigger = trigger };
        }

        internal static bool DeckHasNoNeutralCards(IPlayable source) =>
            source != null && source.Controller.DeckZone.All(e => e.Card.Class != CardClass.NEUTRAL);

        internal static bool HasOverloadedMana(IPlayable source) =>
            source != null && (source.Controller.OverloadLocked > 0 || source.Controller.OverloadOwed > 0);

        internal static bool OpponentControlsDragon(IPlayable source) =>
            source != null && source.Controller.Opponent.BoardZone.AnyInteractable(m => !m.IsDead && m.IsRace(Race.DRAGON));

        internal static bool ControlsMech(IPlayable source) =>
            source != null && source.Controller.BoardZone.AnyInteractable(m => m != source && !m.IsDead && m.IsRace(Race.MECHANICAL));

        internal static bool ControlsQuest(IPlayable source) =>
            source != null && QuestRules.ControlsQuest(source.Controller);

        internal static bool HasPlayedQuest(IPlayable source) =>
            source != null && QuestRules.HasPlayedQuest(source.Controller);

        internal static bool HoldingFivePlusSpell(IPlayable source) =>
            source != null && source.Controller.HandZone.Any(e => e != source && e is Spell && e.Cost >= 5);

        internal static bool IsHighlanderDeck(IPlayable source) =>
            source != null && source.Controller.DeckZone.GroupBy(e => e.Card.Identity).All(g => g.Count() == 1);

        internal static bool IsTreant(Minion minion) =>
            minion != null && (minion.Card.Name == "Treant" || minion.Card.Id.EndsWith("t", StringComparison.Ordinal) && minion.Card.Name.Contains("Treant"));

        internal static bool IsLackey(Card card) =>
            card != null && (card.Id == "DAL_613" || card.Id == "DAL_614" || card.Id == "DAL_615"
                || card.Id == "DAL_739" || card.Id == "DAL_741" || card.Id == "ULD_616" || card.Id == "DRG_052");

        internal static void SummonMinion(Game game, Controller controller, IEntity source, string cardId, int count = 1)
        {
            var tokenCard = Cards.FromId(cardId);
            for (int i = 0; i < count && !controller.BoardZone.IsFull; i++)
            {
                var minion = (Minion)Entity.FromCard(controller, tokenCard, new EntityData
                {
                    [GameTag.ZONE] = (int)Zone.PLAY,
                    [GameTag.DISPLAYED_CREATOR] = source?.Id ?? controller.Hero.Id
                });
                Generic.SummonBlock(game, minion, -1, source);
            }
        }

        internal static void SummonExactCopy(Game game, Controller controller, IEntity source, Minion original)
        {
            if (original == null || controller.BoardZone.IsFull) return;
            new SummonCopyTask(EntityType.TARGET).Process(game, controller, source, original);
        }

        internal static IPlayable AddCardToHand(Controller controller, IEntity source, Card card)
        {
            if (controller.HandZone.IsFull || card == null) return null;
            var created = Entity.FromCard(controller, card, new EntityData
            {
                [GameTag.ZONE] = (int)Zone.HAND,
                [GameTag.DISPLAYED_CREATOR] = source?.Id ?? controller.Hero.Id
            });
            Generic.AddHandPhase(controller, created);
            return created;
        }

        internal static IDisposable SubSpell(Game game, int sourceId, int targetId, string prefab) =>
            SubSpell(game, sourceId, new List<int> { targetId }, prefab);

        internal static IDisposable SubSpell(Game game, int sourceId, List<int> targets, string prefab)
        {
            if (game == null || !game.History || string.IsNullOrEmpty(prefab)) return null;
            game.PowerHistory.Add(new Kettle.PowerHistorySubSpellStart
            {
                Source = sourceId,
                SpellPrefabGuid = prefab,
                Targets = targets ?? new List<int>()
            });
            return new SubSpellEnd(game);
        }

        private sealed class SubSpellEnd : IDisposable
        {
            private readonly Game _game;
            internal SubSpellEnd(Game game) { _game = game; }
            public void Dispose() => _game.PowerHistory.Add(new Kettle.PowerHistorySubSpellEnd());
        }
    }
}
