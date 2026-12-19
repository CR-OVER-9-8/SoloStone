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
    /// Ashes of Outland (BT) Mage cards for Wild Wave 7 (the non-legendary prints; the legendaries land
    /// with a later phase). Font of Power and Apexis Blast share the "deck has no minions" powered-up glow
    /// and gate their bonus with the same condition; Font of Power borrows Crystalsong Portal's
    /// Discover-and-keep-all pair, and Apexis Smuggler's Secret trigger reads the just-played card from the
    /// current event data. Deep Freeze reuses the Core implementation verbatim.
    /// </summary>
    internal static class BtMageCards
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

            // Imprisoned Observer — Dormant for 2 turns; when this awakens, deal 2 damage to all enemy minions.
            Register(56387, "BT_004", card => card.Dormant =
                new DormantDefinition(2, null, onAwaken: new DamageTask(2, EntityType.OP_MINIONS)));

            // Starscryer — Deathrattle: draw a random spell from your deck.
            Register(56439, "BT_014", card => card.Power = new Power { DeathrattleTask = new CustomTask(DrawRandomDeckSpell) });

            // Font of Power — Discover a Mage minion. If your deck has no minions, keep all 3 instead.
            Register(56460, "BT_021", card => {
                card.PoweredUpWhen(DeckHasNoMinions);
                card.Power = new Power { PowerTask = ComplexTask.Conditional(SelfCondition.HasNoMinionInDeck,
                    new DiscoverTask(CardType.MINION, CardClass.MAGE, keepAllCondition: _ => true),
                    new DiscoverTask(CardType.MINION, CardClass.MAGE)) };
            });

            // Apexis Smuggler — After you play a Secret, Discover a spell.
            Register(56461, "BT_022", card => card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD) {
                TriggerSource = TriggerSource.FRIENDLY,
                Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventSource is Spell sp && sp.IsSecret),
                SingleTask = new DiscoverTask(DiscoverType.SPELL)
            } });

            // Deep Freeze — Freeze an enemy. Summon two 3/6 Water Elementals. (Reprint of the Core card.)
            Register(57950, "BT_072", DeepFreeze.Configure);

            // Apexis Blast — Deal 5 damage. If your deck has no minions, summon a random 5-Cost minion.
            Register(57217, "BT_291", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.PoweredUpWhen(DeckHasNoMinions);
                card.Power = new Power { PowerTask = ComplexTask.Create(
                    new DamageTask(5, EntityType.TARGET, spellDmg: true),
                    ComplexTask.Conditional(SelfCondition.HasNoMinionInDeck,
                        ComplexTask.SummonRandomMinion(GameTag.COST, 5))) };
            });
        }

        // Starscryer's deathrattle: one random spell card from the deck, drawn to hand.
        private static void DrawRandomDeckSpell(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var spells = c.DeckZone.OfType<Spell>().ToArray();
            if (spells.Length == 0) return;
            var chosen = spells.Length == 1 ? spells[0] : spells[game.Random.Next(spells.Length)];
            if (spells.Length > 1) game.OnRandomHappened(true);
            Generic.Draw(c, chosen);
        }

        // Font of Power/Apexis Blast powered-up glow: no minions left in the deck (named recipe — lambdas throw at startup).
        private static bool DeckHasNoMinions(IPlayable source) => !source.Controller.DeckZone.Any(e => e is Minion);
    }
}