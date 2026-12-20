using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

public sealed partial class LocalProfile
{
    // Effective ladder position. Rule version 0 is the untouched V10 reservation: its star index is kept and
    // the rest is seeded from settled history; the first settlement persists the seeded state.
    public LadderPosition Ladder => EffectiveLadder(data);
    // Direction of the last ladder move that changed stars, for the native medal's 0/3-vs-3/3 form (LadderRules.Medal).
    public int? ClassicLegendNumber => CurrentLegendNumber(ClassicFormat);
    public LadderPosition ClassicLadder => FormatLadder(data, ClassicFormat);
    public IReadOnlyList<LocalMatchRecord> ClassicRankedHistory => RankedMatches(data, ClassicFormat).Select(Copy).ToArray();
    public IReadOnlyList<LocalMatchRecord> ClassicCasualHistory => data.Matches.Where(m => m.Mode == CasualRules.ClassicMode).Select(Copy).ToArray();
    public double ClassicCasualRating => data.ClassicCasualRating ?? LadderRules.StartRating;
    public int? WildLegendNumber => CurrentLegendNumber(WildFormat);

    internal int? CurrentLegendNumber(string format)
    {
        var ladder = format == StandardFormat ? Ladder : FormatLadder(data, format);
        if (!ladder.LegendReached) return null;
        var history = RankedMatches(data, format);
        return history.LastOrDefault()?.Ladder?.LegendNumberAfter ?? LegendNumberAt(ladder.Rating, history.Count);
    }
    public LadderPosition WildLadder => FormatLadder(data, WildFormat);
    public IReadOnlyList<LocalMatchRecord> WildRankedHistory => RankedMatches(data, WildFormat).Select(Copy).ToArray();
    public IReadOnlyList<LocalMatchRecord> WildCasualHistory => data.Matches.Where(m => m.Mode == CasualRules.WildMode).Select(Copy).ToArray();
    public double WildCasualRating => data.WildCasualRating ?? LadderRules.StartRating;
    public bool LadderArrivedByWin => ArrivedByWin(StandardFormat);
    public bool ArrivedByWin(bool classic) => ArrivedByWin(classic ? ClassicFormat : StandardFormat);
    public bool ArrivedByWin(string format) => ArrivedByWin(data, format);
    private static bool ArrivedByWin(LocalProfileData profile, string format)
    {
        int reset = format == ClassicFormat ? profile.ClassicSeasonResetMatch : format == WildFormat ? profile.WildSeasonResetMatch : profile.StandardSeasonResetMatch;
        return RankedMatches(profile, format).Skip(Math.Max(0, reset)).Select(match => match.Ladder)
            .LastOrDefault(r => r != null && r.LadderRuleVersion >= LadderRules.RuleVersion && r.StarsGained != 0)?.StarsGained > 0;
    }
    public LocalLadderReceipt LadderReceipt(string matchId) => Copy(data.Matches.SingleOrDefault(match => match.Id == matchId)?.Ladder);

    private static LadderPosition LadderOf(LocalProfileData profile) => FormatLadder(profile, StandardFormat);
    private static LadderPosition FormatLadder(LocalProfileData profile, bool classic) => FormatLadder(profile, classic ? ClassicFormat : StandardFormat);
    private static LadderPosition FormatLadder(LocalProfileData profile, string format)
    {
        var state = format == ClassicFormat ? profile.ClassicLadderState : format == WildFormat ? profile.WildLadderState : profile.LadderState;
        int version = format == ClassicFormat ? profile.ClassicLadderRuleVersion : format == WildFormat ? profile.WildLadderRuleVersion : profile.LadderRuleVersion;
        if (version == LadderRules.RuleVersion)
            return LadderRules.Validate(new LadderPosition {
                StarIndex = state.StarIndex, BestStarIndex = state.BestStarIndex, Multiplier = state.Multiplier,
                StreakWins = state.StreakWins, PlacementGames = state.PlacementGames, Rating = state.HiddenRating.Value,
                LegendReached = state.LegendReached
            });
        return LegacySeed(RankedMatches(profile, format));
    }

    // #37: the ladder reads ranked matches only. A Casual record never carries a ladder receipt and never moves stars,
    // hidden rating, calibration, Legend number or the NPC field's drift epoch.
    internal static List<LocalMatchRecord> RankedMatches(LocalProfileData profile, bool classic = false) =>
        RankedMatches(profile, classic ? ClassicFormat : StandardFormat);
    internal static List<LocalMatchRecord> RankedMatches(LocalProfileData profile, string format) =>
        profile.Matches.Where(match => format == ClassicFormat ? match.Mode == CasualRules.ClassicRanked
            : format == WildFormat ? match.Mode == CasualRules.WildRanked : match.Mode == null).ToList();
    internal int RankedMatchCount => data.Matches.Count(match => match.Mode == null);
    public IReadOnlyList<LocalMatchRecord> RankedHistory => RankedMatches(data).Select(Copy).ToArray();
    public IReadOnlyList<LocalMatchRecord> CasualHistory => data.Matches.Where(match => CasualRules.IsStandardCasual(match.Mode)).Select(Copy).ToArray();
    // Hidden Casual matchmaking rating: the stored one, else the seed the first Casual settlement will store.
    public double CasualRating => data.CasualRating ?? CasualRules.Seed(EffectiveLadder(data).Rating);

