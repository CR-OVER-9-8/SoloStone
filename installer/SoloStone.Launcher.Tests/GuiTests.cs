using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using SoloStone;

// Fakes for the two window models. Every call is recorded so tests can see what a click would have touched.
sealed class FakeWizardOps : IWizardOps
{
    public readonly List<string> Calls = new List<string>();
    public readonly List<string> Logged = new List<string>();
    public InstallState Current = InstallState.None;
    public Exception SetupFails, RecoverFails, FirewallFails, SandboxFails; public int FailSetupTimes;
    public Verdict Verdict = Program.AllowVerdict();
    public TargetResult Target = new TargetResult { Required = 12L << 30, Free = 100L << 30 };
    public string[] Clients = new string[0];
    public int Leases, OpenLeases;
    public string[] FindClients() { Calls.Add("FindClients"); return Clients; }
    public string DefaultTarget => @"C:\Users\Public\AppData\Local\SoloStone\client";
    public bool UpdatesConfigured { get; set; } = true;
    public Verdict CheckClient(string folder) { Calls.Add("CheckClient"); return Verdict; }
    public TargetResult CheckTarget(string target, string source) { Calls.Add("CheckTarget"); return Target; }
    public InstallState State() { Calls.Add("State"); return Current; }
    sealed class Lease : IDisposable { readonly FakeWizardOps o; public Lease(FakeWizardOps o) { this.o = o; o.Leases++; o.OpenLeases++; } public void Dispose() { o.OpenLeases--; } }
    public IDisposable Exclusive() { Calls.Add("Exclusive"); return new Lease(this); }
    public InstallRecord Setup(string source, string target, bool acceptedWarning, Action<SetupProgress> progress, CancellationToken cancel) {
        Calls.Add("Setup");
        progress(new SetupProgress { Step = SetupStep.CheckClient, Message = "Checking your client…" });
        cancel.ThrowIfCancellationRequested();
        if (FailSetupTimes > 0) { FailSetupTimes--; throw SetupFails; }
        progress(new SetupProgress { Step = SetupStep.CopyClient, Message = "Copying", Done = 5, Total = 10 });
        Current = InstallState.Committed;
        return new InstallRecord { InstallId = new string('a', 32) };
    }
    public InstallRecord Recover(Action<SetupProgress> progress, CancellationToken cancel) {
        Calls.Add("Recover");
        cancel.ThrowIfCancellationRequested();
        if (RecoverFails != null) throw RecoverFails;
        Current = InstallState.Committed; return new InstallRecord { InstallId = new string('a', 32) };
    }
    public InstallRecord Load() { Calls.Add("Load"); return new InstallRecord { InstallId = new string('a', 32) }; }
    public void ApplyAppContainer(InstallRecord record) {
        Calls.Add("ApplyAppContainer");
        if (SandboxFails != null) throw SandboxFails;
    }
    public void ApplyFirewall(InstallRecord record) { Calls.Add("ApplyFirewall"); if (FirewallFails != null) { var e = FirewallFails; FirewallFails = null; throw e; } }
    public void SaveSettings(bool on) { Calls.Add("SaveSettings:" + on); }
    public void RemovePartial() { Calls.Add("RemovePartial"); Current = InstallState.None; }
    public void Log(string line) { Calls.Add("Log"); Logged.Add(line); }
    public string LogPath => @"C:\x\installer.log";
    public IEnumerable<string> Writes => Calls.Where(c => c == "Setup" || c == "Recover" || c == "ApplyFirewall" || c == "ApplyAppContainer" || c.StartsWith("SaveSettings") || c == "RemovePartial" || c == "Log" || c == "Exclusive");
}
sealed class FakeLauncherOps : ILauncherOps
{
    public readonly List<string> Calls = new List<string>();
    public StatusReport Report = Program.Report();
    public ResumeOutcome Resumed = ResumeOutcome.Nothing;
    public UpdateStatus Checked = new UpdateStatus { State = UpdateState.UpToDate, Message = "SoloStone is up to date." };
    public UpdateResult Applied = new UpdateResult { Outcome = UpdateOutcome.Nothing, Message = "" };
    public RollbackResult RolledBack = new RollbackResult { Outcome = RollbackOutcome.NoPrevious, Message = "There is no previous version to roll back to." };
    public int LaunchCode; public Exception LaunchFails, CheckFails, FirewallFails; public bool? AcceptedWarning; public bool? AppliedAccepting;
    public int OpenLeases;
    sealed class Lease : IDisposable { readonly FakeLauncherOps o; public Lease(FakeLauncherOps o) { this.o = o; o.OpenLeases++; o.Calls.Add("Lease"); } public void Dispose() { o.OpenLeases--; o.Calls.Add("Unlease"); } }
    public Exception LeaseFails, SkipFails; public string LatestNow, AppliedOffered, AppliedSource, PlannedRelease;
    IDisposable ILauncherOps.Lease(bool startup) { if (LeaseFails != null) throw LeaseFails; return new Lease(this); }
    public Exception ResumeFails;
    public Action RecoverRestore;
    public bool AfterHelper { get; set; }
    public ResumeOutcome Resume() { Calls.Add("Resume"); if (ResumeFails != null) throw ResumeFails; return Resumed; }
    public void FinishRestore() {
        Calls.Add("FinishRestore");
        if (OpenLeases == 0) throw new Exception("Recovery must hold the lifecycle lease.");
        RecoverRestore?.Invoke();
    }
    public StatusReport Status() { Calls.Add("Status"); return Report; }
    public UpdateStatus Check(CancellationToken cancel) { Calls.Add("Check"); if (CheckFails != null) throw CheckFails; cancel.ThrowIfCancellationRequested(); return Checked; }
    public UpdateResult Apply(bool acceptWarning, CancellationToken cancel, string offeredVersion, Action committing, string source = null) {
        Calls.Add("Apply"); AppliedAccepting = acceptWarning; AppliedOffered = offeredVersion; AppliedSource = source; cancel.ThrowIfCancellationRequested();
        if (LatestNow != null && offeredVersion != null && LatestNow != offeredVersion) return new UpdateResult { Outcome = UpdateOutcome.NewerOffered, Version = LatestNow, Message = "SoloStone " + LatestNow + " is available" };
        return Applied;
    }
    public void Restart() { Calls.Add("Restart:leases=" + OpenLeases); }
    public int Launch(bool acceptWarning, Action<string> progress) {
        Calls.Add("Launch"); AcceptedWarning = acceptWarning;
        if (LaunchFails != null) throw LaunchFails;
        progress("Starting SoloStone…"); progress("SoloStone is running. Quit from the game to close this launcher.");
        return LaunchCode;
    }
    public RollbackResult Rollback() { Calls.Add("Rollback"); return RolledBack; }
    public Exception RestoreFails;
    public RestoreResult RestoreBackup(string id, bool rollback) { Calls.Add((rollback ? "RestoreRollbackBackup:" : "RestoreBackup:") + id); if (RestoreFails != null) throw RestoreFails; return new RestoreResult { BackupId = id, Message = "Your saves were restored from " + id + "." }; }
    public BackupResult BackupedUp = new BackupResult { BackupId = "20261217T120000000Z-0.1.0", BackupDirectory = @"C:\SoloStone\backups\20261217T120000000Z-0.1.0", Message = "Your saves were backed up to C:\\SoloStone\\backups\\20261217T120000000Z-0.1.0." };
    public Exception BackupFails;
    public BackupResult BackupSaves() { Calls.Add("BackupSaves"); if (BackupFails != null) throw BackupFails; Report.Backups = new[] { BackupedUp.BackupId }; return BackupedUp; }
    public BackupResult BackupSavesToFile(string path) { Calls.Add("BackupSavesToFile:" + path); if (BackupFails != null) throw BackupFails; return BackupedUp; }
    public RestoreResult RestoreSavesFromFile(string path) { Calls.Add("RestoreSavesFromFile:" + path); if (RestoreFails != null) throw RestoreFails; return new RestoreResult { BackupId = System.IO.Path.GetFileName(path), Message = "Your saves were restored from " + path + "." }; }
    public void SaveUpdatesSetting(bool on) { Calls.Add("SaveUpdatesSetting:" + on); }
    public string Skipped;
    public string SkippedVersion() { Calls.Add("SkippedVersion"); return Skipped; }
    public void SkipVersion(string version) { Calls.Add("SkipVersion:" + version); if (SkipFails != null) throw SkipFails; Skipped = version; }
    public void SetProtection(bool appContainer) {
        Calls.Add("Protection:" + appContainer);
        if (FirewallFails != null) throw FirewallFails;
        Report.AppContainer = appContainer;
    }
    public void RepairFirewall() { Calls.Add("RepairFirewall"); if (FirewallFails != null) { var e = FirewallFails; FirewallFails = null; throw e; } }
    public ClientUpgradePlan UpgradePlanResult = new ClientUpgradePlan { Source = @"C:\Games\Hearthstone", Target = @"C:\SoloStone\client", CurrentClientVersion = "37.0.0", SourceVerdict = Program.AllowVerdict(), Space = UpgradeSpaceKind.WithRollback };
    public ClientUpgradeResult UpgradeResult;
    public long DeleteBackupFreed = 14L * 1024 * 1024 * 1024;
    public ClientUpgradePlan PlanClientUpgrade(string source, string releaseVersion = null) { Calls.Add("PlanClientUpgrade:" + source); PlannedRelease = releaseVersion; return UpgradePlanResult; }
    public ClientUpgradeResult UpgradeClient(string source, bool acceptWarning, bool allowNoRollback, Action<string> progress, CancellationToken cancel) {
        Calls.Add("UpgradeClient:" + source + ":warn=" + acceptWarning + ":noRollback=" + allowNoRollback);
        progress("Copying updated client…");
        return UpgradeResult ?? new ClientUpgradeResult { Record = new InstallRecord { ClientVersion = "37.2.0" }, PreviousVersion = "37.0.0", BackupCreated = !allowNoRollback, BackupBytes = allowNoRollback ? 0 : DeleteBackupFreed };
    }
    public long DeleteClientBackup() { Calls.Add("DeleteClientBackup"); Report.ClientBackupVersion = null; Report.ClientBackupBytes = 0; Report.ClientBackupRestorable = false; return DeleteBackupFreed; }
}

