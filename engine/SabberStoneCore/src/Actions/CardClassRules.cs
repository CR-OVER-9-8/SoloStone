using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Actions
{
    /// <summary>Printed deck membership, including modern class masks and historical faction groups.</summary>
    public static class CardClassRules
    {
        internal const GameTag NonRogueHandEntries = (GameTag)32703;

        public static bool IsInternalTag(GameTag tag) => tag == NonRogueHandEntries;

        internal static int CountNonRogueHandEntries(Controller controller) => controller[NonRogueHandEntries];

        internal static void RecordHandEntry(IPlayable card)
        {
            if (!card.Game.HistoricalCardReplay && IsFromAnotherClass(card.Card, CardClass.ROGUE))
                card.Controller[NonRogueHandEntries]++;
        }

        internal static void HideHandEntryCount(Controller controller) => controller.NativeTags.Remove(NonRogueHandEntries);

        internal static bool IsFromAnotherClass(Card card, CardClass heroClass) =>
            card.Class != CardClass.INVALID && !IsAllowedInDeck(card, heroClass);

        /// <summary>True when <paramref name="card"/> belongs to <paramref name="heroClass"/> (single-class or multi-class), never Neutral.</summary>
        public static bool IsClassCard(Card card, CardClass heroClass) =>
            card != null && heroClass != CardClass.NEUTRAL && heroClass != CardClass.INVALID
            && (card.Class != CardClass.NEUTRAL || card[GameTag.MULTIPLE_CLASSES] != 0 || card.MultiClassGroup != 0)
            && IsAllowedInDeck(card, heroClass);

        public static bool IsAllowedInDeck(Card card, CardClass heroClass)
        {
            if (card == null) return false;
            int mask = card[GameTag.MULTIPLE_CLASSES];
            int value = (int)heroClass;
            if (mask != 0) return value > 0 && value <= 32 && (mask & (1 << (value - 1))) != 0;
            switch ((MultiClassGroup)card.MultiClassGroup)
            {
                case MultiClassGroup.GRIMY_GOONS:
                    return heroClass == CardClass.HUNTER || heroClass == CardClass.PALADIN || heroClass == CardClass.WARRIOR;
                case MultiClassGroup.JADE_LOTUS:
                    return heroClass == CardClass.DRUID || heroClass == CardClass.ROGUE || heroClass == CardClass.SHAMAN;
                case MultiClassGroup.KABAL:
                    return heroClass == CardClass.MAGE || heroClass == CardClass.PRIEST || heroClass == CardClass.WARLOCK;
                default: return card.Class == heroClass || card.Class == CardClass.NEUTRAL;
            }
        }
    }
}
