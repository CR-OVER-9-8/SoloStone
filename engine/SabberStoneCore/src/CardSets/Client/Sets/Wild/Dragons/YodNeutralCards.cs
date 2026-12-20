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
    /// <summary>
    /// Galakrond's Awakening (YOD, Set 1403) Neutral cards (8 cards).
    /// </summary>
    internal static class YodNeutralCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null) => register(dbfId, id, configure);

            // Escaped Manasaber — Stealth. Whenever this attacks, gain 1 Mana Crystal this turn only.
            Register(56068, "YOD_006", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask(GainTemporaryMana)
                }
            });

            // Skydiving Instructor — Battlecry: Summon a 1-Cost minion from your deck.
            Register(56116, "YOD_028", card => card.Power = new Power { PowerTask = new CustomTask(SummonOneCostFromDeck) });

            // Hailbringer — Battlecry: Summon two 1/1 Ice Shards that Freeze.
            Register(56118, "YOD_029", card => card.Power = new Power { PowerTask = new SummonTask("YOD_029t", 2) });
            Register(56117, "YOD_029t");

            // Licensed Adventurer — Battlecry: If you control a Quest, add a Coin to your hand.
            Register(56120, "YOD_030", card =>
            {
                card.PoweredUpWhen(DragonsModules.ControlsQuest);
                card.Power = new Power { PowerTask = new CustomTask(LicensedAdventurer) };
            });

            // Frenzied Felwing — Costs (1) less for each damage dealt to your opponent this turn.
            Register(56122, "YOD_032", card =>
            {
                card.ConsumesHistory = true;
                card.Power = new Power
                {
                    Aura = new AdaptiveCostEffect(p =>
                    {
                        var history = p.Game.HistoryFacts.Query;
                        return history.Damage(history.ThisTurn)
                            .Where(f => f.VictimType == CardType.HERO && f.VictimControllerId == p.Controller.Opponent.Id)
                            .Sum(f => f.Amount);
                    })
                };
            });
            Register(56323, "YOD_032e", card => DragonsModules.ConfigureEnchant(card, Effects.ReduceCost(1)));

            // Boompistol Bully — Battlecry: Enemy Battlecry cards cost (5) more next turn.
            Register(56131, "YOD_033", card => card.Power = new Power
            {
                PowerTask = new AddEnchantmentTask("YOD_033e", EntityType.OP_CONTROLLER)
            });
            Register(56130, "YOD_033e", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.OP_HAND, Effects.AddCost(5))
                {
                    Condition = new SelfCondition(p => p.Card[GameTag.BATTLECRY] != 0),
                    RemoveTrigger = (TriggerType.TURN_END, SelfCondition.IsOpTurn)
                }
            });

            // Grand Lackey Erkh — After you play a Lackey, add a Lackey to your hand.
            Register(56135, "YOD_035", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => DragonsModules.IsLackey(p.Card)),
                    SingleTask = new AddLackeyTask(1)
                }
            });

            // Sky Gen'ral Kragg — Taunt. Battlecry: If you've played a Quest this game, summon a 4/2 Parrot with Rush.
            Register(56307, "YOD_038", card =>
            {
                card.PoweredUpWhen(DragonsModules.HasPlayedQuest);
                card.Power = new Power { PowerTask = new CustomTask(SkyGenralKragg) };
            });
            Register(56349, "YOD_038t");
        }

        private static void GainTemporaryMana(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            Generic.AddTempMana(c, 1);
        }

        private static void SummonOneCostFromDeck(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (c.BoardZone.IsFull) return;
            var candidates = c.DeckZone.OfType<Minion>().Where(m => m.Cost == 1).ToArray();
            if (candidates.Length == 0) return;
            var pick = candidates.Length == 1 ? candidates[0] : candidates[game.Random.Next(candidates.Length)];
            if (candidates.Length > 1) game.OnRandomHappened(true);
            c.DeckZone.Remove(pick);
            Generic.SummonBlock(game, pick, -1, source);
        }

        private static void LicensedAdventurer(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (QuestRules.ControlsQuest(c))
                DragonsModules.AddCardToHand(c, source, Cards.FromId("GAME_005"));
        }

        private static void SkyGenralKragg(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (QuestRules.HasPlayedQuest(c))
                DragonsModules.SummonMinion(game, c, source, "YOD_038t", 1);
        }
    }
}