    public bool PrefersCasual => CasualRules.IsCasual(data.PlayMode);
    // Remembers the native picker's mode for the next launch; a no-op when unchanged (no commit per picker open).
    public void SetPreferredPlayMode(bool casual)
    {
        SetPreferredPlayMode(casual, IsClassicPreferred ? ClassicFormat : IsWildPreferred ? WildFormat : StandardFormat);
    }

    public bool IsClassicPreferred => CasualRules.IsClassic(data.PlayMode);
    public bool IsWildPreferred => CasualRules.IsWild(data.PlayMode);
    public void SetPreferredPlayMode(bool casual, bool classic) => SetPreferredPlayMode(casual, classic ? ClassicFormat : StandardFormat);
    public void SetPreferredPlayMode(bool casual, string format)
    {
        bool classic = format == ClassicFormat;
        bool wild = format == WildFormat;
        // A fallback session can play Standard without overwriting the format remembered on a compatible client.
        if ((classic || IsClassicPreferred) && !FairPackRules.IsKnown(FairPackRules.Classic)) return;
        if ((wild || IsWildPreferred) && !FairPackRules.IsKnown(FairPackRules.Wild)) return;
        string mode = classic ? (casual ? CasualRules.ClassicMode : CasualRules.ClassicRanked)
            : wild ? (casual ? CasualRules.WildMode : CasualRules.WildRanked)
            : casual ? CasualRules.Mode : null;
        if (mode == data.PlayMode) return;
        var next = Snapshot();
        next.PlayMode = mode;
        Commit(next);
    }

    private LocalCasualReceipt SettleCasual(LocalProfileData next, string mode, string result, double? opponentRating)
    {
        bool classic = mode == CasualRules.ClassicMode;
        bool wild = mode == CasualRules.WildMode;
        double before = classic ? next.ClassicCasualRating ?? LadderRules.StartRating
            : wild ? next.WildCasualRating ?? LadderRules.StartRating
            : next.CasualRating ?? CasualRules.Seed(EffectiveLadder(next).Rating);
        double opponent = opponentRating ?? before;
        double after = CasualRules.Apply(before, result, opponent);
        if (classic) next.ClassicCasualRating = after;
        else if (wild) next.WildCasualRating = after;
        else next.CasualRating = after;
        return new LocalCasualReceipt { RatingBefore = before, RatingAfter = after, OpponentRating = opponent };
    }

    private static double RateRegularArenaMatch(double before, LocalMatchRecord match) =>
        CasualRules.Apply(before, match.Result, match.NpcRating ?? ArenaRules.RegularStartingRating);

    private static double RateUndergroundArenaMatch(double before, LocalMatchRecord match) =>
        CasualRules.Apply(before, match.Result, match.NpcRating ?? ArenaRules.UndergroundStartingRating);

