using System.Xml.Serialization;
using EngineCards = SabberStoneCore.Model.Cards;

// Run modes on the save (plugin/LocalProfileRuns.cs): a run starts, its boss fights are marked while under way, results move
// the run, XP and class tallies in one commit, interrupted fights are fought again, and the match ledger and ladder stay
// unchanged. A run that ends with at least one boss defeated pays its end-of-run reward (#27) in the same commit,
// through an immutable receipt that survives reloads until the client has presented it. Older saves stay byte-identical,
// and run data that cannot be right is refused at load.
internal static class RunProfileChecks
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); Console.WriteLine("PASS " + message); }
    static void Reject(Action action, string message)
    {
        try { action(); }
        catch (Exception error) when (error is InvalidOperationException || error is IOException || error is InvalidDataException)
        { Console.WriteLine("PASS " + message); return; }
        throw new Exception("Expected rejection: " + message);
    }

    static bool Playable(string id) { try { return EngineCards.FromId(id).Implemented; } catch (KeyNotFoundException) { return false; } }
    static bool Labelled(string id) { try { return EngineCards.FromId(id) != null; } catch (KeyNotFoundException) { return false; } }

    static string Describe(RunState s) => s == null ? "none" : string.Join("|", s.Status, s.Step, s.Round, s.NextBoss, s.LostTo,
        string.Join(",", s.Deck), string.Join(",", s.Passives), string.Join(",", s.BossesFought), string.Join(",", s.PendingRewards),
        string.Join(",", s.ChosenBuckets),
        s.Offer == null ? "-" : s.Offer.Kind + ":" + string.Join(";", s.Offer.Options.Select(o => o.BucketId + "/" + o.Title + "=" + string.Join(",", o.Cards))), s.RunEndSeen);

    internal static RunDefinition Paused(RunDefinition definition) => ShippedRuns.Paused(definition);

    // Exercise the plugin catalog and real save transactions. Only this test assembly embeds the book.
    private static void ChapterProgress(string dir)
    {
        var book = RunCatalog.ForAdventure(9800);
        var dungeon = RunCatalog.ForScenario(2663);
        var hunt = RunCatalog.ForScenario(2706);
        Check(book != null && RunCatalog.ForScenario(9801) == book && RunCatalog.ForScenario(9802) == book
            && RunCatalog.ForScenario(0) == null && RunCatalog.ForScenario(9899) == null
            && dungeon.Id == "loot" && hunt.Id == "gil" && RunCatalog.ForBonusScenario(hunt.BonusChallenge.Scenario) == hunt,
            "one catalog routes both chapters, both ordinary adventures and the bonus mission");
        // Play the ordinary adventures switched on, whatever their shipped pause switch says.
        dungeon = ShippedRuns.Enabled(dungeon);
        hunt = ShippedRuns.Enabled(hunt);
        RunEngine Engine(RunDefinition d) => new RunEngine(RunAdmission.Evaluate(d, Playable, Labelled));
        var engine = Engine(book);
        var off = Paused(book);
        var paused = Engine(off);
        string path = Path.Combine(dir, "chapters.xml");
        string pending, receipt;
        int gold;
        long dust;
        using (var profile = new LocalProfile(path))
        {
            Reject(() => profile.StartRun(paused, "MAGE", "HERO_08", 1, 9801), "a paused book cannot create a run");
            Reject(() => profile.StartRun(engine, "MAGE", "HERO_08", 1, 9802), "a direct start cannot skip the first chapter");
            profile.StartRun(engine, "MAGE", "HERO_08", 1, 9801);
            profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won);
            profile.ChooseRunReward(engine, 0);
            string fight = profile.BeginRunFight(engine).Id;
            Reject(() => profile.ResolveRunFight(paused, fight, RunFightResult.Won), "a paused campaign cannot settle a fight");
            profile.CommitFailure = step => { if (step == "replace") throw new IOException("injected chapter save failure"); };
            try { Reject(() => profile.ResolveRunFight(engine, fight, RunFightResult.Won), "a refused chapter clear can be retried"); }
            finally { profile.CommitFailure = null; }
            Check(!profile.ChapterCleared(book, "first") && profile.RunFightUnderway(book) && profile.UnshownRunRewards(book).Count == 0,
                "the clear, fight and payout roll back together");
            var won = profile.ResolveRunFight(engine, fight, RunFightResult.Won);
            Reject(() => profile.ResolveRunFight(engine, fight, RunFightResult.Won), "a chapter cannot settle twice");
            Check(book.Entry(won) == RunTarget.DungeonCrawl && !profile.CanPlayRunScenario(book, 9802),
                "the first chapter keeps its unseen end banner before moving on");
            Reject(() => profile.MarkRunEndSeen(paused), "a paused chapter cannot consume its end banner");
            profile.MarkRunEndSeen(engine);
            Check(book.Entry(profile.RunOf(book)) == RunTarget.ChapterBook && profile.CanPlayRunScenario(book, 9802),
                "a committed clear unlocks the next chapter");
            profile.StartRun(engine, "MAGE", "HERO_08", 2, 9802);
            var second = profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won);
            Check(second.ChapterId == "second" && second.Offer != null && !profile.CanPlayRunScenario(book, 9801),
                "an active second chapter cannot be replaced by the first");
            pending = Describe(second);
            profile.SetRunClientFlag(book, 8, new long[] { 4 });
            receipt = profile.UnshownRunRewards(book).Single().Id;
            gold = profile.StoredGoldBalance;
            dust = profile.DustBalance;
        }
        ReplaceableChapterRuns(dir, path, book, engine, paused);
        // A clear comes only with the won run counted in Wins, so a slot listing more cleared chapters than won runs (or a
        // won chapter run missing from its clears) was edited or corrupted: it is refused at load and the file left as it was.
        var serializer = new XmlSerializer(typeof(LocalProfileData));
        string ChapterVariant(string source, string name, Action<LocalRunSlot> change)
        {
            LocalProfileData data;
            using (var input = File.OpenRead(source)) data = (LocalProfileData)serializer.Deserialize(input);
            change(data.Runs.Single(slot => slot.Definition == book.Id));
            string file = Path.Combine(dir, name + ".xml");
            using (var output = File.Create(file)) serializer.Serialize(output, data);
            return file;
        }
        void RefusedClears(string file, string what)
        {
            byte[] original = File.ReadAllBytes(file);
            Exception refused = null;
            try { new LocalProfile(file).Dispose(); }
            catch (Exception error) when (error is InvalidOperationException || error is IOException || error is InvalidDataException) { refused = error; }
            bool named = false;
            for (var error = refused; error != null; error = error.InnerException) named |= error.Message.Contains(book.Id + " " + what);
            Check(named && original.SequenceEqual(File.ReadAllBytes(file)), "refused at load, file untouched: " + what);
        }
        using (var profile = new LocalProfile(ChapterVariant(path, "cleared-with-win", slot => { })))
            Check(profile.ChapterCleared(book, "first") && profile.RunWins(book).Single().Runs == 1, "a cleared chapter with its won run loads");
        // The refusal must name the rule: zero won runs would also orphan the earned card back, which is checked later.
        RefusedClears(ChapterVariant(path, "cleared-without-wins", slot => slot.Wins.ForEach(w => { w.Runs = 0; w.DebugRuns = 0; })),
            "cleared chapters without won runs");
        RefusedClears(ChapterVariant(path, "two-cleared-one-win", slot => slot.ClearedChapters.Add("second")), "cleared chapters without won runs");
        // A V24 reader drops chapter fields. Upgrade a pre-chapter save before writing any book progress.
        Check(LocalProfile.SaveVersion >= 25 && LocalProfile.IsSupportedVersion(24), "chapter saves require a schema above V24");
        string legacy = Path.Combine(dir, "ordinary-v24.xml");
        using (var profile = new LocalProfile(legacy))
            profile.StartRun(Engine(dungeon), "MAGE", "HERO_08", 99);
        var older = System.Xml.Linq.XDocument.Load(legacy);
        older.Root.Element("Version").Value = "24";
        older.Save(legacy);
        byte[] v24 = File.ReadAllBytes(legacy);
        using (var profile = new LocalProfile(legacy))
        {
            Check(File.ReadAllBytes(legacy + ".v24.bak").SequenceEqual(v24) && profile.RunOf(dungeon).Seed == 99,
                "V24 migration backs up the original bytes and keeps the ordinary run");
            profile.StartRun(engine, "MAGE", "HERO_08", 1, 9801);
        }
        using (var profile = new LocalProfile(legacy))
            Check(profile.RunOf(book).ChapterId == "first" && profile.RunOf(dungeon).Seed == 99
                && System.Xml.Linq.XDocument.Load(legacy).Root.Element("Version").Value == LocalProfile.SaveVersion.ToString()
                && File.ReadAllBytes(legacy + ".v24.bak").SequenceEqual(v24),
                "chapter writes use the current schema and leave the V24 backup intact");
        using (var profile = new LocalProfile(path))
        {
            byte[] before = File.ReadAllBytes(path);
            Check(off.Entry(null) == RunTarget.None && profile.RunOf(off) == null && !profile.CanPlayRunScenario(off, 9802)
                && profile.NextRunReward(new[] { off }, off, true, false, _ => true) == null
                && profile.UnshownRunCardBacks(off).Count == 0 && profile.OwnedCardBacks.Contains(119),
                "off hides resume and pending claims but keeps earned ownership");
            Reject(() => profile.BeginRunFight(paused), "a paused chapter cannot start a fight");
            Reject(() => profile.ChooseRunReward(paused, 0), "a paused offer cannot be claimed");
            Reject(() => profile.RetireRun(paused), "a paused chapter cannot retire");
            Reject(() => profile.SetRunClientFlag(off, 8, new long[] { 5 }), "a paused client flag cannot change");
            Reject(() => profile.MarkRunRewardsShown(off, new[] { receipt }), "a paused receipt cannot be dismissed");
            Reject(() => profile.MarkRunCardBacksShown(off, new[] { 119 }), "a paused card back cannot be dismissed");
            Check(before.SequenceEqual(File.ReadAllBytes(path)), "paused operations leave the entire save byte-identical");
            // Commit unrelated changes while the chapter is hidden. The profile must still copy its slot.
            profile.StartRun(Engine(dungeon), "MAGE", "HERO_08", 3);
            profile.StartRun(Engine(hunt), "MAGE", "HERO_08", 4);
            Check(profile.RunOf(Paused(dungeon)) == null && profile.RunOf(hunt).Seed == 4
                && profile.RunOf(Paused(hunt)) == null && profile.RunOf(dungeon).Seed == 3,
                "either ordinary adventure can pause independently while the other is playable");
        }
        using (var profile = new LocalProfile(path))
        {
            var run = profile.RunOf(book);
            Check(run.ChapterId == "second" && Describe(run) == pending && profile.ChapterCleared(book, "first")
                && profile.RunClientFlags(book).Single().Values.Single() == 4 && profile.RunOf(dungeon).Seed == 3 && profile.RunOf(hunt).Seed == 4,
                "on again restores the exact offer and progress alongside both ordinary runs");
            Check(profile.UnshownRunRewards(book).Single().Id == receipt && profile.UnshownRunCardBacks(book).Single() == 119
                && profile.NextRunReward(new[] { hunt, book, dungeon }, hunt, true, false, _ => true) == book,
                "a pending chapter receipt is visible again from the chooser");
            profile.MarkRunRewardsShown(book, new[] { receipt });
            profile.MarkRunCardBacksShown(book, new[] { 119 });
            Check(profile.StoredGoldBalance == gold && profile.DustBalance == dust && profile.OwnedCardBacks.Count(x => x == 119) == 1,
                "presentation does not pay twice");
            profile.ChooseRunReward(engine, 0);
            var resumed = profile.BeginRunFight(engine);
            Check(resumed.Encounter.ToSpec(book).MissionId == 9802, "the resumed fight still launches the second mission");
        }
        using (var profile = new LocalProfile(path))
        {
            profile.RecoverInterrupted();
            Check(profile.UnshownRunRewards(book).Count == 0 && profile.UnshownRunCardBacks(book).Count == 0
                && profile.RunOf(book).ChapterId == "second" && profile.RunOf(book).Offer == null,
                "interruption releases only the fight marker, without repeating claims");
            profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won);
            Check(profile.ChapterCleared(book, "second") && profile.RunWins(book).Single().Runs == 2,
                "the second chapter completes through the same run engine");
        }
        using (var profile = new LocalProfile(path))
            Check(profile.ChapterCleared(book, "first") && profile.ChapterCleared(book, "second") && profile.RunOf(book).Status == RunStatus.Won,
                "both clears and the won chapter run load back");
        RefusedClears(ChapterVariant(path, "won-chapter-not-cleared", slot => slot.ClearedChapters.Remove("second")),
            "won chapter missing from cleared chapters");
    }

    // A client save batch with a paused adventure's key is refused whole before anything is written (#534 review): the
    // plugin's SavePreferences asks the catalog first. Shipped keys: Dungeon Run 24/42, Monster Hunt 31/43.
    private static void PausedSaveBatch()
    {
        var shipped = RunCatalog.All;
        var dungeon = RunCatalog.ForScenario(2663);
        var hunt = RunCatalog.ForScenario(2706);
        bool Refused(params int[] keys) => RunCatalog.WritesPausedRun(keys);
        try
        {
            Check(RunCatalog.ForSaveKey(24) == dungeon && RunCatalog.ForSaveKey(42) == dungeon
                && RunCatalog.ForSaveKey(31) == hunt && RunCatalog.ForSaveKey(43) == hunt
                && RunCatalog.ForSaveKey(0) == null && RunCatalog.ForSaveKey(1) == null,
                "each shipped run save key names its adventure; key 0 and an unrelated key name none");
            Check(!Refused(24, 42, 31, 43, 9821, 9822) && !Refused(1, 24, 2) && !Refused(0) && !Refused(1) && !Refused()
                && !RunCatalog.WritesPausedRun(null),
                "with every adventure enabled no batch is refused for a paused key");
            RunDefinition pausedDungeon = Paused(dungeon), pausedHunt = Paused(hunt);
            IReadOnlyList<RunDefinition> With(params RunDefinition[] paused) =>
                shipped.Select(definition => paused.FirstOrDefault(p => p.Id == definition.Id) ?? definition).ToList();

            RunCatalog.TestOverride = With(pausedDungeon);
            Check(Refused(24) && Refused(42) && Refused(1, 24, 2) && Refused(31, 42) && Refused(43, 0, 24)
                && !Refused(31, 43) && !Refused(1, 31, 2) && !Refused(0) && !Refused(1),
                "with Dungeon Run paused a batch is refused whole when any request writes its server or client key");
            RunCatalog.TestOverride = With(pausedHunt);
            Check(Refused(31) && Refused(43) && Refused(24, 1, 43) && !Refused(24, 42) && !Refused(1, 24, 2) && !Refused(0),
                "with Monster Hunt paused only batches that write its keys are refused");
            RunCatalog.TestOverride = With(pausedDungeon, pausedHunt);
            Check(Refused(24) && Refused(43) && !Refused(1, 2) && !Refused(0) && !Refused(9821, 9822),
                "with both adventures paused their keys are refused and other keys are not");
        }
        finally { RunCatalog.TestOverride = shipped; }
        Check(!Refused(24) && !Refused(43) && RunCatalog.ForSaveKey(24) == dungeon, "the shipped catalog is restored after the test override");
    }

    // A downgrade must preserve progress that a newer definition can still resume.
    private static void ReplaceableChapterRuns(string dir, string path, RunDefinition book, RunEngine engine, RunEngine paused)
    {
        RunEngine Engine(RunDefinition d) => new RunEngine(RunAdmission.Evaluate(d, Playable, Labelled));
        string Copy(string name, Func<string, string> edit = null)
        {
            string file = Path.Combine(dir, name);
            string xml = File.ReadAllText(path);
            File.WriteAllText(file, edit == null ? xml : edit(xml));
            return file;
        }
        string Chapter(string file, string chapter)
        {
            File.WriteAllText(file, File.ReadAllText(file).Replace("<ChapterId>second</ChapterId>", chapter == null ? "" : "<ChapterId>" + chapter + "</ChapterId>"));
            return file;
        }
        // Everything of the slot but its run, plus the balances a start must not touch.
        string Kept(LocalProfile profile, RunDefinition definition) => string.Join("|",
            profile.ChapterCleared(definition, "first"), profile.ChapterCleared(definition, "second"),
            string.Join(",", profile.RunWins(definition).Select(w => w.Class + ":" + w.Bosses + "/" + w.Runs)),
            string.Join(",", profile.RunClientFlags(definition).Select(f => f.Subkey + "=" + string.Join(";", f.Values))),
            string.Join(",", profile.UnshownRunRewards(definition).Select(r => r.Id)),
            string.Join(",", profile.UnshownRunCardBacks(definition)), string.Join(",", profile.UnlockedRunTreasures(definition)),
            profile.StoredGoldBalance, profile.DustBalance, string.Join(",", profile.OwnedCardBacks));
        // One start that replaces the dormant run: the adventure is open again, the new run is fresh, and the slot is kept.
        void Replaces(string file, RunDefinition definition, int scenario, string chapter, string what)
        {
            using (var profile = new LocalProfile(file))
            {
                RunEngine starter = Engine(definition);
                Check(profile.RunOf(definition) == null && profile.CanPlayRunScenario(definition, scenario)
                    && (definition.Chapters.Count == 0 || definition.Entry(profile.RunOf(definition)) == RunTarget.ChapterBook),
                    what + ": the stored run is dormant and does not lock the adventure");
                byte[] before = File.ReadAllBytes(file);
                Reject(() => profile.StartRun(starter, "MAGE", "HERO_08", 7, 9899), what + ": an unknown mission still cannot start");
                Reject(() => profile.StartRun(paused, "MAGE", "HERO_08", 7, 9801), what + ": a paused adventure still cannot start");
                Check(before.SequenceEqual(File.ReadAllBytes(file)), what + ": a refused start leaves the save byte-identical");
                string kept = Kept(profile, definition);
                var fresh = profile.StartRun(starter, "MAGE", "HERO_08", 7, scenario);
                Check(fresh.ChapterId == chapter && fresh.Status == RunStatus.Active && fresh.Seed == 7 && fresh.BossesDefeated == 0
                    && fresh.Offer == null && Kept(profile, definition) == kept, what + ": a new start replaces it and keeps the slot");
                Check(profile.BeginRunFight(starter).Encounter.ToSpec(definition).MissionId == scenario, what + ": the new run stages its own mission");
            }
            using (var profile = new LocalProfile(file))
                Check(profile.RunOf(definition)?.Seed == 7 && profile.RunOf(definition).ChapterId == chapter, what + ": the replacement is committed");
        }

        void Protected(string file, RunDefinition definition, string what)
        {
            byte[] before = File.ReadAllBytes(file);
            using (var profile = new LocalProfile(file))
            {
                Check(profile.RunOf(definition) == null && definition.Scenarios().All(id => !profile.CanPlayRunScenario(definition, id)),
                    what + ": no chapter can replace the saved run");
                Reject(() => profile.StartRun(Engine(definition), "MAGE", "HERO_08", 7), what + ": a direct start is refused");
            }
            Check(before.SequenceEqual(File.ReadAllBytes(file)), what + ": the save is unchanged");
        }

        Protected(Chapter(Copy("unknown-chapter.xml"), "future"), book, "active unknown chapter");
        var newer = Reauthored(book, json => json["version"] = 2);
        string future = Copy("newer-chapter.xml", xml => xml.Replace("<DefinitionVersion>1</DefinitionVersion>", "<DefinitionVersion>2</DefinitionVersion>"));
        Protected(future, book, "active chapter after downgrade");
        using (var restored = new LocalProfile(future))
        using (var original = new LocalProfile(path))
        {
            var resumed = restored.RunOf(newer);
            Check(resumed?.ChapterId == "second" && resumed.Offer != null && Describe(resumed) == Describe(original.RunOf(book)),
                "restoring the newer definition resumes the same deck and offer");
        }
        Replaces(Copy("older-chapter.xml"), newer, 9801, "first", "obsolete chapter definition");
        string lost = Copy("lost-unknown-chapter.xml"), retired = Copy("retired-unknown-chapter.xml");
        using (var profile = new LocalProfile(lost))
        {
            profile.ChooseRunReward(engine, 0);
            Check(profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Lost) is { Status: RunStatus.Lost, RunEndSeen: false }
                && !profile.CanPlayRunScenario(book, 9801), "a known lost chapter keeps its end banner first");
        }
        using (var profile = new LocalProfile(retired))
        {
            profile.ChooseRunReward(engine, 0);
            Check(profile.RetireRun(engine).Status == RunStatus.Retired, "a known chapter run can retire");
        }
        Protected(Chapter(lost, "future"), book, "unknown chapter with an unseen end banner");
        File.WriteAllText(lost, File.ReadAllText(lost).Replace("<RunEndSeen>false</RunEndSeen>", "<RunEndSeen>true</RunEndSeen>"));
        Replaces(lost, book, 9801, "first", "an acknowledged end banner from an unknown chapter");
        Replaces(Chapter(retired, "future"), book, 9802, "second", "a retired run of an unknown chapter");
        // The chapter list changed shape without a version bump, both ways.
        Replaces(Chapter(Copy("ordinary-in-book.xml"), null), book, 9801, "first", "an ordinary run under a chapter definition");
        var flat = Reauthored(book, json => ((System.Text.Json.Nodes.JsonObject)json).Remove("chapters"));
        Check(flat.Chapters.Count == 0 && flat.Version == book.Version && Engine(flat).Admission.IsReady, "the book without chapters parses");
        Protected(Copy("chapter-in-flat.xml"), flat, "active chapter under a definition without chapters");
    }

    private static RunDefinition Reauthored(RunDefinition definition, Action<System.Text.Json.Nodes.JsonNode> edit)
    {
        using var resource = typeof(RunCatalog).Assembly.GetManifestResourceStream(definition.ResourceName);
        var json = System.Text.Json.Nodes.JsonNode.Parse(resource);
        edit(json);
        return RunDefinition.Parse(json.ToJsonString());
    }

    private static void ChooserRewards(string dir)
    {
        var hunt = ShippedRuns.Enabled("gil");
        var dungeon = ShippedRuns.Enabled("loot");
        var visible = new[] { hunt, dungeon };
        string path = Path.Combine(dir, "chooser-rewards.xml");
        void EarnReward(LocalProfile profile, RunDefinition definition, bool retire)
        {
            var engine = new RunEngine(RunAdmission.Evaluate(definition, _ => true, _ => true));
            profile.StartRun(engine, "MAGE", "HERO_08", 171);
            var run = profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won);
            while (run.Offer != null) run = profile.ChooseRunReward(engine, 0);
            if (retire) profile.RetireRun(engine);
            else profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Lost);
        }

        using (var profile = new LocalProfile(path))
        {
            EarnReward(profile, dungeon, retire: true);
            EarnReward(profile, hunt, retire: false);
        }
        using (var profile = new LocalProfile(path))
        {
            RunDefinition Next(bool chooser) => profile.NextRunReward(visible, hunt, chooser, false, _ => true);
            Check(Next(false) == null && Next(true) == dungeon,
                "the chooser restores Dungeon Run's pending reward with Monster Hunt selected and its end banner unseen");
            profile.MarkRunEndSeen(new RunEngine(RunAdmission.Evaluate(hunt, _ => true, _ => true)));
            Check(Next(true) == hunt, "the chooser can present the selected adventure once its run end was seen");
            var hiddenHunt = Paused(hunt);
            var hiddenDungeon = Paused(dungeon);
            Check(profile.NextRunReward(new[] { hiddenHunt, dungeon }, hiddenHunt, true, false, _ => true) == dungeon
                && profile.NextRunReward(new[] { hiddenDungeon, hunt }, hiddenDungeon, true, false, _ => true) == hunt
                && profile.NextRunReward(new[] { hiddenHunt, hiddenDungeon }, hiddenHunt, true, false, _ => true) == null,
                "the chooser skips only paused receipts, including when all adventures are paused");
            profile.MarkRunRewardsShown(hunt, profile.UnshownRunRewards(hunt).Select(receipt => receipt.Id));
            Check(Next(false) == null && Next(true) == dungeon, "dismissing the first chooser batch leaves the other adventure eligible");
            profile.MarkRunRewardsShown(dungeon, profile.UnshownRunRewards(dungeon).Select(receipt => receipt.Id));
            Check(Next(true) == null, "acknowledged chooser rewards stay dismissed");
            string xml = File.ReadAllText(path);
            Check(!xml.Contains("<ChapterId") && !xml.Contains("<ClearedChapters"), "ordinary runs still write no chapter fields");
        }
    }

    // Review of #534: the Modes screen opens the chooser whenever the visible adventures offer more than one way in,
    // counting a bonus challenge (only the chooser reaches it). Pausing Dungeon Run must not hide Monster Hunt's.
    private static void ChooserEntries()
    {
        var shipped = RunCatalog.All;
        var dungeon = RunCatalog.ForScenario(2663);
        var hunt = RunCatalog.ForScenario(2706);
        var book = RunCatalog.ForAdventure(9800);
        Check(hunt.BonusChallenge != null && dungeon.BonusChallenge == null && book.BonusChallenge == null,
            "only Monster Hunt has a bonus challenge among the catalog's adventures");
        bool OpensChooser(params RunDefinition[] catalog)
        {
            try
            {
                RunCatalog.TestOverride = catalog;
                return RunCatalog.UsesChooser(RunCatalog.All.Where(definition => definition.Enabled));
            }
            finally { RunCatalog.TestOverride = shipped; }
        }
        Check(OpensChooser(dungeon, hunt), "both adventures visible open the chooser");
        Check(OpensChooser(Paused(dungeon), hunt), "Dungeon Run paused still opens the chooser for Monster Hunt's bonus challenge");
        Check(!OpensChooser(dungeon, Paused(hunt)), "Monster Hunt paused opens Dungeon Run directly");
        Check(!OpensChooser(Paused(dungeon), Paused(hunt)) && !RunCatalog.UsesChooser(Array.Empty<RunDefinition>()),
            "no visible adventure opens no chooser");
        Check(!OpensChooser(book) && !OpensChooser(Paused(dungeon), Paused(hunt), book),
            "a lone adventure without a bonus challenge opens directly, chapters or not");
        Check(OpensChooser(book, dungeon) && OpensChooser(book, Paused(dungeon), hunt)
            && !RunCatalog.UsesChooser(new[] { dungeon, Paused(hunt) }),
            "the rule counts only visible adventures and their bonus challenges");
        Check(RunCatalog.All == shipped, "the test catalog is restored");
    }

    internal static void Run(string root)
    {
        if (NpcWorldJson.Parser == null) NpcWorldJson.Parser = text => MiniJSON.Json.Deserialize(text);
        // Review #534 item 9: every check below runs on the shipped catalog with each adventure switched on, so a maintainer
        // pausing a shipped adventure ("enabled": false) leaves this suite green. Checks that pause one restore this catalog.
        var authored = RunCatalog.TestOverride;
        RunCatalog.TestOverride = ShippedRuns.EnabledCatalog();
        try { RunAll(root); }
        finally { RunCatalog.TestOverride = authored; }
    }

    private static void RunAll(string root)
    {
        RunDefinition definition = RunDefinition.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "runs", "complete-run.json")));
        var engine = new RunEngine(RunAdmission.Evaluate(definition, Playable, Labelled));
        string dir = Path.Combine(root, "runs"); Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "profile.xml");

        // #27: the end-of-run reward table this build ships, and its full-clear row (a fresh save's default pace scales it).
        RunRewardTable rewardTable = RunRewardTable.Rewards();
        rewardTable.Pay(8, out int fullClearGold, out int fullClearDust, out int fullClearPacks);
        // The table's contract with the save (RunCatalog checks the same at load in the plugin): every round of the shipped
        // mode has a row, no row pays over the receipt amount cap at any pace a save can carry, and the table's raw row
        // bound is the save's receipt cap (the suites compile the two apart, so the pair is pinned here).
        rewardTable.CheckCoverage(definition.Rounds.Count);
        rewardTable.CheckPayoutBounds(GrindTiers.All, LocalProfile.MaximumRunRewardAmount);
        Check(RunRewardTable.MaximumRowAmount == LocalProfile.MaximumRunRewardAmount, "the table's raw row bound is the save's receipt amount cap");
        FightXpChecks(dir, engine);
        DraftMetadataChecks(dir);
        MonsterHuntProfileChecks(dir);
        ChooserEntries();
        ChooserRewards(dir);
        ChapterProgress(dir);
        PausedSaveBatch();
        DungeonRunFeatChecks.Run(dir);
        MonsterHuntFeatChecks.Run(dir);
        RunCatalogChecks.Run();
        int Packs(LocalProfile profile) => profile.PackInventory.Sum(pack => pack.Count);
        // Drives a run of cls to a chosen end: bosses wins first (its offers drained), then a loss, a retire, or all eight.
        RunState EndRun(LocalProfile profile, string cls, string hero, long seed, int bosses, string end)
        {
            RunState state = profile.StartRun(engine, cls, hero, seed);
            while (state.Status == RunStatus.Active)
            {
                if (state.Offer != null) state = profile.ChooseRunReward(engine, 0);
                else if (state.BossesDefeated >= bosses && end != "Won")
                    state = end == "Lost" ? profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Lost)
                        : profile.RetireRun(engine);
                else state = profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won);
            }
            return state;
        }

        int gold; long dust; int matches; int stars;
        using (var profile = new LocalProfile(path))
        {
            profile.CommitChange(next => 0);
            Check(profile.RunOf(definition) == null && !File.ReadAllText(path).Contains("<Runs"), "a save that never played a run stores no run data");
            gold = profile.StoredGoldBalance; dust = profile.DustBalance; matches = profile.History.Count; stars = profile.Ladder.StarIndex;
            RunState started = profile.StartRun(engine, "MAGE", "HERO_08", 11);
            Check(started.Status == RunStatus.Active && Describe(profile.RunOf(definition)) == Describe(started), "a run starts and is stored");
            Reject(() => profile.StartRun(engine, "WARRIOR", "HERO_01", 12), "a second run of the mode is refused while one is active");
        }
        string fightId; string before;
        using (var profile = new LocalProfile(path))
        {
            before = Describe(profile.RunOf(definition));
            Check(before.StartsWith("Active|", StringComparison.Ordinal), "the run survives a relaunch");
            LocalRunFight fight = profile.BeginRunFight(engine);
            fightId = fight.Id;
            Check(fight.Encounter.Round == 1 && fight.Encounter.PlayerHealth == 15 && profile.RunFightUnderway(definition), "a boss fight is marked under way");
            Reject(() => profile.BeginLaunch("mage", "warrior", 5, _ => { }), "no ladder match starts during a run fight");
            Reject(() => profile.BeginRunFight(engine), "no second run fight");
            Reject(() => profile.RetireRun(engine), "a run cannot change during its fight");
        }
        using (var profile = new LocalProfile(path))
        {
            // The fight did not settle and the save refused the rollback too: the marker stays on, with it every ladder start is
            // refused, and the run is as it was. The rollback made again (NativeRunModes.FlushFailedStart asks at every match
            // start and scene change) clears it as soon as the save takes it.
            profile.CommitFailure = step => { if (step == "write") throw new IOException("injected write failure"); };
            bool refused = false;
            try { profile.CancelRunFight(definition, fightId); }
            catch (IOException) { refused = true; }
            finally { profile.CommitFailure = null; }
            Check(refused && profile.RunFightUnderway(definition) && Describe(profile.RunOf(definition)) == before, "a rollback the save refuses keeps the fight marker, and the run as it was");
            Reject(() => profile.BeginLaunch("mage", "warrior", 5, _ => { }), "no ladder match starts while the refused marker is on");
            profile.CancelRunFight(definition, fightId);
            LocalMatchRecord ladder = profile.BeginLaunch("mage", "warrior", 5, _ => { });
            Check(ladder != null && !profile.RunFightUnderway(definition), "the rollback made again clears the marker, and a ladder match starts");
            profile.CancelUnstarted(ladder.Id);
            // Stage a fresh fight so the reopen below exercises RecoverInterrupted() on a live marker.
            fightId = profile.BeginRunFight(engine).Id;
            Check(profile.RunFightUnderway(definition), "a fresh boss fight marker is staged for interruption recovery");
        }
        using (var profile = new LocalProfile(path))
        {
            // The game closed mid-fight: recovery clears the marker and the same boss waits, with the same Health and deck.
            profile.RecoverInterrupted();
            Check(!profile.RunFightUnderway(definition) && Describe(profile.RunOf(definition)) == before, "an interrupted fight leaves the run as it was");
            Reject(() => profile.ResolveRunFight(engine, fightId, RunFightResult.Won), "the interrupted fight's result is not accepted");
            LocalRunFight again = profile.BeginRunFight(engine);
            Check(again.Encounter.Boss.Id == profile.RunOf(definition).NextBoss && again.Id != fightId, "the same boss is fought again");
            Reject(() => profile.ResolveRunFight(engine, "not-the-fight", RunFightResult.Won), "a result for another fight is refused");
            profile.CancelRunFight(definition, "not-the-fight");
            Check(profile.RunFightUnderway(definition), "a start rollback leaves another fight's marker alone");
            foreach (string fault in new[] { "write", "replace" })
            {
                profile.CommitFailure = step => { if (step == fault) throw new IOException("injected " + fault + " failure"); };
                bool failed = false;
                try { profile.ResolveRunFight(engine, again.Id, RunFightResult.Won); }
                catch (IOException) { failed = true; }
                finally { profile.CommitFailure = null; }
                Check(failed && profile.RunFightUnderway(definition) && Describe(profile.RunOf(definition)) == before
                    && profile.RunWins(definition).Count == 0 && profile.UnshownRunRewards(definition).Count == 0,
                    "failed " + fault + " keeps the result pending");
            }
            RunState won = profile.ResolveRunFight(engine, again.Id, RunFightResult.Won);
            Reject(() => profile.ResolveRunFight(engine, again.Id, RunFightResult.Won), "a settled fight cannot grant a second win");
            Check(won.Offer != null && won.NextBoss != null && !profile.RunFightUnderway(definition), "a win moves the run to its rewards, the next boss already chosen");
            Check(profile.RunWins(definition).Single().Bosses == 1, "the win counts for the class");
        }
        using (var profile = new LocalProfile(path))
        {
            Check(profile.RunOf(definition).Offer != null, "a pending reward survives a relaunch");
            RunState state = profile.RunOf(definition);
            while (state.Status == RunStatus.Active)
            {
                if (state.Offer != null) state = profile.ChooseRunReward(engine, 1);
                else state = profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won);
            }
            Check(state.Status == RunStatus.Won && state.BossesDefeated == 8, "a whole run is won through the profile");
            var wins = profile.RunWins(definition).Single();
            Check(wins.Class == "MAGE" && wins.Bosses == 8 && wins.Runs == 1, "eight boss wins and one run win for Mage");
            profile.MarkRunEndSeen(engine);
            Check(profile.RunOf(definition).RunEndSeen, "the run-end screen is remembered");

            RunState lost = profile.StartRun(engine, "WARRIOR", "HERO_01", 13);
            lost = profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Lost);
            Check(lost.Status == RunStatus.Lost && profile.RunWins(definition).All(w => w.Class != "WARRIOR"), "a loss ends the run and counts nothing");
            // The won run paid its end-of-run reward (#27); the boss-less loss paid nothing. Neither touched the ledger or ladder.
            GrindTier tier = profile.GrindTier;
            Check(profile.StoredGoldBalance == gold + tier.Gold(fullClearGold) && profile.DustBalance == dust + tier.Dust(fullClearDust)
                && profile.UnopenedPacks == fullClearPacks && profile.History.Count == matches && profile.Ladder.StarIndex == stars,
                "a won run pays its end-of-run reward; a boss-less loss pays nothing; neither moves ladder or match history");
            var paid = profile.UnshownRunRewards(definition);
            Check(paid.Count == 1 && paid[0].Status == "Won" && paid[0].BossesDefeated == 8 && paid[0].Class == "MAGE"
                && paid[0].Gold == tier.Gold(fullClearGold) && paid[0].Dust == tier.Dust(fullClearDust) && paid[0].PackTypes.Count == fullClearPacks
                && paid[0].GrindTier == tier.Id && paid[0].TableVersion == rewardTable.Version,
                "the won run's receipt records the table row, the pace and the pack count of its day");

            profile.SetRunClientFlag(definition, 161, new long[] { 3, 4 });
            profile.SetRunClientFlag(definition, 162, new long[] { 1 });
            profile.SetRunClientFlag(definition, 162, new long[0]);
        }
        using (var profile = new LocalProfile(path))
        {
            var flags = profile.RunClientFlags(definition);
            Check(flags.Count == 1 && flags[0].Subkey == 161 && flags[0].Values.SequenceEqual(new long[] { 3, 4 }), "client flags are kept, and an empty one removed");
            Check(profile.RunOf(definition).Status == RunStatus.Lost, "the last run stays readable after it ended");
        }

        // The mode's card back (the fixture's 119, like Candle King) comes with a run won with each of its classes: owned at
        // once, waiting to be shown in the client, granted only once.
        RunState WinWholeRun(LocalProfile profile, string cls, string hero, long seed)
        {
            RunState state = profile.StartRun(engine, cls, hero, seed);
            while (state.Status == RunStatus.Active)
                state = state.Offer != null ? profile.ChooseRunReward(engine, 0) : profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won);
            return state;
        }
        using (var profile = new LocalProfile(path))
        {
            Check(!profile.OwnedCardBacks.Contains(119) && profile.UnshownRunCardBacks(definition).Count == 0, "no card back while a class has no won run");
            RunState won = WinWholeRun(profile, "WARRIOR", "HERO_01", 31);
            Check(won.Status == RunStatus.Won && profile.OwnedCardBacks.Contains(119) && profile.UnshownRunCardBacks(definition).SequenceEqual(new[] { 119 }),
                "a run won with the last class grants the card back, waiting to be shown");
        }
        using (var profile = new LocalProfile(path))
        {
            Check(profile.OwnedCardBacks.Contains(119) && profile.UnshownRunCardBacks(definition).Count == 1, "the card back grant survives a relaunch");
            // The Warrior clear that earned the back also paid its run reward; another full clear below pays again.
            int backGold = profile.StoredGoldBalance; long backDust = profile.DustBalance;
            profile.MarkRunCardBacksShown(definition, profile.UnshownRunCardBacks(definition));
            Check(profile.UnshownRunCardBacks(definition).Count == 0 && profile.OwnedCardBacks.Contains(119), "shown, the card back stays owned");
            WinWholeRun(profile, "MAGE", "HERO_08", 32);
            Check(profile.UnshownRunCardBacks(definition).Count == 0 && profile.OwnedCardBacks.Count(back => back == 119) == 1, "a later won run grants it no second time");
            Check(profile.StoredGoldBalance == backGold + profile.GrindTier.Gold(fullClearGold) && profile.DustBalance == backDust + profile.GrindTier.Dust(fullClearDust)
                && profile.History.Count == matches, "the card back itself moves no gold, dust or match history (its run's reward does)");
        }

        // ---- End-of-run rewards (#27) ----
        var serializer = new XmlSerializer(typeof(LocalProfileData));
        LocalProfileData Read(string file) { using (var stream = File.OpenRead(file)) return (LocalProfileData)serializer.Deserialize(stream); }
        void Write(string file, LocalProfileData data) { using (var stream = File.Create(file)) serializer.Serialize(stream, data); }
        // The whole curve, ended every way a run ends, on a fresh save: every row pays its tier-scaled gold and dust and its
        // packs (from the standard reward pack selection), balances and inventory move with the receipt, and the packs are
        // fair expansion sets, never the generic Standard or Legacy pack.
        string rewardsPath = Path.Combine(dir, "rewards.xml");
        using (var profile = new LocalProfile(rewardsPath))
        {
            profile.CommitChange(next => 0);
            GrindTier tier = profile.GrindTier;
            // Eight bosses is a full clear: the eighth win ends the run as Won, so only lesser counts can end Lost or Retired.
            for (int bosses = 1; bosses <= 8; bosses++)
                foreach (string end in bosses == 8 ? new[] { "Won" } : new[] { "Lost", "Retired" })
                {
                    int goldBefore = profile.StoredGoldBalance; long dustBefore = profile.DustBalance; int packsBefore = Packs(profile);
                    int receiptsBefore = profile.UnshownRunRewards(definition).Count;
                    RunState state = EndRun(profile, "MAGE", "HERO_08", 1000 + bosses * 10 + end.Length, bosses, end);
                    rewardTable.Pay(bosses, out int rowGold, out int rowDust, out int rowPacks);
                    var receipts = profile.UnshownRunRewards(definition);
                    var receipt = receipts[receipts.Count - 1];
                    Check(state.Status.ToString() == end && receipts.Count == receiptsBefore + 1
                        && receipt.Status == end && receipt.BossesDefeated == bosses && receipt.Class == "MAGE"
                        && receipt.GrindTier == tier.Id && receipt.TableVersion == rewardTable.Version
                        && receipt.Gold == tier.Gold(rowGold) && receipt.Dust == tier.Dust(rowDust) && receipt.PackTypes.Count == rowPacks
                        && profile.StoredGoldBalance == goldBefore + receipt.Gold && profile.DustBalance == dustBefore + receipt.Dust
                        && Packs(profile) == packsBefore + rowPacks
                        && receipt.PackTypes.All(pack => FairPackRules.IsKnown(pack) && pack != FairPackRules.Standard && pack != FairPackRules.Legacy),
                        "a run ended " + end + " after " + bosses + " bosses pays exactly its table row at the save's pace");
                }
            // Boss-less runs are the anti-farm rule: no receipt, no gold, no dust, no packs.
            int noneGold = profile.StoredGoldBalance; long noneDust = profile.DustBalance; int nonePacks = Packs(profile);
            int noneReceipts = profile.UnshownRunRewards(definition).Count;
            Check(EndRun(profile, "WARRIOR", "HERO_01", 2001, 0, "Lost").Status == RunStatus.Lost
                && EndRun(profile, "WARRIOR", "HERO_01", 2002, 0, "Retired").Status == RunStatus.Retired
                && profile.UnshownRunRewards(definition).Count == noneReceipts
                && profile.StoredGoldBalance == noneGold && profile.DustBalance == noneDust && Packs(profile) == nonePacks,
                "a boss-less loss and a boss-less retire pay nothing and store no receipt");
        }
        // Crash recovery: the receipts outlive the session (they were granted, just not presented), marking them shown
        // credits nothing again, and a reload keeps them shown. Balances never move on either path.
        int unshownCount; int shownGold; long shownDust; int shownPacks;
        using (var profile = new LocalProfile(rewardsPath))
        {
            unshownCount = profile.UnshownRunRewards(definition).Count;
            shownGold = profile.StoredGoldBalance; shownDust = profile.DustBalance; shownPacks = Packs(profile);
            Check(unshownCount > 0, "unshown run rewards wait across a reload");
        }
        using (var profile = new LocalProfile(rewardsPath))
        {
            profile.MarkRunRewardsShown(definition, profile.UnshownRunRewards(definition).Select(receipt => receipt.Id));
            Check(profile.UnshownRunRewards(definition).Count == 0
                && profile.StoredGoldBalance == shownGold && profile.DustBalance == shownDust && Packs(profile) == shownPacks,
                "marking run rewards shown credits nothing again");
        }
        using (var profile = new LocalProfile(rewardsPath))
            Check(profile.UnshownRunRewards(definition).Count == 0, "shown run rewards stay shown after another reload");

        // Every pace scales the same row: the receipt keeps the tier it was paid under.
        foreach (GrindTier pace in GrindTiers.All)
        {
            string tierPath = Path.Combine(dir, "tier-" + pace.Id + ".xml");
            using (var tierProfile = new LocalProfile(tierPath))
            {
                tierProfile.CommitChange(next => 0);
                tierProfile.SetGrindTier(pace.Id);
                Check(tierProfile.GrindTier.Id == pace.Id, "the save plays at the " + pace.Name + " pace");
                EndRun(tierProfile, "MAGE", "HERO_08", 3000 + pace.Id.Length, 2, "Lost");
                rewardTable.Pay(2, out int rowGold, out int rowDust, out int rowPacks);
                var receipt = tierProfile.UnshownRunRewards(definition).Single();
                Check(receipt.GrindTier == pace.Id && receipt.Gold == pace.Gold(rowGold) && receipt.Dust == pace.Dust(rowDust)
                    && receipt.PackTypes.Count == rowPacks, "run rewards follow the " + pace.Name + " pace");
            }
        }
        // A later pace change never rewrites a paid receipt; the next run pays at the new pace.
        string pacePath = Path.Combine(dir, "pace.xml");
        string paidTier; int paidGold; long paidDust;
        using (var profile = new LocalProfile(pacePath))
        {
            profile.CommitChange(next => 0);
            EndRun(profile, "MAGE", "HERO_08", 4001, 3, "Lost");
            var receipt = profile.UnshownRunRewards(definition).Single();
            paidTier = receipt.GrindTier; paidGold = receipt.Gold; paidDust = receipt.Dust;
            profile.SetGrindTier(GrindTiers.GrinderId);
        }
        using (var profile = new LocalProfile(pacePath))
        {
            var receipt = profile.UnshownRunRewards(definition).Single();
            Check(receipt.GrindTier == paidTier && receipt.Gold == paidGold && receipt.Dust == paidDust,
                "a pace change never rewrites a paid receipt");
            EndRun(profile, "WARRIOR", "HERO_01", 4002, 3, "Lost");
            rewardTable.Pay(3, out int rowGold, out int rowDust, out _);
            var newest = profile.UnshownRunRewards(definition).Last();
            Check(newest.GrindTier == GrindTiers.GrinderId && newest.Gold == GrindTiers.Grinder.Gold(rowGold)
                && newest.Dust == GrindTiers.Grinder.Dust(rowDust), "the next run pays at the new pace");
        }

        // The history cap bounds presented receipts, never a payout: 21 grants with none presented keep every receipt (each
        // across its own reload), a receipt left out of a batch stays unshown for its own, and marking the last one shown
        // trims the oldest so shown history settles exactly at the cap.
        string capPath = Path.Combine(dir, "cap.xml");
        using (var profile = new LocalProfile(capPath))
        {
            profile.CommitChange(next => 0);
            for (int run = 1; run <= LocalProfile.MaximumRunRewardReceipts + 1; run++)
                EndRun(profile, "MAGE", "HERO_08", 7000 + run, 1, "Lost");
            Check(profile.UnshownRunRewards(definition).Count == LocalProfile.MaximumRunRewardReceipts + 1,
                "the history cap never trims a receipt the client has not presented");
        }
        using (var profile = new LocalProfile(capPath))
            Check(profile.UnshownRunRewards(definition).Count == LocalProfile.MaximumRunRewardReceipts + 1,
                "an unshown receipt survives the cap across a reload");
        string oldest;
        using (var profile = new LocalProfile(capPath))
        {
            oldest = profile.UnshownRunRewards(definition).First().Id;
            profile.MarkRunRewardsShown(definition, profile.UnshownRunRewards(definition).Skip(1).Select(receipt => receipt.Id));
            Check(profile.UnshownRunRewards(definition).Count == 1 && profile.UnshownRunRewards(definition)[0].Id == oldest,
                "only the receipts of a presented batch count as shown");
        }
        using (var profile = new LocalProfile(capPath))
        {
            profile.MarkRunRewardsShown(definition, profile.UnshownRunRewards(definition).Select(receipt => receipt.Id));
            var history = Read(capPath).Runs[0].RunRewards;
            Check(profile.UnshownRunRewards(definition).Count == 0 && history.Count == LocalProfile.MaximumRunRewardReceipts
                && history.All(receipt => receipt.Shown),
                "shown run reward history settles at the cap of " + LocalProfile.MaximumRunRewardReceipts + ", the last unshown (the oldest) presented");
        }

        // The unshown pile itself is bounded at twice the cap: runs ended without their popups ever showing cannot grow the
        // history past what the save would still load (ValidateRuns refuses more than twice the cap), so the oldest
        // never-presented receipt is trimmed too — its grant was credited with its run's end, so every payout still lands.
        string unshownFloodPath = Path.Combine(dir, "unshown-flood.xml");
        int floodGold; long floodDust; int floodPacks; string firstReceipt = null;
        using (var profile = new LocalProfile(unshownFloodPath))
        {
            profile.CommitChange(next => 0);
            floodGold = profile.StoredGoldBalance; floodDust = profile.DustBalance; floodPacks = Packs(profile);
            int floodRuns = 2 * LocalProfile.MaximumRunRewardReceipts + 5;
            for (int run = 1; run <= floodRuns; run++)
            {
                EndRun(profile, "MAGE", "HERO_08", 7600 + run, 1, "Lost");
                if (run == 1) firstReceipt = profile.UnshownRunRewards(definition)[0].Id;
            }
            rewardTable.Pay(1, out int oneGold, out int oneDust, out int onePacks);
            Check(profile.UnshownRunRewards(definition).Count == 2 * LocalProfile.MaximumRunRewardReceipts
                && profile.UnshownRunRewards(definition).All(receipt => receipt.Id != firstReceipt)
                && profile.StoredGoldBalance == floodGold + floodRuns * profile.GrindTier.Gold(oneGold)
                && profile.DustBalance == floodDust + floodRuns * profile.GrindTier.Dust(oneDust)
                && Packs(profile) == floodPacks + floodRuns * onePacks,
                "past twice the cap of unshown receipts the oldest is trimmed, and all " + floodRuns + " payouts still land");
        }
        using (var profile = new LocalProfile(unshownFloodPath))
            Check(profile.UnshownRunRewards(definition).Count == 2 * LocalProfile.MaximumRunRewardReceipts
                && Read(unshownFloodPath).Runs[0].RunRewards.Count == 2 * LocalProfile.MaximumRunRewardReceipts,
                "a history capped on unshown receipts still saves and reloads cleanly");

        // The grant is as atomic as the run's end: a commit that fails mid-write pays nothing, and the retry pays once.
        string atomicPath = Path.Combine(dir, "atomic.xml");
        using (var profile = new LocalProfile(atomicPath))
        {
            profile.CommitChange(next => 0);
            RunState state = profile.StartRun(engine, "MAGE", "HERO_08", 5001);
            state = profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won);
            while (state.Offer != null) state = profile.ChooseRunReward(engine, 0);
            int goldBefore = profile.StoredGoldBalance; long dustBefore = profile.DustBalance; int packsBefore = Packs(profile);
            Check(profile.UnshownRunRewards(definition).Count == 0 && state.Status == RunStatus.Active && state.BossesDefeated == 1,
                "a mid-run win pays nothing yet");
            string payingFight = profile.BeginRunFight(engine).Id;
            foreach (string fault in new[] { "write", "replace" })
            {
                profile.CommitFailure = step => { if (step == fault) throw new IOException("injected " + fault + " failure"); };
                bool failed = false;
                try { profile.ResolveRunFight(engine, payingFight, RunFightResult.Lost); }
                catch (IOException) { failed = true; }
                finally { profile.CommitFailure = null; }
                Check(failed && profile.RunFightUnderway(definition) && profile.UnshownRunRewards(definition).Count == 0
                    && profile.StoredGoldBalance == goldBefore && profile.DustBalance == dustBefore && Packs(profile) == packsBefore,
                    "a failed " + fault + " during a paying run end grants no reward");
            }
            profile.ResolveRunFight(engine, payingFight, RunFightResult.Lost);
            var receipt = profile.UnshownRunRewards(definition).Single();
            rewardTable.Pay(1, out int rowGold, out int rowDust, out _);
            Check(receipt.Status == "Lost" && profile.StoredGoldBalance == goldBefore + receipt.Gold
                && profile.DustBalance == dustBefore + receipt.Dust && receipt.Gold == profile.GrindTier.Gold(rowGold),
                "the retried loss pays its reward exactly once");
        }

        // A save written before run rewards (#27): its ended runs carry no receipts, nothing is re-granted on load, and the
        // emptied list is not written at all (the byte shape of a pre-#27 save).
        string legacyPath = Path.Combine(dir, "legacy.xml");
        using (var profile = new LocalProfile(legacyPath))
        {
            profile.CommitChange(next => 0);
            EndRun(profile, "MAGE", "HERO_08", 6001, 4, "Lost");
            Check(profile.UnshownRunRewards(definition).Count == 1, "the legacy source save holds one receipt");
        }
        var legacy = Read(legacyPath);
        legacy.Runs[0].RunRewards.Clear();
        Write(legacyPath, legacy);
        Check(!File.ReadAllText(legacyPath).Contains("<RunRewards"), "a save without run rewards writes no receipt element");
        using (var profile = new LocalProfile(legacyPath))
            Check(profile.UnshownRunRewards(definition).Count == 0 && profile.RunOf(definition).Status == RunStatus.Lost,
                "a pre-reward save loads with zero breakage and grants nothing on load");

        // A run saved by another version of its definition cannot be continued; a new run can start.
        string Variant(string name, Action<LocalProfileData> change)
        {
            string file = Path.Combine(dir, name + ".xml");
            var data = Read(path); change(data); Write(file, data); return file;
        }
        string old = Variant("older-definition", data => { data.Runs[0].Run.DefinitionVersion = 99; data.Runs[0].Run.Status = "Active"; data.Runs[0].Run.NextBoss = "shaman-a"; data.Runs[0].Run.LostTo = null; });
        using (var profile = new LocalProfile(old))
        {
            Check(profile.RunOf(definition) == null, "a run saved by another definition version is not continued");
            Check(profile.StartRun(engine, "MAGE", "HERO_08", 21).Status == RunStatus.Active, "a new run replaces it");
        }
        // A corrupted Active run that already defeated every boss of the mode cannot exist (the engine ends a run as Won on
        // its last boss): it is refused rather than continued, so it cannot be retired for a full-clear payout.
        string impossible = Variant("active-full-clear", data => { data.Runs[0].Run.Status = "Active"; data.Runs[0].Run.NextBoss = "shaman-a"; data.Runs[0].Run.LostTo = null; });
        using (var profile = new LocalProfile(impossible))
        {
            Check(profile.RunOf(definition) == null, "an Active run with every boss defeated is not continued");
            Check(profile.StartRun(engine, "MAGE", "HERO_08", 23).Status == RunStatus.Active, "a new run replaces the impossible one");
        }
        Reject(() => new LocalProfile(Variant("fight-on-lost-run", data => data.Runs[0].FightId = "x")).Dispose(), "a fight marker on an ended run is refused at load");
        Reject(() => new LocalProfile(Variant("two-slots", data => data.Runs.Add(data.Runs[0]))).Dispose(), "two slots for one mode are refused at load");
        Reject(() => new LocalProfile(Variant("wins-over-bosses", data => data.Runs[0].Wins[0].Runs = data.Runs[0].Wins[0].Bosses + 1)).Dispose(), "more run wins than boss wins is refused at load");
        Reject(() => new LocalProfile(Variant("card-back-not-owned", data => data.OwnedCardBacks.Remove(119))).Dispose(), "a granted card back missing from the owned ones is refused at load");
        Reject(() => new LocalProfile(Variant("card-back-without-grant", data => data.Runs[0].CardBacks.Clear())).Dispose(), "an owned run card back without its grant is refused at load");
        Reject(() => new LocalProfile(Variant("card-back-without-win", data => data.Runs[0].Wins.ForEach(w => w.Runs = 0))).Dispose(), "a run card back without a won run is refused at load");
        Reject(() => new LocalProfile(Variant("unshown-not-granted", data => data.Runs[0].UnshownCardBacks.Add(5))).Dispose(), "an unshown card back that was never granted is refused at load");
        // Receipts are immutable history, but their shape still has to hold: a hand-edited receipt is refused at load.
        Reject(() => new LocalProfile(Variant("receipt-active", data => data.Runs[0].RunRewards[0].Status = "Active")).Dispose(), "a receipt for an active run is refused at load");
        Reject(() => new LocalProfile(Variant("receipt-zero-bosses", data => data.Runs[0].RunRewards[0].BossesDefeated = 0)).Dispose(), "a boss-less receipt is refused at load");
        Reject(() => new LocalProfile(Variant("receipt-unknown-tier", data => data.Runs[0].RunRewards[0].GrindTier = "turbo")).Dispose(), "a receipt of an unknown pace is refused at load");
        Reject(() => new LocalProfile(Variant("receipt-foreign-mode", data => data.Runs[0].RunRewards[0].Definition = "monster-hunt")).Dispose(), "a receipt of another run mode is refused at load");
        Reject(() => new LocalProfile(Variant("receipt-negative-gold", data => data.Runs[0].RunRewards[0].Gold = -1)).Dispose(), "a receipt with negative gold is refused at load");
        Reject(() => new LocalProfile(Variant("receipt-empty-pack", data => data.Runs[0].RunRewards[0].PackTypes.Add(""))).Dispose(), "a receipt with an empty pack type is refused at load");
        Reject(() => new LocalProfile(Variant("receipt-twice", data => data.Runs[0].RunRewards.Add(data.Runs[0].RunRewards[0]))).Dispose(), "the same receipt id twice is refused at load");
        // The cap's overflow is bounded both ways: past twice the cap of receipts altogether, or over the cap of already
        // shown ones, a history is refused at load.
        LocalRunRewardReceipt Receipt(LocalProfileData data) => new LocalRunRewardReceipt { Id = Guid.NewGuid().ToString("D"),
            Definition = data.Runs[0].Definition, Class = "MAGE", Status = "Lost", BossesDefeated = 1, TableVersion = 1, GrindTier = "standard" };
        Reject(() => new LocalProfile(Variant("receipt-flood", data =>
        {
            var receipts = data.Runs[0].RunRewards;
            while (receipts.Count <= 2 * LocalProfile.MaximumRunRewardReceipts) receipts.Add(Receipt(data));
        })).Dispose(), "a run reward history past twice the cap is refused at load");
        Reject(() => new LocalProfile(Variant("receipt-shown-flood", data =>
        {
            var receipts = data.Runs[0].RunRewards;
            receipts.RemoveAll(receipt => true);
            for (int index = 0; index <= LocalProfile.MaximumRunRewardReceipts; index++) { LocalRunRewardReceipt receipt = Receipt(data); receipt.Shown = true; receipts.Add(receipt); }
        })).Dispose(), "more shown run reward receipts than the cap is refused at load");
        // The table's own bounds: a round past its last row, and a row that overflows the receipt amount cap once a pace
        // scales it, are refused when the table is checked (RunCatalog does it at load in the plugin).
        Reject(() => rewardTable.CheckCoverage(rewardTable.MaxBosses + 1), "a round past the table's last row is refused");
        Reject(() => RunRewardTable.Parse("{\"version\": 1, \"rewards\": [{\"bosses\": 0, \"gold\": 0, \"dust\": 0, \"packs\": 0},"
            + " {\"bosses\": 1, \"gold\": 10000000, \"dust\": 0, \"packs\": 0}],"
            + " \"fightXp\": [{\"round\": 1, \"heroXp\": 30, \"petXp\": 15}]}").CheckPayoutBounds(GrindTiers.All, LocalProfile.MaximumRunRewardAmount),
            "a row that overflows the receipt cap at a pace is refused");
    }

    private static void DraftMetadataChecks(string dir)
    {
        const string cthun = "OG_280", potion = "LOOTA_800";
        var definition = RunDefinition.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "runs", "complete-run.json")));
        RunBucket cult = definition.Bucket("mage-fire");
        cult.Cards = cult.Cards.Concat(new[] { cthun }).ToList();
        cult.GuaranteedCard = cthun;
        cult.ChosenWeight = 5;
        definition.PassiveTreasures = definition.PassiveTreasures.Concat(new[] { potion }).ToList();
        definition.RepeatablePassives = new[] { potion };
        var engine = new RunEngine(RunAdmission.Evaluate(definition, Playable, Labelled));
        long seed = Enumerable.Range(0, 100).First(candidate =>
        {
            RunState state = engine.Start("MAGE", "HERO_08", candidate);
            engine.ResolveFight(state, RunFightResult.Won);
            int potionIndex = state.Offer.Options.FindIndex(o => o.Cards.Contains(potion));
            if (potionIndex < 0) return false;
            engine.Choose(state, potionIndex);
            int cultIndex = state.Offer.Options.FindIndex(o => o.BucketId == cult.Id);
            if (cultIndex < 0) return false;
            engine.Choose(state, cultIndex);
            while (state.BossesDefeated < 5)
            {
                if (state.Offer == null) engine.ResolveFight(state, RunFightResult.Won);
                else engine.Choose(state, 0);
            }
            return state.Offer.Options.Any(o => o.Cards.Contains(potion));
        });

        string path = Path.Combine(dir, "draft.xml");
        string legacyOffer;
        using (var profile = new LocalProfile(path))
        {
            profile.StartRun(engine, "MAGE", "HERO_08", seed);
            RunState treasure = profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won);
            RunState shown = profile.ChooseRunReward(engine, treasure.Offer.Options.FindIndex(o => o.Cards.Contains(potion)));
            Check(shown.Offer.Options.Any(o => o.BucketId == cult.Id && o.Cards.Contains(cthun))
                && Describe(profile.RunOf(definition)) == Describe(shown), "a new offer stores its bucket IDs and visible cards");
            profile.CommitChange(next =>
            {
                var legacy = next.Runs.Single().Run;
                legacy.ChosenBuckets = null;
                foreach (var option in legacy.Offer.Options)
                {
                    if (option.BucketId == cult.Id) option.Cards[0] = cult.Cards[0];
                    option.BucketId = null;
                }
                return 0;
            });
            Check(!File.ReadAllText(path).Contains("<ChosenBuckets"), "the legacy fixture has no recorded bucket history");
            legacyOffer = Describe(profile.RunOf(definition));
        }

        string chosen;
        using (var profile = new LocalProfile(path))
        {
            RunState state = profile.RunOf(definition);
            int pick = state.Offer.Options.FindIndex(o => o.Title == cult.Title);
            Check(Describe(state) == legacyOffer && state.Offer.Options.All(o => o.BucketId == null)
                && !state.Offer.Options[pick].Cards.Contains(cthun), "a pre-fix pending offer reopens without rerolling");
            profile.CommitFailure = step => { if (step == "replace") throw new IOException("injected write failure"); };
            Reject(() => profile.ChooseRunReward(engine, pick), "a failed draft save reports failure");
            profile.CommitFailure = null;
            Check(Describe(profile.RunOf(definition)) == legacyOffer, "a failed draft save leaves the exact offer and history intact");
            RunState after = profile.ChooseRunReward(engine, pick);
            Check(after.ChosenBuckets.SequenceEqual(new[] { cult.Id }) && after.Deck.SequenceEqual(state.Deck.Concat(state.Offer.Options[pick].Cards)),
                "retry commits the legacy title's bucket and its visible cards once");
            chosen = Describe(after);
        }

        using (var profile = new LocalProfile(path))
        {
            RunState state = profile.RunOf(definition);
            Check(Describe(state) == chosen && state.Passives.SequenceEqual(new[] { potion }),
                "the selected theme and passive survive a profile reload");
            while (state.BossesDefeated < 5)
                state = state.Offer == null ? profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won)
                    : profile.ChooseRunReward(engine, 0);
            profile.ChooseRunReward(engine, state.Offer.Options.FindIndex(o => o.Cards.Contains(potion)));
        }
        using (var profile = new LocalProfile(path))
        {
            Check(profile.RunOf(definition).Passives.SequenceEqual(new[] { potion, potion }), "both drafted Potions survive a profile reload");
            profile.CommitChange(next =>
            {
                var saved = next.Runs.Single().Run;
                saved.ChosenBuckets = null;
                saved.Deck.Add(cthun);
                return 0;
            });
            Check(profile.RunOf(definition).ChosenBuckets.SequenceEqual(new[] { cult.Id }), "a legacy deck with C'Thun resumes with the inferred Cult weight");
        }

        string found = Path.Combine(dir, "draft-found-cthun.xml");
        using (var profile = new LocalProfile(found))
        {
            profile.StartRun(engine, "MAGE", "HERO_08", seed);
            profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won, new[] { cthun });
        }
        using (var profile = new LocalProfile(found))
        {
            RunState state = profile.RunOf(definition);
            Check(state.Deck.Contains(cthun) && state.ChosenBuckets.Count == 0, "a new save distinguishes finding C'Thun from a Cult pick");
        }
    }

    private static void FightXpChecks(string dir, RunEngine engine)
    {
        const string mage = "HERO_08", pet = "PET_3_1";
        string path = Path.Combine(dir, "fight-xp.xml");
        LocalMatchRecord Practice(LocalProfile profile, int seed, int ticks)
        {
            var match = profile.Begin("warrior", "priest", seed);
            var receipt = profile.Settle(match.Id, "Lost", 8, false, petXp: new LocalPetXpCounts { Medium = ticks });
            profile.AcknowledgeRewardPresentation(match.Id);
            return receipt;
        }
        RunState ClearOffers(LocalProfile profile, RunState state)
        {
            while (state.Offer != null) state = profile.ChooseRunReward(engine, 0);
            return state;
        }

        string firstFight;
        int classXp, petXp, runPetXp;
        using (var profile = new LocalProfile(path))
        {
            profile.CommitChange(next => { next.GoldBalance = 10000; return 0; });
            profile.Purchase("pet-PET_3_1", 1, 5000, "run-pet");
            profile.ArmPetPacing(7250);
            Check(Practice(profile, 9000, 1).PetXpAfter == 725 && !profile.CanUsePetForm("PET_3_2"), "pet starts just below its first unlock");
            Check(profile.ClassXp[mage] == 0 && profile.OwnedCount("CORE_EX1_287") == 0, "Mage starts below the Counterspell unlock");
            profile.StartRun(engine, "MAGE", mage, 9001);
            firstFight = profile.BeginRunFight(engine).Id;

            profile.CommitFailure = step => { if (step == "replace") throw new IOException("injected XP save failure"); };
            try { Reject(() => profile.ResolveRunFight(engine, firstFight, RunFightResult.Won, out _), "refused fight XP save"); }
            finally { profile.CommitFailure = null; }
            Check(profile.RunFightUnderway(engine.Definition) && profile.ClassXp[mage] == 0 && profile.PetXp(pet) == 725
                && profile.OwnedCount("CORE_EX1_287") == 0 && !profile.CanUsePetForm("PET_3_2"), "failed commit changes neither XP nor unlocks");

            var state = profile.ResolveRunFight(engine, firstFight, RunFightResult.Won, out var first);
            Check(first.Hero == mage && first.ClassXpBefore == 0 && first.ClassXpAfter == 60
                && profile.ClassXp[mage] == 60 && profile.ClassLevel(mage) == 2 && profile.OwnedCount("CORE_EX1_287") == 2,
                "round-one win credits 2x Mage XP and unlocks Core in the same commit");
            Check(first.PetFamily == pet && first.PetXpBefore == 725 && first.PetXpAfter == 755
                && profile.PetLevel(pet) == 2 && profile.CanUsePetForm("PET_3_2"), "round-one win credits 2x equipped pet XP and unlocks its form");
            Reject(() => profile.ResolveRunFight(engine, firstFight, RunFightResult.Won, out _), "duplicate fight id refuses another XP grant");
            Check(profile.ClassXp[mage] == 60 && profile.PetXp(pet) == 755, "duplicate settlement leaves both XP totals intact");
            profile.SelectPet("PET_3_2");
            var between = Practice(profile, 9002, 1);
            Check(between.PetXpBefore == 755 && between.PetXpAfter == 765, "ordinary receipt starts from combined pet XP");
            int matches = profile.History.Count, stars = profile.Ladder.StarIndex;

            ClearOffers(profile, state);
            state = profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Tied, out var tie);
            Check(state.Round == 2 && tie.ClassXpAfter - tie.ClassXpBefore == 46 && tie.PetXpAfter - tie.PetXpBefore == 26
                && tie.PetFamily == pet, "round-two tie pays half rounded up before pace and credits the equipped form's family");
            while (state.Status == RunStatus.Active)
            {
                state = ClearOffers(profile, state);
                var fight = profile.BeginRunFight(engine);
                state = profile.ResolveRunFight(engine, fight.Id, RunFightResult.Won, out var win);
                if (fight.Encounter.Round == 8)
                    Check(win.ClassXpAfter - win.ClassXpBefore == 400 && win.PetXpAfter - win.PetXpBefore == 280,
                        "final boss win credits round eight XP");
            }
            Check(state.Status == RunStatus.Won && profile.ClassXp[mage] == 1626
                && profile.ClassRewardGrants.Any(grant => grant.Hero == mage && grant.Level == 11)
                && profile.OwnedCount("CORE_SW_108", 1) == 2, "boss XP crosses a class reward level and grants its golden cards");
            Check(profile.History.Count == matches && profile.Ladder.StarIndex == stars, "boss XP leaves match history and ladder unchanged");

            profile.SetGrindTier(GrindTiers.GrinderId);
            var previousPolicy = PetXpPolicy.Current;
            try
            {
                PetXpPolicy.Current = new PetXpPolicy { PacingPercent = 150 };
                profile.StartRun(engine, "MAGE", mage, 9003);
                var lost = profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Lost, out var loss);
                Check(lost.Status == RunStatus.Lost && loss.ClassXpAfter - loss.ClassXpBefore == 11 && loss.PetXpAfter - loss.PetXpBefore == 9,
                    "normal loss pays half with Grinder and pet-policy pacing");
                profile.StartRun(engine, "MAGE", mage, 9004);
                var conceded = profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Lost, out var zero, conceded: true);
                Check(conceded.Status == RunStatus.Lost && zero.ClassXpAfter == zero.ClassXpBefore && zero.PetXpAfter == zero.PetXpBefore,
                    "conceded boss fight ends the run with zero XP");
            }
            finally { PetXpPolicy.Current = previousPolicy; }

            int cap = LocalShop.Default.PetXpCap(pet);
            profile.ArmPetPacing(cap - 5 - profile.PetXp(pet));
            Check(Practice(profile, 9005, 10).PetXpAfter == cap - 5, "ordinary match moves pet to just below cap after run XP");
            profile.StartRun(engine, "MAGE", mage, 9006);
            profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won, out var capped);
            Check(capped.PetXpAfter == cap && capped.PetXpBefore == cap - 5 && profile.PetLevelXp(pet) == 0,
                "run award clips at pet XP cap");
            profile.SelectPet(null);
            ClearOffers(profile, profile.RunOf(engine.Definition));
            profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Lost, out var unequipped);
            Check(unequipped.PetFamily == null && unequipped.PetXpAfter == 0 && profile.PetXp(pet) == cap,
                "owned pet gets no XP when unequipped");
            classXp = profile.ClassXp[mage];
            petXp = profile.PetXp(pet);
            runPetXp = profile.PetProgress.Single().RunXp;
        }
        // A prerelease V17 save can already contain run XP. Keep it, and preserve its original bytes for recovery.
        string currentVersion = $"<Version>{LocalProfile.SaveVersion}</Version>";
        string currentXml = File.ReadAllText(path);
        Check(LocalProfile.SaveVersion >= 18 && currentXml.Contains(currentVersion), "Dungeon Run XP writes a schema newer than V17");
        File.WriteAllText(path, currentXml.Replace(currentVersion, "<Version>17</Version>"));
        byte[] v17 = File.ReadAllBytes(path);
        using (var profile = new LocalProfile(path))
        {
            Check(File.ReadAllBytes(path + ".v17.bak").SequenceEqual(v17)
                && File.ReadAllText(path).Contains(currentVersion), "V17 upgrade preserves exact backup and persists the current schema");
            Reject(() => profile.ResolveRunFight(engine, firstFight, RunFightResult.Won, out _), "settled fight id remains spent after reload");
            Check(profile.ClassXp[mage] == classXp && profile.PetXp(pet) == petXp && profile.PetProgress.Single().RunXp == runPetXp
                && profile.CanUsePetForm("PET_3_2") && profile.OwnedCount("CORE_SW_108", 1) == 2, "mixed match and boss XP and unlocks round-trip");
            Reject(() => profile.CommitChange(next => --next.PetProgress.Single().RunXp), "pet validation refuses unaccounted XP");
        }
        using (var profile = new LocalProfile(Path.Combine(dir, "fight-xp-cheat-pet.xml"), new ProfileOptions { AllCosmetics = true }))
        {
            profile.SelectPet(pet);
            profile.StartRun(engine, "MAGE", mage, 9007);
            profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won, out var unowned);
            Check(unowned.PetFamily == null && unowned.PetXpAfter == 0 && profile.PetProgress.Count == 0,
                "a pet that is equipped through All Cosmetics earns no XP without ownership");
        }
    }

    private static void MonsterHuntProfileChecks(string dir)
    {
        const string json = @"{
  ""schema"": ""solostone.run/1"",
  ""id"": ""mh-prof"",
  ""version"": 1,
  ""name"": ""Monster Hunt Profile Fixture"",
  ""source"": ""https://hearthstone.wiki.gg/wiki/Monster_Hunt"",
  ""client"": { ""adventure"": 9911, ""mode"": 5, ""scenario"": 9912, ""wing"": 9930, ""extraWings"": [9931, 9932], ""serverKey"": 9940, ""clientKey"": 9941, ""board"": 64, ""bossCardBack"": 131 },
  ""playerHealth"": { ""base"": 10, ""perWin"": 5 },
  ""fight"": { ""playerFirst"": true, ""bossCoin"": false },
  ""rounds"": [
    { ""round"": 1, ""rewards"": [""passiveTreasure"", ""activeTreasure""] },
    { ""round"": 2, ""rewards"": [], ""bossStartingMana"": 2 }
  ],
  ""classes"": [
    { ""class"": ""WARRIOR"", ""hero"": ""BOT_238"", ""startingBoard"": [""CS2_182""], ""deck"": [""CS2_106"", ""CS2_108"", ""CS2_120""] },
    { ""class"": ""MAGE"", ""hero"": ""HERO_08"", ""deck"": [""CS2_024"", ""CS2_029"", ""CS2_182""] }
  ],
  ""bosses"": [
    { ""id"": ""boss-r1"", ""treasureDrop"": ""CS2_023"", ""hero"": ""HERO_02"", ""heroPower"": ""CS2_049"", ""rounds"": [1], ""source"": ""fixture"", ""deck"": [{ ""id"": ""CS2_182"", ""count"": 2 }] },
    { ""id"": ""boss-r2"", ""hero"": ""HERO_04"", ""heroPower"": ""CS2_101"", ""rounds"": [2], ""source"": ""fixture"", ""deck"": [{ ""id"": ""CS2_120"", ""count"": 2 }] }
  ],
  ""buckets"": [],
  ""treasures"": {
    ""passive"": [""CS2_120"", ""CS2_121"", ""CS2_122""],
    ""active"": [""CS2_023"", ""CS2_024"", ""CS2_025"", ""CS2_029""],
    ""doubleStartingHealth"": [],
    ""locked"": [""CS2_023""]
  },
  ""bonusChallenge"": {
    ""scenario"": 9913, ""wing"": 9932, ""heroClass"": ""WARRIOR"", ""hero"": ""BOT_238"", ""heroPower"": ""CS2_102"", ""playerHealth"": 30,
    ""playerDeck"": [{ ""id"": ""CS2_106"", ""count"": 2 }], ""bossHero"": ""HERO_07"", ""bossHeroPower"": ""CS2_056"", ""bossHealth"": 100,
    ""bossStartingMana"": 2, ""bossDeck"": [{ ""id"": ""CS2_120"", ""count"": 2 }], ""source"": ""fixture""
  },
  ""cardBackRewards"": [
    { ""when"": ""bonusChallenge"", ""cardBack"": 131, ""source"": ""fixture"" }
  ]
}";
        RunDefinition def = RunDefinition.Parse(json);
        var engine = new RunEngine(RunAdmission.Evaluate(def, Playable, Labelled));
        string path = Path.Combine(dir, "mh-profile.xml");
        using (var profile = new LocalProfile(path))
        {
            RunState run = profile.StartRun(engine, "WARRIOR", "HERO_01", 31);
            Check(run.Hero == "BOT_238", "guest hero override persisted at StartRun");
            var f1 = profile.BeginRunFight(engine);
            run = profile.ResolveRunFight(engine, f1.Id, RunFightResult.Won, out var xp1);
            Check(xp1.Hero == "HERO_01" && xp1.ClassXpAfter == 60 && profile.ClassXp["HERO_01"] == 60,
                "guest hero fight XP falls back to the class base hero (HERO_01)");
            Check(profile.UnlockedRunTreasures(def).SequenceEqual(new[] { "CS2_023" }),
                "boss TreasureDrop unlocks and persists on LocalRunSlot");
            string pickedPassive = null;
            while (run.Offer != null)
            {
                if (run.Offer.Kind == RunRewardKind.PassiveTreasure) pickedPassive = run.Offer.Options[0].Cards[0];
                run = profile.ChooseRunReward(engine, 0);
            }
            var f2 = profile.BeginRunFight(engine);
            run = profile.ResolveRunFight(engine, f2.Id, RunFightResult.Won, out _, passiveRemovals: new[] { pickedPassive });
            Check(run.Status == RunStatus.Won && !run.Passives.Contains(pickedPassive),
                "ResolveRunFight removes consumed passive treasures");
            Check(!profile.BonusChallengeUnlocked(def), "bonus challenge stays locked until all classes win");
            Reject(() => profile.BeginBonusFight(engine), "locked bonus challenge is refused");

            // Win Mage run as well so bonus challenge unlocks.
            RunState mageRun = profile.StartRun(engine, "MAGE", "HERO_08", 32);
            Check(mageRun.UnlockedTreasures.Contains("CS2_023"), "next run inherits previously unlocked treasures");
            while (mageRun.Status == RunStatus.Active)
            {
                if (mageRun.Offer != null) mageRun = profile.ChooseRunReward(engine, 0);
                else mageRun = profile.ResolveRunFight(engine, profile.BeginRunFight(engine).Id, RunFightResult.Won);
            }
            Check(profile.BonusChallengeUnlocked(def), "all classes winning unlocks the bonus challenge");

            LocalBonusFight cancelled = profile.BeginBonusFight(engine);
            Check(profile.BonusFightUnderway(def) && profile.RunFightUnderway(def), "BeginBonusFight marks bonus fight underway");
            Reject(() => profile.BeginLaunch("mage", "warrior", 5, _ => { }), "ladder blocked while bonus fight underway");
            profile.CancelBonusFight(def, cancelled.Id);
            Check(!profile.BonusFightUnderway(def) && !profile.RunFightUnderway(def), "CancelBonusFight clears bonus fight marker");

            LocalBonusFight interrupted = profile.BeginBonusFight(engine);
            Check(interrupted.Spec.MissionId == 9913, "restarted bonus fight uses bonus scenario");
        }
        using (var profile = new LocalProfile(path))
        {
            profile.RecoverInterrupted();
            Check(!profile.BonusFightUnderway(def) && !profile.BonusChallengeDefeated(def)
                && profile.UnlockedRunTreasures(def).SequenceEqual(new[] { "CS2_023" }),
                "RecoverInterrupted clears interrupted bonus fight marker and preserves unlocked treasures");
            LocalBonusFight debugWin = profile.BeginBonusFight(engine);
            bool won = profile.ResolveBonusFight(engine, debugWin.Id, RunFightResult.Won, out var bx, debugFight: true);
            Check(won && profile.BonusChallengeDefeated(def) && bx.Hero == "HERO_01" && bx.ClassXpAfter > bx.ClassXpBefore
                && profile.OwnedCardBacks.Contains(131) && profile.UnshownRunCardBacks(def).SequenceEqual(new[] { 131 }),
                "winning bonus challenge grants card back 131 and credits guest hero XP");
            LocalProfileData ReadSave(string file)
            {
                using (var stream = File.OpenRead(file))
                    return (LocalProfileData)new XmlSerializer(typeof(LocalProfileData)).Deserialize(stream);
            }
            Check(ReadSave(path).Runs.Single(r => r.Definition == "mh-prof").BonusDebugWin, "debug bonus win sets BonusDebugWin");
            LocalBonusFight cleanWin = profile.BeginBonusFight(engine);
            profile.ResolveBonusFight(engine, cleanWin.Id, RunFightResult.Won);
            Check(!ReadSave(path).Runs.Single(r => r.Definition == "mh-prof").BonusDebugWin, "non-debug bonus win clears BonusDebugWin");
        }
    }
}