static partial class Program
{
    internal static Verdict AllowVerdict() => new Verdict { KindName = "Allow", TestedVersion = "37.0.0", FoundVersion = "37.0.0", Reasons = new string[0], Message = ClientPolicy.Sentence("37.0.0", "37.0.0") };
    internal static Verdict WarningVerdict() => new Verdict { KindName = "Warning", TestedVersion = "37.1.0", FoundVersion = "37.0.0", Reasons = new[] { "SoloStone has not been tested with this exact client." },
        Message = ClientPolicy.Sentence("37.1.0", "37.0.0") + " SoloStone has not been tested with this Hearthstone version." };
    internal static Verdict BlockVerdict() => ClientPolicy.BlockedWith("This SoloStone release runs on Hearthstone 38 only, and your client is Hearthstone 37.", "38.0.0", "37.0.0");
    internal static StatusReport Report(Verdict verdict = null, string previous = null, bool configured = true, bool updates = true) => new StatusReport {
        Installed = true, ClientVersion = "37.0.0", TestedVersion = "37.0.0", ReleaseVersion = "0.1.0", PreviousVersion = previous, Verdict = verdict ?? AllowVerdict(),
        UpdatesConfigured = configured, CheckForUpdates = updates, Backups = new string[0] };
    static readonly Action<Action> Inline = a => a();
    static WizardModel Wizard(IWizardOps ops) => new WizardModel(ops.DefaultTarget, ops.UpdatesConfigured);
    // What the window does on each page, minus the controls: only reads happen before step 5.
    static void ChooseSource(WizardModel m, IWizardOps ops, string path, Verdict verdict = null) {
        int generation = m.BeginSourceCheck(path);
        var fromOps = ops.CheckClient(path);
        m.FinishSourceCheck(generation, verdict ?? fromOps);
    }
    static void ChooseTarget(WizardModel m, IWizardOps ops, string path) {
        int generation = m.BeginTargetCheck(path);
        m.FinishTargetCheck(generation, ops.CheckTarget(path, m.Source));
    }
    static WizardModel AtReview(IWizardOps ops, Verdict verdict = null) {
        var m = Wizard(ops);
        Check(m.Next(), "page 1 to 2");
        ChooseSource(m, ops, @"C:\Hearthstone", verdict);
        if (verdict != null && verdict.Kind == VerdictKind.Warning) m.AcceptWarning(true);
        Check(m.Next(), "page 2 to 3");
        ChooseTarget(m, ops, ops.DefaultTarget);
        Check(m.Next() && m.Page == WizardPage.Review, "page 3 to 4");
        return m;
    }
    static void GuiTests() {
        FolderDiscovery();
        SuggestedDestination();
        WizardPages();
        WizardRuns();
        FirewallBatchWizardTests();
        ProtectionWindowTests();
        LauncherStart();
        LauncherButtons();
        CoupledUpgradeWindow();
        PendingRestoreGates();
        GuiWording();
    }
    static void ProtectionWindowTests() {
        var ops = new FakeWizardOps();
        var wizard = AtReview(ops);
        Check(!wizard.AppContainer && !wizard.Args().AppContainer, "firewall is the default for new installs");
        wizard.ChooseProtection(true);
        Check(wizard.Args().AppContainer && !ops.Writes.Any(), "review is read only");
        wizard.Next();
        var setup = new WizardRunner(wizard, ops, Inline);
        setup.Run(wizard.Args(), CancellationToken.None);
        Check(wizard.Phase == RunPhase.Done && ops.Calls.Contains("ApplyAppContainer")
            && !ops.Calls.Contains("ApplyFirewall") && ops.OpenLeases == 0, "direct beta setup avoids firewall elevation");

        foreach (var error in new InvalidOperationException[] { new FirewallCancelledException(), new FirewallRulesException("missing rules") }) {
            ops = new FakeWizardOps { FirewallFails = error };
            wizard = AtReview(ops); wizard.Next();
            setup = new WizardRunner(wizard, ops, Inline);
            setup.Run(wizard.Args(), CancellationToken.None);
            Check(wizard.CanChangeProtection && !wizard.AppContainer && !ops.Calls.Contains("ApplyAppContainer"),
                "decline or firewall failure offers explicit alternative without switching");
            wizard.ChooseProtection(true);
            setup.Run(wizard.Args(), CancellationToken.None);
            Check(wizard.Phase == RunPhase.Done && wizard.AppContainer && ops.Calls.Count(c => c=="Setup") == 1
                && ops.Calls.Count(c => c=="ApplyFirewall") == 1 && ops.Calls.Count(c => c=="ApplyAppContainer") == 1
                && ops.Calls.Contains("Load"), "switch uses the committed copy and does not ask Windows twice");
        }
        ops = new FakeWizardOps { SandboxFails = new InvalidOperationException("unavailable") };
        wizard = AtReview(ops); wizard.ChooseProtection(true); wizard.Next();
        setup = new WizardRunner(wizard, ops, Inline);
        setup.Run(wizard.Args(), CancellationToken.None);
        Check(wizard.CanChangeProtection && !wizard.CanOpenSoloStone && !ops.Calls.Contains("ApplyFirewall"),
            "unsupported AppContainer offers firewall without requesting elevation");
        wizard.ChooseProtection(false);
        setup.Run(wizard.Args(), CancellationToken.None);
        Check(wizard.Phase == RunPhase.Done && ops.Calls.Contains("ApplyFirewall")
            && ops.Calls.Count(c => c=="Setup") == 1, "firewall fallback reuses the copy");
        var interrupted = new FakeLauncherOps { Report = Report(configured:false), ResumeFails = new InvalidOperationException("cleanup pending") };
        var blocked = Started(interrupted);
        Check(blocked.Installed && blocked.CanChangeProtection && blocked.NoticeIsProblem && blocked.Notice.Contains("cleanup pending")
            && !interrupted.Calls.Contains("Check") && interrupted.OpenLeases == 0, "cleanup failure keeps status and recovery actions available without updating");
        var app = new FakeLauncherOps { Report = Report(configured:false) };
        var model = Started(app);
        var runner = new LauncherRunner(model, app, Inline);
        Check(model.CanChangeProtection && !model.AppContainer && !app.Calls.Any(c=>c.StartsWith("Protection:")),
            "existing installs stay on firewall without prompts, even without updates");
        app.LaunchFails = new FirewallRulesException("missing");
        runner.Play(false);
        Check(model.CanFixFirewall && model.CanChangeProtection, "broken rules offer both repair and switch");
        model.Busy("checking");
        Check(!model.CanPlay && !model.CanChangeProtection && !model.CanClose, "cannot race a mode change");
        runner.SetProtection(true);
        Check(model.AppContainer && !model.FirewallProblem && model.CanPlay && app.OpenLeases==0,
            "verified switch clears the repair offer and releases lease");
        app.FirewallFails = new FirewallCancelledException();
        model.Busy("checking"); runner.SetProtection(false);
        Check(model.AppContainer && model.NoticeIsProblem && model.CanChangeProtection && app.OpenLeases==0,
            "declined reverse switch keeps sandbox and releases lease");
        app.FirewallFails = null;
        model.Busy("checking"); runner.SetProtection(false);
        Check(!model.AppContainer && model.CanPlay && !model.NoticeIsProblem, "verified reverse switch returns to firewall");
        model.Report.ProtectionProblem = "invalid";
        Check(!model.CanPlay && model.CanChangeProtection && model.CanFixFirewall, "a damaged choice offers either checked mode before play");
        runner.RepairFirewall();
        Check(model.CanPlay && !model.CanFixFirewall, "verified firewall repair clears a damaged choice");
    }

    static void CoupledUpgradeWindow() {
        var ops=new FakeLauncherOps { Checked=new UpdateStatus { State=UpdateState.Available, Latest=new LatestRelease { Version="2.0.0" } } };
        var model=new LauncherModel();
        var runner=new LauncherRunner(model,ops,Inline);
        runner.Start(CancellationToken.None);
        ops.Applied=new UpdateResult { Outcome=UpdateOutcome.NeedsClientUpgrade, Version="2.0.0" };
        runner.UpdateNow(CancellationToken.None);
        Check(model.UpgradeOpen && model.CoupledRelease=="2.0.0" && !model.CanRunClientUpgrade && !model.CanPlay,
            "a client mismatch opens the coupled source panel");
        model.CloseUpgrade();
        Check(model.CanPlay && model.CanOffer,"closing the coupled panel lets the player keep using the old pair");
        runner.UpdateNow(CancellationToken.None);
        runner.CheckClientUpgrade(ops.UpgradePlanResult.Source);
        Check(model.CanRunClientUpgrade && ops.PlannedRelease=="2.0.0","source readiness belongs to the offered release");
        model.EditUpgradeSource(@"C:\Other");
        Check(!model.CanRunClientUpgrade,"editing the source invalidates the plan");
        runner.CheckClientUpgrade(ops.UpgradePlanResult.Source);
        ops.Applied=new UpdateResult { Outcome=UpdateOutcome.Swapped, Version="2.0.0" };
        runner.UpgradeClient(ops.UpgradePlanResult.Source,false,false,CancellationToken.None);
        Check(ops.AppliedSource==ops.UpgradePlanResult.Source && ops.AppliedOffered=="2.0.0"
            && ops.Calls.Contains("Restart:leases=0") && !ops.Calls.Any(call=>call.StartsWith("UpgradeClient:",StringComparison.Ordinal)),
            "coupled Apply hands off the selected source after releasing the lease");
    }