    // Casual receipts chain: each step starts where the previous one ended and follows CasualRules; the stored rating is
    // the last step's. The first step's seed is not replayed (it read the ladder at that time), only range-checked: accepted
    // (review 2026-10-28), the hidden Casual rating only picks opponents and pays nothing.
    private static void ValidateCasual(LocalProfileData profile)
    {
        if (profile.CasualRating.HasValue && !CasualRules.ValidRating(profile.CasualRating.Value))
            throw new InvalidOperationException("Invalid Casual rating.");
        if (profile.PlayMode != null && profile.PlayMode != CasualRules.ClassicRanked && profile.PlayMode != CasualRules.WildRanked && !CasualRules.IsCasual(profile.PlayMode))
            throw new InvalidOperationException("Unknown play mode.");
        double? standardLast = null, classicLast = null, wildLast = null;
        double regularArenaRating = ArenaRules.RegularStartingRating;
        double undergroundArenaRating = ArenaRules.UndergroundStartingRating;
        int regularArenaWins = 0;
        foreach (var match in profile.Matches.Concat(profile.Pending == null ? Enumerable.Empty<LocalMatchRecord>() : new[] { profile.Pending }))
        {
            if (match.Mode != null && match.Mode != CasualRules.ClassicRanked && match.Mode != CasualRules.WildRanked && !CasualRules.IsCasual(match.Mode) && !ArenaRules.IsArena(match.Mode))
                throw new InvalidOperationException("Unknown match mode.");
            bool settled = match != profile.Pending;
            // Arena (#6): a run's match has neither a ladder nor a Casual receipt and must name its run; no other mode may.
            if (ArenaRules.IsArena(match.Mode)) {
                if (!Enum.IsDefined(typeof(ArenaMode), match.ArenaMode))
                    throw new InvalidOperationException("Unknown Arena match mode.");
                var rules = DraftRules.For(match.ArenaMode);
                bool regular = match.ArenaMode == ArenaMode.Regular;
                bool underground = match.ArenaMode == ArenaMode.Underground;
                bool tracksOrphans = regular || match.ArenaMode == ArenaMode.Classic;
                var run = profile.FindArenaRun(match.ArenaRunId);
                if (match.Casual != null || match.Ladder != null || (match.TierRewards != null && match.TierRewards.Count != 0)
                    || match.RivalGold != 0 || match.Gold != 0 || match.BonusGold != 0 || match.PackReward
                    || !Guid.TryParseExact(match.ArenaRunId ?? "", "D", out _) || match.Deck != ArenaRules.DeckKey(match.ArenaRunId)
                    || match.ArenaWins < 0 || match.ArenaWins > rules.MaxWins
                    || match.ArenaLosses < 0 || match.ArenaLosses > rules.MaxLosses
                    || match.ArenaWins == rules.MaxWins && match.ArenaLosses == rules.MaxLosses
                    || (!settled || match.ArenaOrphaned) && (match.ArenaWins != 0 || match.ArenaLosses != 0)
                    || match.ArenaOrphaned && (!settled || !tracksOrphans)
                    || settled && (tracksOrphans || underground) && !match.ArenaOrphaned &&
                        (match.Result == "Won" && match.ArenaWins == 0
                        || ArenaRun.IsLoss(match.Result) && match.ArenaLosses == 0)
                    || underground && !settled && run?.Phase != ArenaPhase.Ready
                    || match.ArenaPlayableRedraftCardId != null && (!underground || !ValidAchievementCardId(match.ArenaPlayableRedraftCardId)
                        || settled && match.ArenaLosses == 0)
                    || (match.Packs != null && match.Packs.Count != 0) || (settled && match.DustReward != 0)
                    || run != null && run.Mode != match.ArenaMode)
                    throw new InvalidOperationException("Invalid Arena match record.");
                // Legacy records predate the Regular rating. Orphan matches never advanced a run.
                if (settled && regular && !match.ArenaOrphaned) {
                    regularArenaRating = RateRegularArenaMatch(regularArenaRating, match);
                    if (match.Result == "Won") regularArenaWins++;
                }
                if (settled && underground) undergroundArenaRating = RateUndergroundArenaMatch(undergroundArenaRating, match);
                continue;
            }
            if (match.ArenaRunId != null || match.ArenaOrphaned || match.ArenaPlayableRedraftCardId != null)
                throw new InvalidOperationException("Arena fields on a non-Arena match.");
            if (!CasualRules.IsCasual(match.Mode) || !settled) {
                if (match.Casual != null) throw new InvalidOperationException("Casual receipt on a ranked or pending match.");
                continue;
            }
            bool classic = match.Mode == CasualRules.ClassicMode;
            bool wild = match.Mode == CasualRules.WildMode;
            double? last = classic ? classicLast ?? LadderRules.StartRating : wild ? wildLast ?? LadderRules.StartRating : standardLast;
            var r = match.Casual;
            if (r == null || match.Ladder != null || (match.TierRewards != null && match.TierRewards.Count != 0)
                || !CasualRules.ValidRating(r.RatingBefore) || !CasualRules.ValidRating(r.RatingAfter)
                || double.IsNaN(r.OpponentRating) || double.IsInfinity(r.OpponentRating)
                || (last.HasValue && Math.Abs(last.Value - r.RatingBefore) > RatingTolerance)
                || Math.Abs(CasualRules.Apply(r.RatingBefore, match.Result, r.OpponentRating) - r.RatingAfter) > RatingTolerance)
                throw new InvalidOperationException("Invalid Casual receipt.");
            if (classic) classicLast = r.RatingAfter;
            else if (wild) wildLast = r.RatingAfter;
            else standardLast = r.RatingAfter;
        }
        bool Matches(double? stored, double? expected) => stored.HasValue == expected.HasValue &&
            (!stored.HasValue || (CasualRules.ValidRating(stored.Value) && Math.Abs(stored.Value - expected.Value) <= RatingTolerance));
        if (!Matches(profile.CasualRating, standardLast) || !Matches(profile.ClassicCasualRating, classicLast) || !Matches(profile.WildCasualRating, wildLast))
            throw new InvalidOperationException("Casual rating does not match the last Casual receipt.");
        if (profile.RegularArenaLifetimeWins != regularArenaWins || !CasualRules.ValidRating(profile.RegularArenaRating)
            || Math.Abs(profile.RegularArenaRating - regularArenaRating) > RatingTolerance)
            throw new InvalidOperationException("Regular Arena rating or lifetime wins do not match settled history.");
        if (!Matches(profile.UndergroundArenaRating, undergroundArenaRating))
            throw new InvalidOperationException("Underground Arena rating does not match settled history.");
    }

