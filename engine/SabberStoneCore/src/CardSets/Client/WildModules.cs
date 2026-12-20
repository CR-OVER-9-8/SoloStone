using System;
using System.Collections.Generic;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.CardSets.Client
{
    /// <summary>
    /// Hooks the engine rules consult for Wild card effects, so core files never have to name a Wild set class.
    /// Entries are set once from <see cref="WildModules.Apply"/>.
    /// </summary>
    internal static class WildEffectHooks
    {
        /// <summary>True while the controller's spells hit Poisonous (Professor Slate, SCH_539).</summary>
        internal static Func<Controller, bool> PoisonousSpells;
    }

    /// <summary>
    /// Wild cards scripted for content outside the Standard metas, such as Dungeon Run loot. They register as effect modules
    /// only: unlike <see cref="StandardCardAttribute"/> cards they are not recorded in <see cref="StandardSets"/>, so they stay
    /// out of the Standard stress decks and the AI's card frequency tables, which model what Standard opponents hold.
    /// </summary>
    internal static class WildModules
    {
        // DH has no V1 entry. Preserve pre-Outland class membership independently of live registration.
        private static readonly HashSet<string> LegacyDemonHunter = new HashSet<string>(StringComparer.Ordinal)
        {
            "AV_118", "AV_261", "AV_265", "AV_269", "BAR_325", "BAR_326", "BAR_327", "BAR_328",
            "BAR_329", "BAR_330", "BAR_333", "BE_230", "BE_262", "BE_264", "BE_265", "BE_564",
            "BE_565", "BE_566", "BE_771", "BE_873", "BE_877", "BT_173", "BT_175", "BT_187",
            "BT_427", "BT_429", "BT_430", "BT_490", "BT_601", "BT_753", "BT_814", "BT_937",
            "CATA_151", "CATA_525", "CATA_526", "CATA_527", "CATA_528", "CATA_529", "CATA_530", "CATA_533",
            "CATA_697", "CATA_699", "CORE_BT_035", "CORE_BT_187", "CORE_BT_321", "CORE_BT_351", "CORE_BT_416", "CORE_BT_480",
            "CORE_BT_491", "CORE_BT_493", "CORE_BT_510", "CORE_BT_801", "CORE_BT_921", "CORE_CATA_001", "CORE_TTN_843", "CORE_TTN_866",
            "CORE_WC_701", "CORE_YOP_001", "CS3_020", "DINO_136", "DINO_137", "DINO_138", "EDR_421", "EDR_493",
            "EDR_820", "EDR_840", "EDR_841", "EDR_842", "EDR_882", "EDR_890", "EDR_891", "EDR_892",
            "END_006", "FIR_902", "FIR_904", "FIR_952", "JAIL_206", "JAIL_719", "JAIL_721", "JAIL_730",
            "JAIL_732", "JAIL_733", "JAIL_734", "JAIL_890", "JAIL_891", "JAIL_892", "JAIL_EVENT_101", "SCH_357",
            "SCH_600", "TIME_020", "TIME_021", "TIME_022", "TIME_441", "TIME_442", "TIME_443", "TIME_444",
            "TIME_446", "TIME_448", "TIME_449", "TLC_630", "TLC_631", "TLC_633", "TLC_833", "TLC_840",
            "TLC_841", "TLC_900", "TLC_901", "TLC_902", "TLC_903", "TSC_219",
        };

        internal static bool IsLegacyDemonHunter(string id) => LegacyDemonHunter.Contains(id);

        // These Prime Deathrattles supply their own SpawnToDeckSpell for the matching token.
        internal static bool HasDeckSpawnDeathrattle(string source, Card generated) =>
            (source is "BT_019" or "BT_028" or "BT_109" or "BT_123"
                or "BT_136" or "BT_197" or "BT_210" or "BT_309" or "BT_713")
            && generated.IsSameCardAs(Cards.FromId(source + "t"));

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            Sets.Wild.UldQuests.Apply(register);
            Sets.Wild.UldNeutralCards.Apply(register);
            Sets.Wild.UldHunterCards.Apply(register);
            Sets.Wild.UldWarriorCards.Apply(register);
            Sets.Wild.UldPaladinCards.Apply(register);
            Sets.Wild.UldPriestCards.Apply(register);
            Sets.Wild.UldDruidCards.Apply(register);
            Sets.Wild.UldShamanCards.Apply(register);
            Sets.Wild.UldMageCards.Apply(register);
            Sets.Wild.UldRogueCards.Apply(register);
            Sets.Wild.UldWarlockCards.Apply(register);
            Sets.Wild.UldNeutralSpecialCards.Apply(register);
            Sets.Wild.UldNeutralMoreCards.Apply(register);
            register(Sets.ZephrysTheGreat.DbfId, "ULD_003", Sets.ZephrysTheGreat.Configure);
            Tasks.SpecificTask.ExtraUpgradedHeroPowers["HERO_10bp"] = "HERO_10bp2";
            Tasks.SpecificTask.ExtraUpgradedHeroPowers["HERO_11bp"] = "HERO_11bp2";
            Sets.Wild.WildDemonHunterCards.Apply(register);
            Sets.Wild.PathOfArthasCards.Apply(register);
            Sets.Wild.WildDeathKnightCards.Apply(register);
            Sets.Wild.ScholomancePaladinCards.Apply(register);
            Sets.Wild.ScholomanceNeutralBCards.Apply(register);
            Sets.Wild.WildModernIconsCards.Apply(register);
            Sets.Wild.WildWhizbangWorkshopCards.Apply(register);
            Sets.Wild.BlackTemple.BlackTempleCards.Apply(register);
            Sets.Wild.Dragons.DragonsModules.Apply(register);
            Sets.Wild.ScholomanceSpellburstPilot.Apply(register);
            Sets.Wild.ScholomanceSpellburst.Apply(register);
            Sets.Wild.ScholomanceDemonHunterCards.Apply(register);
            Sets.Wild.ScholomanceMagePriestCards.Apply(register);
            Sets.Wild.ScholomanceNeutralACards.Apply(register);
            Sets.Wild.ScholomanceRogueWarlockCards.Apply(register);
            Sets.Wild.ScholomanceDruidShaman.Apply(register);
            Sets.Wild.ScholomanceHunterWarrior.Apply(register);
            WildEffectHooks.PoisonousSpells = Sets.Wild.ScholomanceHunterWarrior.HasPoisonousSpells;
        }
    }
}