    static void FolderDiscovery() {
        string root = Path.Combine(OperatingSystem.IsMacOS() ? "/private/tmp" : Path.GetTempPath(), "solostone-discovery-" + Guid.NewGuid().ToString("N"));
        try {
            string valid = Path.Combine(root, "game"), empty = Path.Combine(root, "empty"), missing = Path.Combine(root, "missing");
            Directory.CreateDirectory(valid); Directory.CreateDirectory(empty);
            File.WriteAllText(Path.Combine(valid, "Hearthstone.exe"), "test");
            var entries = new[] { ("other", "Hearthstone", valid), ("Hearthstone", "other", empty), ("Hearthstone", "other", missing), ("unrelated", "Other", valid) };
            string[] found = Discovery.UninstallEntries(entries);
            Check(found.Length == 1 && found[0] == valid && Discovery.Prefill("", found) == valid, "uninstall entry pre-fills only an existing game folder");
            Check(Discovery.UninstallEntries(entries.Skip(1)).Length == 0, "missing folder and executable are ignored");
            Check(Discovery.Prefill("typed", found) == "typed", "discovery never replaces a typed path");
            Check(Texts.FolderHint == "Not sure where it is? In Battle.net, open Hearthstone, click the gear next to Play, then Show in Explorer." && Source("Gui/WizardForm.cs").Contains("hint.SetText(Texts.FolderHint)"), "folder hint is shown");
        } finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    static void SuggestedDestination() {
        string root = Path.Combine(OperatingSystem.IsMacOS() ? "/private/tmp" : Path.GetTempPath(), "solostone-target-" + Guid.NewGuid().ToString("N"));
        try {
            string games = Path.Combine(root, "Games"), empty = Path.Combine(root, "empty"), own = Path.Combine(root, "owned"), named = Path.Combine(root, "SoloStone");
            foreach (string folder in new[] { games, empty, own, named }) Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(games, "other"), "x"); File.WriteAllText(Path.Combine(own, InstallRecord.Marker), "owner"); File.WriteAllText(Path.Combine(named, "other"), "x");
            Check(TargetCheck.SuggestedFolder(games) == Path.Combine(games, "SoloStone"), "nonempty parent gets SoloStone child");
            Check(TargetCheck.SuggestedFolder(empty) == empty && TargetCheck.SuggestedFolder(Path.Combine(root, "missing")) == Path.Combine(root, "missing"), "empty or missing destination stays");
            Check(TargetCheck.SuggestedFolder(own, "owner") == own && TargetCheck.SuggestedFolder(named) == named, "owned copy and SoloStone folder stay");
            string child = Path.Combine(games, "SoloStone"); Directory.CreateDirectory(child); File.WriteAllText(Path.Combine(child, "other"), "x");
            Check(TargetCheck.SuggestedFolder(games) == child && TargetCheck.Problem(new TargetFacts { Target = child, Root = Path.Combine(root, "app"), Resolve = p => p, TargetHasContent = true, FreeBytes = long.MaxValue }).Contains("already contains files"), "occupied child remains refused");
        } finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    static void WizardPages() {
        var ops = new FakeWizardOps(); var m = Wizard(ops);
        Check(m.Page == WizardPage.HowItWorks && m.CanNext && !m.CanBack && m.CanCancel, "wizard opens on step 1 and may go forward");
        Check(m.Next() && m.Page == WizardPage.Folder && !m.CanNext && m.CanBack, "step 2 waits for a folder check");
        // Allow, stale results, and a changed folder.
        int first = m.BeginSourceCheck(@"C:\One");
        Check(m.Checking && !m.CanNext, "Next stays off while checking");
        int second = m.BeginSourceCheck(@"C:\Two");
        Check(!m.FinishSourceCheck(first, AllowVerdict()) && m.Checking && m.Source == @"C:\Two", "a result for an old folder is ignored");
        Check(m.FinishSourceCheck(second, AllowVerdict()) && m.CanNext && !m.Checking, "Allow enables Next");
        m.AcceptWarning(true); Check(!m.WarningAccepted, "ticking the warning box means nothing on an Allow");
        // Block.
        second = m.BeginSourceCheck(@"C:\Block");
        m.FinishSourceCheck(second, BlockVerdict());
        Check(!m.CanNext, "Next is disabled on Block"); m.AcceptWarning(true);
        Check(!m.WarningAccepted && !m.CanNext && !m.Next() && m.Page == WizardPage.Folder, "a Block cannot be accepted or skipped");
        second = m.BeginSourceCheck(@"C:\Nothing"); m.FailSourceCheck(second, "That folder could not be read.");
        Check(!m.CanNext && m.Verdict.Kind == VerdictKind.Block, "an unreadable folder blocks");
        // Warning needs its own click, and a new folder loses it.
        second = m.BeginSourceCheck(@"C:\Warn"); m.FinishSourceCheck(second, WarningVerdict());
        Check(!m.CanNext && !m.WarningAccepted, "Warning does not enable Next by itself");
        m.AcceptWarning(true); Check(m.WarningAccepted && m.CanNext, "an explicit click enables Next on Warning");
        m.AcceptWarning(false); Check(!m.CanNext, "unticking disables it again"); m.AcceptWarning(true);
        second = m.BeginSourceCheck(@"C:\Warn2"); m.FinishSourceCheck(second, WarningVerdict());
        Check(!m.WarningAccepted && !m.CanNext, "a different folder needs a fresh click");
        m.AcceptWarning(true); Check(m.Next() && m.Page == WizardPage.CopyTo, "step 3 reached");
        Check(!m.CanNext && m.CanBack, "step 3 waits for the location check");
        // A bad target.
        int t = m.BeginTargetCheck(@"C:\Hearthstone\copy");
        Check(!m.CanNext && m.TargetChecking, "checking disables Next");
        m.FinishTargetCheck(t, new TargetResult { Problem = "The copy must be separate from your Hearthstone folder." });
        Check(!m.CanNext && !m.Next() && m.TargetProblem.Contains("separate"), "a bad target disables Next");
        int oldT = m.BeginTargetCheck(@"C:\Good"); int newT = m.BeginTargetCheck(@"C:\Better");
        Check(!m.FinishTargetCheck(oldT, new TargetResult()) && !m.CanNext, "an old location result is ignored");
        m.FinishTargetCheck(newT, new TargetResult { Required = 13L << 30, Free = 50L << 30 });
        Check(m.CanNext && m.Required == 13L << 30, "a good target enables Next");
        // Going back and changing the folder invalidates the location result.
        Check(m.Back() && m.Page == WizardPage.Folder, "Back works"); int g = m.BeginSourceCheck(@"C:\Other"); m.FinishSourceCheck(g, AllowVerdict());
        Check(m.Next() && !m.TargetKnown && !m.CanNext, "a new source forces a new location check");
        ChooseTarget(m, ops, @"C:\Good");
        Check(m.Next() && m.Page == WizardPage.Review && m.NextText == Texts.Install, "step 4 offers Install");
        m.SetUpdates(false); Check(!m.CheckForUpdates, "update checks can be switched off");
        var noUpdates = new WizardModel("x", false); Check(!noUpdates.CheckForUpdates && !noUpdates.UpdatesConfigured, "without update keys the box starts off");
        noUpdates.SetUpdates(true); Check(!noUpdates.CheckForUpdates, "and cannot be turned on");
        Check(m.Back() && m.Page == WizardPage.CopyTo && m.Back() && m.Page == WizardPage.Folder && m.Back() && m.Page == WizardPage.HowItWorks && !m.Back(), "Back walks to step 1 and stops");
        // Cancel writes nothing, from every page before 5.
        foreach (int stop in new[] { 1, 2, 3, 4 }) {
            var fresh = new FakeWizardOps(); var w = Wizard(fresh);
            if (stop >= 2) { w.Next(); ChooseSource(w, fresh, @"C:\Hearthstone"); }
            if (stop >= 3) { w.Next(); ChooseTarget(w, fresh, fresh.DefaultTarget); }
            if (stop >= 4) w.Next();
            Check((int)w.Page == stop, "wizard at step " + stop);
            Check(w.CancelWizard() && w.Closed && w.ExitCode == 0 && !w.WrittenAnything, "Cancel at step " + stop + " just closes");
            Check(!fresh.Writes.Any() && fresh.Calls.All(c => c == "CheckClient" || c == "CheckTarget"), "Cancel at step " + stop + " wrote nothing: " + string.Join(",", fresh.Calls));
        }
        var atReview = AtReview(new FakeWizardOps());
        Check(atReview.Next() && atReview.Page == WizardPage.Run && atReview.Phase == RunPhase.Idle && !atReview.WrittenAnything && !atReview.CanNext && !atReview.CanBack, "Install moves to step 5 without writing yet");
        Check(!atReview.CancelWizard(), "the plain Cancel does not apply on step 5");
        var s = atReview.Snapshot().ToJson(); Check(s.Contains("\"page\":5") && s.Contains("\"window\":\"wizard\""), "wizard state reads as JSON");
    }
    static void WizardRuns() {
        // Success.
        var ops = new FakeWizardOps(); var m = AtReview(ops); m.Next();
        var runner = new WizardRunner(m, ops, Inline);
        runner.Run(m.Args(), CancellationToken.None);
        Check(m.Phase == RunPhase.Done && m.Rows.All(r => r.State == RowState.Done) && m.CanOpenSoloStone && m.ExitCode == 0, "a clean run finishes");
        Check(ops.Calls.IndexOf("Setup") < ops.Calls.IndexOf("SaveSettings:True") && ops.Calls.IndexOf("SaveSettings:True") < ops.Calls.IndexOf("ApplyFirewall"), "copy, then settings, then the Windows prompt");
        Check(ops.OpenLeases == 0 && ops.Leases == 1, "one lease for the whole run, released after");
        Check(ops.Logged.Any(l => l.Contains("Setup started")) && ops.Logged.Any(l => l.Contains("Setup finished")), "the log records the run");
        // Failure before any copy: Retry runs setup again, no partial copy to remove.
        ops = new FakeWizardOps { SetupFails = new InvalidOperationException("Quit Battle.net first."), FailSetupTimes = 1 };
        m = AtReview(ops); m.Next(); runner = new WizardRunner(m, ops, Inline);
        runner.Run(m.Args(), CancellationToken.None);
        Check(m.Phase == RunPhase.Failed && m.Message == "Quit Battle.net first." && m.CanRetry && m.CanOpenLog && !m.CanRemovePartial && m.ExitCode == 1, "a failure before the copy offers Retry and the log");
        Check(m.Rows.Any(r => r.State == RowState.Failed), "the failing step is marked");
        runner.Run(m.Args(), CancellationToken.None);
        Check(m.Phase == RunPhase.Done && ops.Calls.Count(c => c == "Setup") == 2, "Retry starts setup again");
        // Failure after the pending record: Recover, and Remove partial copy is offered.
        ops = new FakeWizardOps { SetupFails = new InvalidOperationException("Setup stopped; files and saves were preserved."), FailSetupTimes = 1 };
        var failing = new FailingSetupOps(ops);
        m = AtReview(failing); m.Next();
        runner = new WizardRunner(m, failing, Inline);
        runner.Run(m.Args(), CancellationToken.None);
        Check(m.Phase == RunPhase.Failed && m.CopyMayExist && m.CanRemovePartial && m.CanRetry && m.CanOpenLog, "a half copy offers Retry, Remove partial copy and Open log");
        runner.Run(m.Args(), CancellationToken.None);
        Check(failing.Calls.Contains("Recover") && failing.Calls.Count(c => c == "Setup") == 1 && m.Phase == RunPhase.Done, "Retry recovers the half copy instead of starting over blindly");
        // Remove partial copy.
        failing = new FailingSetupOps(new FakeWizardOps { SetupFails = new InvalidOperationException("Setup stopped."), FailSetupTimes = 1 });
        m = AtReview(failing); m.Next(); runner = new WizardRunner(m, failing, Inline);
        runner.Run(m.Args(), CancellationToken.None);
        Check(m.CanRemovePartial, "partial copy present");
        runner.RemovePartial();
        Check(m.Page == WizardPage.Review && m.Phase == RunPhase.Idle && !m.CanRemovePartial && failing.Calls.Contains("RemovePartial"), "removing the partial copy returns to the review page");
        // UAC cancelled: the copy stays and Retry never recopies.
        ops = new FakeWizardOps { FirewallFails = new FirewallCancelledException() };
        m = AtReview(ops); m.Next(); runner = new WizardRunner(m, ops, Inline);
        runner.Run(m.Args(), CancellationToken.None);
        Check(m.Phase == RunPhase.NeedsFirewall && m.RetryText == Texts.AskAgain && m.CanRetry && !m.CanRemovePartial && m.Message.Contains("kept"), "a cancelled Windows prompt keeps the copy and offers to ask again");
        Check(m.Rows[3].State == RowState.Done && m.Rows[4].State == RowState.Failed, "copy steps stay done, the prompt step is marked");
        runner.Run(m.Args(), CancellationToken.None);
        Check(m.Phase == RunPhase.Done && ops.Calls.Count(c => c == "Setup") == 1 && ops.Calls.Count(c => c == "Recover") == 0 && ops.Calls.Count(c => c == "ApplyFirewall") == 2 && ops.Calls.Contains("Load"),
            "asking again does not copy again: " + string.Join(",", ops.Calls.Where(c => c != "Log" && c != "State")));
        // Another firewall failure is a failure, not a cancellation.
        ops = new FakeWizardOps { FirewallFails = new InvalidOperationException("Firewall changes failed. The copy will not launch until protection is verified.") };
        m = AtReview(ops); m.Next(); runner = new WizardRunner(m, ops, Inline); runner.Run(m.Args(), CancellationToken.None);
        Check(m.Phase == RunPhase.Failed && m.CanRetry && !m.CanRemovePartial, "a failed firewall change fails the run");
        // Cancelled during the copy.
        ops = new FakeWizardOps(); m = AtReview(ops); m.Next(); runner = new WizardRunner(m, ops, Inline);
        var cts = new CancellationTokenSource(); cts.Cancel();
        ops.Current = InstallState.Pending;
        runner.Run(m.Args(), cts.Token);
        Check(m.Phase == RunPhase.Cancelled && m.CopyMayExist && m.CanRetry && m.CanRemovePartial && m.CanOpenLog && m.ExitCode == 0, "Cancel during the copy offers Retry, Remove partial copy and Open log");
        Check(ops.Calls.Contains("Recover") || ops.Calls.Contains("Setup"), "the cancelled run reached the copy");
        // Cancel button rules in step 5.
        ops = new FakeWizardOps(); m = AtReview(ops); m.Next(); m.RunStarted();
        Check(m.CanCancel && m.RequestCancel() && m.CancelRequested && !m.CanCancel, "Cancel works once while copying");
        m = AtReview(new FakeWizardOps()); m.Next(); m.RunStarted(); m.FirewallStarted();
        Check(!m.CanCancel && !m.RequestCancel(), "Cancel is off while Windows is asking");
        // An unexpected exception is a message, not a crash.
        ops = new FakeWizardOps { SetupFails = new NullReferenceException("boom"), FailSetupTimes = 1 };
        m = AtReview(ops); m.Next(); runner = new WizardRunner(m, ops, Inline); runner.Run(m.Args(), CancellationToken.None);
        Check(m.Phase == RunPhase.Failed && m.Message.Contains("Your original game was not changed") && !m.Message.Contains("boom"), "unexpected errors become a plain message");
        // Long messages stay whole in the model; the window wraps them.
        string longPath = @"C:\" + string.Join(@"\", Enumerable.Repeat("a-very-long-folder-name-that-goes-on", 8));
        ops = new FakeWizardOps { SetupFails = new InvalidOperationException("Cannot use " + longPath + " because it is too long."), FailSetupTimes = 1 };
        m = AtReview(ops); m.Next(); new WizardRunner(m, ops, Inline).Run(m.Args(), CancellationToken.None);
        Check(m.Message.Contains(longPath), "long messages are kept whole");
        m = Wizard(new FakeWizardOps()); m.StartRecovery("An earlier setup stopped half-way.", InstallState.Pending);
        Check(m.Page == WizardPage.Run && m.Phase == RunPhase.Failed && m.CanRetry && m.CanRemovePartial, "the launcher can open the wizard in recovery");
        foreach (bool appContainer in new[] { false, true }) {
            ops = new FakeWizardOps { Current = InstallState.Pending };
            m = Wizard(ops);
            m.StartRecovery("Setup stopped", InstallState.Pending);
            Check(m.CanChangeProtection && !m.AppContainer, "reopened setup offers both modes before recovery");
            if (appContainer) m.ChooseProtection(true);
            Check(!ops.Writes.Any(), "selecting how to resume does not publish an unverified mode");
            new WizardRunner(m, ops, Inline).Run(m.Args(), CancellationToken.None);
            Check(m.Phase == RunPhase.Done && !m.CanChangeProtection && ops.Calls.Contains("Recover")
                && !ops.Calls.Contains("Setup") && ops.Calls.Contains("ApplyAppContainer") == appContainer
                && ops.Calls.Contains("ApplyFirewall") != appContainer, "recovery uses only the chosen protection");
        }
        // Install record states pick the path.
        ops = new FakeWizardOps(); ops.Current = InstallState.Committed;
        m = AtReview(ops); m.Next(); new WizardRunner(m, ops, Inline).Run(m.Args(), CancellationToken.None);
        Check(!ops.Calls.Contains("Setup") && !ops.Calls.Contains("Recover") && ops.Calls.Contains("Load"), "a committed copy is never copied again");
    }
    sealed class FailingSetupOps : IWizardOps
    {
        readonly FakeWizardOps inner; public readonly List<string> Calls;
        public FailingSetupOps(FakeWizardOps inner) { this.inner = inner; Calls = inner.Calls; }
        public string[] FindClients() => inner.FindClients();
        public string DefaultTarget => inner.DefaultTarget; public bool UpdatesConfigured => inner.UpdatesConfigured;
        public Verdict CheckClient(string f) => inner.CheckClient(f);
        public TargetResult CheckTarget(string t, string s) => inner.CheckTarget(t, s);
        public InstallState State() => inner.State();
        public IDisposable Exclusive() => inner.Exclusive();
        public InstallRecord Setup(string a, string b, bool c, Action<SetupProgress> p, CancellationToken t) {
            Calls.Add("Setup");
            if (inner.FailSetupTimes > 0) { inner.FailSetupTimes--; inner.Current = InstallState.Pending; throw inner.SetupFails; }
            inner.Current = InstallState.Committed; return new InstallRecord { InstallId = new string('a', 32) };
        }
        public InstallRecord Recover(Action<SetupProgress> p, CancellationToken t) => inner.Recover(p, t);
        public InstallRecord Load() => inner.Load();
        public void ApplyAppContainer(InstallRecord r) => inner.ApplyAppContainer(r);
        public void ApplyFirewall(InstallRecord r) => inner.ApplyFirewall(r);
        public void SaveSettings(bool on) => inner.SaveSettings(on);
        public void RemovePartial() => inner.RemovePartial();
        public void Log(string l) => inner.Log(l);
        public string LogPath => inner.LogPath;
    }
    // #review (wizard + batch runner): declining the second of several UAC prompts must reach the window with the
    // batch runner's own sentence — the finished batch count included — and asking again must re-run every batch and
    // finish the rules. The test never builds the cancelled-permission exception itself: it comes out of
    // FirewallBatches.Run, the same loop WindowsHost.Firewall drives, from a declined prompt (Win32 error 1223).
    // The fake also models the firewall rule table every netsh command of a batch that really ran would change,
    // so the test can see the partial rules a decline leaves and the exact one-rule-per-executable a retry finishes.
    sealed class BatchPromptOps : IWizardOps
    {
        readonly ProcessStartInfo[] starts; readonly FakeWizardOps inner = new FakeWizardOps();
        public int DeclineFrom = int.MaxValue;
        public readonly List<string> Ran = new List<string>();
        // One entry per add: (rule name, program path, is the dir=out action=block add). netsh values cannot contain
        // quotes (CmdSafe), so the regex reads each sub-command's name="..." program="..." pair straight off the batch
        // command line. Adds append and a delete removes only its own name and program, so a retry that skipped a
        // deletion or deleted the wrong name would leave a duplicate or leftover the one-per-executable checks catch.
        public readonly List<(string Name,string Program,bool Block)> Rules = new List<(string,string,bool)>();
        static readonly Regex RuleCommand = new Regex("(?<op>delete|add) rule name=\"(?<name>[^\"]*)\" program=\"(?<program>[^\"]*)\"(?<block> dir=out action=block)?");
        public BatchPromptOps(ProcessStartInfo[] starts) { this.starts = starts; inner.Current = InstallState.Committed; }
        public string[] FindClients() => inner.FindClients();
        public string DefaultTarget => inner.DefaultTarget;
        public bool UpdatesConfigured => inner.UpdatesConfigured;
        public Verdict CheckClient(string folder) => inner.CheckClient(folder);
        public TargetResult CheckTarget(string target, string source) => inner.CheckTarget(target, source);
        public InstallState State() => inner.State();
        public IDisposable Exclusive() => inner.Exclusive();
        public InstallRecord Setup(string a, string b, bool c, Action<SetupProgress> p, CancellationToken t) => inner.Setup(a, b, c, p, t);
        public InstallRecord Recover(Action<SetupProgress> p, CancellationToken t) => inner.Recover(p, t);
        public InstallRecord Load() => inner.Load();
        public void ApplyAppContainer(InstallRecord record) => throw new NotSupportedException();
        public void ApplyFirewall(InstallRecord record) => FirewallBatches.Run(starts, true, start => {
            Ran.Add(FirewallPlan.CommandLine(start));
            if (Ran.Count >= DeclineFrom) throw new Win32Exception(1223); // the player clicks No: this batch never ran
            foreach (Match match in RuleCommand.Matches(FirewallPlan.CommandLine(start))) {
                if (match.Groups["op"].Value == "delete")
                    Rules.RemoveAll(r => r.Name.Equals(match.Groups["name"].Value, StringComparison.OrdinalIgnoreCase)
                        && r.Program.Equals(match.Groups["program"].Value, StringComparison.OrdinalIgnoreCase));
                else Rules.Add((match.Groups["name"].Value, match.Groups["program"].Value, match.Groups["block"].Success));
            }
            return 0;
        });
        public static string[] AddedPrograms(ProcessStartInfo start) =>
            RuleCommand.Matches(FirewallPlan.CommandLine(start)).Where(m => m.Groups["op"].Value == "add").Select(m => m.Groups["program"].Value).ToArray();
        public void SaveSettings(bool on) => inner.SaveSettings(on);
        public void RemovePartial() => inner.RemovePartial();
        public void Log(string line) => inner.Log(line);
        public string LogPath => inner.LogPath;
    }
    static void FirewallBatchWizardTests() {
        // /private/tmp, not GetTempPath: the firewall plan link-checks the whole client path, and macOS's own
        // temp folder sits behind the /var symlink.
        string baseFolder = Path.Combine(OperatingSystem.IsMacOS() ? "/private/tmp" : Path.GetTempPath(), "solostone-firewall-batches-" + Guid.NewGuid().ToString("N"));
        var record = new InstallRecord { Schema = InstallRecord.CurrentSchema, InstallId = Guid.NewGuid().ToString("N"),
            Root = Path.Combine(baseFolder, "root"),
            ClientPath = Path.Combine(baseFolder, "a quite long installation folder for the copied game", "client"),
            Files = new Dictionary<string, string>() };
        for (int i = 0; i < 40; i++)
            record.Files["Hearthstone_Data/StreamingAssets/subfolder with a long name/module-" + i.ToString("00") + "/copied executable with a longer name-" + i.ToString("00") + ".exe"] = new string('A', 64);
        record.Files["Hearthstone.exe"] = new string('B', 64);
        var starts = FirewallPlan.Elevation(record, true, Path.Combine(baseFolder, "Windows", "System32"));
        Check(starts.Length > 1, "the fixture splits into several elevated batches: " + starts.Length);
        var ops = new BatchPromptOps(starts);
        var m = AtReview(ops); m.Next();
        var runner = new WizardRunner(m, ops, Inline);
        ops.DeclineFrom = 2; // the second UAC prompt is declined
        runner.Run(m.Args(), CancellationToken.None);
        Check(m.Phase == RunPhase.NeedsFirewall && m.RetryText == Texts.AskAgain && m.CanRetry && !m.CanRemovePartial,
            "declining a later prompt keeps the copy and offers to ask again");
        Check(m.Message.Contains("1 of " + starts.Length + " permission steps"),
            "the window shows the cancellation's own reason with the finished batch count: " + m.Message);
        Check(m.Message.Contains("may already be in place") && m.Message.Contains(Texts.AskAgain),
            "the reason says what may have changed and how to go on: " + m.Message);
        Check(ops.Ran.Count == 2, "the first batch finished and the decline stopped the second: " + ops.Ran.Count + " attempted");
        string[] everyExe = FirewallPlan.Programs(record);
        string[] firstBatchExes = BatchPromptOps.AddedPrograms(starts[0]);
        Check(firstBatchExes.Length > 0 && firstBatchExes.Length < everyExe.Length,
            "the fixture's first batch covers only part of the executables: " + firstBatchExes.Length + " of " + everyExe.Length);
        Check(ops.Rules.Count == firstBatchExes.Length && firstBatchExes.All(exe => ops.Rules.Any(r => r.Program.Equals(exe, StringComparison.OrdinalIgnoreCase))),
            "after the decline only the finished batch's rules exist — partial coverage, as the message says: "
            + ops.Rules.Count + " rules for " + firstBatchExes.Length + " first-batch executables, " + everyExe.Length + " in total");
        ops.DeclineFrom = int.MaxValue; // Ask again: every prompt is answered this time
        runner.Run(m.Args(), CancellationToken.None);
        Check(m.Phase == RunPhase.Done && m.ExitCode == 0, "asking again finishes the firewall rules");
        Check(ops.Ran.Count == 2 + starts.Length, "the retry re-ran every batch: " + ops.Ran.Count + " of " + (2 + starts.Length));
        Check(ops.Ran.Skip(2).SequenceEqual(starts.Select(FirewallPlan.CommandLine)), "the retry repeats the same batches in the same order");
        Check(ops.Rules.Count == everyExe.Length && everyExe.All(exe => ops.Rules.Count(r => r.Program.Equals(exe, StringComparison.OrdinalIgnoreCase)) == 1),
            "the finished rules are exactly one per executable, no duplicate from the re-run first batch: " + ops.Rules.Count + " of " + everyExe.Length);
        foreach (string exe in everyExe) {
            var rules = ops.Rules.Where(r => r.Program.Equals(exe, StringComparison.OrdinalIgnoreCase)).ToList();
            Check(rules.Count == 1 && rules[0].Block && rules[0].Name == FirewallPlan.Name(record, exe),
                "the retry left exactly the expected block rule for " + exe);
        }
    }
    static void PendingRestoreGates() {
        // An interrupted restore (stopped at restore:placed, say) must finish before the launcher swaps release
        // or client files, or its staged saves and settings are stranded and recovery can never complete.
        var ops = new FakeLauncherOps { Checked = new UpdateStatus { State = UpdateState.Available, Latest = new LatestRelease { Version = "0.2.0" } }, Applied = new UpdateResult { Outcome = UpdateOutcome.Swapped, Version = "0.2.0", Message = "installed" } };
        var m = new LauncherModel(); var runner = new LauncherRunner(m, ops, Inline);
        Check(!runner.Start(CancellationToken.None) && m.Phase == LauncherPhase.Ready, "start with a healthy restore");
        // The coupled client+release panel opens while recovery still works.
        ops.Applied = new UpdateResult { Outcome = UpdateOutcome.NeedsClientUpgrade, Version = "2.0.0", Message = "needs a new client copy" };
        Check(!runner.UpdateNow(CancellationToken.None) && m.CoupledRelease == "2.0.0", "the coupled panel opens");
        ops.Applied = new UpdateResult { Outcome = UpdateOutcome.Swapped, Version = "0.2.0", Message = "installed" };
        ops.RecoverRestore = () => throw new InvalidOperationException("restore recovery is blocked");
        ops.Calls.Clear();
        // ApplyChosen (Update now).
        Check(!runner.UpdateNow(CancellationToken.None) && !ops.Calls.Contains("Apply") && ops.Calls.Contains("FinishRestore")
            && m.Update == UpdateUi.Failed && m.UpdateText.Contains("blocked") && m.RestoreRecoveryProblem != null,
            "a blocked restore stops the release update and is reported");
        Check(ops.OpenLeases == 0, "the lease is released when recovery blocks the update");
        // RollBack.
        ops.Calls.Clear(); runner.RollBack();
        Check(!ops.Calls.Contains("Rollback") && ops.Calls.Contains("FinishRestore") && m.NoticeIsProblem && m.RestoreRecoveryProblem != null,
            "a blocked restore stops the rollback and is reported");
        // Client upgrade (routes to the coupled release path while the panel is open).
        ops.Calls.Clear(); runner.UpgradeClient(@"C:\Games\Hearthstone", true, false, CancellationToken.None);
        Check(!ops.Calls.Any(c => c.StartsWith("UpgradeClient:")) && !ops.Calls.Contains("Apply")
            && ops.Calls.Contains("FinishRestore") && m.NoticeIsProblem && m.RestoreRecoveryProblem != null,
            "a blocked restore stops the coupled client and release upgrade");
        m.CloseUpgrade();
        // Plain client upgrade.
        ops.Calls.Clear(); runner.UpgradeClient(@"C:\Games\Hearthstone", true, false, CancellationToken.None);
        Check(!ops.Calls.Any(c => c.StartsWith("UpgradeClient:")) && ops.Calls.Contains("FinishRestore") && m.NoticeIsProblem && m.RestoreRecoveryProblem != null,
            "a blocked restore stops the client upgrade");
        // DeleteClientBackup.
        ops.Calls.Clear(); runner.DeleteClientBackup();
        Check(!ops.Calls.Contains("DeleteClientBackup") && ops.Calls.Contains("FinishRestore") && m.NoticeIsProblem && m.RestoreRecoveryProblem != null,
            "a blocked restore stops the client backup delete");
        // Once recovery succeeds, every action goes through again.
        ops.RecoverRestore = null; ops.Calls.Clear();
        Check(runner.UpdateNow(CancellationToken.None) && ops.Calls.IndexOf("FinishRestore") < ops.Calls.IndexOf("Apply"),
            "a finished restore lets the update proceed");
    }
    static LauncherModel Started(FakeLauncherOps ops, bool preAccepted = false, string restartNote = null) {
        var m = new LauncherModel(preAccepted);
        var r = new LauncherRunner(m, ops, Inline);
        r.Start(CancellationToken.None);
        return m;
    }
    static void LauncherStart() {
        // Order: lease, resume, status, check, apply. The lease covers all of it.
        var ops = new FakeLauncherOps { Checked = new UpdateStatus { State = UpdateState.Available, Message = "SoloStone 0.2.0 is available" }, Applied = new UpdateResult { Outcome = UpdateOutcome.Nothing, Message = "SoloStone is up to date." } };
        var m = new LauncherModel(); var runner = new LauncherRunner(m, ops, Inline);
        Check(!runner.Start(CancellationToken.None), "no restart without a swap");
        Check(ops.Calls.SequenceEqual(new[] { "Lease", "Resume", "FinishRestore", "Status", "Check", "SkippedVersion", "FinishRestore", "Status", "Unlease" }),
            "start resumes and checks recovery and updates under one lease: " + string.Join(",", ops.Calls));
        Check(ops.Calls.IndexOf("Resume") < ops.Calls.IndexOf("Status") && m.Phase == LauncherPhase.Ready && m.CanPlay, "the window is ready only after the update step");
        Check(m.Update == UpdateUi.Offered && m.CanOffer && !ops.Calls.Contains("Apply") && m.UpdateText == "SoloStone 0.2.0 is available", "a newer release is offered, nothing is downloaded");
        // Swapped: restart at once, after the lease is released, and nothing else runs.
        ops = new FakeLauncherOps { Checked = new UpdateStatus { State = UpdateState.Available }, Applied = new UpdateResult { Outcome = UpdateOutcome.Swapped, Version = "0.2.0", Message = "SoloStone 0.2.0 is installed. Restarting." } };
        m = new LauncherModel(); runner = new LauncherRunner(m, ops, Inline);
        Check(!runner.Start(CancellationToken.None) && m.CanOffer, "an available release waits for the player");
        Check(runner.UpdateNow(CancellationToken.None) && ops.AppliedAccepting == false, "Update now applies and asks for a restart");
        Check(ops.Calls.Last() == "Restart:leases=0" && ops.Calls.Count(c => c.StartsWith("Restart")) == 1, "restart happens once, after the lease was released");
        Check(!ops.Calls.Contains("Launch") && ops.Calls.IndexOf("Apply") < ops.Calls.LastIndexOf("Unlease") && ops.Calls.LastIndexOf("Status") < ops.Calls.IndexOf("Apply"), "no more work after a swap, and no launch");
        Check(m.Phase == LauncherPhase.Restarting && m.Update == UpdateUi.Swapped && !m.CanPlay, "the window shows the restart");
        // Warning on the new release.
        ops = new FakeLauncherOps { Checked = new UpdateStatus { State = UpdateState.Available },
            Applied = new UpdateResult { Outcome = UpdateOutcome.NeedsConfirmation, Version = "0.2.0", Message = "Latest client we tested with: 37.0.2. Your client: 37.0.0. SoloStone has not been tested with this exact client." } };
        m = new LauncherModel(); runner = new LauncherRunner(m, ops, Inline);
        Check(!runner.Start(CancellationToken.None) && m.CanOffer, "the offer comes first");
        Check(!runner.UpdateNow(CancellationToken.None) && m.Update == UpdateUi.NeedsConfirmation && m.CanConfirmUpdate && m.CanPlay && m.UpdateText.Contains("has not been tested"), "after Update now a warning on the new release waits for a click, play still works");
        ops.Applied = new UpdateResult { Outcome = UpdateOutcome.Swapped, Message = "installed" };
        Check(runner.ConfirmUpdate(CancellationToken.None) && ops.AppliedAccepting == true && ops.Calls.Last().StartsWith("Restart"), "confirming applies with the warning accepted and restarts");
        // Offer buttons: Later, Skip this version, a newer one, off.
        var avail = new UpdateStatus { State = UpdateState.Available, Latest = new LatestRelease { Version = "0.3.0" }, Message = "SoloStone 0.3.0 is available" };
        ops = new FakeLauncherOps { Checked = avail };
        m = Started(ops);
        Check(m.Update == UpdateUi.Offered && m.OfferedVersion == "0.3.0" && m.CanOffer && m.CanSkipVersion && m.CanPlay && !ops.Calls.Contains("Apply"), "offer: three buttons live, Play on, no apply");
        var snap = m.Snapshot(); Check(snap.CanUpdateNow && snap.CanLater && snap.CanSkipVersion && snap.OfferedVersion == "0.3.0" && snap.ToJson().Contains("canSkipVersion"), "the test hook sees the offer and its buttons");
        runner = new LauncherRunner(m, ops, Inline);
        runner.Later();
        Check(m.Update == UpdateUi.Declined && !m.CanOffer && m.CanPlay && m.Phase == LauncherPhase.Ready && !ops.Calls.Contains("Apply") && !ops.Calls.Any(c => c.StartsWith("SkipVersion")), "Later: nothing applied, nothing saved, Play on");
        m = Started(ops); Check(m.Update == UpdateUi.Offered, "Later asks again on the next start");
        ops.Calls.Clear(); runner = new LauncherRunner(m, ops, Inline);
        runner.SkipVersion();
        Check(ops.Skipped == "0.3.0" && m.Update == UpdateUi.Declined && !m.CanOffer && m.CanPlay && !ops.Calls.Contains("Apply") && ops.OpenLeases == 0, "Skip this version saves it and applies nothing");
        ops.Calls.Clear(); m = Started(ops);
        Check(m.Update == UpdateUi.Declined && !m.CanOffer && m.CanPlay && m.UpdateText.Contains("skipped") && !ops.Calls.Contains("Apply"), "the same version is not offered again");
        ops.Checked = new UpdateStatus { State = UpdateState.Available, Latest = new LatestRelease { Version = "0.3.1" }, Message = "SoloStone 0.3.1 is available" };
        m = Started(ops); Check(m.Update == UpdateUi.Offered && m.OfferedVersion == "0.3.1" && m.CanOffer, "a newer version is offered despite an older skip");
        ops.Checked = new UpdateStatus { State = UpdateState.Available, Latest = new LatestRelease { Version = "0.2.9" }, Message = "x" };
        m = Started(ops); Check(m.Update == UpdateUi.Declined, "a release older than the skipped one stays quiet");
        ops = new FakeLauncherOps { Checked = new UpdateStatus { State = UpdateState.Off, Message = "Update checks are off." }, Report = Report(updates: false) };
        m = Started(ops); Check(m.Update == UpdateUi.Off && !m.CanOffer && !ops.Calls.Contains("SkippedVersion") && !ops.Calls.Contains("Apply"), "updates off: no offer, no apply");
        ops = new FakeLauncherOps { Checked = avail, Applied = new UpdateResult { Outcome = UpdateOutcome.Swapped, Message = "installed" } };
        m = Started(ops); runner = new LauncherRunner(m, ops, Inline);
        Check(runner.UpdateNow(CancellationToken.None) && ops.Calls.Count(c => c == "Apply") == 1 && m.Update == UpdateUi.Swapped, "Update now still swaps and restarts");
        // Fix round: notice, cancel, race, newer release, failing save.
        ops = new FakeLauncherOps { Checked = avail, Applied = new UpdateResult { Outcome = UpdateOutcome.NeedsConfirmation, Version = "0.3.0", Message = "careful" } };
        m = Started(ops); runner = new LauncherRunner(m, ops, Inline);
        m.Busy("Installing the update…"); Check(m.Notice != "", "the form shows a busy notice");
        runner.UpdateNow(CancellationToken.None);
        Check(m.Notice == "" && m.Update == UpdateUi.NeedsConfirmation && m.Phase == LauncherPhase.Ready && ops.AppliedOffered == "0.3.0", "no stale 'Installing' notice, and the offered version is passed");
        ops = new FakeLauncherOps { Checked = avail };
        m = Started(ops); runner = new LauncherRunner(m, ops, Inline);
        var cancel = new CancellationTokenSource(); cancel.Cancel();
        m.Busy("Installing the update…");
        runner.UpdateNow(cancel.Token);
        Check(m.Update == UpdateUi.Skipped && m.CanPlay && m.Phase == LauncherPhase.Ready && m.Notice == "" && ops.OpenLeases == 0, "cancelling Update now ends it and Play is on");
        var applying = new LauncherModel(); applying.BeginStart(); applying.ApplyReport(Report()); applying.Ready(); applying.UpdateApplying();
        Check(applying.CanSkip && !applying.CanPlay, "while installing, Skip update is live");
        applying.UpdateCommitting();
        Check(applying.UpdateBusy && !applying.CanSkip && !applying.CanPlay, "at handoff, the progress bar stays but Skip update is gone");
        ops = new FakeLauncherOps { Checked = avail, LatestNow = "0.3.5" };
        m = Started(ops); runner = new LauncherRunner(m, ops, Inline);
        Check(!runner.UpdateNow(CancellationToken.None) && m.Update == UpdateUi.Offered && m.OfferedVersion == "0.3.5" && m.CanOffer && m.UpdateText.Contains("0.3.5"), "a newer release than the offered one is re-offered, not installed");
        ops = new FakeLauncherOps { Checked = avail, Skipped = "0.2.9", LatestNow = "0.2.9" };
        m = Started(ops); runner = new LauncherRunner(m, ops, Inline);
        Check(m.CanOffer && !runner.UpdateNow(CancellationToken.None) && m.Update == UpdateUi.Declined && !m.CanOffer && m.CanPlay, "refreshing the offer respects a saved skip");
        m = Started(ops = new FakeLauncherOps { Checked = avail }); runner = new LauncherRunner(m, ops, Inline);
        m.Busy("Saving your choice…"); runner.SkipVersion();
        Check(m.Phase == LauncherPhase.Ready && m.Notice == "" && m.Update == UpdateUi.Declined, "Skip this version settles the busy state");
        ops = new FakeLauncherOps { Checked = avail, SkipFails = new IOException("disk full") };
        m = Started(ops); runner = new LauncherRunner(m, ops, Inline);
        m.Busy("Saving your choice…"); runner.SkipVersion();
        Check(ops.Skipped == null && m.NoticeIsProblem && m.Phase == LauncherPhase.Ready && m.Update == UpdateUi.Offered && ops.OpenLeases == 0, "a failed save is reported, the offer stays");
        ops = new FakeLauncherOps { Checked = avail };
        m = Started(ops); runner = new LauncherRunner(m, ops, Inline); ops.LeaseFails = new IOException("busy");
        m.Busy("Saving your choice…"); runner.SkipVersion();
        Check(ops.Skipped == null && m.NoticeIsProblem && m.Phase == LauncherPhase.Ready && m.Update == UpdateUi.Offered, "a lease failure is reported, nothing saved");
        string settingsSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "launcher-source", "Program.cs")) + File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "launcher-source", "Gui", "WindowsOps.cs"));
        Check(!settingsSource.Contains("new Settings") && settingsSource.Contains("Settings.SaveChecks(o.Root") && settingsSource.Contains("Settings.SaveChecks(root, checkForUpdates)") && settingsSource.Contains("Settings.SaveChecks(root, on)"), "the CLI settings command, the wizard and the launcher switch all keep the skipped version");
        // Held, failed, off, not configured, up to date.
        foreach (var (state, ui) in new[] { (UpdateState.Held, UpdateUi.Held), (UpdateState.Failed, UpdateUi.Failed), (UpdateState.Off, UpdateUi.Off), (UpdateState.NotConfigured, UpdateUi.NotConfigured), (UpdateState.UpToDate, UpdateUi.UpToDate), (UpdateState.Busy, UpdateUi.Failed) }) {
            ops = new FakeLauncherOps { Checked = new UpdateStatus { State = state, Message = "message for " + state } };
            m = Started(ops);
            Check(m.Update == ui && m.CanPlay && m.Phase == LauncherPhase.Ready && !ops.Calls.Contains("Apply"), "update state " + state + " keeps Play on and applies nothing");
        }
        ops = new FakeLauncherOps { Checked = new UpdateStatus { State = UpdateState.Held, Message = "SoloStone 0.2.0 is on hold: it failed its first start." } };
        m = Started(ops); Check(m.UpdateText.Contains("on hold"), "a held update explains itself");
        ops = new FakeLauncherOps { Checked = new UpdateStatus { State = UpdateState.NotConfigured } , Report = Report(configured: false)};
        m = Started(ops); Check(m.UpdateText.Contains("not set up") && !m.CanSwitch && m.CanPlay, "not configured: plain words, switch disabled, play works");
        ops = new FakeLauncherOps { Checked = new UpdateStatus { State = UpdateState.Off }, Report = Report(updates: false) };
        m = Started(ops); Check(!m.UpdatesOn && m.CanSwitch, "updates off shows the switch off");
        // A failing request never blocks play.
        ops = new FakeLauncherOps { CheckFails = new IOException("offline") };
        m = Started(ops); Check(m.Update == UpdateUi.Failed && m.CanPlay && m.UpdateText == "Couldn't check for updates.", "a network failure keeps the current version playable");
        // Skip.
        ops = new FakeLauncherOps { Checked = new UpdateStatus { State = UpdateState.Available } };
        var skip = new CancellationTokenSource(); skip.Cancel();
        m = new LauncherModel(); new LauncherRunner(m, ops, Inline).Start(skip.Token);
        Check(m.Update == UpdateUi.Skipped && m.CanPlay && m.Phase == LauncherPhase.Ready && ops.OpenLeases == 0, "Skip ends the update step and play is available");
        var busy = new LauncherModel(); busy.BeginStart(); busy.ApplyReport(Report()); busy.UpdateChecking();
        Check(busy.CanSkip && !busy.CanPlay && !busy.CanRollback && !busy.CanUninstall && !busy.CanSwitch, "while updating only Skip is live");
        // Resume.
        ops = new FakeLauncherOps { Resumed = ResumeOutcome.Undone };
        m = Started(ops); Check(m.Notice.Contains("undone") && m.NoticeIsProblem && m.CanPlay, "an undone update is reported");
        // Not installed.
        ops = new FakeLauncherOps { Report = new StatusReport { Installed = false, InstallProblem = "SoloStone is not installed here." } };
        m = Started(ops); Check(m.Phase == LauncherPhase.NotInstalled && !ops.Calls.Contains("Check") && !m.CanPlay, "no install record: no update, no play");
    }
    static void LauncherButtons() {
        // Block.
        var ops = new FakeLauncherOps { Report = Report(BlockVerdict()) };
        var m = Started(ops);
        Check(!m.CanPlay && m.Kind == VerdictKind.Block && m.Headline.Contains("38") && m.Headline.Contains("37"), "Block disables Play and says why");
        Check(m.TestedLine.StartsWith("Latest client we tested with:") && m.YourLine.StartsWith("Your client:"), "both versions are always named");
        // Warning.
        ops = new FakeLauncherOps { Report = Report(WarningVerdict()) };
        m = Started(ops);
        Check(m.ShowWarning && !m.CanPlay, "Warning needs a click first");
        m.ConfirmWarning(true); Check(m.CanPlay, "after the click Play is on");
        var runner = new LauncherRunner(m, ops, Inline);
        Check(runner.Play(m.WarningConfirmed) == 0 && ops.AcceptedWarning == true && m.Phase == LauncherPhase.Closing, "Play passes the accepted warning to the launch");
        m = Started(new FakeLauncherOps { Report = Report(WarningVerdict()) }, preAccepted: true); Check(m.CanPlay, "--accept-warning pre-ticks the box");
        m = Started(new FakeLauncherOps { Report = Report(AllowVerdict()) }, preAccepted: true); Check(!m.WarningConfirmed, "an Allow client never holds a stale tick");
        // Play and all network finished.
        ops = new FakeLauncherOps { Checked = new UpdateStatus { State = UpdateState.Available }, Applied = new UpdateResult { Outcome = UpdateOutcome.Nothing, Message = "" } };
        m = new LauncherModel(); runner = new LauncherRunner(m, ops, Inline); runner.Start(CancellationToken.None); runner.UpdateNow(CancellationToken.None);
        Check(ops.Calls.Contains("Apply") && ops.Calls.Contains("Check"), "the update calls ran before Play");
        int before = ops.Calls.Count; runner.Play(false);
        Check(ops.Calls.Skip(before).SequenceEqual(new[] { "Lease", "FinishRestore", "Launch", "Unlease" })
            && ops.Calls.IndexOf("Launch") > ops.Calls.LastIndexOf("Apply") && ops.Calls.IndexOf("Launch") > ops.Calls.LastIndexOf("Check"), "update finishes before Play, which recovers and launches under the same lease");
        var starting = new LauncherModel(); starting.BeginStart();
        Throws<InvalidOperationException>(() => new LauncherRunner(starting, new FakeLauncherOps(), Inline).Play(false), "Play before the start finished");
        // Launch failures.
        ops = new FakeLauncherOps { LaunchFails = new FirewallRulesException("SoloStone firewall protection is incomplete. Run SoloStone firewall --apply.") };
        m = Started(ops); runner = new LauncherRunner(m, ops, Inline);
        Check(runner.Play(false) == 1 && m.Phase == LauncherPhase.Ready && m.NoticeIsProblem && m.FirewallProblem && m.CanFixFirewall && m.CanPlay, "a firewall refusal offers the fix");
        runner.RepairFirewall(); Check(!m.FirewallProblem && !m.CanFixFirewall && ops.Calls.Contains("RepairFirewall"), "fixing the firewall clears it");
        ops.LaunchFails = new InvalidOperationException("Windows Firewall must be enabled for all network profiles.");
        Check(runner.Play(false) == 1 && !m.CanFixFirewall, "a policy problem cannot be fixed by reapplying local rules");
        ops.FirewallFails = new FirewallCancelledException(); runner.RepairFirewall(); Check(m.NoticeIsProblem && m.Notice.Contains("cancelled"), "a cancelled prompt is reported");
        ops = new FakeLauncherOps { LaunchFails = new InvalidOperationException("SoloStone 0.2.0 failed its first start, so 0.1.0 was restored. Start SoloStone again.") };
        m = Started(ops); runner = new LauncherRunner(m, ops, Inline); runner.Play(false);
        Check(m.Phase == LauncherPhase.Ready && m.Notice.Contains("restored") && m.NoticeIsProblem && !m.FirewallProblem, "a restored release is reported and the window stays");
        ops = new FakeLauncherOps { LaunchCode = 0 }; m = Started(ops); runner = new LauncherRunner(m, ops, Inline);
        runner.Play(false); Check(m.Phase == LauncherPhase.Closing && m.ExitCode == 0, "the launcher closes with the game");
        ops = new FakeLauncherOps { LaunchCode = 3 }; m = Started(ops); runner = new LauncherRunner(m, ops, Inline);
        runner.Play(false); Check(m.Phase == LauncherPhase.Ready && m.NoticeIsProblem, "an odd exit code is reported, not hidden");
        // Rollback outcomes.
        ops = new FakeLauncherOps { Report = Report(previous: "0.0.9") };
        m = Started(ops); runner = new LauncherRunner(m, ops, Inline);
        Check(m.CanRollback, "Roll back is offered when a previous version exists");
        // A failed first start restored the previous release: this process's files changed, so Play must not stay enabled.
        { var restored = new FakeLauncherOps { LaunchFails = new UpdateRestoredException("SoloStone 2.0.0 failed its first start, so 1.0.0 was restored.") };
          var rm = new LauncherModel(); var rr = new LauncherRunner(rm, restored, a => a()); rr.Start(CancellationToken.None);
          rr.Play(false);
          Check(restored.Calls.Last() == "Restart:leases=0" && rm.Phase == LauncherPhase.Restarting && !rm.CanPlay, "an automatic restore restarts instead of leaving Play enabled"); }
        ops.RolledBack = new RollbackResult { Outcome = RollbackOutcome.Done, Version = "0.0.9", Message = "SoloStone 0.0.9 is restored. Restart the launcher." };
        runner.RollBack(); Check(ops.Calls.Last().StartsWith("Restart:leases=0") && m.Phase == LauncherPhase.Restarting, "a rollback restarts from the app folder");
        foreach (var outcome in new[] { RollbackOutcome.NoPrevious, RollbackOutcome.NotIdle }) {
            ops = new FakeLauncherOps { Report = Report(previous: "0.0.9"), RolledBack = new RollbackResult { Outcome = outcome, Message = "no " + outcome } };
            m = Started(ops); runner = new LauncherRunner(m, ops, Inline); runner.RollBack();
            Check(m.Notice == "no " + outcome && m.NoticeIsProblem && m.Phase == LauncherPhase.Ready && !ops.Calls.Any(c => c.StartsWith("Restart")), "rollback " + outcome + " explains and stays");
        }
        ops = new FakeLauncherOps { Report = Report(previous: "0.0.9"),
            RolledBack = new RollbackResult { Outcome = RollbackOutcome.SaveSchemaTooNew,
                Backup = new SaveBackupInfo { Id = "20261106T010203000Z-0.1.0", Utc = "2026-11-06T01:02:03.0000000Z" },
                Message = "SoloStone 0.0.9 cannot read your current saves. Restoring this backup replaces your current progress." } };
        ops.Report.RetainedBackupIds = new[] { ops.RolledBack.BackupId };
        m = Started(ops); runner = new LauncherRunner(m, ops, Inline); runner.RollBack();
        Check(m.CanRestoreBackup && m.BackupId != null && m.Notice.Contains("replaces your current progress"), "a save problem offers the backup and states the loss");
        runner.BackupSaves();
        Check(m.CanRestoreBackup && m.Notice.Contains("backed up") && m.RollbackRestoreConfirmation.Contains(m.BackupId)
            && m.RollbackRestoreConfirmation.Contains("2026-11-06 01:02:03.000 UTC")
            && !m.RollbackRestoreConfirmation.Contains(ops.BackupedUp.BackupId), "rollback confirmation names its own backup after a manual backup");
        m.Info("Restore cancelled.");
        Check(m.RollbackRestoreConfirmation.Contains(ops.RolledBack.Message), "a cancelled picker keeps the rollback warning");
        runner.RestoreBackup(m.BackupId, rollback: true);
        Check(!m.CanRestoreBackup && m.Notice.Contains("Your saves were restored") && ops.Calls.Contains("RestoreRollbackBackup:" + ops.RolledBack.BackupId), "rollback recovery restores the offered backup and clears its prompt");
        runner.RollBack();
        ops.Report.RetainedBackupIds = new[] { ops.BackupedUp.BackupId };
        runner.BackupSaves();
        Check(!m.OffersBackup && m.RollbackRestoreConfirmation == null, "pruning clears the rollback offer");
        // Back up saves: an on-demand, read-only copy, reported with its folder.
        ops = new FakeLauncherOps(); m = Started(ops); runner = new LauncherRunner(m, ops, Inline);
        Check(!m.HasSaveBackups && m.CanRestoreSaves && m.Snapshot().ToJson().Contains("\"canRestoreSaves\":true"), "Restore saves works with zero internal backups: the player picks a .zip or profile file");
        Check(m.CanBackupSaves && m.Snapshot().ToJson().Contains("\"canBackupSaves\":true"), "Back up saves is live on a settled install");
        m.Busy("Backing up your saves…"); Check(!m.CanBackupSaves, "Back up saves waits while the launcher is busy");
        runner.BackupSaves();
        Check(ops.Calls.Contains("BackupSaves") && ops.Calls.LastIndexOf("Status") > ops.Calls.IndexOf("BackupSaves") && ops.OpenLeases == 0
            && !m.NoticeIsProblem && m.Notice.Contains("backed up to") && m.Notice.Contains("20261217T120000000Z-0.1.0")
            && m.Snapshot().Backups.Contains("20261217T120000000Z-0.1.0") && m.Phase == LauncherPhase.Ready && m.CanBackupSaves,
            "a finished backup says where it went and the restore list gains it at once");
        Check(m.CanRestoreSaves && !m.CanRestoreBackup && m.Snapshot().ToJson().Contains("\"canRestoreSaves\":true"),
            "manual restore is available immediately, independent of rollback recovery");
        string older = "20261216T120000000Z-0.1.0";
        ops.Report.Backups = new[] { ops.BackupedUp.BackupId, older };
        m.Busy(Texts.RestoringSaves);
        Check(m.HasSaveBackups && !m.CanRestoreSaves, "restore is disabled while work is in progress");
        runner.RestoreBackup(older);
        Check(m.CanRestoreSaves && m.Notice.Contains(older) && ops.Calls.LastIndexOf("RestoreBackup:" + older) < ops.Calls.LastIndexOf("Status")
            && m.Snapshot().Backups.Contains(older) && ops.OpenLeases == 0, "restoring the selected ID refreshes availability and reports success");
        ops.RestoreFails = new InvalidOperationException(ClientPolicy.GameRunning);
        ops.Report = Report();
        ops.Report.Verdict.RetryRunning = true;
        ops.Report.Backups = new[] { older };
        m.Busy(Texts.RestoringSaves); runner.RestoreBackup(older);
        Check(m.Notice == ClientPolicy.GameRunning && m.NoticeIsProblem && m.HasSaveBackups && m.Idle,
            "running-game refusal refreshes availability and reports the problem; the engine refuses the file itself");
        ops.Report.Verdict.RetryRunning = false;
        ops.Report.Backups = Array.Empty<string>();
        ops.RestoreFails = new InvalidOperationException(Texts.NoSaveBackups);
        m.Busy(Texts.RestoringSaves); runner.RestoreBackup(older);
        Check(m.Notice == Texts.NoSaveBackups && m.NoticeIsProblem && !m.HasSaveBackups && m.Idle,
            "a vanished backup refreshes the list and reports refusal");
        ops.RestoreFails = new IOException("restore failed after moving saves");
        ops.RecoverRestore = () => throw new IOException("save directory is locked");
        m.Busy(Texts.RestoringSaves); runner.RestoreBackup(older);
        Check(!m.CanPlay && m.ShouldRetryStatus && m.Notice.Contains("recovery is blocked"), "failed post-restore recovery blocks Play");
        Check(runner.Play(false) == 1 && !ops.Calls.Contains("Launch") && !m.CanPlay, "Play retries recovery under lease and refuses to launch on failure");
        ops.RecoverRestore = null;
        m.ApplyReport(runner.RefreshStatus());
        Check(m.CanPlay && m.RestoreRecoveryProblem == null, "leased status refresh re-enables Play after recovery");
        ops.RecoverRestore = () => throw new IOException("new interrupted restore");
        Check(runner.Play(false) == 1 && !ops.Calls.Contains("Launch") && !m.CanPlay, "Play checks for a newly interrupted restore after status");
        ops.RecoverRestore = null;
        m.ApplyReport(runner.RefreshStatus());
        ops.BackupFails = new InvalidOperationException("Hearthstone is running. Quit it, then try again.");
        m.Busy("Backing up your saves…"); runner.BackupSaves();
        Check(m.NoticeIsProblem && m.Notice.Contains("Hearthstone is running") && m.Phase == LauncherPhase.Ready && m.CanBackupSaves && ops.OpenLeases == 0,
            "a refused backup explains why and leaves the window usable");
        // Portable Save-As / Open-File: the player picks where the backup goes and which file comes back.
        ops.BackupFails = null; ops.RestoreFails = null; ops.RecoverRestore = null;
        string zip = @"C:\Games\SoloStone-saves-2026-12-19.zip", profile = @"C:\Games\profile.xml";
        runner.BackupSavesToFile(zip);
        Check(ops.Calls.Contains("BackupSavesToFile:" + zip) && ops.Calls.LastIndexOf("Status") > ops.Calls.IndexOf("BackupSavesToFile:" + zip)
            && ops.OpenLeases == 0 && !m.NoticeIsProblem && m.Notice.Contains("backed up to") && m.Phase == LauncherPhase.Ready,
            "Save-As writes the portable zip to the picked file and reports success");
        runner.RestoreSavesFromFile(profile);
        Check(ops.Calls.Contains("RestoreSavesFromFile:" + profile) && ops.OpenLeases == 0 && !m.NoticeIsProblem && m.Notice.Contains("restored from"),
            "Open-File restores from the picked .zip or profile and reports success");
        Check(Texts.RestoreFileWarning(zip) == Texts.RestoreWarning && Texts.RestoreFileWarning(profile) == Texts.RestoreProfileWarning,
            "the restore warning names its source: a zip replaces saves and settings, a profile only saves");
        Check(Texts.DefaultBackupFileName().StartsWith("SoloStone-saves-", StringComparison.Ordinal)
            && Texts.DefaultBackupFileName().EndsWith(".zip", StringComparison.Ordinal) && Texts.BackUpSaves == "Back up saves…",
            "the Save-As dialog suggests a dated zip file name");
        // The switch.
        ops = new FakeLauncherOps(); m = Started(ops); runner = new LauncherRunner(m, ops, Inline);
        runner.SetUpdates(false); Check(ops.Calls.Contains("SaveUpdatesSetting:False") && !m.UpdatesOn && m.Update == UpdateUi.Off, "the switch saves and shows off");
        // The state is readable as JSON for the live driver.
        var json = m.Snapshot().ToJson(); Check(json.Contains("\"window\":\"launcher\"") && json.Contains("\"canPlay\""), "launcher state reads as JSON");
    }
    static void GuiWording() {
        // Plain words for the player: no build-process vocabulary in anything the windows say.
        string[] jargon = { "payload", "manifest", " sha", "hash", "json", "token", "journal", "stderr", "exception", "ed25519", "minisign", "bouncy" };
        var texts = typeof(Texts).GetFields().Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue())
            .Concat(new[] { Texts.ReviewBody(@"C:\Hearthstone", @"C:\copy", true), Texts.ReviewBody(@"C:\Hearthstone", @"C:\copy", false), Texts.TestedLine("37.0.0"), Texts.YourLine(null), Texts.SoloStoneLine(null), Texts.SpaceLine(1L << 30, 5L << 30) })
            .Concat(WizardModel.RowTexts).ToList();
        foreach (string text in texts) foreach (string word in jargon) Check(!text.ToLowerInvariant().Contains(word), "no jargon '" + word + "' in: " + text.Substring(0, Math.Min(50, text.Length)));
        Check(Texts.TestedLine("37.0.0") == "Latest client we tested with: 37.0.0" && Texts.YourLine("37.0.0") == "Your client: 37.0.0", "step 2 wording is fixed");
        var warning = WarningVerdict();
        Check(Texts.Detail(warning) == "SoloStone has not been tested with this Hearthstone version." && Texts.Headline(warning).Contains("not been tested"), "detail leaves out the two version lines");
        Check(Texts.Detail(null) == "" && Texts.Headline(ClientPolicy.Blocked("Missing file.")).Contains("Missing file"), "headlines");
        // Restore replaces both trees, so the warning must say so (restore replaces saves and BepInEx settings alike).
        Check(Texts.RestoreWarning.Contains("saves and SoloStone settings") && Texts.RestoreWarning.Contains("replaced saves and settings"),
            "the restore warning names saves and settings");
        Check(Texts.YourLine("") == "Your client: unknown", "unknown client is said plainly");
        var busy = ClientPolicy.Blocked(ClientPolicy.GameRunning);
        Check(Texts.Headline(busy).Contains("Hearthstone") && Texts.Headline(busy).Contains("Quit"), "running game headline names it");
        Check(Texts.Headline(ClientPolicy.Blocked(ClientPolicy.AgentRunning)).Contains("still closing") && ClientPolicy.IsRunningFailure(ClientPolicy.AgentRunning), "the lingering updater says to wait, and the windows retry");
        // #492: an unrelated Agent.exe must not read as Battle.net's updater, and the window names what it waits for.
        string host = Source("WindowsHost.cs");
        int idleStart = host.IndexOf("internal static string[] IdleFailures(", StringComparison.Ordinal);
        string idleGate = idleStart < 0 ? "" : host.Substring(idleStart, host.IndexOf("static string BlockingProcess(", StringComparison.Ordinal) - idleStart);
        Check(idleGate.Contains("BlockingProcess(\"Battle.net\",ClientPolicy.IsBattleNetClientPath") && idleGate.Contains("else")
            && idleGate.Contains("BlockingProcess(\"Agent\",ClientPolicy.IsBattleNetAgentPath"), "the updater is named only when Battle.net itself is closed, and only Blizzard's own executables count");
        Check(host.Contains("static string BlockingProcess(string name,Func<string,bool> isBattleNet,Func<string,string> message)")
            && host.Contains("if(path!=null && !isBattleNet(path)) continue;")
            && host.Contains("QueryFullProcessImageName") && host.Contains("if(path==null) return ClientPolicy.UnidentifiedProcess(name,process.Id)") && host.Contains("return message(path);"), "IdleFailures asks each same-named process for its executable path and fails safe when it cannot be read");
        Check(Texts.VerdictColor(VerdictKind.Block) == VerdictTone.Block && Texts.VerdictColor(VerdictKind.Warning) == VerdictTone.Warning && Texts.VerdictColor(VerdictKind.Allow) == VerdictTone.Neutral, "verdict colours");
        Check(Texts.TestedLine(Texts.Version("37.0.0", "254477")).EndsWith("37.0.0.254477") && Texts.YourLine(Texts.Version("37.0.0", "255790")).EndsWith("37.0.0.255790"), "versions include available builds");
        var allowed = new Verdict { KindName="Allow", TestedBuild="254477", FoundBuild="255790" };
        Check(Texts.Detail(allowed).Contains("build differs"), "different allowed build is noted");
        Check(Texts.FanNotice == "Unofficial fan project, not affiliated with Blizzard. Offline only; use at your own risk.", "fan notice wording");
        string wizardSource = Source("Gui/WizardForm.cs"), launcherSource = Source("Gui/LauncherForm.cs");
        Check(wizardSource.Contains("legal, fanNotice") && wizardSource.Contains("fanNotice.SetText(Texts.FanNotice)"), "step 1 shows fan notice after fine print");
        Check(launcherSource.Contains("uninstallButtons, fanNotice") && launcherSource.Contains("fanNotice.SetText(Texts.FanNotice)") && !launcherSource.Contains("launcher.close"), "launcher shows fan notice and no Close button");
        Check(Texts.ProjectUrl == "https://github.com/KeyStarr/SoloStone" && Texts.ProjectLinkText == "GitHub"
            && Texts.FreeNotice == "SoloStone is a free, community-driven project (GitHub). It will never cost money or ask for payment — if someone sold this to you, you were scammed.",
            "launcher anti-scam notice and official project link");
        Check(Texts.FreeNoticePrefix.Length == Texts.FreeNotice.IndexOf("GitHub", StringComparison.Ordinal)
            && Texts.FreeNotice.Substring(Texts.FreeNoticePrefix.Length, Texts.ProjectLinkText.Length) == "GitHub"
            && launcherSource.Contains("LinkArea = new LinkArea(Texts.FreeNoticePrefix.Length, Texts.ProjectLinkText.Length)"),
            "only GitHub is inside the footer link bounds");
        Check(launcherSource.Contains("Name = \"launcher.free-notice\", Text = Texts.FreeNotice, Dock = DockStyle.Bottom")
            && launcherSource.Contains("Controls.Add(footer); Controls.Add(freeNotice); Controls.Add(header);")
            && launcherSource.Contains("freeNotice.LinkClicked +=") && launcherSource.Contains("ProcessStartInfo(Texts.ProjectUrl)"),
            "anti-scam link stays docked to the launcher window across status changes");
        // Card names and English text ship in the card data file, so the first step must not say that nothing from Blizzard comes along.
        string how = (Texts.HowBody + Texts.LegalLine).ToLowerInvariant();
        Check(!how.Contains("nothing from blizzard") && how.Contains("card names") && how.Contains("names and text") && how.Contains("no hearthstone program files, art or sound") && how.Contains("notice"), "step 1 says what ships from the game");
        Check(!how.Contains("approved") && !how.Contains("legal") && !how.Contains("licensed"), "and makes no legal claim");
        Check(Messages.Friendly(new UnauthorizedAccessException()).Contains("denied") && Messages.Friendly(new IOException()).Contains("Battle.net") && Messages.Friendly(new OperationCanceledException()).StartsWith("Stopped"), "plain messages for system errors");
        Check(new FirewallCancelledException() is InvalidOperationException && new FirewallCancelledException().Message.Contains("cancelled"), "the cancelled prompt is its own error but still an invalid operation");
        // Uninstall removes the rules first, so a refused or timed-out first prompt has removed nothing. Several
        // batches (#236) mean an earlier prompt may already have removed its share; Inno's exit-6 line stays honest
        // about that, and says may: a batch whose rules were already absent still exits zero.
        string iss = Source("SoloStone.iss");
        Check(new FirewallCancelledException(true).Message == FirewallCancelledException.RemovingText && Source("Program.cs").Contains("e is FirewallCancelledException?6:")
            && iss.Contains("(Code = 6)") && iss.Contains("Permission wasn''t given.") && iss.Contains("may already have been removed") && !iss.Contains("were already removed") && !iss.Contains("unused sibling"), "a refused uninstall prompt keeps its facts straight");
    }
}