    private static LadderPosition CheatLegendOne(double rating) => LadderRules.Validate(new LadderPosition {
        StarIndex = LadderRules.LegendIndex, BestStarIndex = LadderRules.LegendIndex, Multiplier = 1,
        PlacementGames = LadderRules.PlacementLength, Rating = rating, LegendReached = true
    });

    internal static double LegendOneCreationRating()
    {
        try { return NpcLegendTopRating?.Invoke(0) ?? 1900d; }
        catch (Exception) { return 1900d; }
    }

    private LadderPosition EffectiveLadder(LocalProfileData profile) => profileOptions.StartLegendOne
        && profile.LadderRuleVersion == 0 && !profile.Matches.Any(match => match.Mode == null) ? CheatLegendOne(profileOptions.LegendRating) : LadderOf(profile);

    // The reservation's position, derived from history alone so the first ladder receipt can be checked against it:
    // star index = the legacy fold; best = the fold at V10 migration (matches without receipts), then its running
    // maximum over the shop's folded rule-1 receipts, exactly as MigrateV9 and ApplyMatchReceipt store them.
    private static LadderPosition LegacySeed(IEnumerable<LocalMatchRecord> matches)
    {
        int stars = 0, best = 0;
        var history = new List<LadderOutcome>();
        foreach (var match in matches)
        {
            stars = NextStars(stars, match.Result);
            best = match.Ladder == null ? stars : Math.Max(best, stars);
            history.Add(LadderRules.Outcome(match.Result));
        }
        return LadderRules.Seed(stars, best, history);
    }

    internal double? ClassicPlacementRating => PreviousPlacementRating(data, ClassicLadder, ClassicFormat);
    internal double? WildPlacementRating => PreviousPlacementRating(data, WildLadder, WildFormat);
    internal double? PlacementRating => PreviousPlacementRating(data, Ladder, StandardFormat);

    // Only matches of the current ladder season feed the placement rating: a previous season's last placement
    // receipt must not leak across a cash-in reset into this season's placement games.
    private static double? PreviousPlacementRating(LocalProfileData profile, LadderPosition before, string format = StandardFormat) =>
        before.PlacementGames < LadderRules.PlacementLength
            ? RankedMatches(profile, format).Skip(LatestSeasonReset(profile, format)).LastOrDefault()?.Ladder?.PlacementRatingAfter
            : null;

    // The newest season boundary for one format, or 0 when the save never cashed in. Receipts are the only source:
    // the standalone per-format reset marker was retired with the strict cash-in validation (#608 review).
    internal static int LatestSeasonReset(LocalProfileData profile, string format) =>
        SeasonResets(profile, format).LastOrDefault();

    internal LocalProfileData Ledger => data;

    // This season's ranked matches for one format: everything after the latest cash-in reset. The medal's season
    // game/win counts read these, so a fresh season starts its counters at zero (lifetime history stays for the NPC
    // field and every replay).
    internal IReadOnlyList<LocalMatchRecord> SeasonRankedHistory(string format) =>
        RankedMatches(data, format).Skip(LatestSeasonReset(data, format)).Select(Copy).ToArray();

    private static LocalPlacementOpponent Copy(LocalPlacementOpponent placement) => placement == null ? null :
        new LocalPlacementOpponent { NpcId = placement.NpcId, DeckId = placement.DeckId, Rating = placement.Rating };

