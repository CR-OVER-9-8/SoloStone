using System.Globalization;
using System.Xml.Serialization;
using SabberStoneCore.Enums;

// #608 Cash in rank: one atomic Snapshot -> Commit -> Backup("season") pays the season chest for the rank reached
// (LadderRules.SeasonCashInReward), resets that format's ladder to a fresh Bronze 10 season, and leaves every other
// save area outside the grant (decks, history, first-time milestones, other formats' seasons) untouched. Refuses on
// a pending match or pack reveal, Bronze 10, or an unsettled ladder; saves that never cashed in load unchanged without the new fields.
internal static class SeasonCashInChecks
{
    static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    static void Reject(Action action, string message)
    {
        try { action(); }
        catch (Exception e) when (e is InvalidOperationException || e is ArgumentException || e is IOException) { return; }
        throw new Exception("Expected rejection: " + message);
    }
    static LocalProfileData Read(string path) { using var s = File.OpenRead(path); return (LocalProfileData)new XmlSerializer(typeof(LocalProfileData)).Deserialize(s); }
    static void Write(string path, LocalProfileData p) { using var s = File.Create(path); new XmlSerializer(typeof(LocalProfileData)).Serialize(s, p); }
    static LocalMatchRecord PlayWin(LocalProfile p, int seed, string mode = null) => Play(p, "Won", seed, mode);
    // A win against a real LocalPlacementOpponent (as LocalLadder matches one): the hidden rating moves.
    static LocalMatchRecord PlayPlacementWin(LocalProfile p, int seed) =>
        Play(p, "Won", seed, null, new LocalPlacementOpponent { NpcId = "npc.g.0001", DeckId = "priest", Rating = 1450 });
    static LocalMatchRecord Play(LocalProfile p, string result, int seed, string mode = null, LocalPlacementOpponent placementOpponent = null)
    {
        var match = placementOpponent != null
            ? p.BeginLaunch("mage", "priest", seed, "npc.g.0001", "priest", 1450, null, mode, mark => p.MarkStarted(mark.Id), placementOpponent)
            : mode == null
            ? p.Begin("mage", "priest", seed, "npc.g.0001", "priest", 1450)
            : p.Begin("mage", "priest", seed, "npc.g.0001", "priest", 1450, mode);
        var settled = p.Settle(match.Id, result, 10, false);
        p.AcknowledgeRewardPresentation(match.Id);
        return settled;
    }
    static bool SameLadder(LadderPosition a, LadderPosition b) => a.StarIndex == b.StarIndex && a.BestStarIndex == b.BestStarIndex
        && a.Multiplier == b.Multiplier && a.StreakWins == b.StreakWins && a.PlacementGames == b.PlacementGames && a.Rating == b.Rating
        && a.LegendReached == b.LegendReached;
    static LocalLadderState FreshState() => new LocalLadderState {
        StarIndex = 0, BestStarIndex = 0, Multiplier = LadderRules.Fresh().Multiplier, StreakWins = 0,
        PlacementGames = LadderRules.Fresh().PlacementGames, HiddenRating = LadderRules.Fresh().Rating, LegendReached = false,
        FloorsRewarded = new List<string>()
    };
    static string Packs(IEnumerable<LocalPackCount> packs) => string.Join(",", packs.GroupBy(row => row.PackType)
        .OrderBy(group => group.Key).Select(group => group.Key + "x" + group.Sum(row => row.Count)));
    static void CheckDuplicateProtection()
    {
        const string type = FairPackRules.Standard;
        var pool = FairPackRules.Eligible(type, FairPackRules.RuleVersion).ToDictionary(card => card.Id);
        string rare = pool.Values.First(card => card.Rarity == Rarity.RARE).Id;
        string epic = pool.Values.First(card => card.Rarity == Rarity.EPIC).Id;
        // Every other identity has been acquired twice, whether still owned or already disenchanted.
        int LifetimeAcquired(string id) => id == rare || id == epic ? 1 : 2;
        var draws = FairPackRules.SeasonCards(type, 42, 1, 3, 1, LifetimeAcquired);
        Check(draws[0] == rare && draws[3] == epic, "last missing playset copy is protected independently at each rarity");
        Check(draws.Take(3).All(id => pool[id].Rarity == Rarity.RARE)
            && draws.Take(3).GroupBy(id => id).All(group => group.Count() <= 2),
            "exhausted rarity permits repeats up to a playset in a single reward");
        var exhausted = FairPackRules.SeasonCards(type, 42, 1, 7, 1, _ => 2);
        Check(exhausted.Count == 8 && exhausted.Take(7).All(id => pool[id].Rarity == Rarity.RARE)
            && pool[exhausted[7]].Rarity == Rarity.EPIC && exhausted.GroupBy(id => id).All(group => group.Count() <= 2),
            "fully acquired pool can still fill a Legend chest");
        Check(exhausted.SequenceEqual(FairPackRules.SeasonCards(type, 42, 1, 7, 1, _ => 2)),
            "season card draws are deterministic for the same lifetime acquisition and seed");
    }

    static void ClimbToLegend(LocalProfile p)
    {
        for (int seed = 1; !p.Ladder.LegendReached; seed++) PlayWin(p, seed);
    }

