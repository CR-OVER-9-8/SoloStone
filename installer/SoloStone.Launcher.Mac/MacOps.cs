using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace SoloStone
{
    public sealed class TargetResult { public string Problem, Target; public long Required, Free; }

    public sealed class MacStatus
    {
        public InstallRecord Record;
        public Verdict Verdict;
        public ClientBackupInfo ClientBackup;
        public SaveBackupInfo[] SaveBackups = Array.Empty<SaveBackupInfo>();
        public bool UpdatesConfigured;
        public bool CheckForUpdates;
        public string SyncedVersion;
        public string RecoveryNote;
        public string Error;
        // True when a Record of null does not mean "not installed": an interrupted transaction or a copy that recovery
        // could not finish yet. Setup must stay closed until recovery has run.
        public bool RecoveryBlocked;

        // The window's one rule for a missing record: setup is offered only when nothing waits on recovery.
        public bool SetupOffered => Record == null && !RecoveryBlocked && Verdict?.RetryRunning != true;
        public bool CanBackupSaves => Record != null && !RecoveryBlocked && Error == null && Verdict?.RetryRunning != true;
        public bool CanRestoreSaves => CanBackupSaves;
    }

    // macOS uses the shared save operations and manifest check. Client swaps use the .dmg installer.
    sealed class MacUpdateHost : IUpdateHost
    {
        readonly Func<string[]> idleFailures;
        public MacUpdateHost(string saveRoot = null, Func<string[]> idleFailures = null)
        {
            SaveRoot = saveRoot ?? MacHost.SaveRoot;
            this.idleFailures = idleFailures ?? MacHost.IdleFailures;
        }
        public string SaveRoot { get; }
        public string IdleProblem()
        {
            string[] idle = idleFailures();
            return idle.Length > 0 ? string.Join(" ", idle) : null;
        }
        public Verdict CheckStaged(string stagedApp, string root, string source = null, bool prepared = false) =>
            throw new NotSupportedException("In-place app swap is handled via the macOS .dmg installer.");
        public IEnumerable<string> RegisteredFolders() => new string[0];
        public bool RunningFrom(string folder) => false;
        public void HandOffSwap(string stagedApp, string version, string source = null, bool acceptWarning = false) =>
            throw new NotSupportedException("In-place app swap is handled via the macOS .dmg installer.");
        public void HandOffUndo(string helperFolder) =>
            throw new NotSupportedException("In-place undo is not used on macOS.");
    }

    // macOS launcher backend used by both the Avalonia UI and CLI commands.
    public sealed class MacLauncherBackend
    {
        public string Root { get; }
        public string BundleDir { get; }
        public IBindingCheck Bindings { get; }

        public MacLauncherBackend(string root = null, string bundleDir = null, IBindingCheck bindings = null)
        {
            // One spelling per folder. Safety.Canonical drops a trailing separator, which Path.GetFullPath keeps: the
            // lease is keyed by the root's text, so two spellings used to open two leases on the same folder.
            Root = Safety.Canonical(string.IsNullOrWhiteSpace(root) ? MacHost.DefaultRoot : Path.GetFullPath(root));
            BundleDir = string.IsNullOrWhiteSpace(bundleDir) ? MacHost.BundlePayloadDir : CanonicalFolder(bundleDir);
            Bindings = bindings ?? new ReleaseBindingCheck();
        }

        // The payload folder is only ever joined with file names, so a path Safety.Canonical refuses keeps its full spelling.
        static string CanonicalFolder(string path)
        {
            path = Path.GetFullPath(path);
            try { return Safety.Canonical(path); }
            catch (InvalidOperationException) { return path; }
        }

        public bool IsInstalled => File.Exists(Path.Combine(Root, "install.json"));

        public string DefaultClientTarget => MacHost.DefaultClientTarget(Root);

        public string[] FindClients() => MacHost.FindClients();

        public IDisposable AcquireLease(string busyMessage = null)
        {
            Directory.CreateDirectory(Root);
            return Lease.Open(Root, busyMessage);
        }

        internal Func<string[]> IdleFailures { get; set; } = MacHost.IdleFailures;
        internal string SaveRoot { get; set; } = MacHost.SaveRoot;

        UpdateEngine Engine() => new UpdateEngine(Root, new MacUpdateHost(SaveRoot, IdleFailures))
        {
            MaxSaveSchema = ReleaseInfo.TryRead(BundleDir)?.SaveSchema
        };

        internal string PrepareSavesFolder()
        {
            using (AcquireLease())
            {
                if (Engine().RestorePending)
                    throw new InvalidOperationException("Finish recovering your saves before opening the saves folder.");
                Directory.CreateDirectory(SaveRoot);
                return SaveRoot;
            }
        }

        string RecoverInstall()
        {
            if (IsInstalled) Engine().FinishRestore();
            return MacInstaller.Recover(Root);
        }

        void RequireIdle()
        {
            var failures = IdleFailures();
            if (failures.Length != 0) throw new InvalidOperationException(string.Join(" ", failures));
        }

        public string Recover()
        {
            using (AcquireLease())
            {
                RequireIdle();
                return RecoverInstall();
            }
        }

        public Verdict CheckSourceClient(string folder)
        {
            string normalized = MacHost.NormalizeClientFolder(folder);
            if (string.IsNullOrWhiteSpace(normalized) || !Directory.Exists(normalized))
                return ClientPolicy.Blocked("That folder does not exist.");
            string[] idle = MacHost.IdleFailures();
            var facts = ClientFacts.Read(normalized);
            var manifest = new ManifestStore(Root, UpdateConfig.Compiled()).Current();
            var verdict = ClientGate.Evaluate(facts, TestedClient.Compiled(), manifest, Bindings, idle);
            if (verdict.Kind != VerdictKind.Block)
            {
                string completeProblem = MacHost.SourceCompletenessProblem(normalized);
                if (completeProblem != null) return ClientPolicy.Blocked(completeProblem);
                string idProblem = ClientIdentity.SourceProblem(normalized);
                if (idProblem != null) return ClientPolicy.Blocked(idProblem);
            }
            return verdict;
        }

        public TargetResult CheckTarget(string target, string source) =>
            MacInstaller.CheckTarget(target, Root, MacHost.NormalizeClientFolder(source));

        public InstallRecord Setup(string source, string target, bool acceptedWarning, Action<int, string, long, long> progress, CancellationToken cancel)
        {
            using (AcquireLease("Another SoloStone window or operation is already running."))
            {
                RequireIdle();
                MacInstaller.Recover(Root);
                return MacInstaller.Setup(Root, source, target, acceptedWarning, BundleDir, progress, cancel);
            }
        }

        public MacStatus LoadStatus(bool syncPayload = true)
        {
            var config = UpdateConfig.Compiled();
            var status = new MacStatus
            {
                UpdatesConfigured = config.Configured,
                CheckForUpdates = false,
            };

            // The lease and the settings read are inside the check, so any failure they raise is a status,
            // never an escape: the window always clears its busy state and shows what happened, and a damaged
            // or linked settings.json blocks setup instead of throwing.
            IDisposable lease = null;
            try
            {
                lease = AcquireLease();
                using (lease)
                {
                    status.CheckForUpdates = Settings.Load(Root).CheckForUpdates;
                    bool hasPending = MacTransaction.HasPending(Root);
                    var failures = IdleFailures();
                    if (failures.Length != 0)
                    {
                        // After an interrupted transaction the record's copy can be moved aside for the moment, so the record
                        // is read best-effort: a copy that is missing must not hide that the game is running and recovery waits.
                        if (IsInstalled) { try { status.Record = InstallRecord.Load(Root); } catch { } }
                        status.RecoveryBlocked = hasPending || IsInstalled;
                        status.Error = string.Join(" ", failures);
                        status.Verdict = ClientPolicy.Blocked(status.Error);
                        status.Verdict.RetryRunning = true;
                        return status;
                    }
                    status.RecoveryNote = RecoverInstall();
                    if (!IsInstalled) return status;
                    if (syncPayload)
                        status.SyncedVersion = MacInstaller.SyncBundledPayloadIfNeeded(Root, BundleDir);
                    status.Record = InstallRecord.Load(Root);
                    status.Verdict = MacInstaller.EvaluateInstalled(status.Record, Bindings, IdleFailures);
                    status.ClientBackup = MacInstaller.ClientBackupStatus(Root);
                    status.SaveBackups = Engine().ListSaveBackups();
                    return status;
                }
            }
            catch (Exception ex)
            {
                status.CheckForUpdates = false;
                status.Error = ex.Message;
                // Any unexpected status failure blocks setup: an unknown state must never read as "not set up".
                status.RecoveryBlocked = true;
                if (lease == null && ex is InvalidOperationException)
                {
                    // Another window or operation holds the lease. It ends by itself, so the window keeps asking.
                    status.Verdict = ClientPolicy.Blocked(status.Error);
                    status.Verdict.RetryRunning = true;
                }
                // Every other failure needs a person, not a retry loop, so the status carries the error and no verdict.
                return status;
            }
        }

        public UpdateStatus CheckUpdates(CancellationToken cancel)
        {
            var config = UpdateConfig.Compiled();
            var engine = Engine();
            var service = new UpdateService(Root, config, new WebHttp(), engine);
            var result = service.Check(cancel);
            if (result.State == UpdateState.Available && result.Latest != null)
            {
                string skipped = Settings.Load(Root).SkippedVersion;
                if (SemVer.Valid(skipped) && !SemVer.Newer(result.Latest.Version, skipped))
                {
                    result.State = UpdateState.UpToDate;
                    result.Message = "SoloStone " + result.Latest.Version + " is available, but you skipped it.";
                }
            }
            return result;
        }

        public string ReleasePageUrl(string version)
        {
            var config = UpdateConfig.Compiled();
            if (!config.Configured || string.IsNullOrWhiteSpace(config.Repo)) return null;
            if (!string.IsNullOrWhiteSpace(version) && SemVer.Valid(version))
                return "https://github.com/" + config.Repo + "/releases/tag/v" + version;
            return "https://github.com/" + config.Repo + "/releases";
        }

        public void SetCheckForUpdates(bool on) => Settings.SaveChecks(Root, on);

        public void SkipUpdateVersion(string version)
        {
            if (SemVer.Valid(version)) Settings.SaveSkipped(Root, version);
        }

        public ClientUpgradePlan PlanClientUpgrade(string source) =>
            MacInstaller.PlanClientUpgrade(Root, source, Bindings);

        public ClientUpgradeResult UpgradeClient(string source, bool acceptWarning, bool allowNoRollback, Action<string> progress, CancellationToken cancel)
        {
            using (AcquireLease("Another SoloStone window or operation is already running."))
            {
                RequireIdle();
                RecoverInstall();
                return MacInstaller.UpgradeClient(Root, source, acceptWarning, allowNoRollback, BundleDir, progress, cancel, Bindings);
            }
        }

        public ClientRollbackResult RollbackClient()
        {
            using (AcquireLease("Another SoloStone window or operation is already running."))
            {
                RequireIdle();
                RecoverInstall();
                return MacInstaller.RollbackClient(Root, BundleDir);
            }
        }

        public long DeleteClientBackup()
        {
            using (AcquireLease("Another SoloStone window or operation is already running."))
            {
                RequireIdle();
                RecoverInstall();
                return MacInstaller.DeleteClientBackup(Root);
            }
        }

        public BackupResult BackupSaves()
        {
            using (AcquireLease("Another SoloStone window or operation is already running."))
            {
                RequireIdle();
                RecoverInstall();
                return Engine().BackupSaves(InstallRecord.Load(Root));
            }
        }

        public BackupResult BackupSavesToFile(string path)
        {
            using (AcquireLease("Another SoloStone window or operation is already running."))
            {
                RequireIdle();
                RecoverInstall();
                return Engine().BackupSavesToFile(InstallRecord.Load(Root), path);
            }
        }

        public RestoreResult RestoreSavesFromFile(string path)
        {
            using (AcquireLease("Another SoloStone window or operation is already running."))
            {
                RequireIdle();
                RecoverInstall();
                return Engine().RestoreSavesFromFile(path);
            }
        }

        public RestoreResult RestoreBackup(string id)
        {
            using (AcquireLease("Another SoloStone window or operation is already running."))
            {
                RequireIdle();
                RecoverInstall();
                return Engine().RestoreBackup(id);
            }
        }

        public int Launch(bool acceptWarning, Action<string> progress)
        {
            using (AcquireLease("SoloStone is already running."))
            {
                RequireIdle();
                RecoverInstall();
                MacInstaller.SyncBundledPayloadIfNeeded(Root, BundleDir);
                return MacInstaller.Launch(Root, acceptWarning, progress);
            }
        }

        public void Uninstall(bool deleteSaves)
        {
            using (AcquireLease("Another SoloStone window or operation is already running."))
            {
                RequireIdle();
                var engine = Engine();
                if (engine.RestorePending) engine.FinishRestore();
                MacInstaller.Recover(Root);
                MacInstaller.Uninstall(Root, deleteSaves);
            }
        }
    }
}