    // Applies one settled match to the snapshot's ladder state; call before the match joins the snapshot's history.
    private LocalLadderReceipt SettleLadder(LocalProfileData next, LocalMatchRecord match, string result, double? opponentRating)
    {
        string format = match.Mode == CasualRules.ClassicRanked ? ClassicFormat
            : match.Mode == CasualRules.WildRanked ? WildFormat : StandardFormat;
        var before = format == StandardFormat ? EffectiveLadder(next) : FormatLadder(next, format);
        double? placementRating = PreviousPlacementRating(next, before, format);
        // A legacy opponent has no rating. Each Elo calculation treats it as equally rated to the player.
        if (opponentRating == null && placementRating.HasValue && match.PlacementOpponent == null)
            match.PlacementOpponent = new LocalPlacementOpponent { Rating = placementRating.Value };
        var step = LadderRules.Apply(before, LadderRules.Outcome(result), opponentRating ?? before.Rating, GrindTiers.Find(match.GrindTier).Ladder,
            placementRating, match.PlacementOpponent?.Rating);
        var after = step.After;
        int? legendBefore = null, legendAfter = null;
        if (after.LegendReached)
        {
            var history = RankedMatches(next, format);
            if (before.LegendReached)
            {
                legendBefore = history.LastOrDefault()?.Ladder?.LegendNumberAfter;
                if (result != "Abandoned") legendBefore = legendBefore ?? LegendNumberAt(before.Rating, history.Count);
            }
            legendAfter = result == "Abandoned" ? legendBefore
                : LegendNumberAt(after.Rating, history.Count + 1) ?? legendBefore;
            // Keep the result monotonic on wins even when the NPC field advances to a new epoch.
            if (step.Outcome == LadderOutcome.Win && legendBefore.HasValue && legendAfter > legendBefore)
                legendAfter = legendBefore;
        }
        var state = (format == ClassicFormat ? next.ClassicLadderState : format == WildFormat ? next.WildLadderState : next.LadderState) ?? new LocalLadderState();
        state.StarIndex = after.StarIndex; state.BestStarIndex = after.BestStarIndex; state.Multiplier = after.Multiplier;
        state.StreakWins = after.StreakWins; state.PlacementGames = after.PlacementGames; state.HiddenRating = after.Rating;
        state.LegendReached = after.LegendReached;
        if (format == ClassicFormat) { next.ClassicLadderState = state; next.ClassicLadderRuleVersion = LadderRules.RuleVersion; }
        else if (format == WildFormat) { next.WildLadderState = state; next.WildLadderRuleVersion = LadderRules.RuleVersion; }
        else { next.LadderState = state; next.LadderRuleVersion = LadderRules.RuleVersion; }
        return new LocalLadderReceipt {
            LadderRuleVersion = LadderRules.RuleVersion, Outcome = step.Outcome.ToString(),
            StarsBefore = before.StarIndex, StarsAfter = after.StarIndex, BestBefore = before.BestStarIndex, BestAfter = after.BestStarIndex,
            StarsGained = step.StarsGained, MultiplierBefore = before.Multiplier, MultiplierAfter = after.Multiplier,
            StreakBefore = before.StreakWins, StreakAfter = after.StreakWins,
            PlacementBefore = before.PlacementGames, PlacementAfter = after.PlacementGames,
            RatingBefore = before.Rating, RatingAfter = after.Rating, OpponentRating = step.OpponentRating,
            LegendNumberBefore = legendBefore, LegendNumberAfter = legendAfter,
            PlacementRatingAfter = step.PlacementRatingAfter,
            StreakBonus = step.StreakBonus, StoppedAtDiamondFive = step.StoppedAtDiamondFive, LegendReached = step.LegendReachedNow,
            FloorsReached = FloorIds(step.FloorsReached)
        };
    }

    private static int LegacyPrefix(LocalProfileData profile) => RankedMatches(profile)
        .TakeWhile(match => match.Ladder == null || match.Ladder.LadderRuleVersion < LadderRules.RuleVersion).Count();

    private static bool TryCalibrateLadder(LocalProfileData profile)
    {
        if (profile.LadderCalibration != null || profile.Pending != null) return false;
        int legacy = LegacyPrefix(profile);
        if (legacy == 0 || LegacySeed(RankedMatches(profile).Take(legacy)).PlacementGames != LadderRules.PlacementLength) return false;
        var position = LadderOf(profile);
        position.Rating = LadderRules.StartRating;
        position.PlacementGames = 0;
        var state = profile.LadderState ?? new LocalLadderState();
        state.StarIndex = position.StarIndex; state.BestStarIndex = position.BestStarIndex; state.Multiplier = position.Multiplier;
        state.StreakWins = position.StreakWins; state.PlacementGames = position.PlacementGames; state.HiddenRating = position.Rating;
        state.LegendReached = position.LegendReached;
        profile.LadderState = state;
        profile.LadderRuleVersion = LadderRules.RuleVersion;
        profile.LadderCalibration = new LocalLadderCalibration { Version = 1, MatchCount = RankedMatches(profile).Count };
        return true;
    }

    // Replay the frozen old seed/receipts, with one derived difficulty transition at the persisted boundary.
    private static void ValidateLadder(LocalProfileData profile, double legendRating = 0)
    {
        try {
            ValidateCasual(profile);
            ValidateSeasonCashIns(profile);
            ValidateLadderCore(profile, legendRating, StandardFormat);
            ValidateLadderCore(profile, 0, ClassicFormat);
            ValidateLadderCore(profile, 0, WildFormat);
        }
        catch (ArgumentException error) { throw new InvalidOperationException("Invalid ladder state: " + error.Message); }
    }

