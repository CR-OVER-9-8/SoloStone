using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace SoloStone
{
    public static class MacInstaller
    {
        public static Payload LoadBundledPayload(string bundleDir)
        {
            string path = Path.Combine(bundleDir, "payload.json");
            if (!File.Exists(path))
                throw new InvalidOperationException("SoloStone app bundle is missing payload.json (" + path + "). Rebuild the macOS app.");
            var payload = Json.Read<Payload>(path);
            payload.Verify(bundleDir);
            return payload;
        }

        public static string ReadReleaseVersion(string bundleDir)
        {
            string versionFile = Path.Combine(bundleDir, "VERSION.txt");
            if (File.Exists(versionFile)) return File.ReadAllText(versionFile).Trim();
            return typeof(MacInstaller).Assembly.GetName().Version?.ToString(3) ?? "0.5.0";
        }

        // The strict read: a bundle without VERSION.txt cannot say what release it is, and is never accepted
        // where it would replace a payload (compatibility checks, rollback). Unlike ReadReleaseVersion there is
        // no assembly fallback to hide a broken bundle behind.
        public static string BundledVersion(string bundleDir)
        {
            string versionFile = Path.Combine(bundleDir ?? "", "VERSION.txt");
            if (!File.Exists(versionFile))
                throw new InvalidOperationException("The app bundle is missing VERSION.txt. Rebuild the macOS app.");
            return File.ReadAllText(versionFile).Trim();
        }

        public static long DirectorySize(string folder)
        {
            long total = 0;
            foreach (string file in Safety.Tree(folder))
                total += new FileInfo(file).Length;
            return total;
        }

        public static TargetResult CheckTarget(string target, string root, string source)
        {
            if (string.IsNullOrWhiteSpace(target))
                return new TargetResult { Target = target ?? "", Problem = "Choose a folder for the offline copy." };
            try
            {
                string canonical = Safety.Canonical(target);
                string problem = Safety.ClientPathProblem(canonical, root, string.IsNullOrWhiteSpace(source) ? null : source, MacHost.SaveRoot);
                long required = 0;
                if (!string.IsNullOrWhiteSpace(source) && Directory.Exists(source))
                    required = DirectorySize(source) + 512L * 1024 * 1024;

                long free = 0;
                try { free = FreeBytes(canonical); }
                catch { }

                if (problem == null)
                {
                    Safety.NoLinks(canonical);
                    if (File.Exists(canonical)) problem = "That path is a file. Choose a folder.";
                    else if (Directory.Exists(canonical) && Directory.GetFileSystemEntries(canonical).Length != 0)
                        problem = "That folder already contains files. Choose an empty folder or a new one.";
                    else if (free > 0 && required > 0 && free < required)
                        problem = "Not enough available space on that drive.";
                }
                return new TargetResult { Target = canonical, Problem = problem, Required = required, Free = free };
            }
            catch (Exception ex)
            {
                return new TargetResult { Target = target, Problem = ex.Message };
            }
        }

        public static InstallRecord Setup(
            string root,
            string source,
            string target,
            bool acceptedWarning,
            string bundleDir,
            Action<int, string, long, long> progress,
            CancellationToken cancel)
        {
            root = Safety.Canonical(root);
            source = Safety.Canonical(MacHost.NormalizeClientFolder(source));
            target = Safety.Canonical(target);

            // Step 0: Check source client
            progress(0, "Checking your Hearthstone folderâ€¦", 0, 1);
            cancel.ThrowIfCancellationRequested();

            string[] idle = MacHost.IdleFailures();
            var facts = ClientFacts.Read(source);
            var manifest = new ManifestStore(root, UpdateConfig.Compiled()).Current();
            var verdict = ClientGate.Evaluate(facts, TestedClient.Compiled(), manifest, new ReleaseBindingCheck(), idle);
            if (verdict.Kind == VerdictKind.Block)
                throw new InvalidOperationException(verdict.Message);
            if (verdict.Kind == VerdictKind.Warning && !acceptedWarning)
                throw new InvalidOperationException(verdict.Message);

            string completeProblem = MacHost.SourceCompletenessProblem(source);
            if (completeProblem != null)
                throw new InvalidOperationException(completeProblem);

            string idProblem = ClientIdentity.SourceProblem(source);
            if (idProblem != null)
                throw new InvalidOperationException(idProblem);

            // Step 1: Check copy location
            progress(1, "Checking the copy locationâ€¦", 0, 1);
            cancel.ThrowIfCancellationRequested();

            var targetCheck = CheckTarget(target, root, source);
            if (targetCheck.Problem != null)
                throw new InvalidOperationException(targetCheck.Problem);

            var payload = LoadBundledPayload(bundleDir);
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(Path.Combine(root, "reports"));

            string stage = InstallRecord.StageOf(target);
            if (File.Exists(Path.Combine(root, "install.json")))
                throw new InvalidOperationException("SoloStone is already installed.");
            var record = new InstallRecord {
                Schema = InstallRecord.CurrentSchema, InstallId = Guid.NewGuid().ToString("N"),
                Root = root, Source = source, ClientPath = target, Files = facts.Files,
                ClientVersion = facts.Build ?? facts.Version, ReleaseVersion = ReadReleaseVersion(bundleDir), Payload = payload };
            var transaction = MacTransaction.Begin(record, "setup");

            try
            {
                // Step 2: Clone/copy and verify
                progress(2, "Copying Hearthstone into an isolated folderâ€¦", 0, 100);
                cancel.ThrowIfCancellationRequested();
                MacHost.CloneOrCopyDirectory(source, stage, (done, total) =>
                {
                    cancel.ThrowIfCancellationRequested();
                    progress(2, "Copying Hearthstoneâ€¦", done, total);
                });

                progress(2, "Verifying copied client filesâ€¦", 90, 100);
                Hashes.Verify(stage, facts.Files);

                // Step 3: Add SoloStone offline files, patch identity, ad-hoc sign
                progress(3, "Adding SoloStone offline files and isolating settingsâ€¦", 0, 100);
                cancel.ThrowIfCancellationRequested();

                var identityHashes = ClientIdentity.Apply(stage);

                foreach (var entry in payload.Files)
                {
                    string src = Safety.Child(bundleDir, entry.Key);
                    string dst = Safety.Child(stage, entry.Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(src, dst, true);
                }

                progress(3, "Signing isolated Hearthstone.app for macOSâ€¦", 75, 100);
                MacHost.AdHocSignApp(Path.Combine(stage, "Hearthstone.app"));

                // Record post-sign hashes of the isolated copy (codesign updates the outer Mach-O signature).
                var signedFiles = ClientFacts.Read(stage).Files;

                // Verify the sandbox before publishing the copy; the journal owns staging throughout.
                progress(4, "Verifying macOS offline sandbox…", 0, 100);
                cancel.ThrowIfCancellationRequested();
                string profilePath = MacHost.WriteOfflineProfile(root);
                MacHost.VerifySandboxBlocksNetwork(profilePath);
                record.MacSourceExecutableSha256 = facts.Files[OuterExecutable];
                record.Files = signedFiles;
                record.IdentityFiles = identityHashes;
                transaction.Commit(record);
                progress(4, "Setup complete.", 100, 100);
                return record;
            }
            catch
            {
                try { Recover(root); } catch { }
                throw;
            }
        }

        // Whether the payload bundled in this app may replace the installed one. Strict on purpose, and in a
        // fixed order: damaged or unreadable saves refuse every bundle before anything else is trusted; a
        // bundle must then prove what it is (a valid VERSION.txt, a valid release.json that agrees with it —
        // there is no assembly-version fallback); its save schema must cover the player's saves; and an
        // installed release that cannot be verified, or is newer than the bundle, is never replaced. Returns
        // null when the bundled payload may be installed, and the reason it may not otherwise.
        internal static string CheckPayloadCompatibility(InstallRecord record, string bundleDir, string saveRoot)
        {
            var scan = Saves.Scan(saveRoot ?? MacHost.SaveRoot);
            if (scan.Problem != null)
                return scan.Problem;
            string bundledVersion;
            try { bundledVersion = BundledVersion(bundleDir); }
            catch (InvalidOperationException e) { return e.Message; }
            if (!SemVer.Valid(bundledVersion))
                return "The app bundle's version number (" + bundledVersion + ") is not a valid release version. Rebuild the macOS app.";
            var release = ReleaseInfo.TryRead(bundleDir);
            if (release == null || string.IsNullOrEmpty(release.Version))
                return "The app bundle's release.json is missing or invalid, so its payload cannot be checked against this installation. Rebuild the macOS app.";
            if (!string.Equals(release.Version, bundledVersion, StringComparison.Ordinal))
                return "The app bundle's VERSION.txt (" + bundledVersion + ") does not match its release.json ("
                    + release.Version + "). Rebuild the macOS app.";
            if (scan.MaxVersion > release.SaveSchema)
                return "The app bundle's SoloStone reads saves up to version " + release.SaveSchema + ", and yours are version "
                    + scan.MaxVersion + ". Keep the installed SoloStone.";
            if (string.IsNullOrEmpty(record.ReleaseVersion) || !SemVer.Valid(record.ReleaseVersion))
                return "The installed SoloStone version (" + (record.ReleaseVersion ?? "missing") + ") cannot be verified, so this app bundle's ("
                    + bundledVersion + ") cannot be checked against it. Reinstall SoloStone.";
            if (SemVer.Newer(record.ReleaseVersion, bundledVersion))
                return "The installed SoloStone (" + record.ReleaseVersion + ") is newer than this app bundle's (" + bundledVersion + ").";
            return null;
        }

        // Copies this app's payload into the installed copy when they differ. Every refusal writes nothing and
        // leaves the installed payload working: an older app must not replace a newer payload, a payload for an
        // older save schema must not be given saves a newer SoloStone wrote, and an unprovable bundle touches
        // nothing at all.
        public static string SyncBundledPayloadIfNeeded(string root, string bundleDir, string saveRoot = null)
        {
            root = Safety.Canonical(root);
            string installPath = Path.Combine(root, "install.json");
            if (!File.Exists(installPath)) return null;
            if (string.IsNullOrWhiteSpace(bundleDir) || !File.Exists(Path.Combine(bundleDir, "payload.json"))) return null;

            var record = InstallRecord.Load(root);
            if (!Directory.Exists(record.Client)) return null;

            if (CheckPayloadCompatibility(record, bundleDir, saveRoot) != null) return null;

            var bundled = LoadBundledPayload(bundleDir);
            string bundledVersion = ReadReleaseVersion(bundleDir);

            bool sameFiles = record.Payload?.Files != null && Hashes.SameSet(record.Payload.Files, bundled.Files);
            bool sameVersion = string.Equals(record.ReleaseVersion, bundledVersion, StringComparison.Ordinal);
            if (sameFiles && sameVersion)
            {
                // Also verify the files on disk still match; if they do, nothing to sync.
                try { bundled.Verify(record.Client); return null; }
                catch { }
            }

            if (record.Payload?.Files != null)
            {
                foreach (string oldRel in record.Payload.Files.Keys)
                {
                    if (bundled.Files.ContainsKey(oldRel)) continue;
                    try
                    {
                        string oldDst = Safety.Child(record.Client, oldRel);
                        if (File.Exists(oldDst)) File.Delete(oldDst);
                    }
                    catch { }
                }
            }

            foreach (var entry in bundled.Files)
            {
                string src = Safety.Child(bundleDir, entry.Key);
                string dst = Safety.Child(record.Client, entry.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(src, dst, true);
            }

            bundled.Verify(record.Client);
            record.Payload = bundled;
            record.ReleaseVersion = bundledVersion;
            Json.Save(installPath, record);
            return bundledVersion;
        }

        public static string Recover(string root)
        {
            root = Safety.Canonical(root);
            if (!Directory.Exists(root)) return null;
            return MacTransaction.Recover(root);
        }

        public static ClientBackupInfo ClientBackupStatus(string root)
        {
            root = Safety.Canonical(root);
            var backup = ClientUpgrade.LoadBackup(root);
            if (backup == null) return null;
            bool exists = !string.IsNullOrEmpty(backup.BackupPath) && Directory.Exists(backup.BackupPath);
            if (!exists) return null;
            bool canRestore = false;
            try
            {
                var current = InstallRecord.Load(root);
                MacTransaction.ValidateBackupForRestore(current, backup);
                canRestore = true;
            }
            catch { }
            return new ClientBackupInfo
            {
                ClientVersion = backup.ClientVersion,
                ReleaseVersion = backup.ReleaseVersion,
                BackupPath = backup.BackupPath,
                Utc = backup.Utc,
                Bytes = backup.Bytes,
                CanRestore = canRestore,
            };
        }

        // Free space on the volume that holds a folder; a missing folder counts from its nearest existing parent.
        internal static Func<string, long> FreeBytes = path =>
        {
            string existing = path;
            while (!string.IsNullOrEmpty(existing) && !Directory.Exists(existing))
                existing = Path.GetDirectoryName(existing);
            return new DriveInfo(existing ?? "/").AvailableFreeSpace;
        };

        // An APFS clone shares extents with what it was cloned from, so deleting the existing backup frees an amount
        // that cannot be known in advance. Staging is planned on the free space that is there, never on bytes a
        // deletion might return: nothing is credited, for the backup or for the active client.
        internal static (UpgradeSpaceKind Kind, long ExtraForRollback, long Shortfall) EvaluateStagingSpace(long required, long free)
            => ClientUpgrade.EvaluateSpace(required, free, 0, 0);

        public static ClientUpgradePlan PlanClientUpgrade(string root, string source, IBindingCheck binding = null)
        {
            root = Safety.Canonical(root);
            var record = InstallRecord.Load(root);
            string normalized = MacHost.NormalizeClientFolder(source);
            var plan = new ClientUpgradePlan
            {
                Source = normalized,
                Target = record.Client,
                CurrentClientVersion = record.ClientVersion,
            };

            if (string.IsNullOrWhiteSpace(normalized) || !Directory.Exists(normalized))
            {
                plan.Problem = "Choose your Hearthstone folder.";
                return plan;
            }

            try
            {
                string canonicalSource = Safety.Canonical(normalized);
                plan.Source = canonicalSource;
                if (Safety.Same(canonicalSource, record.Client) || Safety.Within(canonicalSource, record.Client) || Safety.Within(record.Client, canonicalSource))
                {
                    plan.Problem = "Choose your Battle.net Hearthstone folder, not SoloStone's own copy.";
                    return plan;
                }

                string[] idle = MacHost.IdleFailures();
                plan.RetryRunning = idle.Length > 0;
                var facts = ClientFacts.Read(canonicalSource);
                var manifest = new ManifestStore(root, UpdateConfig.Compiled()).Current();
                var verdict = ClientGate.Evaluate(facts, TestedClient.Compiled(), manifest, binding ?? new ReleaseBindingCheck(), idle);
                plan.SourceVerdict = verdict;

                if (verdict.Kind == VerdictKind.Block)
                {
                    plan.Problem = verdict.Message;
                    return plan;
                }

                string completeProblem = MacHost.SourceCompletenessProblem(canonicalSource);
                if (completeProblem != null)
                {
                    plan.Problem = completeProblem;
                    return plan;
                }

                string idProblem = ClientIdentity.SourceProblem(canonicalSource);
                if (idProblem != null)
                {
                    plan.Problem = idProblem;
                    return plan;
                }

                long required = DirectorySize(canonicalSource) + 512L * 1024 * 1024;
                long currentBytes = Directory.Exists(record.Client) ? DirectorySize(record.Client) : 0;
                // Reported for the window only. Its bytes are not counted as space below.
                var existingBackup = ClientUpgrade.LoadBackup(root);
                long backupBytes = 0;
                if (existingBackup != null) {
                    MacTransaction.ValidateBackupPath(record, existingBackup);
                    if (Directory.Exists(existingBackup.BackupPath)) backupBytes = DirectorySize(existingBackup.BackupPath);
                }
                long free = FreeBytes(record.Client);

                var (kind, extra, shortfall) = EvaluateStagingSpace(required, free);
                plan.RequiredBytes = required;
                plan.FreeBytes = free;
                plan.CurrentClientBytes = currentBytes;
                plan.ExistingBackupBytes = backupBytes;
                plan.Space = kind;
                plan.ExtraBytesForRollback = extra;
                plan.ShortfallBytes = shortfall;
                if (kind == UpgradeSpaceKind.Insufficient)
                    plan.Problem = "Not enough free disk space (need about " + ClientUpgrade.Gb(shortfall) + " more).";
                return plan;
            }
            catch (Exception ex)
            {
                plan.Problem = ex.Message;
                return plan;
            }
        }

        public static ClientUpgradeResult UpgradeClient(
            string root,
            string source,
            bool acceptWarning,
            bool allowNoRollback,
            string bundleDir,
            Action<string> progress,
            CancellationToken cancel,
            IBindingCheck binding = null,
            string saveRoot = null)
        {
            root = Safety.Canonical(root);
            progress ??= _ => { };
            // First of all, before anything on disk is read for a decision or touched: a cancelled upgrade leaves everything as it was.
            cancel.ThrowIfCancellationRequested();
            var plan = PlanClientUpgrade(root, source, binding);
            if (!plan.Ready)
                throw new InvalidOperationException(plan.Problem ?? "That Hearthstone folder cannot be used.");
            if (plan.NeedsWarningConfirmation && !acceptWarning)
                throw new InvalidOperationException(plan.SourceVerdict.Message);
            if (plan.NeedsNoRollbackConfirmation && !allowNoRollback)
                throw new InvalidOperationException("Not enough free space to keep a rollback backup.");

            var record = InstallRecord.Load(root);
            string canonicalSource = plan.Source;
            var facts = ClientFacts.Read(canonicalSource);
            var payload = LoadBundledPayload(bundleDir);
            string releaseVersion = ReadReleaseVersion(bundleDir);
            // Before anything is mutated: an upgrade is never also a silent plugin downgrade. The bundle has to
            // be able to serve the installed release and the player's saves, or the upgrade is refused outright.
            string payloadProblem = CheckPayloadCompatibility(record, bundleDir, saveRoot);
            if (payloadProblem != null)
                throw new InvalidOperationException("The app bundle cannot update this installation: " + payloadProblem
                    + " Nothing was changed.");
            string target = record.Client;
            string stage = InstallRecord.StageOf(target);

            MacTransaction.RequireAbsent(stage);
            // Read again, because the plan's figure is from a moment ago. The existing rollback backup is retired only
            // once the free space covers the stage on its own: a refused upgrade must never have cost that backup.
            long free = FreeBytes(target);
            if (free < plan.RequiredBytes)
                throw new InvalidOperationException("Not enough free disk space to stage the replacement client (need about "
                    + ClientUpgrade.Gb(plan.RequiredBytes - free) + " more). The previous rollback backup was kept.");
            // Re-checked immediately before the rollback backup is retired: a cancel that arrived during the
            // space read must never cost the backup.
            cancel.ThrowIfCancellationRequested();
            DeleteClientBackup(root);
            var backupRecord = new ClientBackupRecord {
                Schema = ClientBackupRecord.CurrentSchema, InstallId = record.InstallId,
                ClientVersion = record.ClientVersion, ReleaseVersion = record.ReleaseVersion,
                MacSourceExecutableSha256 = record.MacSourceExecutableSha256,
                BackupPath = record.Backup, Bytes = plan.CurrentClientBytes, Files = record.Files,
                IdentityFiles = record.IdentityFiles, Payload = record.Payload, Utc = DateTime.UtcNow.ToString("o") };
            var transaction = MacTransaction.Begin(record, "upgrade", backupRecord);

            try
            {
                progress("Copying updated Hearthstone into stagingâ€¦");
                cancel.ThrowIfCancellationRequested();
                MacHost.CloneOrCopyDirectory(canonicalSource, stage, (done, total) =>
                {
                    cancel.ThrowIfCancellationRequested();
                    if (total > 0) progress("Copying Hearthstoneâ€¦ " + (int)(done * 100 / total) + "%");
                });

                progress("Verifying copied client filesâ€¦");
                Hashes.Verify(stage, facts.Files);

                progress("Adding SoloStone offline files and isolating settingsâ€¦");
                cancel.ThrowIfCancellationRequested();
                var identityHashes = ClientIdentity.Apply(stage);

                foreach (var entry in payload.Files)
                {
                    string src = Safety.Child(bundleDir, entry.Key);
                    string dst = Safety.Child(stage, entry.Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(src, dst, true);
                }

                File.WriteAllText(Path.Combine(stage, InstallRecord.Marker), record.InstallId + "\n", new UTF8Encoding(false));

                progress("Signing isolated Hearthstone.app for macOSâ€¦");
                MacHost.AdHocSignApp(Path.Combine(stage, "Hearthstone.app"));
                var signedFiles = ClientFacts.Read(stage).Files;

                bool keepBackup = true;
                string previousVersion = record.ClientVersion;
                long backupBytes = plan.CurrentClientBytes;
                progress("Swapping in the updated client copy…");
                record.Source = canonicalSource;
                record.ClientVersion = facts.Build ?? facts.Version;
                record.ReleaseVersion = releaseVersion;
                record.MacSourceExecutableSha256 = facts.Files[OuterExecutable];
                record.Files = signedFiles;
                record.IdentityFiles = identityHashes;
                record.Payload = payload;
                transaction.Commit(record);

                return new ClientUpgradeResult
                {
                    Record = record,
                    PreviousVersion = previousVersion,
                    BackupCreated = keepBackup,
                    BackupBytes = keepBackup ? backupBytes : 0,
                };
            }
            catch
            {
                try { Recover(root); } catch { }
                throw;
            }
        }

        public static ClientRollbackResult RollbackClient(string root, string bundleDir, string saveRoot = null)
        {
            root = Safety.Canonical(root);
            var record = InstallRecord.Load(root);
            var backup = ClientUpgrade.LoadBackup(root);
            if (backup == null || string.IsNullOrEmpty(backup.BackupPath) || !Directory.Exists(backup.BackupPath))
                throw new InvalidOperationException("No previous client backup is available to restore.");
            if (!InstallRecord.OwnsCopy(backup.BackupPath, record.InstallId))
                throw new InvalidOperationException("The client backup does not match this SoloStone installation.");

            MacTransaction.ValidateBackupForRestore(record, backup);
            ClientIdentity.Verify(backup.BackupPath, backup.IdentityFiles);
            Hashes.Verify(backup.BackupPath, backup.Files);
            backup.Payload.Verify(backup.BackupPath);
            // Before the transaction opens, so a refusal leaves no journal and touches neither copy.
            MacTransaction.RequireComplete(backup.BackupPath, "The previous client copy is incomplete, so it was not restored.");
            // A rollback must not end with an older plugin that refuses the player's saves: the bundle follows
            // the restored copy forward inside the transaction itself. It is compared against the ORIGINAL
            // installed release — never the backup's — and a bundle that cannot prove it may take over (no
            // payload, missing or invalid VERSION.txt or release.json, an older release, an older save schema)
            // is refused here, before the transaction opens, so a corrupt bundle or a downgrade never deletes
            // the previous client or starts a rollback at all.
            string payloadProblem = CheckPayloadCompatibility(record, bundleDir, saveRoot);
            if (payloadProblem != null)
                throw new InvalidOperationException("The app bundle cannot follow the restored copy: " + payloadProblem
                    + " Rollback was refused; nothing was changed.");
            var bundled = LoadBundledPayload(bundleDir);
            string bundledVersion = BundledVersion(bundleDir);
            string replacedVersion = record.ClientVersion;
            // The bundle travels with the transaction (BundleDir): recovery applies and verifies it on the
            // restored copy before the previous client is retired, so there is no crash window where the
            // restored copy is live but its payload was never brought forward.
            var transaction = MacTransaction.Begin(record, "rollback", backup, bundleDir);
            record.ClientVersion = backup.ClientVersion;
            record.MacSourceExecutableSha256 = backup.MacSourceExecutableSha256;
            record.Files = backup.Files;
            record.IdentityFiles = backup.IdentityFiles;
            record.Payload = bundled;
            record.ReleaseVersion = bundledVersion;
            transaction.Commit(record);

            return new ClientRollbackResult
            {
                Record = InstallRecord.Load(root),
                RestoredVersion = backup.ClientVersion,
                ReplacedVersion = replacedVersion,
            };
        }

        public static long DeleteClientBackup(string root)
        {
            root = Safety.Canonical(root);
            // Read the record file directly, not through LoadBackup: that returns null for partial metadata
            // (a null payload, no file hashes), and such a record — an interrupted write, a partial crash —
            // must still be retirable, so uninstall and upgrades are never stuck on it.
            string bp = ClientUpgrade.BackupRecordPath(root);
            Safety.NoLinks(bp);
            if (!File.Exists(bp)) return 0;
            var backup = Json.Read<ClientBackupRecord>(bp);
            var record = InstallRecord.ReadRecord(root, "install.json");
            // Deletion needs only the record's own metadata: an empty shell a crash left after the marker was
            // deleted, or partial metadata, must still be retirable so uninstall and upgrades are never stuck.
            MacTransaction.ValidateBackupPath(record, backup);
            long bytes = backup.Bytes;
            if (!string.IsNullOrEmpty(backup.BackupPath) && Directory.Exists(backup.BackupPath))
                MacTransaction.DeleteOwned(backup.BackupPath, record.InstallId);
            if (File.Exists(bp)) File.Delete(bp);
            return bytes;
        }

        public static int Launch(string root, bool acceptWarning, Action<string> progress)
            => RunGame(root, acceptWarning, progress, new LaunchHost());

        // Admission, integrity and the handshake run for every start. A save switch restarts the game, and Battle.net may
        // have been opened in the meantime: the next start is checked exactly like the first.
        internal static int RunGame(string root, bool acceptWarning, Action<string> progress, LaunchHost host)
        {
            root = Safety.Canonical(root);
            progress ??= _ => { };

            string previousRun = null;
            string relaunchToken = null;
            string targetSlot = null;
            var usedTokens = new HashSet<string>();

            for (;;)
            {
                var record = InstallRecord.Load(root);

                progress("Checking installation integrity…");
                var facts = InstalledFacts(record);
                var verdict = EvaluateInstalled(record, facts, host.Binding, host.IdleFailures());
                ClientIdentity.Verify(record.Client, record.IdentityFiles);
                Hashes.Verify(record.Client, record.Files);
                record.Payload.Verify(record.Client);
                // Accepted once per client and release: a restart for a save switch never makes a second backup.
                var current = record;
                string verdictText = LaunchGate.Admit(root, verdict, facts, record.ReleaseVersion, acceptWarning,
                    () => host.BackupSaves(current));

                string profilePath = MacHost.WriteOfflineProfile(root);
                string reports = Path.Combine(root, "reports");
                Safety.NoLinks(reports);
                Directory.CreateDirectory(reports);

                string runId = Guid.NewGuid().ToString("D");
                string markerPath = Path.Combine(reports, "plugin-loaded.txt");
                string boundPath = Path.Combine(reports, "save-bound.txt");
                string logPath = Path.Combine(reports, "Player.log");
                // Read before the game starts, so a log left by the previous run never reads as progress.
                var bootLog = ClientLogProgress.Baseline(logPath);
                DateTime launchedUtc = DateTime.UtcNow;
                try
                {
                    RemoveMarkers(reports);
                    LaunchGrant.Write(reports, runId, verdictText, record.ClientVersion);

                    progress(previousRun == null ? "Starting SoloStone…" : "Switching save…");
                    using IGameProcess game = host.Start(new GameStart
                    {
                        Info = GameCommand(record, root, profilePath, runId, logPath, previousRun, relaunchToken),
                        RunId = runId,
                        SaveSwitch = previousRun != null,
                    });

                    // The whole handshake is supervised: any exception inside it, from a marker that cannot be
                    // read to a grant that cannot be removed, still removes the grant and kills a game that was
                    // never confirmed, so an exceptional exit never leaves one running unsupervised.
                    bool confirmed = false;
                    try
                    {
                        // Nothing confirms this launch before plugin-loaded.txt, so the wait is bounded from the moment the process exists.
                        // An exit before it, exit 0 included, is a launch that never loaded SoloStone.
                        if (!WaitMarker(game, markerPath, lines => PluginLoaded(lines, runId, host.Identity), Health.FirstStartSeconds,
                            out bool timedOut, () => ClientCheckFile.Holding(reports, runId), bootLog, host.Clock))
                        {
                            // Read before any kill: a killed client reports a meaningless code.
                            int? exitCode = game.HasExited ? game.ExitCode : (int?)null;
                            if (!game.HasExited) { game.Kill(); game.WaitForExit(); }
                            throw new InvalidOperationException(LaunchStop.Message(timedOut, exitCode, StoppedMessage));
                        }
                        LaunchGrant.Remove(reports);
                        progress("SoloStone is running.");

                        // A save switch's successor must bind the selected save before it is left alone.
                        if (previousRun != null && !WaitMarker(game, boundPath, lines => SaveBoundLines(lines, runId, targetSlot, host.SaveRoot),
                            Health.FirstStartSeconds, out _, null, null, host.Clock))
                        {
                            if (!game.HasExited) { game.Kill(); game.WaitForExit(); }
                            throw new InvalidOperationException("The selected save was not confirmed. SoloStone was stopped; saves were preserved.");
                        }
                        confirmed = true;
                    }
                    finally
                    {
                        // Every handshake exit, exceptional or not: the grant never outlives the launch it
                        // admitted, and a game that was never confirmed is stopped before the launcher turns away.
                        try { LaunchGrant.Remove(reports); } catch { }
                        if (!confirmed && !game.HasExited)
                        {
                            try { game.Kill(); game.WaitForExit(); } catch { }
                        }
                    }

                    game.WaitForExit();
                    relaunchToken = ReadSaveSwitch(game.ExitCode, host.SaveRoot, runId, launchedUtc, out targetSlot);
                    if (relaunchToken != null)
                    {
                        if (!usedTokens.Add(relaunchToken))
                            throw new InvalidOperationException("A save-switch token was reused. Start SoloStone again.");
                        previousRun = runId;
                        // The successor plugin consumes the request after binding the selected save.
                        continue;
                    }
                    return game.ExitCode;
                }
                finally
                {
                    // Every return and every failure: a grant never outlives the launch it admitted.
                    try { LaunchGrant.Remove(reports); } catch { }
                }
            }
        }

        // A marker left by an earlier run must never confirm this one. Unlike the grant, which the finally block removes,
        // a marker that cannot be removed stops the launch here, before any game starts.
        internal static void RemoveMarkers(string reports)
        {
            foreach (string name in new[] { "plugin-loaded.txt", "save-bound.txt", "save-bound.txt.tmp" })
            {
                string path = Path.Combine(reports, name);
                Safety.NoLinks(path);
                if (File.Exists(path)) File.Delete(path);
            }
            // The plugin's marker side files carry a unique name per write; a crash mid-write can still leave one behind.
            // Only that exact shape is ours (MarkerTemps), so cleanup never deletes a file it does not own.
            MarkerTemps.RemoveStale(reports);
        }

        // plugin/OfflineProbe.cs writes the run ID, the user it runs as, and a timestamp. The first two lines name this
        // launch; any other file, whatever wrote it, is not a confirmation.
        internal static bool PluginLoaded(string[] lines, string runId, string userName)
            => lines != null && lines.Length >= 2 && lines[0] == runId && lines[1] == userName;

        // One bounded wait for a plugin marker, on LaunchWait: the plain deadline, extended while the plugin's own check
        // still holds and, where a boot log is given, while the client's log still advances. The process and the clock
        // are the caller's, so the handshake runs on a fake process in virtual time.
        static bool WaitMarker(IGameProcess game, string path, Func<string[], bool> validate, int seconds, out bool timedOut,
            Func<bool> holding, ClientLogProgress log, ILaunchClock clock)
        {
            Func<LaunchWait.Poll> poll = () =>
            {
                if (game.HasExited) return LaunchWait.Poll.Exited;
                Safety.NoLinks(path);
                if (File.Exists(path))
                {
                    if (new FileInfo(path).Length > 8192) return LaunchWait.Poll.Bad;
                    try { if (validate(File.ReadAllLines(path))) return LaunchWait.Poll.Ready; }
                    catch (IOException) { }
                }
                return LaunchWait.Poll.Waiting;
            };
            // Monotonic time (the clock's Stopwatch), never the wall clock: a system clock jump cannot shorten or extend the wait.
            return LaunchWait.Wait(poll, holding, log != null ? log.Advanced : (Func<bool>)null, seconds, Health.ChecksWaitSeconds, Health.SlowStartSeconds,
                Health.SlowQuietSeconds, clock.Elapsed, clock.Sleep, out timedOut);
        }

        // An exit before the plugin confirmed. The code is the game's own; a save switch (46) cannot reach here, because it needs the plugin.
        static string StoppedMessage(int code) => "The game stopped before SoloStone loaded (exit " + code + "). Your installation and saves were kept.";

        // sandbox-exec -f <profile> /bin/bash -c <script>: the game with its doorstop and BepInEx environment.
        static ProcessStartInfo GameCommand(InstallRecord record, string root, string profilePath, string runId, string logPath,
            string previousRun, string relaunchToken)
        {
            var gameArgs = new List<string>
            {
                "-launch",
                "-uid", ClientIdentity.GameUid,
                "-hs-installer-root", root,
                "-hs-native-ui-run", runId,
                "-logFile", logPath,
            };
            if (previousRun != null && relaunchToken != null)
            {
                gameArgs.Add("-hs-profile-previous-run");
                gameArgs.Add(previousRun);
                gameArgs.Add("-hs-profile-relaunch-token");
                gameArgs.Add(relaunchToken);
            }

            // Export DYLD_INSERT_LIBRARIES inside the sandboxed subshell because /usr/bin/sandbox-exec is SIP-protected.
            var script = new StringBuilder();
            script.Append("export DOORSTOP_ENABLED=1; ");
            script.Append("export DOORSTOP_TARGET_ASSEMBLY=").Append(ShellQuote(Path.Combine(record.Client, "BepInEx", "core", "BepInEx.Preloader.dll"))).Append("; ");
            script.Append("export DOORSTOP_MONO_DLL_SEARCH_PATH_OVERRIDE=").Append(ShellQuote(Path.Combine(record.Client, "BepInEx", "unstripped_corlib"))).Append("; ");
            script.Append("export DYLD_LIBRARY_PATH=").Append(ShellQuote(record.Client)).Append("; ");
            script.Append("export DYLD_INSERT_LIBRARIES=").Append(ShellQuote(Path.Combine(record.Client, "libdoorstop.dylib"))).Append("; ");
            script.Append("exec ").Append(ShellQuote(Path.Combine(record.Client, "Hearthstone.app", "Contents", "MacOS", "Hearthstone")));
            foreach (string a in gameArgs) script.Append(' ').Append(ShellQuote(a));

            var psi = new ProcessStartInfo("/usr/bin/sandbox-exec")
            {
                UseShellExecute = false,
                WorkingDirectory = record.Client,
            };
            psi.ArgumentList.Add("-f");
            psi.ArgumentList.Add(profilePath);
            psi.ArgumentList.Add("/bin/bash");
            psi.ArgumentList.Add("-c");
            psi.ArgumentList.Add(script.ToString());
            return psi;
        }

        internal static string ReadSaveSwitch(int exitCode, string saveRoot, string run, DateTime started, out string slot)
        {
            slot = null;
            return exitCode == Health.ExitSaveSwitch
                ? Relaunch.Read(Path.Combine(saveRoot, "profile-switch.xml"), run, started, out slot) : null;
        }

        // The plugin's save-bound marker names this run, the selected slot and the profile it bound (ProfileStartupStatus.WriteBound).
        internal static bool SaveBoundLines(string[] lines, string run, string slot, string saveRoot)
        {
            string profile = slot == "legacy" ? Path.Combine(saveRoot, "profile.xml") : Path.Combine(saveRoot, "profiles", slot, "profile.xml");
            return lines != null && lines.Contains("schema=1") && lines.Contains("runId=" + run) && lines.Contains("slotId=" + slot)
                && lines.Any(line => Safety.Same(line, "profilePath=" + profile));
        }

        internal static bool SaveBound(string path, string run, string slot, string saveRoot)
        {
            Safety.NoLinks(path);
            if (!File.Exists(path) || new FileInfo(path).Length > 8192) return false;
            try { return SaveBoundLines(File.ReadAllLines(path), run, slot, saveRoot); }
            catch (IOException) { return false; }
        }

        const string OuterExecutable = "Hearthstone.app/Contents/MacOS/Hearthstone";

        internal static ClientFacts InstalledFacts(InstallRecord record)
        {
            var facts = ClientFacts.Read(record.Client);
            // Only reverse our own signing change. Older records keep the observed hash.
            if (!string.IsNullOrEmpty(record.MacSourceExecutableSha256)
                && facts.Files.TryGetValue(OuterExecutable, out string current)
                && record.Files.TryGetValue(OuterExecutable, out string signed)
                && Safety.Same(current, signed))
                facts.Files[OuterExecutable] = record.MacSourceExecutableSha256;
            return facts;
        }

        public static Verdict EvaluateInstalled(InstallRecord record, IBindingCheck binding = null)
            => EvaluateInstalled(record, binding, MacHost.IdleFailures);

        internal static Verdict EvaluateInstalled(InstallRecord record, IBindingCheck binding, Func<string[]> idleFailures)
            => EvaluateInstalled(record, InstalledFacts(record), binding, idleFailures());

        static Verdict EvaluateInstalled(InstallRecord record, ClientFacts facts, IBindingCheck binding, string[] idle)
        {
            var tested = TestedClient.Compiled();
            var manifest = new ManifestStore(record.Root, UpdateConfig.Compiled()).Current();
            return ClientGate.Evaluate(facts, tested, manifest, binding ?? new ReleaseBindingCheck(), idle);
        }

        public static void Uninstall(string root, bool deleteSaves, string saveRoot = null)
        {
            root = Safety.Canonical(root);
            string installPath = Path.Combine(root, "install.json");
            // Launcher state and backups belong to an installation only: an arbitrary folder passed as --root
            // must never lose its state, offline profile or backups. Refuse exactly as the Windows installer does.
            if (!File.Exists(installPath))
                throw new InvalidOperationException("SoloStone is not installed here.");
            DeleteClientBackup(root);
            // The record's paths, without the ownership check that needs the copy.
            var written = InstallRecord.ReadRecord(root, "install.json");
            if (Directory.Exists(written.Client) && Directory.EnumerateFileSystemEntries(written.Client).Any())
            {
                // A copy with files in it is deleted only as the owned copy this installation made.
                MacTransaction.DeleteOwned(InstallRecord.Load(root).Client, written.InstallId);
            }
            else if (Directory.Exists(written.Client))
            {
                // A crash between deleting the copy and its record leaves an empty shell: nothing is left to verify or keep.
                Safety.NoLinks(written.Client);
                Directory.Delete(written.Client);
            }
            File.Delete(installPath);
            // From here on the record was present and valid, so the rest belongs to this installation.
            FsOps.DeleteTree(Path.Combine(root, "state"));
            string sb = Path.Combine(root, "offline.sb");
            if (File.Exists(sb)) File.Delete(sb);

            RemoveTraces();

            // Explicit choice only. The backups hold the same progress as the saves, so they go too.
            if (deleteSaves)
                Installer.DeleteSaves(root, saveRoot ?? MacHost.SaveRoot);
        }

        // The game's own settings and logs in the user's Library. Tests replace it, so they never touch the real ones.
        internal static Action RemoveTraces = MacHost.RemoveSoloStoneTraces;

        static string ShellQuote(string s) => "'" + s.Replace("'", "'\\''") + "'";
    }

    // What the launch handshake needs from the game process. Production wraps Process; the tests answer from a script.
    internal interface IGameProcess : IDisposable
    {
        bool HasExited { get; }
        int ExitCode { get; }
        void Kill();
        void WaitForExit();
    }

    internal sealed class GameProcess : IGameProcess
    {
        readonly Process process;
        internal GameProcess(Process process) { this.process = process; }
        public bool HasExited => process.HasExited;
        public int ExitCode => process.ExitCode;
        public void Kill() => process.Kill();
        public void WaitForExit() => process.WaitForExit();
        public void Dispose() => process.Dispose();
    }

    // Monotonic time and the poll sleep of the handshake. Production sleeps for real; the tests advance a virtual clock.
    internal interface ILaunchClock
    {
        long Elapsed();
        void Sleep(int milliseconds);
    }

    internal sealed class LaunchClock : ILaunchClock
    {
        readonly Stopwatch watch = Stopwatch.StartNew();
        public long Elapsed() => watch.ElapsedMilliseconds;
        public void Sleep(int milliseconds) => Thread.Sleep(milliseconds);
    }

    // One start of the game, as the handshake sees it: the command, and the run whose markers the plugin will write.
    internal sealed class GameStart
    {
        internal ProcessStartInfo Info;
        internal string RunId;
        internal bool SaveSwitch;
    }

    // What a launch takes from the machine. Production is the real game process, clock, process list and save root; the
    // tests run the same loop on a fake process and a virtual clock.
    internal sealed class LaunchHost
    {
        internal Func<string[]> IdleFailures = MacHost.IdleFailures;
        internal IBindingCheck Binding = new ReleaseBindingCheck();
        internal string SaveRoot = MacHost.SaveRoot;
        // The second line of plugin-loaded.txt: the user the game runs as.
        internal string Identity = Environment.UserName;
        internal Func<InstallRecord, BackupResult> BackupSaves = record => new UpdateEngine(record.Root, new MacUpdateHost()).BackupNow(record);
        internal Func<GameStart, IGameProcess> Start = start => new GameProcess(Process.Start(start.Info));
        internal ILaunchClock Clock = new LaunchClock();
    }
}
