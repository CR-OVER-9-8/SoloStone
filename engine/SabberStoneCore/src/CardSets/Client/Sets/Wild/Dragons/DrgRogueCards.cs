using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Sets.Wild.Dragons
{
    internal static class DrgRogueCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null) => register(dbfId, id, configure);

            Register(55094, "DRG_027", card =>
            {
                card.PoweredUpWhen(GalakrondRules.HasInvokedTwice);
                card.Power = new Power { PowerTask = new CustomTask(AddCoins) };
            });
            Register(55095, "DRG_028", card => card.Power = new Power { PowerTask = new CustomTask(DragonHoard) });
            Register(55097, "DRG_030", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = ComplexTask.Create(
                    new AddEnchantmentTask("DRG_030e", EntityType.TARGET), new CustomTask(Invoke)) };
            });
            Register(55875, "DRG_030e", card => DragonsModules.ConfigureEnchant(card, Effects.Attack_N(1)));
            Register(55099, "DRG_031", card =>
            {
                card.PoweredUpWhen(ComboReady);
                card.Power = new Power { ComboTask = new CustomTask(DrawAndCopyDeathrattle), InfoCardId = "DRG_031e" };
            });
            Register(55107, "DRG_031e");
            Register(55101, "DRG_033", card =>
            {
                card.PoweredUpWhen(LegacyPoweredUpRules.HoldingDragon);
                card.Power = new Power { Aura = new AdaptiveCostEffect(CandleBreathDiscount), PowerTask = new DrawTask(3) };
            });
            Register(55102, "DRG_034", card =>
            {
                card.ConsumesHistory = true;
                card.Power = new Power { PowerTask = new CustomTask(DrawAddedCards) };
            });
            Register(55103, "DRG_035", card => card.Power = new Power { PowerTask = new AddCardTo("DRG_035t", EntityType.HAND, 2) });
            Register(56044, "DRG_035t");
            Register(55104, "DRG_036", card => card.Power = new Power { DeathrattleTask = new AddCardTo("DRG_036t", EntityType.DECK) });
            Register(55111, "DRG_036t", card =>
            {
                card.Tags[GameTag.CASTSWHENDRAWN] = 1;
                DragonsModules.ConfigureSummonSpell(card, new SummonTask("DRG_036", SummonSide.SPELL));
                card.Power.TopdeckTask = new CustomTask(CastCandle);
            });
            Register(55105, "DRG_037", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(DestroyCopies) };
            });
            Register(55246, "DRG_247", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_UNDAMAGED_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = ComplexTask.Create(
                    new DamageTask(3, EntityType.TARGET, spellDmg: true), new CustomTask(Invoke)) };
            });
        }

        private static bool ComboReady(IPlayable source) => source.Controller.NumCardsPlayedThisTurn > 0;

        private static int CandleBreathDiscount(IPlayable source) => LegacyPoweredUpRules.HoldingDragon(source) ? 3 : 0;

        private static void Invoke(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack) =>
            GalakrondRules.Invoke(game, c, source, 1);

        private static void AddCoins(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (GalakrondRules.HasInvokedTwice((IPlayable)source))
                new AddCardTo("GAME_005", EntityType.HAND, 3).Process(game, c, source, null);
        }

        private static void DragonHoard(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var pool = Cards.RandomPool(game, PoolDestination.Hand, source, c);
            var candidates = pool.All.Where(card => card.Type == CardType.MINION && card.Rarity == Rarity.LEGENDARY
                && card.Class != CardClass.NEUTRAL
                && !(pool.Legacy ? card.Class == c.HeroClass : pool.InClass(card, c.HeroClass))).ToList();
            var offers = new List<Card>(3);
            while (offers.Count < 3 && candidates.Count > 0)
            {
                if (candidates.Count > 1) game.OnRandomHappened(true);
                var pick = candidates[candidates.Count == 1 ? 0 : game.Random.Next(candidates.Count)];
                offers.Add(pick);
                candidates.RemoveAll(card => card.IsSameCardAs(pick));
            }
            if (offers.Count > 0)
                new EffectContext(game, c.Id, source.Id).Discover(offers.ToArray());
        }

        private static void DrawAndCopyDeathrattle(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var eligible = c.DeckZone.OfType<Minion>().Where(m => m.HasDeathrattle).ToArray();
            if (eligible.Length == 0) return;
            if (eligible.Length > 1) game.OnRandomHappened(true);
            var drawn = Generic.Draw(c, eligible[eligible.Length == 1 ? 0 : game.Random.Next(eligible.Length)]);
            if (drawn != null)
                PayloadRules.GainDeathrattles((IPlayable)source, drawn, "DRG_031e");
        }

        private static void DrawAddedCards(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            for (int i = 0; i < 2 && game.State == State.RUNNING; i++)
            {
                var eligible = c.DeckZone.Where(card => !game.HistoryFacts.Query.StartedInDeck(card.Id, c.Id)).ToArray();
                if (eligible.Length == 0) break;
                if (eligible.Length > 1) game.OnRandomHappened(true);
                Generic.Draw(c, eligible[eligible.Length == 1 ? 0 : game.Random.Next(eligible.Length)]);
            }
        }

        private static void CastCandle(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            new PlayTask(PlayType.SPELL).Process(game, c, source, null, new TaskStack { Playables = new[] { (IPlayable)source } });
            Generic.Draw(c);
        }

        internal const string FlikPrimaryPrefab = "FlikSkyshiv_Battlecry_Primary_FX:de2d29bd758679f40ad4e4fdab58f9eb";
        internal const string FlikSecondaryPrefab = "FlikSkyshiv_Battlecry_Secondary_FX:5a7a446b3bd89494cae17a13e21630fe";

        private static void DestroyCopies(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(target is Minion primary)) return;

            var definition = primary.Card;
            using (DragonsModules.SubSpell(game, source.Id, primary.Id, FlikPrimaryPrefab))
                primary.ToBeDestroyed = true;

            var otherBoard = new List<Minion>();
            foreach (var owner in new[] { c, c.Opponent })
                foreach (var minion in owner.BoardZone.Interactable.Where(m => m.Id != primary.Id && m.Card.IsSameCardAs(definition)))
                    otherBoard.Add(minion);
            if (otherBoard.Count > 0)
            {
                using (DragonsModules.SubSpell(game, primary.Id, otherBoard.Select(m => m.Id).ToList(), FlikSecondaryPrefab))
                    foreach (var minion in otherBoard)
                        minion.ToBeDestroyed = true;
            }

            foreach (var owner in new[] { c, c.Opponent })
            {
                var handCopies = owner.HandZone.Where(e => e.Card.IsSameCardAs(definition)).ToArray();
                if (handCopies.Length > 0)
                {
                    using (DragonsModules.SubSpell(game, primary.Id, handCopies.Select(e => e.Id).ToList(), FlikSecondaryPrefab))
                        foreach (var card in handCopies)
                            if (card.Zone == owner.HandZone)
                                owner.GraveyardZone.Add(owner.HandZone.Remove(card));
                }

                foreach (var card in owner.DeckZone.Where(e => e.Card.IsSameCardAs(definition)).ToArray())
                    owner.GraveyardZone.Add(owner.DeckZone.Remove(card));
            }
        }
    }
}