    private static void ValidateLadderCore(LocalProfileData profile, double legendRating, string format)
    {
        bool classic = format == ClassicFormat;
        bool wild = format == WildFormat;
        bool sideFormat = classic || wild;
        if (profile.Pending?.Ladder != null) throw new InvalidOperationException("Pending match with a ladder receipt.");
        string pendingFormat = profile.Pending?.Mode == CasualRules.ClassicRanked ? ClassicFormat
            : profile.Pending?.Mode == CasualRules.WildRanked ? WildFormat : StandardFormat;
        if (profile.Pending?.PlacementOpponent != null && pendingFormat == format && FormatLadder(profile, format).PlacementGames >= LadderRules.PlacementLength)
            throw new InvalidOperationException("Pending placement opponent outside placement.");
        var matches = RankedMatches(profile, format);
        if (classic) ValidateClassicMilestones(profile, matches);
        else if (wild) ValidateWildMilestones(profile, matches);
        var marker = classic ? profile.ClassicLadderCalibration : wild ? profile.WildLadderCalibration : profile.LadderCalibration;
        int version = classic ? profile.ClassicLadderRuleVersion : wild ? profile.WildLadderRuleVersion : profile.LadderRuleVersion;
        // #608 cash in rank: the ladder was reset to a fresh season after this many ranked matches, once per cash-in.
        // Every receipt carries its reset point, so a second cash-in keeps the first season's boundary valid; saves
        // from before the receipts existed fall back to the single per-format reset marker (0 = never reset).
        var seasonResets = SeasonResets(profile, format);
        var state = classic ? profile.ClassicLadderState : wild ? profile.WildLadderState : profile.LadderState;
        int legacy = sideFormat ? 0 : LegacyPrefix(profile);
        if (sideFormat && version == 0 && state != null) throw new InvalidOperationException("Unexpected " + format + " ladder state.");
        var expected = legendRating > 0 && legacy == 0 ? CheatLegendOne(legendRating) : LegacySeed(matches.Take(legacy));
        if (marker != null && (marker.Version != 1 || marker.MatchCount < legacy || marker.MatchCount > matches.Count
            || legacy == 0 || expected.PlacementGames != LadderRules.PlacementLength))
            throw new InvalidOperationException("Invalid ladder calibration.");
        // Profile rule version 0 = V10 reservation (receipts, if any, are the folded legacy rule 1).
        if (version != 0 && version != LadderRules.RuleVersion)
            throw new InvalidOperationException("Unknown ladder rule version.");
        if (version == 0)
        {
            if (marker != null || legacy != matches.Count)
                throw new InvalidOperationException("Ladder receipt/calibration without ladder state.");
            if (seasonResets.Count != 0) throw new InvalidOperationException("Season reset without ladder state.");
            FormatLadder(profile, format);
            return;
        }
        if (state?.HiddenRating == null)
            throw new InvalidOperationException("Missing ladder state.");
        if (seasonResets.Any(reset => reset <= 0 || reset > matches.Count)
            || seasonResets.Zip(seasonResets.Skip(1), (first, second) => first >= second).Any(outOfOrder => outOfOrder)
            || seasonResets.Count != 0 && seasonResets[0] < Math.Max(legacy, marker?.MatchCount ?? 0))
            throw new InvalidOperationException("Invalid ladder season reset.");
        var position = FormatLadder(profile, format);
        if (matches.Count == 0 && marker == null && Same(position, LadderRules.Fresh())) return;
        double? placementRating = null;
        bool arrivedByWin = false;
        int seasonStart = 0;
        for (int i = legacy; i <= matches.Count; i++)
        {
            if (marker != null && marker.MatchCount == i) {
                expected.Rating = LadderRules.StartRating;
                expected.PlacementGames = 0;
                placementRating = null;
            }
            // Each season reset restarts the climb from the same fresh position the calibration marker seeds. The
            // replayed display rank at the boundary must be the rank the receipt paid: the reset point cannot claim
            // a chest the ledger never climbed to (including Bronze 10 3/3 on a win arrival).
            if (seasonResets.Contains(i)) {
                var cashIn = profile.SeasonCashIns.Single(receipt => receipt != null && receipt.Format == format && receipt.ResetMatchCount == i);
                int displayStars = DisplayStarIndex(expected.StarIndex, arrivedByWin);
                if (displayStars < 3 || displayStars != cashIn.Stars || LadderRules.RankName(displayStars) != cashIn.RankLabel)
                    throw new InvalidOperationException("Season cash-in rank disagrees with the replayed ladder.");
                if (cashIn.CardBackId != 0 && matches.Skip(seasonStart).Take(i - seasonStart).Count(match => match.Result == "Won") < 5)
                    throw new InvalidOperationException("Unearned season card back.");
                seasonStart = i;
                expected = LadderRules.Fresh();
                placementRating = null;
                arrivedByWin = false;
            }
            if (i == matches.Count) break;
            var match = matches[i];
            var r = match.Ladder;
            if (r == null || r.LadderRuleVersion != LadderRules.RuleVersion || r.Outcome != LadderRules.Outcome(match.Result).ToString()
                || r.FloorsReached == null || r.StarsGained != r.StarsAfter - r.StarsBefore
                || r.RatingBefore == null || r.RatingAfter == null || r.OpponentRating == null
                || r.LegendNumberBefore.HasValue && (r.LegendNumberBefore <= 0 || r.StarsBefore != LadderRules.LegendIndex)
                || r.LegendNumberAfter.HasValue && (r.LegendNumberAfter <= 0 || r.StarsAfter != LadderRules.LegendIndex)
                || double.IsNaN(r.OpponentRating.Value) || double.IsInfinity(r.OpponentRating.Value)
                || !Same(expected, ReceiptPosition(r, before: true), i == legacy && marker?.MatchCount != i ? RatingTolerance : 0))
                throw new InvalidOperationException("Invalid ladder receipt.");
            var placement = match.PlacementOpponent;
            if (placement != null && expected.PlacementGames >= LadderRules.PlacementLength)
                throw new InvalidOperationException("Placement opponent outside placement.");
            if (placement != null && placement.NpcId == null && (placement.Rating != placementRating || r.OpponentRating != r.RatingBefore))
                throw new InvalidOperationException("Invalid unrated placement opponent.");
            var replay = LadderRules.Apply(ReceiptPosition(r, before: true), LadderRules.Outcome(match.Result), r.OpponentRating.Value,
                GrindTiers.Find(match.GrindTier).Ladder, placementRating, placement?.Rating);
            if (replay.PlacementRatingAfter.HasValue != r.PlacementRatingAfter.HasValue
                || r.PlacementRatingAfter.HasValue && !(Math.Abs(replay.PlacementRatingAfter.Value - r.PlacementRatingAfter.Value) <= RatingTolerance))
                throw new InvalidOperationException("Invalid placement rating.");
            placementRating = r.PlacementRatingAfter;
            if (!Same(replay.After, ReceiptPosition(r, before: false), RatingTolerance) || replay.StarsGained != r.StarsGained || replay.StreakBonus != r.StreakBonus
                || replay.StoppedAtDiamondFive != r.StoppedAtDiamondFive || replay.LegendReachedNow != r.LegendReached
                || !FloorIds(replay.FloorsReached).SequenceEqual(r.FloorsReached))
                throw new InvalidOperationException("Ladder receipt does not follow the rules.");
            expected = ReceiptPosition(r, before: false);
            if (r.StarsGained != 0) arrivedByWin = r.StarsGained > 0;
        }
        if ((legacy == matches.Count && marker == null) || !Same(position, expected))
            throw new InvalidOperationException("Ladder state does not match the last receipt/calibration.");
    }

