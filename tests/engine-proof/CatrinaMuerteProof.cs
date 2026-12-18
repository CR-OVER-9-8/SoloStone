using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class CatrinaMuerteProof
{
    internal static void Run()
    {
        var nonUndeadOnly = new Game(new GameConfig
        {
            RandomSeed = 11,
            StartPlayer = 1,
            SkipMulligan = true,
            History = true,
            Logging = false,
            FormatType = FormatType.FT_WILD
        });
        nonUndeadOnly.StartGame();
        var p1 = nonUndeadOnly.Player1;
        var wisp = Summon(p1, "CS2_231");
        Kill(nonUndeadOnly, wisp);
        var catrina1 = Summon(p1, "DAL_721");
        Core2026Proof.Check(catrina1.Card.Cost == 7 && catrina1.IsRace(Race.UNDEAD),
            "Catrina Muerte has cost 7 and Race.UNDEAD");
        End(nonUndeadOnly);
        Core2026Proof.Check(p1.BoardZone.Count == 1 && p1.BoardZone[0].Id == catrina1.Id,
            "Catrina Muerte does not resurrect a friendly non-Undead minion");

        var mixedDeaths = new Game(new GameConfig
        {
            RandomSeed = 11,
            StartPlayer = 1,
            SkipMulligan = true,
            History = true,
            Logging = false,
            FormatType = FormatType.FT_WILD
        });
        mixedDeaths.StartGame();
        var p = mixedDeaths.Player1;
        var nonUndead = Summon(p, "CS2_231");
        var undead = Summon(p, "CORE_EX1_012");
        Core2026Proof.Check(undead.IsRace(Race.UNDEAD), "Core Bloodmage Thalnos has Race.UNDEAD in fixture");
        Kill(mixedDeaths, nonUndead);
        Kill(mixedDeaths, undead);
        var catrina2 = Summon(p, "DAL_721");
        End(mixedDeaths);
        var resurrected = p.BoardZone.Where(m => m.Id != catrina2.Id).ToArray();
        Core2026Proof.Check(resurrected.Length == 1 && resurrected[0].Card.Id == "CORE_EX1_012",
            "Catrina Muerte resurrects only the friendly Undead minion when both Undead and non-Undead died");

        Console.WriteLine("PASS Catrina Muerte: end-of-turn resurrection filters to friendly Undead");
    }
}
