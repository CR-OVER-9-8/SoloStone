internal static class MonsterHuntFeatChecks
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static void Run(string root)
    {
        var definition = ShippedRuns.Enabled("gil");
        var engine = new RunEngine(RunAdmission.Evaluate(definition, _ => true, _ => true));
        Check(definition.Classes.Select(hunter => hunter.Class).ToHashSet().SetEquals(
            MonsterHuntAchievements.Hunters.Select(hunter => hunter.Class)), "Monster Hunt feats cover the shipped hunters");
        string path = Path.Combine(root, "monster-hunt-feats.xml");

        void Clear(LocalProfile profile, string cls, bool debug = false, bool tie = false)
        {
            string hero = definition.Classes.Single(hunter => hunter.Class == cls).Hero;
            var state = profile.StartRun(engine, cls, hero, 171);
            if (debug || tie)
            {
                var first = profile.BeginRunFight(engine);
                state = profile.ResolveRunFight(engine, first.Id, tie ? RunFightResult.Tied : RunFightResult.Won,
                    out _, debugFight: debug);
            }
            while (state.Status == RunStatus.Active)
                state = state.Offer != null ? profile.ChooseRunReward(engine, 0)
                    : profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won);
            Check(state.Status == RunStatus.Won, "test run clears the adventure");
        }

        static HashSet<string> Earned(LocalProfile profile) =>
            profile.FeatsSnapshot().MonsterHuntFeatUnlocks.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);

        string shaw = MonsterHuntAchievements.HunterFeat("HUNTER");
        using (var profile = new LocalProfile(path))
        {
            Clear(profile, "HUNTER", debug: true);
            Check(Earned(profile).Count == 0 && profile.PendingNonMatchAchievementNoticeId == null, "Debug runs earn no feats");
            Clear(profile, "HUNTER", tie: true);
            Check(Earned(profile).SetEquals(new[] { shaw, MonsterHuntAchievements.AfterTie }), "A clean clear after a tie grants both feats");
            Check(profile.PendingNonMatchAchievementNoticeId == shaw && profile.AcknowledgeNonMatchAchievementNotice(shaw) &&
                profile.PendingNonMatchAchievementNoticeId == MonsterHuntAchievements.AfterTie &&
                !profile.AcknowledgeNonMatchAchievementNotice(shaw), "The durable toast queue acknowledges one feat at a time");
            Clear(profile, "HUNTER");
            Check(!Earned(profile).Contains(MonsterHuntAchievements.ThreeClears), "Debug clears do not count toward three");
            Clear(profile, "HUNTER");
            Check(Earned(profile).Contains(MonsterHuntAchievements.ThreeClears), "Three clean clears grant Back for More");
            foreach (var hunter in MonsterHuntAchievements.Hunters.Where(hunter => hunter.Class != "HUNTER"))
                Clear(profile, hunter.Class);
            Check(Earned(profile).Contains(MonsterHuntAchievements.AllHeroes), "One clean clear per hunter grants All Hunters");
            var debugBonus = profile.BeginBonusFight(engine);
            profile.ResolveBonusFight(engine, debugBonus.Id, RunFightResult.Won, debugFight: true);
            Check(!Earned(profile).Contains(MonsterHuntAchievements.Hagatha), "A debug Final Challenge earns no feat");
            var realBonus = profile.BeginBonusFight(engine);
            profile.ResolveBonusFight(engine, realBonus.Id, RunFightResult.Won);
            Check(Earned(profile).SetEquals(MonsterHuntAchievements.Feats().Select(feat => feat.Id)),
                "A clean Final Challenge after a debug win earns the eighth feat");
        }

        using (var reopened = new LocalProfile(path))
        {
            int points = MonsterHuntAchievements.Feats().Sum(feat => feat.Points);
            var feats = LocalAchievementFeats.Create(reopened.Achievements, reopened.FeatsSnapshot());
            Check(feats.Stats.Unclaimed == 8 && reopened.ClaimFeat(shaw) && reopened.UnclaimedFeatCount == 7
                && reopened.PendingNonMatchAchievementNoticeId == MonsterHuntAchievements.AfterTie,
                "Claiming a Monster Hunt feat must leave other notices intact.");
            Check(feats.Categories.Count == 5 && feats.Categories.Select(category => category.RetailIcon).Distinct().Count() == 5,
                "Each feat category has its own slot in the native Journal");
            Check(Earned(reopened).Count == 8 && reopened.PendingNonMatchAchievementNoticeId == MonsterHuntAchievements.AfterTie &&
                feats.All.Where(feat => feat.CategoryId == "modes" && feat.SubcategoryId == "monster-hunt" && feat.Earned)
                    .Sum(feat => feat.Points) == points, "The Modes section and unacknowledged toasts survive reload");
        }

        PausedChecks(root, path);

        string old = Path.Combine(root, "monster-hunt-feats-legacy.xml");
        using (var prior = new LocalProfile(old))
            prior.StartRun(engine, "HUNTER", definition.Classes.Single(hunter => hunter.Class == "HUNTER").Hero, 171);
        Check(!File.ReadAllText(old).Contains("MonsterHuntFeatUnlocks", StringComparison.Ordinal), "Empty saves omit the optional feat ledger");
        byte[] before = File.ReadAllBytes(old);
        using (var prior = new LocalProfile(old))
            Check(Earned(prior).Count == 0 && File.ReadAllBytes(old).SequenceEqual(before),
                "A save without the Monster Hunt ledger opens without a rewrite");

        Console.WriteLine("PASS Monster Hunt feats: eight awards, debug exclusions, optional ledger and persisted toasts");
    }

    // A paused Monster Hunt is hidden and inert while Dungeon Run's feats stay; its rows and tallies wait in the save.
    private static void PausedChecks(string root, string path)
    {
        static HashSet<string> Earned(LocalProfile profile) =>
            profile.FeatsSnapshot().MonsterHuntFeatUnlocks.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
        static LocalAchievementFeats Feats(LocalProfile profile) => LocalAchievementFeats.Create(profile.Achievements, profile.FeatsSnapshot());
        string tie = MonsterHuntAchievements.AfterTie;
        byte[] saved = File.ReadAllBytes(path);
        DungeonRunFeatChecks.WhilePaused(MonsterHuntAchievements.Mode, () =>
        {
            using var profile = new LocalProfile(path);
            var feats = Feats(profile);
            Check(Earned(profile).Count == 8 && File.ReadAllBytes(path).SequenceEqual(saved)
                && feats.Categories.Count == 4 && feats.Categories.All(category => category.Id != "modes")
                && feats.All.All(feat => !MonsterHuntAchievements.IsFeat(feat.Id))
                && feats.Categories.SelectMany(category => category.Subcategories).Any(sub => sub.Id == "dungeon-run")
                && feats.Stats.Unclaimed == 0 && profile.UnclaimedFeatCount == 0 && profile.PendingNonMatchAchievementNoticeId == null
                && !profile.ClaimFeat(tie) && File.ReadAllBytes(path).SequenceEqual(saved),
                "A paused Monster Hunt keeps its feats in the save but shows, counts, notices and claims none of them");
        });
        using (var profile = new LocalProfile(path))
            Check(Earned(profile).Count == 8 && Feats(profile).Categories.Count == 5 && Feats(profile).Stats.Unclaimed == 7
                && profile.UnclaimedFeatCount == 7 && profile.PendingNonMatchAchievementNoticeId == tie,
                "On again, the kept Monster Hunt feats and their notice return");

        // Tallies with no feat rows yet: the pause holds the backfill back, and turning it on runs it once.
        string bare = Path.Combine(root, "monster-hunt-feats-paused.xml");
        using (var profile = new LocalProfile(path))
        {
            var data = profile.FeatsSnapshot();
            data.MonsterHuntFeatUnlocks.Clear();
            using var file = File.Create(bare);
            new System.Xml.Serialization.XmlSerializer(typeof(LocalProfileData)).Serialize(file, data);
        }
        byte[] before = File.ReadAllBytes(bare);
        DungeonRunFeatChecks.WhilePaused(MonsterHuntAchievements.Mode, () =>
        {
            using var profile = new LocalProfile(bare);
            Check(Earned(profile).Count == 0 && File.ReadAllBytes(bare).SequenceEqual(before),
                "A paused Monster Hunt backfills no feats and leaves the save untouched");
        });
        // The retained run is the last clean clear, without the tie, so the tie feat cannot be proven again.
        var expected = MonsterHuntAchievements.Feats().Select(feat => feat.Id).Where(id => id != tie);
        using (var profile = new LocalProfile(bare))
            Check(Earned(profile).SetEquals(expected) && profile.UnclaimedFeatCount == 7 && Feats(profile).Stats.Unclaimed == 7,
                "On again, Monster Hunt backfills its feats from the kept tallies");
        byte[] filled = File.ReadAllBytes(bare);
        using (var profile = new LocalProfile(bare))
            Check(Earned(profile).Count == 7 && File.ReadAllBytes(bare).SequenceEqual(filled), "The held-back backfill happens once");
        Console.WriteLine("PASS Monster Hunt feats: a paused adventure backfills, shows and claims none, and keeps its rows for later");
    }
}
