using System;
using SabberStoneCore.Model;

namespace SabberStoneCore.CardSets.Client
{
    /// <summary>
    /// Wild cards scripted for content outside the Standard metas, such as Dungeon Run loot. They register as effect modules
    /// only: unlike <see cref="StandardCardAttribute"/> cards they are not recorded in <see cref="StandardSets"/>, so they stay
    /// out of the Standard stress decks and the AI's card frequency tables, which model what Standard opponents hold.
    /// </summary>
    internal static class WildModules
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            register(Sets.ZephrysTheGreat.DbfId, "ULD_003", Sets.ZephrysTheGreat.Configure);
            Tasks.SpecificTask.ExtraUpgradedHeroPowers["HERO_10bp"] = "HERO_10bp2";
            Tasks.SpecificTask.ExtraUpgradedHeroPowers["HERO_11bp"] = "HERO_11bp2";
            Sets.Wild.WildDemonHunterCards.Apply(register);
            Sets.Wild.WildDeathKnightCards.Apply(register);
            Sets.Wild.WildModernIconsCards.Apply(register);
            Sets.Wild.WildWhizbangWorkshopCards.Apply(register);
        }
    }
}
