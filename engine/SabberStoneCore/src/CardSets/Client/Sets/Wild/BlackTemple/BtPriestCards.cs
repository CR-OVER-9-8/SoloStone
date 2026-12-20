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
    /// Ashes of Outland (BT) Priest cards for Wild Wave 7 (the non-legendary prints; the legendaries land
    /// with a later phase). Psyche Split buffs its target first and then summons a copy that carries the
    /// same enchantment — it works on enemy minions too, and the copy lands on your own board. Sethekk
    /// Veilweaver reads the just-cast spell's target from the current event data (only a minion target
    /// fires it), Dragonmaw Overseer buffs one random other friendly minion at the end of the turn,
    /// Dragonmaw Sentinel shares its holding-a-Dragon check between the powered-up glow and the
    /// Battlecry, and Skeletal Dragon adds a random Dragon to the hand at the end of the turn.
    /// </summary>
    internal static class BtPriestCards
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

            // Renew — Restore 3 Health. Discover a spell.
            Register(56595, "BT_252", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power { PowerTask = ComplexTask.Create(
                    new HealTask(3, EntityType.TARGET),
                    new DiscoverTask(DiscoverType.SPELL)) };
            });

            // Psyche Split — Give a minion +1/+2. Summon a copy of it. The enchantment lands first, so the
            // copy (even of an enemy minion, which the shared summon-copy task re-controllers to your board)
            // inherits the +1/+2.
            Register(56598, "BT_253", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = ComplexTask.Create(
                    new AddEnchantmentTask("BT_253e", EntityType.TARGET),
                    new SummonCopyTask(EntityType.TARGET)) };
            });
            Register(57687, "BT_253e", card => BlackTempleCards.ConfigureEnchant(card, false,
                Effects.Attack_N(1), Effects.Health_N(2)));

            // Sethekk Veilweaver — After you cast a spell on a minion, add a Priest spell to your hand. The
            // just-cast spell's event target is the condition: untargeted spells leave it null and
            // hero-targeted spells leave it a hero, so only a minion target fires the trigger.
            Register(56603, "BT_254", card => card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_CAST) {
                TriggerSource = TriggerSource.FRIENDLY,
                Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is Minion),
                SingleTask = ComplexTask.Create(new RandomCardTask(CardType.SPELL, CardClass.PRIEST),
                    new AddStackTo(EntityType.HAND))
            } });

            // Dragonmaw Overseer — At the end of your turn, give another random friendly minion +2/+2.
            Register(56681, "BT_256", card => card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_END) {
                SingleTask = new CustomTask(BuffAnotherFriendlyMinion)
            } });
            Register(56690, "BT_256e", card => BlackTempleCards.ConfigureEnchant(card, false,
                Effects.Attack_N(2), Effects.Health_N(2)));

            // Apotheosis — Give a minion +2/+3 and Lifesteal.
            Register(56623, "BT_257", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new AddEnchantmentTask("BT_257e", EntityType.TARGET) };
            });
            Register(56670, "BT_257e", card => BlackTempleCards.ConfigureEnchant(card, false,
                Effects.Attack_N(2), Effects.Health_N(3), Effects.Lifesteal));

            // Imprisoned Homunculus — Dormant for 2 turns; the Taunt comes from the card data.
            Register(56624, "BT_258", card => card.Dormant = new DormantDefinition(2, null));

            // Dragonmaw Sentinel — Battlecry: If you're holding a Dragon, gain +1 Attack and Lifesteal. The
            // same hand-Dragon check drives the powered-up glow.
            Register(56632, "BT_262", card => {
                card.PoweredUpWhen(HoldingDragon);
                card.Power = new Power { PowerTask = new CustomTask(DragonmawSentinelBattlecry) };
            });
            Register(60178, "BT_262e", card => BlackTempleCards.ConfigureEnchant(card, false,
                Effects.Attack_N(1), Effects.Lifesteal));

            // Skeletal Dragon — Taunt. At the end of your turn, add a random Dragon to your hand.
            Register(57688, "BT_341", card => card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_END) {
                SingleTask = ComplexTask.Create(new RandomCardTask(CardType.MINION, CardClass.INVALID, Race.DRAGON),
                    new AddStackTo(EntityType.HAND))
            } });
        }

        // Dragonmaw Overseer: one random OTHER friendly minion takes the buff. Interactable already skips
        // Dormant (Untouchable) minions and the source itself is excluded, so it never buffs itself.
        private static void BuffAnotherFriendlyMinion(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Minion overseer || overseer.IsDead || overseer.Zone != c.BoardZone) return;
            var others = c.BoardZone.Interactable.Where(m => m != overseer && !m.IsDead).ToArray();
            if (others.Length == 0) return;
            var chosen = others.Length == 1 ? others[0] : others[game.Random.Next(others.Length)];
            if (others.Length > 1) game.OnRandomHappened(true);
            Generic.AddEnchantmentBlock(game, Cards.FromId("BT_256e"), overseer, chosen);
        }

        // Dragonmaw Sentinel's Battlecry: the +1 Attack/Lifesteal enchantment only lands when a Dragon is
        // still held in hand at the moment the Sentinel enters the board.
        private static void DragonmawSentinelBattlecry(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Minion sentinel || !HoldingDragon(sentinel)) return;
            Generic.AddEnchantmentBlock(game, Cards.FromId("BT_262e"), sentinel, sentinel);
        }

        // Dragonmaw Sentinel's powered-up glow and Battlecry gate: a Dragon other than the Sentinel itself
        // is in hand (named recipe — lambdas throw at startup).
        private static bool HoldingDragon(IPlayable source) =>
            source.Controller.HandZone.Any(c => c != source && c is Minion m && m.IsRace(Race.DRAGON));
    }
}