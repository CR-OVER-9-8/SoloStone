using System;
using System.Linq;
using PegasusShared;
using BepInEx.Logging;
using HarmonyLib;

// Gameplay Players are offline, so retail gives them empty rank translators. Bind the frozen local match instead;
// native NameBanner still owns medal visuals and ShowOpponentRankInGame policy.
internal static class NativeGameplayRank
{
    private static ManualLogSource log;

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        var ranked = AccessTools.Method(typeof(GameUtils), nameof(GameUtils.IsGameTypeRanked), Type.EmptyTypes);
        var playerRank = AccessTools.Method(typeof(Player), nameof(Player.GetRank), Type.EmptyTypes);
        if (ranked == null || playerRank == null) throw new MissingMethodException("Required gameplay rank hook missing");
        harmony.Patch(ranked, postfix: new HarmonyMethod(typeof(NativeGameplayRank), nameof(ProjectRankedGame)));
        harmony.Patch(playerRank, postfix: new HarmonyMethod(typeof(NativeGameplayRank), nameof(ProjectPlayerRank)));
    }

    private static bool OwnsMatch(out LocalProfile profile, out LocalMatchRecord pending)
    {
        profile = LocalLadder.Profile;
        pending = profile?.Pending;
        // Casual and Arena keep the native unranked GT_VS_AI presentation: never a rank in an Arena match.
        if (pending != null ? CasualRules.IsCasual(pending.Mode) || ArenaRules.IsArena(pending.Mode) : NativeArena.MatchActive) return false;
        return NativeUIProbe.OwnsGameplayRank(LocalLadder.Screen, LocalLadder.MatchId, pending?.Id,
            ClientBridge.DiagnosticMatchId);
    }

    private static void ProjectRankedGame(ref bool __result)
    {
        if (!__result && OwnsMatch(out _, out _)) __result = true;
    }

    private static void ProjectPlayerRank(Player __instance, ref MedalInfoTranslator __result)
    {
        if (__instance == null || !OwnsMatch(out LocalProfile profile, out LocalMatchRecord pending)) return;
        try
        {
            bool classic = pending.Mode == CasualRules.ClassicRanked;
            bool wild = pending.Mode == CasualRules.WildRanked;
            var format = classic ? FormatType.FT_CLASSIC : wild ? FormatType.FT_WILD : FormatType.FT_STANDARD;
            string formatName = classic ? LocalProfile.ClassicFormat : wild ? LocalProfile.WildFormat : LocalProfile.StandardFormat;
            var playerLadder = classic ? profile.ClassicLadder : wild ? profile.WildLadder : profile.Ladder;
            var ranked = classic ? profile.ClassicRankedHistory : wild ? profile.WildRankedHistory : profile.RankedHistory;
            LadderPosition position;
            double rating;
            int wins;
            bool arrivedByWin;
            double? playerLegendRating = null;
            if (__instance.GetSide() == Player.Side.FRIENDLY)
            {
                position = playerLadder;
                rating = position.Rating;
                wins = ranked.Count(match => match.Result == "Won");
                arrivedByWin = profile.ArrivedByWin(formatName);
            }
            else if (__instance.GetSide() == Player.Side.OPPOSING && pending.NpcRating.HasValue)
            {
                // Easy/Medium NPCs are shown at the player's rank (NpcDifficultyLevel.DisplayRating); Hard shows the real rating.
                rating = NpcPetSeats.ShownRating(pending, pending.NpcRating.Value, playerLadder.StarIndex, playerLadder.Rating);
                position = NativeUIProbe.ProjectOpponentLadder(rating);
                wins = 0;
                arrivedByWin = false;
                if (playerLadder.LegendReached) playerLegendRating = playerLadder.Rating;
            }
            else return;

            var league = NativeUIProbe.ResolveMedalLeague(playerLadder, out _, formatName);
            int top = league.Ranks.Max(row => row.StarLevel);
            var medal = LadderRules.Medal(position, league.ID, league.Ranks.Select(row => new LadderRankRow {
                StarLevel = row.StarLevel, Stars = row.Stars, Legend = row.StarLevel == top
            }), arrivedByWin, GrindTiers.Find(pending.GrindTier).Ladder);   // the match's stamp, not a later pace change
            // Season counters read this season's matches only; the lifetime ledger stays for the NPC field.
            var seasonRanked = profile.SeasonRankedHistory(formatName);
            if (__instance.GetSide() == Player.Side.FRIENDLY) wins = seasonRanked.Count(m => m.Result == "Won");
            var packet = NativeUIProbe.ProjectMedal(medal, rating, seasonRanked.Count, wins, playerLegendRating,
                format: format, lifetimeGames: ranked.Count, playerRank: profile.CurrentLegendNumber(formatName));
            if (!NativeUIProbe.CompleteGameplayMedal(medal, packet, format)) return;
            var translated = new MedalInfoTranslator(packet);
            var current = translated.GetCurrentMedal(format);
            if (!translated.IsDisplayable() || !current.IsValid()) return;
            __result = translated;
            log?.LogInfo("GAMEPLAY_MEDAL match=" + pending.Id + " side=" + __instance.GetSide()
                + " league=" + current.leagueId + " level=" + current.starLevel + " legend=" + current.legendIndex
                + " showOpponent=" + current.RankConfig.ShowOpponentRankInGame);
        }
        catch (Exception error)
        {
            log?.LogWarning("GAMEPLAY_MEDAL projection failed side=" + __instance.GetSide() + " " + error.Message);
        }
    }
}