    // The ordered season reset boundaries for one format, oldest first. The receipts are the only source; a save with
    // a per-format reset marker but no matching receipts fails validation (fail closed, #608 review).
    private static List<int> SeasonResets(LocalProfileData profile, string format) =>
        profile.SeasonCashIns.Where(receipt => receipt != null && receipt.Format == format)
            .Select(receipt => receipt.ResetMatchCount).ToList();

    // Receipt history is immutable and append-only, and every field is checked against the save it lives in: a null or
    // malformed receipt, a chest below Bronze 9 (nothing to cash in), a reset marker outside its format's ranked
    // ledger, a season number out of sequence, or a marker without matching receipts all fail closed (#608 review).
    private static void ValidateSeasonCashIns(LocalProfileData profile)
    {
        if (profile.SeasonCashIns.Any(receipt => receipt == null))
            throw new InvalidOperationException("Invalid season cash-in history.");
        foreach (var receipt in profile.SeasonCashIns)
        {
            if (receipt.Format != StandardFormat && receipt.Format != ClassicFormat && receipt.Format != WildFormat
                || string.IsNullOrEmpty(receipt.PackType)
                || receipt.Gold < 0 || receipt.Dust < 0 || receipt.PackCount < 0
                || receipt.Stars < 3 || receipt.Stars > LadderRules.LegendIndex
                || string.IsNullOrEmpty(receipt.Utc)
                || !DateTime.TryParse(receipt.Utc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var utc)
                || utc.Kind != DateTimeKind.Utc)
                throw new InvalidOperationException("Invalid season cash-in receipt.");
            // Early V24 builds paid currency. Never replay a grant when loading an existing receipt.
            if (receipt.RewardVersion == 0 && receipt.Gold > 0 && receipt.CardBackId == 0 && receipt.Cards.Count == 0) continue;
            var chest = LadderRules.SeasonCashInReward(receipt.Stars);
            if (receipt.RewardVersion != 1 || receipt.Gold != 0 || receipt.Dust != 0 || receipt.CardBackId < 0
                || receipt.PackType != SeasonChestPackType(receipt.Format) || receipt.PackCount != chest.Packs
                || receipt.Cards.Count != chest.Rares + chest.Epics)
                throw new InvalidOperationException("Invalid season rewards.");
            // The grant records rares first, then epics. A saved card can be disenchanted or
            // rotate out of its format, but must still have a lifetime acquisition record.
            for (int i = 0; i < receipt.Cards.Count; i++)
            {
                string id = receipt.Cards[i];
                if (!KnownStoredCard(id) || LocalDecks.StoredCard(id)?.Rarity != (i < chest.Rares
                    ? SabberStoneCore.Enums.Rarity.RARE : SabberStoneCore.Enums.Rarity.EPIC))
                    throw new InvalidOperationException("Invalid season reward rarity.");
            }
            foreach (var group in receipt.Cards.GroupBy(id => id))
                if (group.Count() > 2
                    || !profile.Collection.Any(card => card.Id == group.Key && card.Acquired >= group.Count()))
                    throw new InvalidOperationException("Invalid season reward card.");
        }
        foreach (var format in new[] { StandardFormat, ClassicFormat, WildFormat })
        {
            var receipts = profile.SeasonCashIns.Where(receipt => receipt.Format == format).ToList();
            int season = SeasonOf(profile, format);
            int marker = format == ClassicFormat ? profile.ClassicSeasonResetMatch : format == WildFormat ? profile.WildSeasonResetMatch : profile.StandardSeasonResetMatch;
            // Seasons read 1 for a save that never cashed in, then 2, 3, ... one per receipt; the marker matches the
            // newest receipt's reset point and is 0 only when the format has no receipts.
            if (season != receipts.Count + 1
                || marker != (receipts.Count == 0 ? 0 : receipts[receipts.Count - 1].ResetMatchCount)
                || receipts.Prepend(new LocalSeasonCashIn { Season = 1 }).Zip(receipts, (previous, receipt) => receipt.Season != previous.Season + 1).Any(outOfOrder => outOfOrder)
                || receipts.Prepend(new LocalSeasonCashIn { ResetMatchCount = 0 }).Zip(receipts, (previous, receipt) => receipt.ResetMatchCount <= previous.ResetMatchCount).Any(outOfOrder => outOfOrder)
                || receipts.Any(receipt => receipt.ResetMatchCount <= 0 || receipt.ResetMatchCount > RankedMatches(profile, format).Count))
                throw new InvalidOperationException("Invalid season cash-in history.");
        }
    }