    internal static void Run(string root)
    {
        CheckDuplicateProtection();
        int legendBack = 0;
        // Refusals: a fresh profile is Bronze 10 with nothing to cash in; an unsettled (legacy) ladder refuses too.
        string path = Path.Combine(root, "season-cash-in.xml");
        using (var p = new LocalProfile(path))
        {
            Check(!p.CanCashInRank() && !p.CanCashInRank(LocalProfile.ClassicFormat) && !p.CanCashInRank(LocalProfile.WildFormat),
                "fresh profile cannot cash in");
            Reject(() => p.CashInRank(), "Bronze 10 cash-in");

            // A pending match blocks the cash-in even above Bronze 10; settling it clears the block.
            var pending = p.Begin("mage", "priest", 99, "npc.g.0001", "priest", 1450);
            Check(!File.ReadAllText(path).Contains("SeasonCashIns") && !File.ReadAllText(path).Contains("SeasonResetMatch")
                && p.LadderSeason() == 1 && p.SeasonCashIns.Count == 0
                && LocalProfile.CashInBlock(Read(path), LocalProfile.StandardFormat) == "Finish the pending match first.",
                "a save that never cashed in keeps the old schema, reads as season 1, and the pending match blocks the cash-in");
            p.Settle(pending.Id, "Won", 10, false);
            p.AcknowledgeRewardPresentation(pending.Id);
            // One placement win reaches star index 6 (Bronze 8): above the block, eligible for a reset without loot.
            Check(LocalProfile.CashInBlock(Read(path), LocalProfile.StandardFormat) == null,
                "settling the pending match clears the block once above Bronze 10");

            // Atomic grant: climb to Legend, cash in, and check every paid area against the chest table.
            p.SetGrindTier(GrindTiers.Relaxed6xId);
            for (int i = 0; i < 3; i++) PlayWin(p, 100 + i);
            Play(p, "Lost", 103);
            Check(!p.EarnedSeasonBack(LocalProfile.StandardFormat), "four wins and one loss do not qualify for the season back");
            int unownedBack = LocalShop.HistoricalBonusBacks.First(id => !p.OwnsCardBack(id));
            Reject(() => p.CashInRank(cardBackId: unownedBack), "back before the fifth win");
            PlayWin(p, 104);
            Check(p.EarnedSeasonBack(LocalProfile.StandardFormat) && !p.EarnedSeasonBack(LocalProfile.ClassicFormat)
                && !p.EarnedSeasonBack(LocalProfile.WildFormat), "the fifth win qualifies in its own format");
            ClimbToLegend(p);
            Check(p.CanCashInRank() && p.LadderStars() == LadderRules.LegendIndex && p.LadderRank() == "Legend",
                "Legend climb can cash in");

            var opening = p.BeginNativePack(FairPackRules.Standard);
            byte[] duringReveal = File.ReadAllBytes(path);
            Check(p.PackRevealPending && !p.CanCashInRank()
                && p.CashInBlockReason() == "Finish opening your packs first.", "pending native pack reveal blocks cash-in");
            Reject(() => p.CashInRank(), "cash-in during a native pack reveal");
            Check(File.ReadAllBytes(path).SequenceEqual(duringReveal), "refused cash-in leaves pending pack save unchanged");
            Check(p.CompleteNativePackReveal(p.PackSequence, opening.Cards.Select(card => card.Key)) && p.CanCashInRank(),
                "acknowledging the pack reveal restores cash-in");

            int goldBefore = p.Gold;
            long dustBefore = p.DustBalance;
            var packsBefore = p.PackInventory.ToArray();
            int historyBefore = p.History.Count;
            var savedBefore = Read(path);
            var floorsBefore = savedBefore.LadderState.FloorsRewarded.ToArray();
            var ladderBefore = p.Ladder;
            Check(ladderBefore.LegendReached && ladderBefore.StarIndex == LadderRules.LegendIndex, "climb reached Legend");

            Reject(() => p.CashInRank(cardBackId: int.MaxValue), "unknown season card back");
            legendBack = LocalShop.HistoricalBonusBacks.First(id => !p.OwnsCardBack(id));
            var receipt = p.CashInRank(cardBackId: legendBack);
            Check(receipt.Season == 2 && receipt.Format == LocalProfile.StandardFormat && receipt.RankLabel == "Legend"
                && receipt.Stars == LadderRules.LegendIndex && receipt.RewardVersion == 1 && receipt.Gold == 0 && receipt.Dust == 0
                && receipt.PackCount == 5 && receipt.PackType == FairPackRules.Standard && receipt.CardBackId == legendBack
                && DateTime.Parse(receipt.Utc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) <= DateTime.UtcNow,
                "Legend cash-in records the Standard season chest and chosen card back");
            var eligible = FairPackRules.Eligible(FairPackRules.Standard, FairPackRules.RuleVersion).ToDictionary(card => card.Id);
            Check(receipt.Cards.Count == 8 && receipt.Cards.Count(id => eligible[id].Rarity == Rarity.RARE) == 7
                && receipt.Cards.Count(id => eligible[id].Rarity == Rarity.EPIC) == 1, "Legend chest has seven Standard rares and one Standard epic");
            Check(p.Gold == goldBefore && p.DustBalance == dustBefore, "cash-in pays no currency");
            Check(Packs(p.PackInventory) == Packs(packsBefore.Append(new LocalPackCount { PackType = FairPackRules.Standard, Count = 5 })),
                "cash-in adds exactly five Standard packs to the existing inventory");
            Check(p.PackSequence == savedBefore.PackSequence, "season cards leave the pack sequence unchanged");
            Check(p.LadderSeason() == 2 && p.LadderStars() == 0 && SameLadder(p.Ladder, LadderRules.Fresh()),
                "cash-in resets the Standard ladder to a fresh Bronze 10 season 2");
            Check(!p.EarnedSeasonBack(LocalProfile.StandardFormat) && p.OwnsCardBack(legendBack),
                "cash-in grants the back and clears season win eligibility");
            var savedAfter = Read(path);
            var cardDeltas = receipt.Cards.GroupBy(id => id).ToDictionary(group => group.Key, group => group.Count());
            var oldCards = savedBefore.Collection.ToDictionary(card => card.Id);
            var newCards = savedAfter.Collection.ToDictionary(card => card.Id);
            Check(newCards.Keys.ToHashSet().SetEquals(oldCards.Keys.Concat(cardDeltas.Keys)),
                "normal collection rows match the previous collection plus chest identities");
            foreach (var (id, card) in newCards)
            {
                oldCards.TryGetValue(id, out var before);
                int added = cardDeltas.GetValueOrDefault(id);
                int acquired = before?.Acquired ?? 0;
                int expectedAcquired = added == 0 ? acquired : Math.Max(acquired, Math.Min(2, acquired + added));
                Check(card.Count == (before?.Count ?? 0) + added && card.Acquired == expectedAcquired,
                    "normal card ownership and lifetime acquisition match receipt for " + id);
            }
            Check(p.History.Count == historyBefore, "cash-in leaves match history untouched");
            Check(Read(path).LadderState.FloorsRewarded.SequenceEqual(floorsBefore), "first-time rank milestones are never reset");
            Check(p.SeasonCashIns.Count == 1 && p.LastSeasonCashIn().Season == 2, "cash-in receipt recorded once");
            Check(Read(path).StandardSeasonResetMatch == p.RankedMatchCount && Read(path).LadderState.StarIndex == 0,
                "season reset marker stored at the reset match count");
            Check(!p.CanCashInRank(), "a fresh reset ladder cannot cash in again");
            Reject(() => p.CashInRank(), "double cash-in");
        }

        // The season grant, the reset and the receipt persist across save/reload; the next climb replays across the marker.
        using (var p = new LocalProfile(path))
        {
            Check(p.LadderSeason() == 2 && p.LadderStars() == 0 && p.LastSeasonCashIn().Cards.Count == 8
                && p.LastSeasonCashIn().PackCount == 5 && p.LastSeasonCashIn().CardBackId == legendBack && p.OwnsCardBack(legendBack), "restart keeps the season, the reset rank and the receipt");
            var won = PlayWin(p, 51);
            Check(won.Ladder.StarsBefore == 0 && won.Ladder.StarsAfter == p.Ladder.StarIndex && p.LadderSeason() == 2,
                "the new season climbs from Bronze 10");
        }
        using (var p = new LocalProfile(path))
        {
            Check(p.History.Last().Ladder.StarsBefore == 0 && p.LadderSeason() == 2 && p.Ladder.StarIndex > 0,
                "the loader replays ranked matches across the season reset marker");

            // A mid-table cash-in pays its own chest and bumps the season again.
            var floors3 = Read(path).LadderState.FloorsRewarded.ToArray();
            for (int i = 0; i < 4; i++) PlayWin(p, 60 + i);
            Check(p.EarnedSeasonBack(LocalProfile.StandardFormat), "five new wins qualify after the reset");
            Reject(() => p.CashInRank(cardBackId: legendBack), "cash-in cannot grant an already owned back");
            var mid = p.CashInRank();
            var chest = LadderRules.SeasonCashInReward(mid.Stars);
            Check(p.LadderSeason() == 3 && mid.Season == 3 && mid.Gold == 0 && mid.Dust == 0 && mid.CardBackId == 0
                && mid.Cards.Count == chest.Rares + chest.Epics && mid.PackCount == chest.Packs && mid.PackType == FairPackRules.Standard,
                "mid-rank cash-in pays its own chest and bumps to season 3");
            Check(p.LadderStars() == 0 && !p.CanCashInRank(LocalProfile.ClassicFormat),
                "reset again to Bronze 10");
            Check(Read(path).LadderState.FloorsRewarded.SequenceEqual(floors3), "first-time rank milestones survive the mid-table season 3 cash-in");
        }

        // Reload after the season 3 cash-in and play: the loader replays across two season reset boundaries in one pass.
        using (var p = new LocalProfile(path))
        {
            Check(p.LadderSeason() == 3 && p.LadderStars() == 0 && p.LastSeasonCashIn().Season == 3,
                "restart keeps the second cash-in's season, reset rank and receipt");
            PlayWin(p, 61);
        }
        using (var p = new LocalProfile(path))
        {
            Check(p.History.Last().Ladder.StarsBefore == 0 && p.LadderSeason() == 3 && p.Ladder.StarIndex > 0,
                "the loader replays ranked matches across both season reset boundaries in one pass");
        }

        // Multi-format isolation: cashing in one format pays and resets only that format's ladder and season.
        string classicPath = Path.Combine(root, "season-cash-in-classic.xml");
        using (var p = new LocalProfile(classicPath))
        {
            p.SetGrindTier(GrindTierForClassic());
            var won = PlayWin(p, 70);
            Check(won.Ladder.StarsAfter > 0 && won.Ladder.StarsAfter < LadderRules.SilverTenIndex
                && won.Ladder.FloorsReached.Count == 0 && (won.TierRewards == null || won.TierRewards.Count == 0),
                "single warm-up win below the first floor");
            var saved = Read(classicPath);
            // Relabel the settled Standard ledger as Classic: same receipt chain, Classic state from the last receipt.
            saved.Matches.Single().Mode = CasualRules.ClassicRanked;
            var after = saved.Matches.Single().Ladder;
            saved.ClassicLadderState = new LocalLadderState {
                StarIndex = after.StarsAfter, BestStarIndex = after.BestAfter, Multiplier = after.MultiplierAfter,
                StreakWins = after.StreakAfter, PlacementGames = after.PlacementAfter, HiddenRating = after.RatingAfter,
                LegendReached = after.LegendReached, FloorsRewarded = new List<string>()
            };
            saved.ClassicLadderRuleVersion = LadderRules.RuleVersion;
            saved.LadderState = FreshState();
            Write(classicPath, saved);
        }
        using (var p = new LocalProfile(classicPath))
        {
            Check(p.LadderStars(LocalProfile.ClassicFormat) > 0 && p.LadderStars() == 0 && p.LadderSeason() == 1 && p.LadderSeason(LocalProfile.ClassicFormat) == 1,
                "a settled Classic ladder beside a fresh Standard ladder");
            int standardStars = p.LadderStars();
            var wildSeason = p.LadderSeason(LocalProfile.WildFormat);
            var receipt = p.CashInRank(LocalProfile.ClassicFormat);
            Check(receipt.Format == LocalProfile.ClassicFormat && receipt.PackType == FairPackRules.Classic
                && p.LadderSeason(LocalProfile.ClassicFormat) == 2 && p.LadderStars(LocalProfile.ClassicFormat) == 0,
                "Classic cash-in bumps only the Classic season");
            Check(p.LadderStars() == standardStars && p.LadderSeason() == 1 && p.LadderSeason(LocalProfile.WildFormat) == wildSeason
                && Read(classicPath).StandardSeasonResetMatch == 0,
                "Standard ladder and season untouched by the Classic cash-in");
            Check(SameLadder(p.ClassicLadder, LadderRules.Fresh()) && SameLadder(p.WildLadder, LadderRules.Fresh())
                && Read(classicPath).WildLadderRuleVersion == 0,
                "reset Classic ladder is fresh and Wild is untouched");
            Check(!p.CanCashInRank(LocalProfile.ClassicFormat) && !p.CanCashInRank(LocalProfile.WildFormat),
                "no cash-in without a climbed ladder in the other formats");
        }

        // Wild cash-in: the chest follows the Wild pool, and the season,
        // the reset marker and the ladder reset stay per-format.
        string wildPath = Path.Combine(root, "season-cash-in-wild.xml");
        using (var p = new LocalProfile(wildPath))
        {
            p.SetGrindTier(GrindTiers.Relaxed6xId);
            PlayWin(p, 80);
            var saved = Read(wildPath);
            // Relabel the settled Standard ledger as Wild: same receipt chain, Wild state from the last receipt.
            saved.Matches.Single().Mode = CasualRules.WildRanked;
            var after = saved.Matches.Single().Ladder;
            saved.WildLadderState = new LocalLadderState {
                StarIndex = after.StarsAfter, BestStarIndex = after.BestAfter, Multiplier = after.MultiplierAfter,
                StreakWins = after.StreakAfter, PlacementGames = after.PlacementAfter, HiddenRating = after.RatingAfter,
                LegendReached = after.LegendReached, FloorsRewarded = new List<string>()
            };
            saved.WildLadderRuleVersion = LadderRules.RuleVersion;
            saved.LadderState = FreshState();
            Write(wildPath, saved);
        }
        using (var p = new LocalProfile(wildPath))
        {
            Check(p.LadderStars(LocalProfile.WildFormat) > 0 && p.LadderStars() == 0
                && p.LadderSeason(LocalProfile.WildFormat) == 1,
                "a settled Wild ladder beside a fresh Standard ladder");
            var receipt = p.CashInRank(LocalProfile.WildFormat);
            var wildSaved = Read(wildPath);
            Check(receipt.Format == LocalProfile.WildFormat && receipt.PackType == FairPackRules.Wild
                && p.LadderSeason(LocalProfile.WildFormat) == 2 && p.LadderStars(LocalProfile.WildFormat) == 0
                && wildSaved.WildSeason == 2 && wildSaved.WildSeasonResetMatch == receipt.ResetMatchCount
                && wildSaved.WildSeasonResetMatch > 0,
                "Wild cash-in bumps only the Wild season, records the Wild pack type, and stores its reset marker");
            Check(!p.CanCashInRank(LocalProfile.WildFormat) && p.LadderSeason() == 1
                && SameLadder(p.WildLadder, LadderRules.Fresh()) && SameLadder(p.Ladder, LadderRules.Fresh()),
                "reset Wild ladder cannot cash in again and Standard is untouched");
        }

        // Review regression: an early cash-in during placement games, played against a real placement opponent so the
        // hidden rating moves are exercised. A fresh profile is mid-placement; one win reaches star index 6, cash in
        // there, then play on and reload. The reset boundary must replay cleanly and the previous season's placement
        // receipt must never leak into the new season (PreviousPlacementRating skips matches at or before the latest
        // reset, and the fresh season's own placement games start from a clean rating).
        string placePath = Path.Combine(root, "season-cash-in-placement.xml");
        using (var p = new LocalProfile(placePath))
        {
            Check(p.Ladder.PlacementGames < LadderRules.PlacementLength, "a fresh profile is mid-placement");
            var first = PlayPlacementWin(p, 90);
            Check(first.Ladder.PlacementAfter == 1 && first.Ladder.StarsAfter == 6, "one placement win reaches the Bronze 9 3/3 boundary (index 6)");
            Check(p.LadderRank() == "Bronze 9" && p.LadderRank() == LocalResultsReceipt.DisplayRank(6, true),
                "confirm display rank honours the 3/3 boundary (Bronze 9 on win arrival, not raw Bronze 8)");
            Check(first.Ladder.PlacementRatingAfter.HasValue, "a real placement opponent moves the hidden rating");
            var before = Read(placePath);
            var placementReceipt = p.CashInRank();
            Check(placementReceipt.Cards.Count == 0 && placementReceipt.PackCount == 0 && placementReceipt.CardBackId == 0
                && p.Gold == before.GoldBalance && p.DustBalance == before.DustBalance && Packs(p.PackInventory) == Packs(before.UnopenedPacks),
                "early Bronze cash-in grants no cards, packs, cosmetics or currency");
            Check(placementReceipt.Season == 2 && placementReceipt.Stars == 5 && placementReceipt.RankLabel == "Bronze 9",
                "an early placement cash-in records the display rank reached (Bronze 9 at raw index 6 on win arrival)");
            Check(p.LadderSeason() == 2 && p.LadderStars() == 0, "the placement cash-in resets to season 2");
            Check(p.PlacementRating == null, "the cash-in clears the previous season's placement rating");
            var next = PlayWin(p, 91);
            Check(next.Ladder.StarsBefore == 0, "the match after the reset climbs the fresh season");
            Check(!next.Ladder.PlacementRatingAfter.HasValue, "season 2 placement games never inherit season 1's rating");
            var settledPlacement = PlayPlacementWin(p, 92);
            Check(settledPlacement.Ladder.PlacementRatingAfter.HasValue && p.LadderSeason() == 2,
                "a season 2 placement match settles against a real opponent rating");
        }
        using (var p = new LocalProfile(placePath))
            Check(p.LadderSeason() == 2 && p.LastSeasonCashIn().Season == 2
                && p.History.Single(m => m.Seed == 91).Ladder.StarsBefore == 0
                && p.Ladder.StarIndex > 0 && p.PlacementRating != null,
                "an early placement cash-in followed by placement matches reloads cleanly across the reset boundary");

        // Review regression (#615): Bronze 10 at 3/3 (raw star index 3 arrived by a win) still displays as Bronze 10,
        // so it must NOT permit cash-in or pay a Bronze 9 chest. Reproduced on Grinder pace with W/W/L/W.
        string boundaryPath = Path.Combine(root, "season-cash-in-bronze10-3of3.xml");
        using (var p = new LocalProfile(boundaryPath))
        {
            p.SetGrindTier(GrindTiers.GrinderId);
            PlayWin(p, 301); PlayWin(p, 302); Play(p, "Lost", 303); PlayWin(p, 304);
            Check(p.LadderStars() == 3 && p.ArrivedByWin(LocalProfile.StandardFormat),
                "Grinder W/W/L/W lands on raw index 3 arrived by a win (Bronze 10 3/3)");
            Check(p.LadderRank() == "Bronze 10" && !p.CanCashInRank() && p.SeasonCashInPreview().Chest == null
                && p.CashInBlockReason() == "Climb above Bronze 10 to cash in.",
                "Bronze 10 3/3 cannot cash in and has no preview chest");
            Reject(() => p.CashInRank(), "Bronze 10 3/3 cash-in");
            PlayWin(p, 305);
            Check(p.LadderStars() > 3 && p.CanCashInRank() && p.LadderRank() != "Bronze 10",
                "one more win past Bronze 10 3/3 unlocks cash-in");
            var bReceipt = p.CashInRank();
            Check(bReceipt.Season == 2 && bReceipt.Stars >= 3, "clearing Bronze 10 3/3 cashes in cleanly");
        }
        using (var p = new LocalProfile(boundaryPath))
            Check(p.LadderSeason() == 2 && p.LastSeasonCashIn().Stars >= 3, "post-boundary cash-in reloads cleanly");

        // Review regression: Classic and Wild re-cross floors a previous season already paid. FloorsRewarded survives
        // every reset, so the second climb pays nothing at the old floors and the validators must expect exactly that.
        string wildRecrossPath = Path.Combine(root, "season-cash-in-wild-recross.xml");
        using (var p = new LocalProfile(wildRecrossPath))
        {
            p.SetGrindTier(GrindTiers.Relaxed6xId);
            for (int i = 0; p.WildLadder.StarIndex < 15; i++) PlayWin(p, 200 + i, CasualRules.WildRanked);
            var rewardedBefore = Read(wildRecrossPath).WildLadderState.FloorsRewarded.ToArray();
            Check(p.WildLadder.StarIndex >= 15 && rewardedBefore.Length > 0,
                "the first Wild climb recorded its first-time Bronze 5 floor");
            var receipt = p.CashInRank(LocalProfile.WildFormat);
            var wildEligible = FairPackRules.Eligible(FairPackRules.Wild, FairPackRules.RuleVersion).ToDictionary(card => card.Id);
            Check(receipt.Cards.Count == 1 && wildEligible[receipt.Cards.Single()].Rarity == Rarity.RARE,
                "Wild Bronze 5 chest grants a Wild rare");
            Check(receipt.Season == 2 && p.LadderSeason(LocalProfile.WildFormat) == 2 && p.WildLadder.StarIndex == 0,
                "the Wild cash-in starts season 2");
            int packsAfterCashIn = p.UnopenedPacks;
            LocalMatchRecord crossing = null;
            for (int i = 0; p.WildLadder.StarIndex < 15; i++) crossing = PlayWin(p, 210 + i, CasualRules.WildRanked);
            Check(crossing != null && crossing.Ladder.FloorsReached.Count > 0
                && (crossing.TierRewards == null || crossing.TierRewards.Count == 0),
                "re-crossing the paid Wild Bronze 5 floor pays nothing");
            Check(p.UnopenedPacks == packsAfterCashIn,
                "the Wild re-crossing granted no duplicate milestone pack rewards");
            Check(Read(wildRecrossPath).WildLadderState.FloorsRewarded.SequenceEqual(rewardedBefore),
                "Wild FloorsRewarded stays unchanged after re-crossing");
        }
        using (var p = new LocalProfile(wildRecrossPath))
            Check(p.LadderSeason(LocalProfile.WildFormat) == 2 && p.WildLadder.StarIndex >= 15,
                "a Wild re-cross of every previously rewarded floor reloads cleanly");

        // Mirror the two-season re-cross ledger into Classic (tests/ladder runs without a Classic client catalog, so
        // this exercises ValidateClassicMilestones directly across two real climbs and a cash-in boundary).
        string classicRecrossPath = Path.Combine(root, "season-cash-in-classic-recross.xml");
        {
            var saved = Read(wildRecrossPath);
            foreach (var match in saved.Matches)
            {
                match.Mode = CasualRules.ClassicRanked;
                if (match.TierRewards == null) continue;
                foreach (var tier in match.TierRewards)
                {
                    tier.MilestoneId = tier.MilestoneId.Replace("wild-", "classic-");
                    foreach (var grant in tier.Grants)
                        if (grant.Kind == LocalTierGrantKind.Pack) grant.Ref = FairPackRules.Classic;
                }
            }
            saved.ClassicLadderState = saved.WildLadderState;
            saved.ClassicLadderState.FloorsRewarded = saved.ClassicLadderState.FloorsRewarded.Select(id => id.Replace("wild-", "classic-")).ToList();
            saved.ClassicLadderRuleVersion = saved.WildLadderRuleVersion;
            saved.ClassicSeason = saved.WildSeason;
            saved.ClassicSeasonResetMatch = saved.WildSeasonResetMatch;
            saved.WildLadderState = null; saved.WildLadderRuleVersion = 0; saved.WildSeason = 0; saved.WildSeasonResetMatch = 0;
            foreach (var receipt in saved.SeasonCashIns)
            {
                receipt.Format = LocalProfile.ClassicFormat;
                receipt.PackType = FairPackRules.Classic;
                var chest = LadderRules.SeasonCashInReward(receipt.Stars);
                receipt.Cards = FairPackRules.SeasonCards(receipt.PackType, (ulong)saved.PackSeed, receipt.Season - 1,
                    chest.Rares, chest.Epics, _ => 0);
                foreach (string id in receipt.Cards)
                    saved.Collection.Add(new LocalCardCount { Id = id, Count = 1, Acquired = 1 });
            }
            foreach (var pack in saved.UnopenedPacks)
                if (pack.PackType == FairPackRules.Wild) pack.PackType = FairPackRules.Classic;
            Write(classicRecrossPath, saved);
        }
        using (var p = new LocalProfile(classicRecrossPath))
            Check(p.LadderSeason(LocalProfile.ClassicFormat) == 2 && p.ClassicLadder.StarIndex >= 15
                && Read(classicRecrossPath).ClassicLadderState.FloorsRewarded.Count > 0,
                "a Classic re-cross of every previously rewarded floor reloads cleanly");

        // A pre-season profile must keep a byte-exact rollback copy before the first upgrade.
        foreach (int previous in new[] { 22, 23 })
        {
            string legacyPath = Path.Combine(root, $"season-cash-in-v{previous}.xml");
            using (var p = new LocalProfile(legacyPath)) PlayWin(p, 130);
            var legacy = Read(legacyPath);
            Check(legacy.StandardSeason == 0 && legacy.SeasonCashIns.Count == 0,
                "profiles without resets omit season data");
            legacy.Version = previous;
            Write(legacyPath, legacy);
            byte[] original = File.ReadAllBytes(legacyPath);
            using (var p = new LocalProfile(legacyPath))
            {
                Check(p.LadderSeason() == 1 && p.SeasonCashIns.Count == 0 && Read(legacyPath).Version == LocalProfile.SaveVersion,
                    $"V{previous} upgrades to the current schema in season 1");
                Check(p.CashInRank().Season == 2, "the upgraded profile cashes in");
            }
            using (var p = new LocalProfile(legacyPath))
                Check(p.LadderSeason() == 2 && p.LastSeasonCashIn().Season == 2 && Read(legacyPath).Version == LocalProfile.SaveVersion,
                    "the reset persists across reload");
            Check(File.ReadAllBytes(legacyPath + $".v{previous}.bak").SequenceEqual(original),
                $"the original V{previous} bytes survive migration, cash-in and reload");
        }

        // Backup("season"): the cash-in's automatic backup is a valid, listable, restorable backup.
        string seasonBackupPath = Path.Combine(root, "season-cash-in-backup.xml");
        using (var p = new LocalProfile(seasonBackupPath)) { while (p.Ladder.StarIndex < 3) PlayWin(p, 140); p.CashInRank(); }
        var seasonEntry = LocalProfileBackups.List(seasonBackupPath).FirstOrDefault(entry => entry.Reason == "season");
        Check(seasonEntry != null, "Backup(\"season\") creates a listable automatic backup");
        Check(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(seasonBackupPath)), "backups", seasonEntry.Id + ".xml"))
            .SequenceEqual(File.ReadAllBytes(seasonBackupPath)), "the season backup holds the committed cash-in bytes");
        LocalProfileBackups.Restore(seasonBackupPath, seasonEntry.Id);
        Check(File.ReadAllBytes(seasonBackupPath).SequenceEqual(File.ReadAllBytes(Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(seasonBackupPath)), "backups", seasonEntry.Id + ".xml"))), "the season backup restores");
        using (var p = new LocalProfile(seasonBackupPath))
            Check(p.LadderSeason() == 2 && p.LastSeasonCashIn().Season == 2, "the restored season backup reloads");

        // Review regression: every malformed or tampered receipt fails closed on load.
        string tamperBase = Path.Combine(root, "season-cash-in-tamper.xml");
        LocalProfileData tamperedRoot;
        using (var p = new LocalProfile(tamperBase)) { while (p.Ladder.StarIndex < 3) PlayWin(p, 150); p.CashInRank(); }
        tamperedRoot = Read(tamperBase);
        var tampers = new (string Name, Action<LocalProfileData> Tamper)[] {
            ("null receipt", d => d.SeasonCashIns.Add(null)),
            ("unknown format", d => d.SeasonCashIns[0].Format = "Arena"),
            ("broken timestamp", d => d.SeasonCashIns[0].Utc = "not-a-time"),
            ("empty timestamp", d => d.SeasonCashIns[0].Utc = ""),
            ("wrong reward version", d => d.SeasonCashIns[0].RewardVersion = 2),
            ("unexpected currency", d => d.SeasonCashIns[0].Gold = 1),
            ("unexpected pack", d => d.SeasonCashIns[0].PackCount += 1),
            ("wrong format pack", d => d.SeasonCashIns[0].PackType = FairPackRules.Wild),
            ("unexpected card", d => d.SeasonCashIns[0].Cards.Add("unknown-card")),
            ("unearned back", d => {
                int id = LocalShop.HistoricalBonusBacks.First(back => !d.OwnedCardBacks.Contains(back));
                d.SeasonCashIns[0].CardBackId = id;
                d.OwnedCardBacks.Add(id);
            }),
            ("negative gold", d => d.SeasonCashIns[0].Gold = -1),
            ("negative dust", d => d.SeasonCashIns[0].Dust = -1),
            ("negative packs", d => d.SeasonCashIns[0].PackCount = -1),
            ("empty pack type", d => d.SeasonCashIns[0].PackType = ""),
            ("Bronze 10 chest", d => d.SeasonCashIns[0].Stars = 0),
            ("above Legend", d => d.SeasonCashIns[0].Stars = LadderRules.LegendIndex + 1),
            ("zero reset match", d => d.SeasonCashIns[0].ResetMatchCount = 0),
            ("reset beyond the ledger", d => d.SeasonCashIns[0].ResetMatchCount = d.Matches.Count(m => m.Mode == null) + 1),
            ("season out of sequence", d => d.SeasonCashIns[0].Season = 5),
            ("season counter behind", d => d.StandardSeason = 1),
            ("marker without its receipt", d => d.StandardSeasonResetMatch = 99),
            ("marker cleared with receipts present", d => d.StandardSeasonResetMatch = 0),
            ("chest rank above the replayed ladder", d => d.SeasonCashIns[0].Stars += 1),
        };
        foreach (var (name, tamper) in tampers)
        {
            string tamperedPath = Path.Combine(root, "season-cash-in-tamper-" + name.Replace(' ', '-') + ".xml");
            var copy = LocalProfile.Clone(tamperedRoot);
            tamper(copy);
            Write(tamperedPath, copy);
            Reject(() => { using var ignored = new LocalProfile(tamperedPath); }, "tampered receipt: " + name);
        }

        var legendSave = Read(path);
        var badLegendChests = new (string Name, Action<LocalSeasonCashIn> Tamper)[] {
            ("missing-card", receipt => receipt.Cards.RemoveAt(0)),
            ("wrong-rarity", receipt => receipt.Cards.Reverse()),
            ("wrong-pack-type", receipt => receipt.PackType = FairPackRules.Classic),
            ("wrong-pack-count", receipt => receipt.PackCount++),
            ("currency-in-card-chest", receipt => receipt.Gold++),
            ("unknown-card", receipt => receipt.Cards[0] = "unknown-card"),
            ("over-playset", receipt => receipt.Cards[1] = receipt.Cards[2] = receipt.Cards[0]),
            ("unrecorded-back", receipt => receipt.CardBackId = 0),
        };
        foreach (var (name, tamper) in badLegendChests)
        {
            string invalidPath = Path.Combine(root, "season-cash-in-legend-" + name + ".xml");
            var copy = LocalProfile.Clone(legendSave);
            tamper(copy.SeasonCashIns[0]);
            Write(invalidPath, copy);
            Reject(() => { using var ignored = new LocalProfile(invalidPath); }, "malformed Legend receipt: " + name);
        }

        // Older V24 currency receipts and balances load without replaying the old grant.
        string currencyPath = Path.Combine(root, "season-cash-in-v24-currency.xml");
        var currencySave = LocalProfile.Clone(tamperedRoot);
        currencySave.Version = 24;
        var currencyReceipt = currencySave.SeasonCashIns.Single();
        currencyReceipt.RewardVersion = 0;
        currencyReceipt.Gold = 50;
        currencyReceipt.PackType = FairPackRules.NewestSet;
        currencySave.GoldBalance += currencyReceipt.Gold;
        Write(currencyPath, currencySave);
        using (var p = new LocalProfile(currencyPath))
            Check(p.LadderSeason() == 2 && p.LastSeasonCashIn().Gold == 50 && p.Gold == currencySave.GoldBalance,
                "V24 currency chest remains in history and is never paid again");

        // Review regression: a commit fault during the cash-in rolls back to the pre-cash-in save, which still cashes in.
        string faultPath = Path.Combine(root, "season-cash-in-fault.xml");
        using (var p = new LocalProfile(faultPath)) { while (p.Ladder.StarIndex < 3) PlayWin(p, 160); }
        byte[] beforeFault = File.ReadAllBytes(faultPath);
        var commitFault = new IOException("cash-in commit fault");
        using (var p = new LocalProfile(faultPath))
        {
            LocalProfile.CommitFaultHook = at => { if (at == "replace") throw commitFault; };
            try
            {
                try { p.CashInRank(); throw new Exception("CashInRank did not throw"); }
                catch (IOException error) { Check(ReferenceEquals(error, commitFault), "the commit fault surfaced unchanged"); }
            }
            finally { LocalProfile.CommitFaultHook = null; }
            Check(p.SeasonCashIns.Count == 0 && p.LadderSeason() == 1, "the faulted cash-in left no in-memory receipt");
        }
        Check(File.ReadAllBytes(faultPath).SequenceEqual(beforeFault), "the faulted cash-in left the save bytes unchanged");
        Check(!File.Exists(faultPath + ".tmp"), "the faulted commit leaked no temp file");
        using (var p = new LocalProfile(faultPath))
        {
            Check(p.SeasonCashIns.Count == 0 && p.CanCashInRank(), "the rolled-back save still cashes in");
            var receipt = p.CashInRank();
            Check(receipt.Season == 2, "the retry after the rollback cashes in");
        }

        Console.WriteLine("PASS season cash-in: chest cards and packs, lifetime protection, season backs, atomic resets, refusals, per-format isolation, old saves,"
            + " placement cash-in, Classic/Wild re-cross, V22/V23 upgrades, Backup(\"season\"), tamper rejection, commit-fault rollback");
    }

    // The relabel path keeps the replay honest: the matches were played and settled by the real ledger, only the mode
    // label, the milestone ids and the per-format state move, so the side-format replay re-derives the same receipts.
    static void RelabelClimb(string path, string mode, string prefix, string packType,
        Action<LocalProfileData, LocalLadderState> setState, Action<LocalProfileData> setRuleVersion,
        Action<LocalProfileData> freshStandard)
    {
        using (var p = new LocalProfile(path))
        {
            p.SetGrindTier(GrindTiers.Relaxed6xId);
            while (p.Ladder.StarIndex < 15) PlayWin(p, p.History.Count + 1);
        }
        var saved = Read(path);
        foreach (var match in saved.Matches)
        {
            match.Mode = mode;
            if (match.TierRewards == null) continue;
            foreach (var tier in match.TierRewards)
            {
                tier.MilestoneId = prefix + tier.MilestoneId;
                foreach (var grant in tier.Grants)
                    if (grant.Kind == LocalTierGrantKind.Pack) grant.Ref = packType;
            }
        }
        var after = saved.Matches.Last().Ladder;
        var relabeled = new LocalLadderState {
            StarIndex = after.StarsAfter, BestStarIndex = after.BestAfter, Multiplier = after.MultiplierAfter,
            StreakWins = after.StreakAfter, PlacementGames = after.PlacementAfter, HiddenRating = after.RatingAfter,
            LegendReached = after.LegendReached, FloorsRewarded = saved.LadderState.FloorsRewarded.Select(id => prefix + id).ToList()
        };
        setState(saved, relabeled);
        setRuleVersion(saved);
        freshStandard(saved);
        Write(path, saved);
    }

    // The relabel path keeps the replay honest: the matches were played and settled by the real ledger, only the
    // mode label and the per-format state move, so the Classic replay re-derives the same receipts.
    static string GrindTierForClassic() => GrindTiers.Relaxed6xId;
}
