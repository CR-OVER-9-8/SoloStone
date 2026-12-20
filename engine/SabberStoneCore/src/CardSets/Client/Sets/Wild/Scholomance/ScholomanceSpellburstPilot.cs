using System;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// The two Spellburst pilot cards of the reusable Spellburst mechanic (Actions/SpellburstRules). Scholomance cards in
    /// Wild: registered as effect modules like the other Wild scripts, not in the Standard stress corpus. Card data
    /// (stats, text, the SPELLBURST tag itself) comes from the frozen facts file; only the powers are scripted here.
    /// </summary>
    internal static class ScholomanceSpellburstPilot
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

            // [SCH_236] Diligent Notetaker — Spellburst: Return the spell to your hand.
            // A fresh copy enters the hand and the original cast spell stays where the cast cleanup put it (the
            // graveyard), so spell completion never re-retires the returned card and two Notetakers yield two copies.
            // A full hand keeps the spell dead (the Spellburst is still spent by SpellburstRules).
            Register(58977, "SCH_236", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is Spell spell && !c.HandZone.IsFull)
                        Generic.Copy(c, s, spell, Zone.HAND);
                }))
            });

            // [SCH_313] Wretched Tutor — Spellburst: Deal 2 damage to all other minions.
            // ALLMINIONS_NOSOURCE reads both boards through BoardZone.GetAll, which already skips Untouchable minions
            // (see BoardZone.Interactable), and excludes the Tutor itself as the source.
            Register(59036, "SCH_313", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new DamageTask(2, EntityType.ALLMINIONS_NOSOURCE))
            });
        }
    }
}
