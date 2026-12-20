using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class CatrinaMuerteProof
{
    private static Game WildGame()
    {
        var game = new Game(new GameConfig
        {
            RandomSeed = 11,
            StartPlayer = 1,
            SkipMulligan = true,
            History = true,
            Logging = false,
            FormatType = FormatType.FT_WILD
        });
        game.StartGame();
        return game;
    }

    internal static void Run()
    {
        var nonUndeadOnly = WildGame();
        var p1 = nonUndeadOnly.Player1;
        var wisp = Summon(p1, "CS2_231");
        Kill(nonUndeadOnly, wisp);
        var catrina1 = Summon(p1, "DAL_721");
        Core2026Proof.Check(catrina1.Card.Cost == 7 && catrina1.IsRace(Race.UNDEAD),
            "Catrina Muerte has cost 7 and Race.UNDEAD");
        Core2026Proof.Check(catrina1.Card.Text == "[x]At the end of your turn,\nresurrect another friendly\nUndead minion.",
            "Catrina Muerte displays updated Undead rework text");
        End(nonUndeadOnly);
        Core2026Proof.Check(p1.BoardZone.Count == 1 && p1.BoardZone[0].Id == catrina1.Id,
            "Catrina Muerte does not resurrect a friendly non-Undead minion");

        var selfOnly = WildGame();
        var ps = selfOnly.Player1;
        var deadCatrina = Summon(ps, "DAL_721");
        Kill(selfOnly, deadCatrina);
        var catrinaSelf = Summon(ps, "DAL_721");
        End(selfOnly);
        Core2026Proof.Check(ps.BoardZone.Count == 1 && ps.BoardZone[0].Id == catrinaSelf.Id,
            "Catrina Muerte does not resurrect another dead copy of Catrina Muerte");

        var mixedDeaths = WildGame();
        var p = mixedDeaths.Player1;
        var nonUndead = Summon(p, "CS2_231");
        var deadCatrina2 = Summon(p, "DAL_721");
        var undead = Summon(p, "CORE_EX1_012");
        Core2026Proof.Check(undead.IsRace(Race.UNDEAD), "Core Bloodmage Thalnos has Race.UNDEAD in fixture");
        Kill(mixedDeaths, nonUndead);
        Kill(mixedDeaths, deadCatrina2);
        Kill(mixedDeaths, undead);
        var catrina2 = Summon(p, "DAL_721");
        End(mixedDeaths);
        var resurrected = p.BoardZone.Where(m => m.Id != catrina2.Id).ToArray();
        Core2026Proof.Check(resurrected.Length == 1 && resurrected[0].Card.Id == "CORE_EX1_012",
            "Catrina Muerte resurrects only another friendly Undead when non-Undead, Catrina, and another Undead died");

        var amalgamGame = WildGame();
        var pa = amalgamGame.Player1;
        var amalgam = Summon(pa, "GIL_681");
        Core2026Proof.Check(amalgam.IsRace(Race.ALL) && amalgam.IsRace(Race.UNDEAD),
            "Nightmare Amalgam counts as Race.ALL and Race.UNDEAD");
        Kill(amalgamGame, amalgam);
        var catrina3 = Summon(pa, "DAL_721");
        End(amalgamGame);
        var revivedAmalgam = pa.BoardZone.Where(m => m.Id != catrina3.Id).ToArray();
        Core2026Proof.Check(revivedAmalgam.Length == 1 && revivedAmalgam[0].Card.Id == "GIL_681",
            "Catrina Muerte resurrects a friendly Amalgam (Race.ALL)");

        Console.WriteLine("PASS Catrina Muerte: cost 7, Race.UNDEAD, updated text, excludes self, includes Amalgam");
    }
}