    private static LadderPosition ReceiptPosition(LocalLadderReceipt r, bool before) => LadderRules.Validate(new LadderPosition {
        StarIndex = before ? r.StarsBefore : r.StarsAfter, BestStarIndex = before ? r.BestBefore : r.BestAfter,
        Multiplier = before ? r.MultiplierBefore : r.MultiplierAfter, StreakWins = before ? r.StreakBefore : r.StreakAfter,
        PlacementGames = before ? r.PlacementBefore : r.PlacementAfter, Rating = (before ? r.RatingBefore : r.RatingAfter).Value,
        LegendReached = (before ? r.StarsBefore : r.StarsAfter) == LadderRules.LegendIndex
    });

    // Field copy: History copies every receipt, and an XmlSerializer round trip per match is slow on Mono.
    private static LocalLadderReceipt Copy(LocalLadderReceipt r) => r == null ? null : new LocalLadderReceipt {
        StarsBefore = r.StarsBefore, StarsAfter = r.StarsAfter, MultiplierBefore = r.MultiplierBefore, MultiplierAfter = r.MultiplierAfter,
        StreakBefore = r.StreakBefore, StreakAfter = r.StreakAfter, RatingBefore = r.RatingBefore, RatingAfter = r.RatingAfter,
        StarsGained = r.StarsGained, FloorsReached = r.FloorsReached?.ToList(), LegendReached = r.LegendReached, LadderRuleVersion = r.LadderRuleVersion,
        LegendNumberBefore = r.LegendNumberBefore, LegendNumberAfter = r.LegendNumberAfter,
        Outcome = r.Outcome, BestBefore = r.BestBefore, BestAfter = r.BestAfter, PlacementBefore = r.PlacementBefore, PlacementAfter = r.PlacementAfter,
        OpponentRating = r.OpponentRating, PlacementRatingAfter = r.PlacementRatingAfter, StreakBonus = r.StreakBonus, StoppedAtDiamondFive = r.StoppedAtDiamondFive
    };

    private static List<string> FloorIds(IEnumerable<int> floors) => floors.Select(floor => floor.ToString(CultureInfo.InvariantCulture)).ToList();

    // Replays recompute Elo with Math.Pow; allow a last-digit rounding flip across runtimes, never a rule difference.
    private const double RatingTolerance = 0.002;
    private static bool Same(LadderPosition a, LadderPosition b, double tolerance = 0) =>
        a.StarIndex == b.StarIndex && a.BestStarIndex == b.BestStarIndex && a.Multiplier == b.Multiplier && a.StreakWins == b.StreakWins
        && a.PlacementGames == b.PlacementGames && Math.Abs(a.Rating - b.Rating) <= tolerance && a.LegendReached == b.LegendReached;

}
