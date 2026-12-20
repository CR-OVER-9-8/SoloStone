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

namespace SabberStoneCore.CardSets.Client.Sets.Wild.BlackTemple
{
    /// <summary>
    /// Ashes of Outland (BT) Warlock cards for Wild Wave 7 (the non-legendary prints; the legendaries land
    /// with a later phase). Hand of Gul'dan rides the Fist of Jaraxxus play-or-discard shape (a PowerTask
    /// draw plus a HAND-activated DISCARD trigger), Nightshade Matron discards the highest-Cost card in hand
    /// with a random tie-break, The Dark Portal draws a random deck minion and discounts it only once the
    /// hand reaches eight cards after the draw, Imprisoned Scrap Imp buffs every minion card in hand when it
    /// wakes, and Shadow Council replaces the hand one-for-one with random Demons from the match Wild pool.
    /// Rush (Nightshade Matron), Taunt (Enhanced Dreadlord) and Lifesteal (Desperate Dreadlord) come from
    /// the card data.
    /// </summary>
    internal static class BtWarlockCards
    {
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

            // Unstable Felbolt — deal 3 damage to an enemy minion and 3 damage to a random friendly one.
            Register(57149, "BT_199", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 },
                    { PlayReq.REQ_ENEMY_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                    // A repeated cast loses a target the first hit killed; the random friendly hit resolves anyway.
                    var targets = new List<int>();
                    if (t != null) targets.Add(t.Id);
                    var friends = c.BoardZone.Interactable.ToArray();
                    if (friends.Length > 0)
                    {
                        targets.Add(friends.Length == 1 ? friends[0].Id : friends[g.Random.Next(friends.Length)].Id);
                        if (friends.Length > 1) g.OnRandomHappened(true);
                    }
                    if (targets.Count > 0)
                        new EffectContext(g, c.Id, s.Id, stack: stack).DamageBatch(targets, 3, spellDamage: true);
                }) };
            });

            // Hand of Gul'dan — when you play or discard this, draw 3 cards (the AT_022 Fist of Jaraxxus
            // shape: a play task plus a HAND-activated discard trigger on the card itself).
            Register(56501, "BT_300", card => card.Power = new Power {
                PowerTask = new DrawTask(3),
                Trigger = new Trigger(TriggerType.DISCARD) {
                    TriggerActivation = TriggerActivation.HAND,
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new DrawTask(3)
                }
            });

            // Nightshade Matron — Rush (card data). Battlecry: discard your highest-Cost card.
            Register(56502, "BT_301", card => card.Power = new Power { PowerTask = new CustomTask(DiscardHighestCostHandCard) });

            // The Dark Portal — draw a random minion from your deck; if you have at least 8 cards in hand
            // after the draw, its Cost is reduced by (5).
            Register(56511, "BT_302", card => {
                card.PoweredUpWhen(HasEightCardsInHand);
                card.Power = new Power { PowerTask = new CustomTask(DrawMinionAndDiscount) };
            });
            Register(58060, "BT_302e", card => BlackTempleCards.ConfigureEnchant(card, Effects.ReduceCost(5)));

            // Enhanced Dreadlord — Taunt (card data). Deathrattle: summon a 5/5 Desperate Dreadlord with
            // Lifesteal (the token's stats and keyword ride its card data).
            Register(56516, "BT_304", card => card.Power = new Power {
                DeathrattleTask = new SummonTask("BT_304t", SummonSide.DEATHRATTLE)
            });
            Register(57702, "BT_304t");

            // Imprisoned Scrap Imp — Dormant for 2 turns; when this awakens, give all minions in your hand
            // +2/+2.
            Register(56519, "BT_305", card => card.Dormant = new DormantDefinition(2, null,
                onAwaken: new CustomTask(BuffHandMinions)));
            Register(57954, "BT_305e", card => BlackTempleCards.ConfigureEnchant(card, false,
                Effects.Attack_N(2), Effects.Health_N(2)));

            // Shadow Council — replace your hand with random Demons and give them +2/+2.
            Register(56520, "BT_306", card => card.Power = new Power { PowerTask = new CustomTask(ReplaceHandWithDemons) });
            Register(56521, "BT_306e", card => BlackTempleCards.ConfigureEnchant(card, false,
                Effects.Attack_N(2), Effects.Health_N(2)));
        }

        // Nightshade Matron's Battlecry: the highest-Cost card in hand is discarded; ties roll randomly.
        private static void DiscardHighestCostHandCard(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var hand = c.HandZone.ToArray();
            if (hand.Length == 0) return;
            int highest = hand.Max(card => card.Cost);
            var tied = hand.Where(card => card.Cost == highest).ToArray();
            var chosen = tied.Length == 1 ? tied[0] : tied[game.Random.Next(tied.Length)];
            if (tied.Length > 1) game.OnRandomHappened(true);
            Generic.DiscardBlock.Invoke(c, chosen);
        }

        // The Dark Portal: a random deck minion is drawn, and once the hand holds at least eight cards
        // after the draw (the Portal itself has left the hand), the drawn minion takes the (5) discount.
        private static void DrawMinionAndDiscount(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var minions = c.DeckZone.OfType<Minion>().ToArray();
            if (minions.Length == 0) return;
            var chosen = minions.Length == 1 ? minions[0] : minions[game.Random.Next(minions.Length)];
            if (minions.Length > 1) game.OnRandomHappened(true);
            var drawn = Generic.Draw(c, chosen);
            if (drawn is Minion m && m.Zone == c.HandZone && c.HandZone.Count >= 8)
                Generic.AddEnchantmentBlock(game, Cards.FromId("BT_302e"), (IPlayable)source, m);
        }

        // Imprisoned Scrap Imp's awakening: every minion card in hand takes the +2/+2.
        private static void BuffHandMinions(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            foreach (var minion in c.HandZone.OfType<Minion>().ToArray())
                Generic.AddEnchantmentBlock(game, Cards.FromId("BT_305e"), (IPlayable)source, minion);
        }

        // Shadow Council: the hand is set aside one-for-one and replaced with random Demons from the
        // match Wild pool, each carrying the +2/+2.
        private static void ReplaceHandWithDemons(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            int n = c.HandZone.Count;
            foreach (var card in c.HandZone.ToArray())
            {
                c.HandZone.Remove(card);
                c.SetasideZone.Add(card);
            }
            var demons = RandomCardTask.GetCardList(source, CardType.MINION, race: Race.DEMON, controller: c);
            if (demons.Count == 0) return;
            var buff = Cards.FromId("BT_306e");
            for (int i = 0; i < n; i++)
            {
                var card = demons.Count == 1 ? demons[0] : demons[game.Random.Next(demons.Count)];
                if (demons.Count > 1) game.OnRandomHappened(true);
                var playable = Entity.FromCard(c, card);
                playable[GameTag.DISPLAYED_CREATOR] = source.Id;
                Generic.AddHandPhase.Invoke(c, playable);
                if (playable.Zone == c.HandZone)
                    Generic.AddEnchantmentBlock(game, buff, (IPlayable)source, playable);
            }
        }

        // The Dark Portal's powered-up glow: at least eight cards in hand while the Portal is still held
        // (named recipe — lambdas throw at startup).
        private static bool HasEightCardsInHand(IPlayable source) => source.Controller.HandZone.Count >= 8;
    }
}
