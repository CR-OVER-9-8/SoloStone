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

namespace SabberStoneCore.CardSets.Client.Sets.Wild.BlackTemple
{
    /// <summary>
    /// Ashes of Outland (BT) Rogue cards for Wild Wave 7 (the non-legendary prints; the legendaries land
    /// with a later phase). Bamboozle's mid-swing transform reads the attacked minion from the current event,
    /// rolls the (Cost+3) bucket from the match Wild pool and hands the swing to the transformed body; the
    /// Spymistress reprint rides the shared CORE configuration; the rest are Secret, Battlecry and Deathrattle
    /// bodies on the shared BlackTemple helpers.
    /// </summary>
    internal static class BtRogueCards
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

            // Bamboozle — Secret: when one of your minions is attacked, transform it into a random minion costing (3) more.
            Register(57145, "BT_042", card => card.Power = new Power { Trigger = new Trigger(TriggerType.ATTACK) {
                TriggerSource = TriggerSource.ENEMY,
                OwnerCondition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is Minion defender
                    && defender.Controller == p.Controller && !defender.IsDead),
                SingleTask = ComplexTask.Secret(new CustomTask(BamboozleTransform))
            } });

            // Spymistress — the Stealth body reuses the shared CORE reprint configuration.
            Register(56377, "BT_701", Spymistress.Configure);

            // Ashtongue Slayer — Battlecry: give a Stealthed minion +3 Attack and Immune this turn.
            Register(56378, "BT_702", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 },
                    { PlayReq.REQ_STEALTHED_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(BuffStealthedMinion) };
            });
            Register(56396, "BT_702e", card => BlackTempleCards.ConfigureEnchant(card, true,
                Effects.Attack_N(3), Effects.Immune));

            // Cursed Vagrant — Deathrattle: summon a 7/5 Stealth Cursed Shadow (stats and Stealth ride the card data).
            Register(56379, "BT_703", card => card.Power = new Power {
                DeathrattleTask = new SummonTask("BT_703t", SummonSide.DEATHRATTLE)
            });
            Register(57498, "BT_703t");

            // Ambush — Secret: after your opponent plays a minion, summon a 2/3 Poisonous Broken Ambusher.
            Register(56524, "BT_707", card => card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION) {
                TriggerSource = TriggerSource.ENEMY,
                OwnerCondition = new SelfCondition(p => !p.Controller.BoardZone.IsFull
                    && p.Game.CurrentEventData?.EventSource is Minion),
                SingleTask = ComplexTask.Secret(new SummonTask("BT_707t"))
            } });
            Register(57218, "BT_707t");

            // Dirty Tricks — Secret: after your opponent casts a spell, draw 2 cards.
            Register(56526, "BT_709", card => card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_CAST) {
                TriggerSource = TriggerSource.ENEMY,
                SingleTask = ComplexTask.Secret(new DrawTask(2))
            } });

            // Greyheart Sage — Battlecry: if you control a Stealthed minion, draw 2 cards.
            Register(56527, "BT_710", card => {
                card.PoweredUpWhen(ControlsStealthedMinion);
                card.Power = new Power { PowerTask = new CustomTask(DrawIfStealthed) };
            });

            // Blackjack Stunner — Battlecry: if you control a Secret, return a minion to its owner's hand; it costs (2) more.
            Register(56528, "BT_711", card => {
                card.PoweredUpWhen(ControlsSecret);
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE_AND_MINIMUM_FRIENDLY_SECRETS, 1 },
                    { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(BounceForSecret) };
            });
            Register(56543, "BT_711e", card => BlackTempleCards.ConfigureEnchant(card, Effects.AddCost(2)));
        }

        // Bamboozle: the attacked friendly minion is the event's target, so the transform reads it from the
        // current event and uses the shared evolve bands before redirecting the attack.
        private static void BamboozleTransform(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (game.CurrentEventData?.EventTarget is not Minion defender
                || defender.Controller != c || defender.Zone != c.BoardZone || defender.IsDead) return;
            var pool = Cards.RandomPool(game, PoolDestination.Transform, source, c);
            var candidates = TransformMinionTask.Candidates(pool, source, defender, 3);
            if (candidates.Count == 0) return;
            var chosen = candidates.Count == 1 ? candidates[0] : candidates[game.Random.Next(candidates.Count)];
            if (candidates.Count > 1) game.OnRandomHappened(true);
            int position = defender.ZonePosition;
            if (!Generic.TransformBlock(c, chosen, defender)) return;
            // The old body left the board, so the in-flight swing must follow the new one or it would cancel.
            var transformed = c.BoardZone.Interactable.FirstOrDefault(m => m.ZonePosition == position);
            if (transformed != null && game.CurrentEventData?.EventTarget == defender)
            {
                game.ProposedDefender = transformed.Id;
                game.CurrentEventData.EventTarget = transformed;
                game.CurrentEventData.ForgetfulRedirected = true;
            }
        }

        // Ashtongue Slayer's Battlecry: the Stealthed target takes the one-turn +3 Attack / Immune enchantment.
        private static void BuffStealthedMinion(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (target is not Minion minion || minion.IsDead || minion.Zone != minion.Controller.BoardZone) return;
            Generic.AddEnchantmentBlock(game, Cards.FromId("BT_702e"), (IPlayable)source, minion);
        }

        private static bool ControlsStealthedMinion(IPlayable source) =>
            source.Controller.BoardZone.AnyInteractable(m => m.HasStealth && !m.IsDead);

        private static bool ControlsSecret(IPlayable source) => source.Controller.SecretZone.Count > 0;

        // Greyheart Sage's Battlecry draws 2 only while a Stealthed minion is controlled.
        private static void DrawIfStealthed(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!ControlsStealthedMinion((IPlayable)source)) return;
            new DrawTask(2).Process(game, c, source, target, stack);
        }

        // Blackjack Stunner's Battlecry: only a player controlling a Secret may bounce, and the bounced card
        // takes the +2 Cost enchantment once it reaches its owner's hand (a full hand destroys it instead).
        private static void BounceForSecret(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (c.SecretZone.Count == 0) return;
            if (target is not Minion minion || minion.Untouchable || minion.IsDead
                || minion.Zone != minion.Controller.BoardZone) return;
            Generic.ReturnToHandBlock(minion.Controller, minion);
            if (minion.Zone == minion.Controller.HandZone)
                Generic.AddEnchantmentBlock(game, Cards.FromId("BT_711e"), (IPlayable)source, minion);
        }
    }
}