#region copyright
// SoloStone rules built on SabberStone. SabberStone is AGPL; see LICENSE.
#endregion
using SabberStoneCore.Conditions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.Actions
{
    /// <summary>
    /// Shared Spellburst (<see cref="GameTag.SPELLBURST"/>) rules. After its controller casts a spell, a card in play with
    /// a live Spellburst fires its effect once and spends the keyword. Cards build their effect with
    /// <see cref="AfterSpell"/>; liveness, spending and one-shot removal live here so card scripts cannot drift.
    /// </summary>
    internal static class SpellburstRules
    {
        /// <summary>
        /// The listener is still live at dispatch: spent or silenced owners have no keyword left, a spell that killed the
        /// owner removed the listener with the death, and a weapon must still be equipped. Untouchable minions (including
        /// Dormant ones) are outside the game and never fire even when a trigger of theirs somehow got activated. A minion
        /// summoned by the resolving spell activates after the sequence was validated, so it stays unvalidated for that
        /// spell and does not fire off its own summoning spell (retail rule).
        /// </summary>
        private static readonly SelfCondition ListenerLive = new SelfCondition(owner =>
            owner[GameTag.SPELLBURST] <= 0 ? false
                : owner is Minion m ? m.Zone == m.Controller.BoardZone && !m.ToBeDestroyed && !m.Untouchable && !m.IsSilenced
                : owner is Weapon w && w.Controller.Hero.Weapon == w);

        /// <summary>
        /// A one-shot Spellburst trigger. Fires after the owner's controller casts a spell (only the first time), spends
        /// the keyword (SPELLBURST=0 with a TAG_CHANGE the client turns into removing the lightning-bolt icon) and then
        /// removes itself, so a second spell cannot fire it and copies of the owner carry no fresh Spellburst.
        /// </summary>
        internal static Trigger AfterSpell(ISimpleTask effect)
        {
            return new SpellburstTrigger
            {
                TriggerSource = TriggerSource.FRIENDLY,
                RemoveAfterTriggered = true,
                OwnerCondition = ListenerLive,
                SingleTask = ComplexTask.Create(
                    // Spend before the effect: the glow clears even when the effect does nothing (full hand, no targets).
                    new CustomTask((g, c, s, t, stack) => s[GameTag.SPELLBURST] = 0),
                    effect)
            };
        }

        /// <summary>
        /// Sequence validation only opens the gate; eligibility is decided here, per event, pinned to the exact spell
        /// the trigger was validated for. The shared Validated bit alone would leak across casts: a nested spell, a
        /// choice resume's fresh frame or an opponent's cast revalidating (or not clearing) the bit could admit a
        /// listener the cast never saw. The pin lives on the one-shot listener itself, so it survives nesting and
        /// Discover/choice resumes without adding any game state.
        /// </summary>
        internal sealed class SpellburstTrigger : Trigger
        {
            private int _validatedCastId;

            public SpellburstTrigger() : base(TriggerType.SPELLBURST) { }

            private SpellburstTrigger(Trigger prototype, IEntity owner) : base(prototype, owner) { }

            protected override Trigger CreateInstance(IEntity owner) => new SpellburstTrigger(this, owner);

            protected override void CopyCloneState(Trigger source, Game targetGame)
            {
                if (source is SpellburstTrigger st)
                    _validatedCastId = st._validatedCastId;
            }

            protected override void NoteValidated(IEntity source) => _validatedCastId = source?.Id ?? 0;

            protected override bool EligibleAtDispatch(IEntity source) =>
                source is Spell cast && cast.Controller == _owner.Controller && cast.Id == _validatedCastId;
        }
    }
}
