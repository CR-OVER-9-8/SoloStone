using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using System.Xml.Linq;
using SoloStone;

static class Program
{
    static int checks;
    // A valid minimal typed pack ledger (LocalShop.ValidateV10): every fixture save of Version 10 or later carries one.
    const string PackLedger = "<PackCounters><LocalPackProgress><PackType>LEGACY</PackType><Counters><PacksOpened>0</PacksOpened><PacksSinceLegendary>0</PacksSinceLegendary><PacksSinceEpic>0</PacksSinceEpic><FirstLegendaryReceived>false</FirstLegendaryReceived></Counters></LocalPackProgress><LocalPackProgress><PackType>STANDARD</PackType><Counters><PacksOpened>0</PacksOpened><PacksSinceLegendary>0</PacksSinceLegendary><PacksSinceEpic>0</PacksSinceEpic><FirstLegendaryReceived>false</FirstLegendaryReceived></Counters></LocalPackProgress><LocalPackProgress><PackType>SET_A</PackType><Counters><PacksOpened>0</PacksOpened><PacksSinceLegendary>0</PacksSinceLegendary><PacksSinceEpic>0</PacksSinceEpic><FirstLegendaryReceived>false</FirstLegendaryReceived></Counters></LocalPackProgress></PackCounters>";
    static void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; }
    static void Refuses(Action action) { try { action(); } catch (InvalidOperationException) { checks++; return; } throw new Exception("Expected refusal"); }
    static void Cancels(Action action) { try { action(); } catch (OperationCanceledException) { checks++; return; } throw new Exception("Expected cancellation"); }
    sealed class Crash : Exception { }
    static void Put(string root, string relative, string text) {
        string path = Path.Combine(root, relative); Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, text);
    }
    static string assemblyDll; // One Assembly-CSharp for every fixture client, so ClientVersion reads a real version.
    static string BuildAssembly(string temp) {
        var builder = new PersistedAssemblyBuilder(new AssemblyName("Assembly-CSharp"), typeof(object).Assembly);
        var type = builder.DefineDynamicModule("client").DefineType("Network", TypeAttributes.Public);
        type.DefineField("CosmeticVersion", typeof(string), FieldAttributes.Public | FieldAttributes.Static | FieldAttributes.Literal).SetConstant("37.2");
        var il = type.DefineMethod("get_BranchName", MethodAttributes.Public | MethodAttributes.Static, typeof(string), Type.EmptyTypes).GetILGenerator();
        il.Emit(OpCodes.Ldstr, "37.2.0"); il.Emit(OpCodes.Ret); type.CreateType();
        string dll = Path.Combine(temp, "Assembly-CSharp.dll");
        builder.Save(dll);
        return dll;
    }
    static InstallRecord Fixture(string root, string version = "old") {
        Directory.CreateDirectory(root);
        var r = new InstallRecord { Schema = 2, Root = root, Source = Path.Combine(Path.GetDirectoryName(root), "source"),
            ClientPath = Path.Combine(root, "client"), InstallId = Guid.NewGuid().ToString("N"), ClientVersion = version,
            ReleaseVersion = "0.6.0", Files = new Dictionary<string,string>(), IdentityFiles = new Dictionary<string,string>() };
        Fill(r, r.Client, version);
        Atomic.Save(Path.Combine(root, "install.json"), r);
        return r;
    }
    // The files MacHost.SourceCompletenessProblem asks for, so every fixture copy is a whole client (tests set
    // MacHost.RequiredMacDataBundles to this small count; the real release keeps the thousands it ships with).
    static void CompleteClient(string folder) {
        foreach (string file in new[] { "Data/OSX/dbf.unity3d", "Data/OSX/asset_manifest.unity3d" }) Put(folder, file, "bundle");
        foreach (string file in new[] { "GLOBAL.txt", "GLUE.txt", "GAMEPLAY.txt" }) Put(folder, "Strings/enUS/" + file, "strings");
    }
    static void Fill(InstallRecord r, string folder, string version) {
        Put(folder, InstallRecord.Marker, r.InstallId);
        foreach (string file in ClientFacts.MacPinnedFiles) {
            if (file == ClientVersion.MacAssemblyPath) {
                string path = Path.Combine(folder, file);
                Directory.CreateDirectory(Path.GetDirectoryName(path)); File.Copy(assemblyDll, path, true);
            }
            else Put(folder, file, version);
        }
        CompleteClient(folder);
        r.Files = ClientFacts.MacPinnedFiles.ToDictionary(f => f, f => Hashes.FileHash(Path.Combine(folder, f)));
        var files = new Dictionary<string,string>();
        foreach (string file in new[] { "libdoorstop.dylib", "client.config", "BepInEx/core/BepInEx.dll", "BepInEx/core/BepInEx.Preloader.dll",
            "BepInEx/unstripped_corlib/mscorlib.dll", "BepInEx/core/0Harmony.dll", PublicNames.PluginPayloadPath, "BepInEx/plugins/SabberStoneCore.dll" }) {
            Put(folder, file, "payload"); files[file] = Hashes.FileHash(Path.Combine(folder, file));
        }
        r.Payload = new Payload { Schema = 1, DoorstopVersion = "4.6.0", SourceRevision = "fixture", Files = files,
            EngineSha256 = files["BepInEx/plugins/SabberStoneCore.dll"], PluginSha256 = files[PublicNames.PluginPayloadPath] };
        foreach (string file in ClientIdentity.MacPaths) Put(folder, file, ClientIdentity.NewName);
        r.IdentityFiles = ClientIdentity.MacPaths.ToDictionary(f => f, f => Hashes.FileHash(Path.Combine(folder, f)));
    }
    // A whole, unpatched client folder: what setup and an upgrade copy from.
    static void SourceClient(string folder) {
        Directory.CreateDirectory(folder);
        foreach (string file in ClientFacts.MacPinnedFiles) {
            if (file == ClientVersion.MacAssemblyPath) {
                string path = Path.Combine(folder, file);
                Directory.CreateDirectory(Path.GetDirectoryName(path)); File.Copy(assemblyDll, path, true);
            }
            else Put(folder, file, "retail");
        }
        CompleteClient(folder);
        foreach (string file in ClientIdentity.MacPaths) Put(folder, file, ClientIdentity.OldName);
    }
    static ClientBackupRecord Backup(InstallRecord r) => new ClientBackupRecord {
        Schema = 1, InstallId = r.InstallId, BackupPath = r.Backup, Files = r.Files, IdentityFiles = r.IdentityFiles,
        Payload = r.Payload, ClientVersion = r.ClientVersion, ReleaseVersion = r.ReleaseVersion };
    static string BundleDir(string path, string version, string fileText, int saveSchema) {
        Directory.CreateDirectory(path);
        var files = new Dictionary<string,string>();
        foreach (string file in new[] { "libdoorstop.dylib", "client.config", "BepInEx/core/BepInEx.dll", "BepInEx/core/BepInEx.Preloader.dll",
            "BepInEx/unstripped_corlib/mscorlib.dll", "BepInEx/core/0Harmony.dll", PublicNames.PluginPayloadPath, "BepInEx/plugins/SabberStoneCore.dll" }) {
            Put(path, file, fileText); files[file] = Hashes.FileHash(Path.Combine(path, file));
        }
        Json.Save(Path.Combine(path, "payload.json"), new Payload { Schema = 1, DoorstopVersion = "4.6.0", SourceRevision = "fixture", Files = files,
            EngineSha256 = files["BepInEx/plugins/SabberStoneCore.dll"], PluginSha256 = files[PublicNames.PluginPayloadPath] });
        Put(path, "VERSION.txt", version);
        if (saveSchema > 0) Json.Save(Path.Combine(path, "release.json"),
            new ReleaseInfo { Schema = 1, Version = version, SaveSchema = saveSchema, SourceRevision = "fixture" });
        return path;
    }
    static void CrashMatrix(string temp) {
        foreach (string kind in new[] { "setup", "upgrade", "rollback" })
        foreach (string step in new[] { "ready", "previous-moved", "incoming-moved", "record", "cleanup" }) {
            if (kind == "setup" && step == "previous-moved") continue;
            string root = Path.Combine(temp, kind + "-" + step);
            var r = Fixture(root);
            var backup = Backup(r);
            if (kind == "setup") { Directory.Delete(r.Client, true); File.Delete(Path.Combine(root, "install.json")); }
            if (kind == "rollback") { Fill(r, r.Backup, "restored"); backup = Backup(r); Atomic.Save(ClientUpgrade.BackupRecordPath(root), backup); }
            var tx = MacTransaction.Begin(r, kind, kind == "setup" ? null : backup);
            if (kind != "rollback") Fill(r, r.Stage, "new");
            r.ClientVersion = "new";
            MacTransaction.Checkpoint = at => { if (at == step) throw new Crash(); };
            bool crashed = false;
            try { tx.Commit(r); } catch (Crash) { crashed = true; }
            finally { MacTransaction.Checkpoint = null; }
            Check(crashed, "crash reached " + kind + " " + step);
            Check(File.Exists(MacTransaction.Journal(root)), "journal survives interruption");
            new MacLauncherBackend(root).Recover();
            var loaded = InstallRecord.Load(root);
            Check(loaded.ClientVersion == "new", "metadata and copy committed together");
            Hashes.Verify(loaded.Client, loaded.Files);
            Check(!File.Exists(MacTransaction.Journal(root)), "journal removed after commit");
            Check(MacInstaller.Recover(root) == null, "recovery idempotent");
        }
    }
    static void EarlyCrashes(string temp) {
        foreach (string kind in new[] { "setup", "upgrade", "rollback" })
        foreach (string step in new[] { "pending", "journal" }) {
            var r = Fixture(Path.Combine(temp, "early-" + kind + "-" + step));
            var backup = Backup(r);
            if (kind == "setup") { Directory.Delete(r.Client, true); File.Delete(Path.Combine(r.Root, "install.json")); }
            if (kind == "rollback") Fill(r, r.Backup, "backup");
            MacTransaction.Checkpoint = at => { if (at == step) throw new Crash(); };
            try { MacTransaction.Begin(r, kind, kind == "setup" ? null : backup); throw new Exception("Expected early crash"); }
            catch (Crash) { }
            finally { MacTransaction.Checkpoint = null; }
            MacInstaller.Recover(r.Root);
            Check(!File.Exists(MacTransaction.Journal(r.Root)) && !File.Exists(Path.Combine(r.Root, MacTransaction.Pending)), "early metadata recovered");
            Check(Directory.Exists(r.Client) == (kind != "setup"), "early failure preserves original copy");
            if (kind == "rollback") Check(Directory.Exists(r.Backup), "unstarted rollback preserves backup");
        }
    }
    static void OwnershipAndLease(string temp) {
        var r = Fixture(Path.Combine(temp, "ownership"));
        Check(Safety.ClientPathProblem(Path.Combine(r.Root, "state", "mac-transaction.json"), r.Root, null, null) != null, "transaction metadata cannot overlap a chosen client folder");
        Put(r.Stage, "unrelated", "keep");
        Refuses(() => MacTransaction.Begin(r, "upgrade", Backup(r)));
        Check(File.Exists(Path.Combine(r.Stage, "unrelated")), "unrelated staging preserved");
        Directory.Delete(r.Stage, true);
        var tx = MacTransaction.Begin(r, "upgrade", Backup(r));
        Put(r.Stage, "partial", "copy");
        var backend = new MacLauncherBackend(r.Root, Path.Combine(temp, "bundle"));
        using (backend.AcquireLease()) {
            Check(backend.LoadStatus().Error != null, "status reports busy");
            Refuses(() => backend.Recover());
            Check(File.Exists(Path.Combine(r.Stage, "partial")), "busy status preserves active stage");
        }
        MacInstaller.Recover(r.Root);
        Check(!Directory.Exists(r.Stage) && Directory.Exists(r.Client), "aborted update removes owned staging only");
        tx = MacTransaction.Begin(r, "upgrade", Backup(r));
        File.WriteAllText(Path.Combine(r.Stage, InstallRecord.Marker), "foreign");
        Refuses(() => MacInstaller.Recover(r.Root));
        Check(File.Exists(MacTransaction.Journal(r.Root)), "ownership failure retains journal");
        File.WriteAllText(Path.Combine(r.Stage, InstallRecord.Marker), r.InstallId);
        MacInstaller.Recover(r.Root);
        var bad = Backup(r); bad.BackupPath = Path.Combine(temp, "unrelated-backup");
        Fill(r, bad.BackupPath, "keep");
        Atomic.Save(ClientUpgrade.BackupRecordPath(r.Root), bad);
        Refuses(() => MacInstaller.DeleteClientBackup(r.Root));
        Check(Directory.Exists(bad.BackupPath), "backup path must match record even with matching marker");
    }
    static void LegacyRecovery(string temp) {
        var r = Fixture(Path.Combine(temp, "legacy"));
        var backup = Backup(r);
        string pending = Path.Combine(r.Root, "state", "client-backup.pending.json");
        Atomic.Save(pending, backup);
        Directory.Move(r.Client, r.Backup);
        MacInstaller.Recover(r.Root);
        Check(InstallRecord.Load(r.Root).InstallId == r.InstallId && !File.Exists(pending), "legacy missing-copy recovery reads metadata without marker");
        Atomic.Save(pending, backup);
        Put(r.Client, ClientFacts.MacPinnedFiles[0], "mismatched");
        Refuses(() => MacInstaller.Recover(r.Root));
        Check(File.Exists(pending), "legacy recovery retains pointer on inconsistent copy");
    }
    static void LayoutAndRetry(string temp) {
        var builder = new PersistedAssemblyBuilder(new AssemblyName("Assembly-CSharp"), typeof(object).Assembly);
        var type = builder.DefineDynamicModule("client").DefineType("Network", TypeAttributes.Public);
        type.DefineField("CosmeticVersion", typeof(string), FieldAttributes.Public | FieldAttributes.Static | FieldAttributes.Literal).SetConstant("37.2");
        var il = type.DefineMethod("get_BranchName", MethodAttributes.Public | MethodAttributes.Static, typeof(string), Type.EmptyTypes).GetILGenerator();
        il.Emit(OpCodes.Ldstr, "37.2.0"); il.Emit(OpCodes.Ret); type.CreateType();
        string dll = Path.Combine(temp, "layout", ClientVersion.MacAssemblyPath);
        Directory.CreateDirectory(Path.GetDirectoryName(dll)); builder.Save(dll);
        Check(ClientVersion.Read(Path.Combine(temp, "layout")) == "37.2.0", "macOS assembly layout reads version");
        var tested = TestedClient.Compiled();
        Check(tested.Files.Keys.All(ClientFacts.MacPinnedFiles.Contains), "macOS manifest matches macOS layout");
        var facts = new ClientFacts { Version = tested.Version, Files = tested.Files };
        var busy = ClientPolicy.Decide(facts, tested, null, null, BindingResult.Passed, MacHost.IdleFailures(_ => true));
        var ready = ClientPolicy.Decide(facts, tested, null, null, BindingResult.Passed, MacHost.IdleFailures(_ => false));
        Check(busy.RetryRunning && busy.Kind == VerdictKind.Block && ready.Kind == VerdictKind.Allow, "process exit changes blocked to ready");
        Check(MacInstaller.EvaluateStagingSpace(100, 20).Kind == UpgradeSpaceKind.Insufficient, "staging cannot credit active client");
        Check(MacInstaller.EvaluateStagingSpace(100, 99).Kind == UpgradeSpaceKind.Insufficient, "a rollback backup never counts as free space");
        Check(MacInstaller.EvaluateStagingSpace(100, 100).Kind == UpgradeSpaceKind.WithRollback, "space that covers the stage permits rollback");
        string bound = Path.Combine(temp, "save-bound.txt"), saves = Path.Combine(temp, "saves");
        Put(temp, "save-bound.txt", "schema=1\nrunId=successor\nslotId=legacy\nprofilePath=" + Path.Combine(saves, "profile.xml"));
        Check(MacInstaller.SaveBound(bound, "successor", "legacy", saves), "successor save confirmation");
        Check(!MacInstaller.SaveBound(bound, "old-run", "legacy", saves), "stale confirmation refused");
        Check(!MacInstaller.SaveBound(bound, "successor", "another-slot", saves), "wrong save refused");
        string run = Guid.NewGuid().ToString("D"), token = Guid.NewGuid().ToString("N");
        Put(saves, "profile-switch.xml", "<ProfileSwitchRequest><Version>1</Version><RunId>" + run
            + "</RunId><Token>" + token + "</Token><TargetId>legacy</TargetId></ProfileSwitchRequest>");
        Check(MacInstaller.ReadSaveSwitch(0, saves, run, DateTime.UtcNow, out _) == null, "normal exit does not switch saves");
        Check(MacInstaller.ReadSaveSwitch(46, saves, run, DateTime.UtcNow, out string slot) == token && slot == "legacy", "exit 46 reads shared save-root request");
        Check(File.Exists(Path.Combine(saves, "profile-switch.xml")), "request preserved for successor");
        Refuses(() => MacInstaller.ReadSaveSwitch(46, saves, Guid.NewGuid().ToString("D"), DateTime.UtcNow, out _));
    }
    static void RollbackIntegrity(string temp) {
        var r = Fixture(Path.Combine(temp, "integrity"));
        string exe = ClientFacts.MacPinnedFiles[0];
        string saves = Path.Combine(temp, "integrity-saves");
        Directory.CreateDirectory(saves);
        string bundle = BundleDir(Path.Combine(temp, "integrity-bundle"), "0.6.0", "bundle-0.6", 3);
        Check(MacInstaller.InstalledFacts(r).Files[exe] == r.Files[exe], "legacy record keeps actual hash");
        Fill(r, r.Backup, "previous");
        var backup = Backup(r);
        backup.MacSourceExecutableSha256 = new string('a', 64);
        Atomic.Save(ClientUpgrade.BackupRecordPath(r.Root), backup);
        foreach (var file in new[] { exe, ClientIdentity.MacPaths[0], PublicNames.PluginPayloadPath }) {
            string path = Path.Combine(r.Backup, file);
            byte[] original = File.ReadAllBytes(path);
            File.WriteAllText(path, "corrupt");
            Refuses(() => MacInstaller.RollbackClient(r.Root, bundle, saves));
            Check(!File.Exists(MacTransaction.Journal(r.Root)) && !File.Exists(Path.Combine(r.Root, MacTransaction.Pending)),
                "bad backup refused before transaction");
            Check(File.ReadAllText(Path.Combine(r.Client, exe)) == "old", "active copy preserved");
            File.WriteAllBytes(path, original);
        }
        var restored = MacInstaller.RollbackClient(r.Root, bundle, saves).Record;
        var facts = MacInstaller.InstalledFacts(restored);
        Check(facts.Files[exe] == backup.MacSourceExecutableSha256, "rollback preserves original executable hash");
        int backups = 0;
        var warning = new Verdict { KindName = "Warning", Reasons = new[] { "untested" } };
        string Admit(bool accepted) => LaunchGate.Admit(r.Root, warning, facts, restored.ReleaseVersion, accepted, () => backups++);
        Refuses(() => Admit(false));
        Check(backups == 0 && Admit(true) == "warning" && Admit(true) == "warning" && backups == 1, "one backup on acceptance");
        Put(restored.Client, exe, "modified");
        Check(MacInstaller.InstalledFacts(restored).Files[exe] == Hashes.FileHash(Path.Combine(restored.Client, exe)),
            "changed executable keeps observed hash");
    }
    static void BusyClient(string temp) {
        var r = Fixture(Path.Combine(temp, "busy"));
        MacTransaction.Begin(r, "upgrade", Backup(r));
        var backend = new MacLauncherBackend(r.Root) { IdleFailures = () => new[] { ClientPolicy.GameRunning } };
        var status = backend.LoadStatus();
        Check(status.Record != null && status.Verdict.RetryRunning, "busy status can retry");
        Refuses(() => backend.Recover());
        Refuses(() => backend.RollbackClient());
        Refuses(() => backend.UpgradeClient(r.Source, true, true, null, default));
        Refuses(() => backend.Uninstall(false));
        Refuses(() => backend.BackupSaves());
        Check(Directory.Exists(r.Stage) && Directory.Exists(r.Client), "busy operations leave pending and active copies untouched");
    }
    static void SaveBackupRestore(string temp) {
        var r = Fixture(Path.Combine(temp, "save-backup-restore"));
        string bundle = BundleDir(Path.Combine(temp, "save-backup-bundle"), "0.6.0", "bundle", 23);
        string saves = Path.Combine(r.Root, "saves");
        string profile = Path.Combine(saves, "profile.xml");
        string config = Path.Combine(r.Client, "BepInEx", "config", "player.cfg");
        var backend = new MacLauncherBackend(r.Root, bundle) { SaveRoot = saves, IdleFailures = () => Array.Empty<string>() };
        const string MandatoryV13 = "<ClassXp><LocalClassXp><Hero>HERO_08</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_04</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_09</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_01</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_06</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_05</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_03</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_02</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_07</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_10</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_11</Hero><Xp>0</Xp></LocalClassXp></ClassXp><NextCustomDeckId>910000010</NextCustomDeckId>" + PackLedger;
        void WriteSave(int version) {
            Put(saves, "profile.xml", "<LocalProfileData><Version>" + (13 + version) + "</Version><PackRevealPending>false</PackRevealPending>" + MandatoryV13 + "</LocalProfileData>");
            Put(r.Client, "BepInEx/config/player.cfg", "config " + version);
        }

        WriteSave(1);
        var empty = backend.LoadStatus(syncPayload: false);
        Check(empty.CanBackupSaves && empty.CanRestoreSaves && empty.SaveBackups.Length == 0,
            "Restore saves stays available with zero internal backups: the player picks a .zip or profile file");
        Refuses(() => backend.RestoreBackup(null));
        Check(File.ReadAllText(profile).Contains("<Version>14"), "an empty restore leaves saves in place");
        var oldest = backend.BackupSaves();
        Check(backend.LoadStatus(syncPayload: false).CanRestoreSaves, "backup makes Restore saves available immediately");
        WriteSave(2);
        var newer = backend.BackupSaves();
        WriteSave(3);
        var damaged = backend.BackupSaves();
        Put(damaged.BackupDirectory, "saves/profile.xml", "corrupt");
        var available = backend.LoadStatus(syncPayload: false);
        Check(available.SaveBackups.Select(b => b.Id).SequenceEqual(new[] { newer.BackupId, oldest.BackupId })
            && available.SaveBackups[1].Path == oldest.BackupDirectory && DateTimeOffset.TryParse(available.SaveBackups[1].Utc, out _)
            && available.SaveBackups[1].From == r.ReleaseVersion, "macOS status lists verified backups newest first with metadata");

        backend.IdleFailures = () => new[] { ClientPolicy.GameRunning };
        var busy = backend.LoadStatus(syncPayload: false);
        Check(!busy.CanRestoreSaves && busy.Verdict.RetryRunning, "restore is disabled while Hearthstone runs");
        Refuses(() => backend.RestoreBackup(oldest.BackupId));
        backend.IdleFailures = () => Array.Empty<string>();
        Refuses(() => backend.RestoreBackup(damaged.BackupId));
        Check(File.ReadAllText(profile).Contains("<Version>16") && File.ReadAllText(config) == "config 3", "refusals preserve active saves and settings");

        var restored = backend.RestoreBackup(oldest.BackupId);
        Check(restored.BackupId == oldest.BackupId && File.ReadAllText(profile).Contains("<Version>14")
            && File.ReadAllText(config) == "config 1", "restore applies the selected older backup and its settings");
        Check(File.ReadAllText(Path.Combine(restored.MovedAsideTo, "saves", "profile.xml")).Contains("<Version>16")
            && restored.Message.Contains(restored.MovedAsideTo), "restore preserves replaced saves and reports their location");
        Check(backend.LoadStatus(syncPayload: false).SaveBackups.Select(b => b.Id).SequenceEqual(available.SaveBackups.Select(b => b.Id)),
            "both verified backups remain available after restore");

        // Portable Save-As / Open-File: a .zip the player picks, restorable even with no internal backups.
        string portable = Path.Combine(Path.GetDirectoryName(r.Root), "portable.zip");
        backend.BackupSavesToFile(portable);
        Check(File.Exists(portable), "Save-As writes the portable zip to the picked file");
        WriteSave(4);
        var fileRestored = backend.RestoreSavesFromFile(portable);
        Check(File.ReadAllText(profile).Contains("<Version>14") && File.ReadAllText(config) == "config 1"
            && fileRestored.Message != null, "Open-File restores saves and settings from the picked portable zip");
        backend.IdleFailures = () => new[] { ClientPolicy.GameRunning };
        Refuses(() => backend.BackupSavesToFile(portable));
        Refuses(() => backend.RestoreSavesFromFile(portable));
        backend.IdleFailures = () => Array.Empty<string>();
        Check(File.ReadAllText(profile).Contains("<Version>14"), "busy refusals leave the active saves in place");

        var engine = new UpdateEngine(r.Root, new MacUpdateHost(saves, backend.IdleFailures)) { MaxSaveSchema = 23 };
        engine.Fault = point => {
            if (point != "restore:aside") return;
            Refuses(() => backend.PrepareSavesFolder());
            Check(!Directory.Exists(saves), "opening Saves during restore cannot recreate the directory");
            throw new Crash();
        };
        using (backend.AcquireLease()) {
            try { engine.RestoreBackup(newer.BackupId); throw new Exception("Expected interrupted restore"); } catch (Crash) { }
        }
        Check(!Directory.Exists(saves), "interrupted restore moved the original saves aside");
        Refuses(() => backend.PrepareSavesFolder());
        Check(!Directory.Exists(saves), "opening Saves while recovery is pending cannot recreate the directory");
        Check(backend.LoadStatus(syncPayload: false).CanRestoreSaves && File.ReadAllText(profile).Contains("<Version>15")
            && File.ReadAllText(config) == "config 2", "macOS status completes both trees after interrupted restore");
        Check(backend.PrepareSavesFolder() == saves, "opening Saves works again after recovery");

        using (backend.AcquireLease()) {
            try { engine.RestoreBackup(oldest.BackupId); throw new Exception("Expected interrupted restore"); } catch (Crash) { }
        }
        backend.IdleFailures = () => new[] { ClientPolicy.GameRunning };
        var blocked = backend.LoadStatus(syncPayload: false);
        Check(blocked.Record != null && blocked.RecoveryBlocked && engine.RestorePending,
            "busy macOS status retains the installed record and blocks pending restore recovery");
        Refuses(() => backend.Uninstall(false));
        Check(backend.IsInstalled && engine.RestorePending, "busy uninstall preserves the record and pending restore");
        backend.IdleFailures = () => Array.Empty<string>();
        backend.Uninstall(false);
        Check(!backend.IsInstalled && !engine.RestorePending && File.ReadAllText(profile).Contains("<Version>14"),
            "macOS uninstall finishes the pending restore before removing the installation record");
    }
    static void ToolChecks(string temp) {
        const string denial = "nc: connectx to 127.0.0.1 port 1 (tcp) failed: Operation not permitted";
        Check(MacHost.NetworkDenied(1, denial) && !MacHost.NetworkDenied(0, denial), "require failed network connection");
        foreach (string error in new[] { "", "sandbox-exec: syntax error", "sandbox-exec: /usr/bin/nc: Permission denied",
            "nc: connectx to 127.0.0.1 port 1 (tcp) failed: Connection refused" })
            Check(!MacHost.NetworkDenied(1, error), "unrelated tool failure refused");
        if (!OperatingSystem.IsMacOS()) return;
        var result = MacHost.RunTool("/bin/sh", new[] { "-c", "head -c 1048576 /dev/zero >&2; echo done" });
        Check(result.ExitCode == 0 && result.StdErr.Length == 1048576 && result.StdOut.Trim() == "done", "both pipes drained");
        string profile = MacHost.WriteOfflineProfile(temp);
        MacHost.VerifySandboxBlocksNetwork(profile);
        File.WriteAllText(profile, "invalid profile");
        Refuses(() => MacHost.VerifySandboxBlocksNetwork(profile));
    }
    static void NativeCopy(string temp) {
        if (!OperatingSystem.IsMacOS()) { Console.WriteLine("Native APFS copy check runs on macOS only."); return; }
        var r = Fixture(Path.Combine(temp, "native-copy"));
        string source = Path.Combine(temp, "native-source");
        Put(source, "nested/file", "copied");
        MacTransaction.Begin(r, "upgrade", Backup(r));
        MacHost.CloneOrCopyDirectory(source, r.Stage);
        Check(File.ReadAllText(Path.Combine(r.Stage, "nested", "file")) == "copied", "native copy keeps source contents at staging root");
        Check(InstallRecord.OwnsCopy(r.Stage, r.InstallId), "native copy preserves ownership marker");
        MacInstaller.Recover(r.Root);
    }

    // #1: the lease is keyed by the root's text, so every spelling of the same folder shares one lease.
    static void LeaseSpelling(string temp) {
        string root = Path.Combine(temp, "spelling");
        Directory.CreateDirectory(root);
        var backend = new MacLauncherBackend(root);
        var trailing = new MacLauncherBackend(root + Path.DirectorySeparatorChar);
        Check(Safety.Same(backend.Root, trailing.Root), "one spelling per root");
        using (backend.AcquireLease())
            Refuses(() => trailing.AcquireLease());
    }

    // #2: a backup is restored only when it is whole: every pinned file recorded, and the copy itself complete.
    static void BackupCompleteness(string temp) {
        var r = Fixture(Path.Combine(temp, "backup-nopin"));
        Fill(r, r.Backup, "previous");
        var missing = Backup(r);
        missing.Files = new Dictionary<string,string>(missing.Files);
        missing.Files.Remove(ClientFacts.MacPinnedFiles[0]);
        Atomic.Save(ClientUpgrade.BackupRecordPath(r.Root), missing);
        Refuses(() => MacInstaller.RollbackClient(r.Root, null));
        Check(!File.Exists(MacTransaction.Journal(r.Root)) && !File.Exists(Path.Combine(r.Root, MacTransaction.Pending)),
            "unrecorded pinned file refused without a pending journal");
        Check(File.ReadAllText(Path.Combine(r.Client, ClientFacts.MacPinnedFiles[0])) == "old", "active copy preserved");
        Check(Directory.Exists(r.Backup), "refused backup kept");
        foreach (string absent in new[] { "Data/OSX/dbf.unity3d", "Strings" }) {
            var r2 = Fixture(Path.Combine(temp, "backup-no-" + absent.Replace('/', '-')));
            Fill(r2, r2.Backup, "previous");
            string path = Path.Combine(r2.Backup, absent);
            if (File.Exists(path)) File.Delete(path); else Directory.Delete(path, true);
            Atomic.Save(ClientUpgrade.BackupRecordPath(r2.Root), Backup(r2));
            Refuses(() => MacInstaller.RollbackClient(r2.Root, null));
            Check(!File.Exists(MacTransaction.Journal(r2.Root)) && !File.Exists(Path.Combine(r2.Root, MacTransaction.Pending)),
                "incomplete backup refused before the transaction (" + absent + ")");
            Check(File.ReadAllText(Path.Combine(r2.Client, ClientFacts.MacPinnedFiles[0])) == "old", "active copy preserved (" + absent + ")");
            Check(Directory.Exists(r2.Backup), "incomplete backup kept (" + absent + ")");
        }
    }

    sealed class PassedBindings : IBindingCheck { public BindingResult Check(string folder) => BindingResult.Passed; }
    sealed class VirtualClock : ILaunchClock { long now; public long Elapsed() => now; public void Sleep(int ms) => now += ms; }
    sealed class FakeGame : IGameProcess {
        internal bool exited, killed, reaped; internal int code;
        public bool HasExited => exited;
        public int ExitCode => code;
        public void Kill() { killed = true; exited = true; }
        public void WaitForExit() { reaped = true; exited = true; }
        public void Dispose() { }
    }

    // A virtual clock whose sleeps can fail mid-handshake, so the supervised wait's exceptional exit is exercised.
    sealed class ThrowingClock : ILaunchClock {
        long now;
        internal bool throwOnSleep;
        public long Elapsed() => now;
        public void Sleep(int ms) { if (throwOnSleep) throw new Crash(); now += ms; }
    }
    static string SaveSwitchRequest(string saves, string run) => "<ProfileSwitchRequest><Version>1</Version><RunId>" + run
        + "</RunId><Token>" + new string('b', 32) + "</Token><TargetId>legacy</TargetId></ProfileSwitchRequest>";

    // #3: the startup handshake confirms this launch (run and user), bounds the wait, and never leaves a grant behind.
    static void Handshake(string temp) {
        string root = Path.Combine(temp, "handshake");
        var r = Fixture(root);
        string reports = Path.Combine(root, "reports");
        string saves = Path.Combine(temp, "handshake-saves");
        Directory.CreateDirectory(saves);

        Check(MacInstaller.PluginLoaded(new[] { "run", "user" }, "run", "user"), "marker accepted");
        Check(!MacInstaller.PluginLoaded(new[] { "another-run", "user" }, "run", "user"), "another run's marker refused");
        Check(!MacInstaller.PluginLoaded(new[] { "run", "someone-else" }, "run", "user"), "another user's marker refused");
        Check(!MacInstaller.PluginLoaded(new[] { "run" }, "run", "user"), "marker without a user refused");

        string Refusal(LaunchHost host) { try { MacInstaller.RunGame(root, true, null, host); } catch (InvalidOperationException e) { return e.Message; } throw new Exception("Expected refusal"); }
        LaunchHost Host(Func<GameStart, FakeGame> start, VirtualClock clock) => new LaunchHost {
            IdleFailures = () => new string[0], Binding = new PassedBindings(), SaveRoot = saves, Identity = "tester",
            BackupSaves = _ => null, Start = start, Clock = clock };

        // Startup timeout: nothing confirms and the game never exits, so the wait ends and the game is killed.
        var hanging = new FakeGame();
        var timeout = new VirtualClock();
        Check(Refusal(Host(_ => hanging, timeout)) == LaunchStop.TimeoutMessage, "startup without confirmation is bounded");
        Check(hanging.killed, "unconfirmed start is killed");
        Check(!File.Exists(LaunchGrant.PathIn(reports)), "a failed launch leaves no grant");

        // An exit before the plugin confirmed, exit 0 included, is a launch that never loaded SoloStone.
        var exited0 = new FakeGame { code = 0 }; exited0.exited = true;
        Check(Refusal(Host(_ => exited0, new VirtualClock())) == LaunchStop.NoConfirmMessage, "unconfirmed exit refused");
        Check(!exited0.killed, "already exited, not killed");
        Check(!File.Exists(LaunchGrant.PathIn(reports)), "a failed launch leaves no grant");

        // Stale markers cannot confirm: only this run's file does, and only SoloStone's own temp shapes are removed.
        var game = new FakeGame();
        GameStart last = null;
        string ours = "plugin-loaded.txt." + new string('a', 32) + ".tmp";
        Put(root, "reports/plugin-loaded.txt", "an-old-run\ntester\n");
        Put(root, "reports/plugin-loaded.txt.tmp", "foreign");
        Put(root, "reports/" + ours, "ours");
        Check(MacInstaller.RunGame(root, true, null, Host(start => { last = start;
            Put(root, "reports/plugin-loaded.txt", start.RunId + "\ntester\n"); return game; }, new VirtualClock())) == 0,
            "a clean marker room starts the game");
        Check(game.exited, "game ran to its own exit");
        Check(File.ReadAllLines(Path.Combine(reports, "plugin-loaded.txt"))[0] == last.RunId, "only this run's marker confirms");
        Check(File.Exists(Path.Combine(reports, "plugin-loaded.txt.tmp")), "a foreign temp file is not ours to delete");
        Check(!File.Exists(Path.Combine(reports, ours)), "SoloStone's own stale temps are removed");
        Check(!File.Exists(LaunchGrant.PathIn(reports)), "grant removed after a good start");
    }

    // #4: a save switch restarts the game, so admission, idle and integrity run again on the relaunch, and the
    // accepted warning is not paid twice. Each scenario gets a fresh root: the save backup is paid once per install.
    static void SaveSwitchLoop(string temp) {
        string reportsOf(string root) => Path.Combine(root, "reports");
        string saves = Path.Combine(temp, "switch-saves");
        Directory.CreateDirectory(saves);

        // Battle.net opened while the first run exited for a save switch: the relaunch is refused.
        string root = Path.Combine(temp, "switch-blocked");
        var r = Fixture(root);
        int backups = 0, starts = 0;
        var busy = new List<string>();
        var host = new LaunchHost {
            IdleFailures = () => busy.ToArray(), Binding = new PassedBindings(), SaveRoot = saves, Identity = "tester",
            BackupSaves = _ => { backups++; return null; },
            Start = start => { starts++; busy.Add(ClientPolicy.BattleRunning);
                Put(root, "reports/plugin-loaded.txt", start.RunId + "\ntester\n");
                Put(saves, "profile-switch.xml", SaveSwitchRequest(saves, start.RunId));
                return new FakeGame { code = Health.ExitSaveSwitch }; },
            Clock = new VirtualClock() };
        string refused = null;
        try { MacInstaller.RunGame(root, true, null, host); } catch (InvalidOperationException e) { refused = e.Message; }
        Check(refused != null && refused.Contains(ClientPolicy.BattleRunning), "the relaunch re-checks admission");
        Check(starts == 1, "a blocked relaunch never starts the game");
        Check(backups == 1, "saves backed up once, before the first start");
        Check(!File.Exists(LaunchGrant.PathIn(reportsOf(root))), "grant removed from the refused relaunch");

        // Clean relaunch: the successor binds the selected save, and the backup is not made twice.
        string root2 = Path.Combine(temp, "switch-clean");
        var r2 = Fixture(root2);
        backups = 0; starts = 0;
        string boundRun = null;
        var host2 = new LaunchHost {
            IdleFailures = () => new string[0], Binding = new PassedBindings(), SaveRoot = saves, Identity = "tester",
            BackupSaves = _ => { backups++; return null; },
            Start = start => { starts++;
                Put(root2, "reports/plugin-loaded.txt", start.RunId + "\ntester\n");
                Put(saves, "profile-switch.xml", SaveSwitchRequest(saves, start.RunId));
                if (start.SaveSwitch) { boundRun = start.RunId;
                    Put(root2, "reports/save-bound.txt", "schema=1\nrunId=" + start.RunId + "\nslotId=legacy\nprofilePath=" + Path.Combine(saves, "profile.xml"));
                    return new FakeGame();
                }
                return new FakeGame { code = Health.ExitSaveSwitch }; },
            Clock = new VirtualClock() };
        Check(MacInstaller.RunGame(root2, true, null, host2) == 0, "the save switch relaunches once");
        Check(starts == 2 && boundRun != null, "two starts, the successor confirmed");
        Check(backups == 1, "a save switch never backs up twice");
        Check(!File.Exists(LaunchGrant.PathIn(reportsOf(root2))), "grant removed after the switch");

        // The successor must confirm the selected save: the wait is bounded and the game is stopped.
        string root3 = Path.Combine(temp, "switch-timeout");
        var r3 = Fixture(root3);
        starts = 0;
        var silent = new FakeGame();
        var host3 = new LaunchHost {
            IdleFailures = () => new string[0], Binding = new PassedBindings(), SaveRoot = saves, Identity = "tester",
            BackupSaves = _ => null,
            Start = start => { starts++;
                Put(root3, "reports/plugin-loaded.txt", start.RunId + "\ntester\n");
                Put(saves, "profile-switch.xml", SaveSwitchRequest(saves, start.RunId));
                return start.SaveSwitch ? silent : new FakeGame { code = Health.ExitSaveSwitch }; },
            Clock = new VirtualClock() };
        string unbound = null;
        try { MacInstaller.RunGame(root3, true, null, host3); } catch (InvalidOperationException e) { unbound = e.Message; }
        Check(unbound == "The selected save was not confirmed. SoloStone was stopped; saves were preserved.",
            "the save-bound wait is bounded");
        Check(starts == 2 && silent.killed, "an unbound successor is stopped");
        Check(!File.Exists(LaunchGrant.PathIn(reportsOf(root3))), "grant removed from the stopped successor");
    }

    // #5: an interrupted transaction behind a busy machine is a blocked recovery, not "not set up"; it recovers once idle.
    static void BusyRecovery(string temp) {
        string root = Path.Combine(temp, "busy-setup");
        var r = Fixture(root);
        Directory.Delete(r.Client, true); File.Delete(Path.Combine(root, "install.json"));
        MacTransaction.Begin(r, "setup");
        var backend = new MacLauncherBackend(root) { IdleFailures = () => new[] { ClientPolicy.GameRunning } };
        var busy = backend.LoadStatus();
        Check(busy.Record == null && busy.RecoveryBlocked && busy.Verdict != null && busy.Verdict.RetryRunning && !busy.SetupOffered,
            "a busy interrupted setup is blocked, not offered as fresh");
        backend.IdleFailures = () => new string[0];
        var idle = backend.LoadStatus();
        Check(idle.Record == null && !idle.RecoveryBlocked && idle.SetupOffered, "once idle, the interrupted setup offers setup again");
        Check(!File.Exists(MacTransaction.Journal(root)) && !File.Exists(Path.Combine(root, MacTransaction.Pending)), "setup transaction recovered");

        string root2 = Path.Combine(temp, "busy-upgrade");
        var r2 = Fixture(root2);
        var tx = MacTransaction.Begin(r2, "upgrade", Backup(r2));
        Fill(r2, r2.Stage, "new");
        r2.ClientVersion = "new";
        MacTransaction.Checkpoint = at => { if (at == "previous-moved") throw new Crash(); };
        try { tx.Commit(r2); } catch (Crash) { }
        finally { MacTransaction.Checkpoint = null; }
        Check(!Directory.Exists(r2.Client), "the copy is aside after the interruption");
        var backend2 = new MacLauncherBackend(root2) { IdleFailures = () => new[] { ClientPolicy.GameRunning } };
        var blocked = backend2.LoadStatus();
        Check(blocked.Record == null && blocked.RecoveryBlocked && blocked.Verdict != null && blocked.Verdict.RetryRunning && !blocked.SetupOffered,
            "a busy interrupted upgrade is blocked, not offered as fresh");
        backend2.IdleFailures = () => new string[0];
        var done = backend2.LoadStatus();
        Check(done.Record != null && !done.RecoveryBlocked && done.Record.ClientVersion == "new", "recovery completes once idle");
        Check(Directory.Exists(r2.Client) && !File.Exists(MacTransaction.Journal(root2)), "the client copy is back after recovery");
    }

    // #6: an empty scratch shell (its marker already deleted) is cleaned, an unmarked non-empty one is refused, and
    // uninstall copes with an empty or missing client dir under a leftover install.json.
    static void ScratchAndUninstall(string temp) {
        var r = Fixture(Path.Combine(temp, "scratch-empty"));
        MacTransaction.Begin(r, "upgrade", Backup(r));
        File.Delete(Path.Combine(r.Stage, InstallRecord.Marker));
        MacInstaller.Recover(r.Root);
        Check(!Directory.Exists(r.Stage) && !File.Exists(MacTransaction.Journal(r.Root)) && !File.Exists(Path.Combine(r.Root, MacTransaction.Pending)),
            "an empty scratch shell is recovered");
        Check(Directory.Exists(r.Client), "the active copy is kept");

        var r2 = Fixture(Path.Combine(temp, "scratch-unmarked"));
        MacTransaction.Begin(r2, "upgrade", Backup(r2));
        File.Delete(Path.Combine(r2.Stage, InstallRecord.Marker));
        Put(r2.Stage, "junk", "keep");
        Refuses(() => MacInstaller.Recover(r2.Root));
        Check(File.Exists(MacTransaction.Journal(r2.Root)), "an unmarked non-empty scratch is refused with its journal kept");
        Check(Directory.Exists(r2.Stage) && Directory.Exists(r2.Client), "nothing is removed on the refusal");

        var r3 = Fixture(Path.Combine(temp, "uninstall-shell"));
        Directory.Delete(r3.Client, true); Directory.CreateDirectory(r3.Client);
        MacInstaller.Uninstall(r3.Root, false);
        Check(!Directory.Exists(r3.Client) && !File.Exists(Path.Combine(r3.Root, "install.json")), "an empty client shell uninstalls");
        Check(!Directory.Exists(Path.Combine(r3.Root, "state")), "launcher state removed");

        var r4 = Fixture(Path.Combine(temp, "uninstall-missing"));
        Directory.Delete(r4.Client, true);
        MacInstaller.Uninstall(r4.Root, false);
        Check(!File.Exists(Path.Combine(r4.Root, "install.json")) && !Directory.Exists(r4.Client), "a missing client dir uninstalls");
    }

    // #7: deleteSaves is the only thing that takes the saves and the backups; the launcher's own state always goes.
    static void UninstallSaves(string temp) {
        var r = Fixture(Path.Combine(temp, "uninstall-saves"));
        string saves = Path.Combine(temp, "saves-deleted");
        Put(saves, "profile.xml", "<LocalProfileData><Version>1</Version><PackRevealPending>false</PackRevealPending></LocalProfileData>");
        Put(r.Root, "backups/20240101T000000000Z-a/manifest.json", "{}");
        Put(r.Root, "state/accepted-warnings.json", "{\"keys\":[]}");
        MacInstaller.Uninstall(r.Root, true, saves);
        Check(!Directory.Exists(saves), "deleteSaves removes the saves");
        Check(!Directory.Exists(Path.Combine(r.Root, "backups")), "deleteSaves removes the root's backups too");
        Check(!Directory.Exists(Path.Combine(r.Root, "state")), "state removed during uninstall");
        Check(!File.Exists(Path.Combine(r.Root, "install.json")) && !Directory.Exists(r.Client), "uninstalled");

        var r2 = Fixture(Path.Combine(temp, "uninstall-keep"));
        string saves2 = Path.Combine(temp, "saves-kept");
        Put(saves2, "profile.xml", "<LocalProfileData><Version>1</Version><PackRevealPending>false</PackRevealPending></LocalProfileData>");
        Put(r2.Root, "backups/20240101T000000000Z-a/manifest.json", "{}");
        Put(r2.Root, "state/accepted-warnings.json", "{\"keys\":[]}");
        MacInstaller.Uninstall(r2.Root, false, saves2);
        Check(Directory.Exists(saves2), "saves kept without deleteSaves");
        Check(Directory.Exists(Path.Combine(r2.Root, "backups")), "backups kept without deleteSaves");
        Check(!Directory.Exists(Path.Combine(r2.Root, "state")), "state removed without deleteSaves");
        Check(!File.Exists(Path.Combine(r2.Root, "install.json")), "uninstalled");
    }

    // #8: the bundled payload syncs up, never down, and never onto saves a newer schema wrote.
    static void PayloadSync(string temp) {
        string saves = Path.Combine(temp, "sync-saves");
        Put(saves, "profile.xml", "<LocalProfileData><Version>23</Version><PackRevealPending>false</PackRevealPending><ClassXp><LocalClassXp><Hero>HERO_08</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_04</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_09</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_01</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_06</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_05</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_03</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_02</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_07</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_10</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_11</Hero><Xp>0</Xp></LocalClassXp></ClassXp><NextCustomDeckId>910000010</NextCustomDeckId>" + PackLedger + "</LocalProfileData>");
        Check(Saves.Scan(saves).MaxVersion == 23, "the save scan reads the schema version");

        var r = Fixture(Path.Combine(temp, "sync-upgrade"));
        string plugin = PublicNames.PluginPayloadPath;
        string newer = BundleDir(Path.Combine(temp, "bundle-newer"), "0.7.0", "payload-0.7", 23);
        Check(MacInstaller.SyncBundledPayloadIfNeeded(r.Root, newer, saves) == "0.7.0", "a newer bundled payload syncs");
        Check(File.ReadAllText(Path.Combine(r.Client, plugin)) == "payload-0.7", "the payload file was replaced");
        Check(InstallRecord.Load(r.Root).ReleaseVersion == "0.7.0", "the record carries the synced version");

        string older = BundleDir(Path.Combine(temp, "bundle-older"), "0.5.0", "payload-0.5", 23);
        Check(MacInstaller.SyncBundledPayloadIfNeeded(r.Root, older, saves) == null, "an older bundled payload is refused");
        Check(File.ReadAllText(Path.Combine(r.Client, plugin)) == "payload-0.7", "a refused downgrade changes nothing");
        Check(InstallRecord.Load(r.Root).ReleaseVersion == "0.7.0", "a refused downgrade keeps the record");

        string stale = BundleDir(Path.Combine(temp, "bundle-stale"), "0.8.0", "payload-0.8", 22);
        Check(MacInstaller.SyncBundledPayloadIfNeeded(r.Root, stale, saves) == null, "a payload for an older save schema is refused");
        Check(File.ReadAllText(Path.Combine(r.Client, plugin)) == "payload-0.7", "a refused schema change changes nothing");
        Check(InstallRecord.Load(r.Root).ReleaseVersion == "0.7.0", "a refused schema change keeps the record");

        string profile = Path.Combine(saves, "profile.xml");
        string reset = File.ReadAllText(profile).Replace("<Version>23</Version>", "<Version>24</Version>")
            .Replace("</LocalProfileData>", "<StandardSeason>2</StandardSeason></LocalProfileData>");
        File.WriteAllText(profile, reset);
        string beforeSeasons = BundleDir(Path.Combine(temp, "bundle-v23"), "0.8.0", "payload-v23", 23);
        Check(Saves.Scan(saves).MaxVersion == 24 && MacInstaller.SyncBundledPayloadIfNeeded(r.Root, beforeSeasons, saves) == null
            && File.ReadAllText(profile) == reset && File.ReadAllText(Path.Combine(r.Client, plugin)) == "payload-0.7",
            "a V23 bundle cannot replace the payload over a V24 season reset");

        string chapters = reset.Replace("<Version>24</Version>", "<Version>25</Version>")
            .Replace("</LocalProfileData>", "<Runs><LocalRunSlot><Run><ChapterId>first</ChapterId></Run></LocalRunSlot></Runs></LocalProfileData>");
        File.WriteAllText(profile, chapters);
        string beforeChapters = BundleDir(Path.Combine(temp, "bundle-v24"), "0.8.0", "payload-v24", 24);
        Check(Saves.Scan(saves).MaxVersion == 25 && MacInstaller.SyncBundledPayloadIfNeeded(r.Root, beforeChapters, saves) == null
            && File.ReadAllText(profile) == chapters && File.ReadAllText(Path.Combine(r.Client, plugin)) == "payload-0.7",
            "a V24 bundle cannot replace the payload over a V25 chapter save");
    }

    // #9: a cancelled or space-refused upgrade never costs the existing rollback backup.
    static void UpgradeBackupSafety(string temp) {
        var r = Fixture(Path.Combine(temp, "upgrade-space"));
        Fill(r, r.Backup, "previous");
        Atomic.Save(ClientUpgrade.BackupRecordPath(r.Root), Backup(r));
        string source = Path.Combine(temp, "upgrade-source");
        SourceClient(source);
        string saves = Path.Combine(temp, "upgrade-saves");
        Directory.CreateDirectory(saves);
        // The bundle proves itself with a release.json, so the payload compatibility check passes and the
        // free-space behaviour below is what is under test.
        string bundle = BundleDir(Path.Combine(temp, "upgrade-bundle"), "0.6.0", "payload", 1);

        Cancels(() => MacInstaller.UpgradeClient(r.Root, source, true, true, bundle, null,
            new CancellationToken(true), new PassedBindings()));
        Check(Directory.Exists(r.Backup) && File.Exists(ClientUpgrade.BackupRecordPath(r.Root))
            && File.ReadAllText(Path.Combine(r.Backup, ClientFacts.MacPinnedFiles[0])) == "previous",
            "a cancelled upgrade preserves the rollback backup");

        var real = MacInstaller.FreeBytes;
        try {
            // The plan passes, but the fresh read before the backup is retired refuses: the backup is kept.
            int reads = 0;
            MacInstaller.FreeBytes = _ => ++reads == 1 ? long.MaxValue : 1024;
            Refuses(() => MacInstaller.UpgradeClient(r.Root, source, true, true, bundle, null, CancellationToken.None, new PassedBindings(), saves));
            Check(reads == 2, "free space is read again before the backup is retired");
        }
        finally { MacInstaller.FreeBytes = real; }
        Check(Directory.Exists(r.Backup) && File.Exists(ClientUpgrade.BackupRecordPath(r.Root))
            && File.ReadAllText(Path.Combine(r.Backup, ClientFacts.MacPinnedFiles[0])) == "previous",
            "a space-refused upgrade preserves the rollback backup");

        var real2 = MacInstaller.FreeBytes;
        try {
            MacInstaller.FreeBytes = _ => 1024;
            Refuses(() => MacInstaller.UpgradeClient(r.Root, source, true, true, bundle, null, CancellationToken.None, new PassedBindings(), saves));
        }
        finally { MacInstaller.FreeBytes = real2; }
        Check(Directory.Exists(r.Backup) && File.Exists(ClientUpgrade.BackupRecordPath(r.Root)), "a refused plan preserves the rollback backup");
    }

    // #10: a cancel that arrives while the free space is read, right before the backup is retired, still keeps the backup.
    static void CancelBeforeBackupDelete(string temp) {
        var r = Fixture(Path.Combine(temp, "cancel-before-delete"));
        Fill(r, r.Backup, "previous");
        Atomic.Save(ClientUpgrade.BackupRecordPath(r.Root), Backup(r));
        string source = Path.Combine(temp, "cancel-source");
        SourceClient(source);
        string saves = Path.Combine(temp, "cancel-saves");
        Directory.CreateDirectory(saves);
        string bundle = BundleDir(Path.Combine(temp, "cancel-bundle"), "0.6.0", "payload", 1);
        var cts = new CancellationTokenSource();
        var real = MacInstaller.FreeBytes;
        try {
            // The plan's own read is what cancels; the next check, before DeleteClientBackup, must throw on it.
            MacInstaller.FreeBytes = _ => { cts.Cancel(); return long.MaxValue; };
            Cancels(() => MacInstaller.UpgradeClient(r.Root, source, true, true, bundle, null, cts.Token, new PassedBindings(), saves));
        }
        finally { MacInstaller.FreeBytes = real; }
        Check(Directory.Exists(r.Backup) && File.Exists(ClientUpgrade.BackupRecordPath(r.Root))
            && File.ReadAllText(Path.Combine(r.Backup, ClientFacts.MacPinnedFiles[0])) == "previous",
            "a cancel during the space read preserves the rollback backup");
        Check(Directory.Exists(r.Client) && !Directory.Exists(r.Stage) && !File.Exists(MacTransaction.Journal(r.Root)),
            "a cancel during the space read changes nothing");
    }

    // #11: recovery refuses to publish an incomplete copy or partial metadata, and keeps every copy while it refuses.
    static void RecoveryIncompleteClient(string temp) {
        // A torn move: the staged copy arrived as the client but lost a file before recovery ran.
        string root = Path.Combine(temp, "recovery-torn");
        var r = Fixture(root);
        var backup = Backup(r);
        var tx = MacTransaction.Begin(r, "upgrade", backup);
        Fill(r, r.Stage, "new");
        r.ClientVersion = "new";
        MacTransaction.Checkpoint = at => { if (at == "incoming-moved") throw new Crash(); };
        try { tx.Commit(r); } catch (Crash) { }
        finally { MacTransaction.Checkpoint = null; }
        File.Delete(Path.Combine(r.Client, "Data/OSX/dbf.unity3d"));
        Refuses(() => MacInstaller.Recover(root));
        Check(File.ReadAllText(Path.Combine(root, "install.json")).Contains("\"old\"")
            || InstallRecord.Load(root).ClientVersion == "old", "a torn copy is not published");
        Check(Directory.Exists(r.Backup), "the previous copy survives a refused recovery");
        Check(File.Exists(MacTransaction.Journal(root)) && File.Exists(Path.Combine(root, MacTransaction.Pending)),
            "recovery metadata survives a refused recovery");
        Check(!File.Exists(ClientUpgrade.BackupRecordPath(root)), "no rollback record published for a torn copy");

        // A partial record: the pending record lost a pinned file's hash.
        string root2 = Path.Combine(temp, "recovery-partial-record");
        var r2 = Fixture(root2);
        var tx2 = MacTransaction.Begin(r2, "upgrade", Backup(r2));
        Fill(r2, r2.Stage, "new");
        r2.ClientVersion = "new";
        MacTransaction.Checkpoint = at => { if (at == "incoming-moved") throw new Crash(); };
        try { tx2.Commit(r2); } catch (Crash) { }
        finally { MacTransaction.Checkpoint = null; }
        string pending = Path.Combine(root2, MacTransaction.Pending);
        var partial = Json.Read<InstallRecord>(pending);
        partial.Files.Remove(ClientFacts.MacPinnedFiles[0]);
        Atomic.Save(pending, partial);
        Refuses(() => MacInstaller.Recover(root2));
        Check(InstallRecord.Load(root2).ClientVersion == "old", "a partial record is never published");
        Check(Directory.Exists(r2.Client) && Directory.Exists(r2.Backup), "both copies survive a partial record");
        Check(File.Exists(MacTransaction.Journal(root2)) && File.Exists(pending), "recovery metadata survives a partial record");
    }

    // #12: Commit checks the staged copy before it says Ready, and recovery cleans an already-ready bad copy.
    static void CommitRejectsIncompleteStaging(string temp) {
        // A staged copy missing a file never becomes Ready: nothing is published.
        string root = Path.Combine(temp, "commit-incomplete");
        var r = Fixture(root);
        var tx = MacTransaction.Begin(r, "upgrade", Backup(r));
        Fill(r, r.Stage, "new");
        File.Delete(Path.Combine(r.Stage, "Data/OSX/asset_manifest.unity3d"));
        Refuses(() => tx.Commit(r));
        var journal = Json.Read<MacTransaction>(MacTransaction.Journal(root));
        Check(!journal.Ready, "an incomplete staging copy never marks the journal Ready");
        Check(InstallRecord.Load(root).ClientVersion == "old", "an incomplete staging copy publishes nothing");
        Check(Directory.Exists(r.Client), "the active copy is untouched by the refusal");

        // The same for a record whose pinned hashes are incomplete.
        string root2 = Path.Combine(temp, "commit-partial-record");
        var r2 = Fixture(root2);
        var tx2 = MacTransaction.Begin(r2, "upgrade", Backup(r2));
        Fill(r2, r2.Stage, "new");
        r2.Files.Remove(ClientFacts.MacPinnedFiles[0]);
        Refuses(() => tx2.Commit(r2));
        Check(!Json.Read<MacTransaction>(MacTransaction.Journal(root2)).Ready, "a partial record never marks the journal Ready");
        Check(InstallRecord.Load(root2).ClientVersion == "old", "a partial record publishes nothing");

        // Recovery of an already-ready invalid staging copy aborts cleanly while the original client is intact.
        string root3 = Path.Combine(temp, "commit-ready-invalid");
        var r3 = Fixture(root3);
        var tx3 = MacTransaction.Begin(r3, "upgrade", Backup(r3));
        Fill(r3, r3.Stage, "new");
        r3.ClientVersion = "new";
        MacTransaction.Checkpoint = at => { if (at == "ready") throw new Crash(); };
        try { tx3.Commit(r3); } catch (Crash) { }
        finally { MacTransaction.Checkpoint = null; }
        Put(r3.Stage, ClientFacts.MacPinnedFiles[0], "corrupt");
        string note = MacInstaller.Recover(root3);
        Check(note != null && note.Contains("invalid prepared client copy"), "recovery removes an invalid ready copy");
        Check(!File.Exists(MacTransaction.Journal(root3)) && !File.Exists(Path.Combine(root3, MacTransaction.Pending)),
            "the cleared transaction leaves no metadata");
        Check(Directory.Exists(r3.Client) && File.ReadAllText(Path.Combine(r3.Client, ClientFacts.MacPinnedFiles[0])) == "old",
            "the original client survives the aborted staging");
        Check(!Directory.Exists(r3.Stage), "the invalid staging copy is removed");
        Check(InstallRecord.Load(root3).ClientVersion == "old", "the aborted staging publishes nothing");
    }

    // #13: an arbitrary folder without install.json refuses uninstall and keeps its state and backups.
    static void UninstallArbitraryRoot(string temp) {
        string root = Path.Combine(temp, "uninstall-arbitrary");
        Put(root, "state/offline-profile.sb", "profile");
        Put(root, "backups/20240101T000000000Z-a/backup.json", "{}");
        Refuses(() => MacInstaller.Uninstall(root, false));
        Refuses(() => MacInstaller.Uninstall(root, true));
        Check(Directory.Exists(Path.Combine(root, "state")) && Directory.Exists(Path.Combine(root, "backups")),
            "an arbitrary root keeps its state and backups");
        Check(!File.Exists(Path.Combine(root, "install.json")), "an arbitrary root never gains an install record");
    }

    // #14: an exception inside either handshake wait still kills, reaps the game and removes the grant.
    static void HandshakeExceptions(string temp) {
        string root = Path.Combine(temp, "handshake-exception");
        var r = Fixture(root);
        string reports = Path.Combine(root, "reports");
        string saves = Path.Combine(temp, "handshake-exception-saves");
        Directory.CreateDirectory(saves);

        // The plugin-loaded wait itself fails: the game never ran confirmed.
        var first = new FakeGame();
        var clock = new ThrowingClock { throwOnSleep = true };
        try {
            MacInstaller.RunGame(root, true, null, new LaunchHost {
                IdleFailures = () => new string[0], Binding = new PassedBindings(), SaveRoot = saves, Identity = "tester",
                BackupSaves = _ => null, Start = _ => first, Clock = clock });
            throw new Exception("Expected the failing wait to surface");
        }
        catch (Crash) { }
        Check(first.killed && first.reaped, "a failing startup wait kills and reaps the game");
        Check(!File.Exists(LaunchGrant.PathIn(reports)), "a failing startup wait leaves no grant");

        // The save-bound wait fails on the relaunch: the successor is stopped and reaped too.
        var successor = new FakeGame();
        var clock2 = new ThrowingClock();
        try {
            MacInstaller.RunGame(root, true, null, new LaunchHost {
                IdleFailures = () => new string[0], Binding = new PassedBindings(), SaveRoot = saves, Identity = "tester",
                BackupSaves = _ => null,
                Start = start => {
                    Put(root, "reports/plugin-loaded.txt", start.RunId + "\ntester\n");
                    if (!start.SaveSwitch) {
                        Put(saves, "profile-switch.xml", SaveSwitchRequest(saves, start.RunId));
                        return new FakeGame { code = Health.ExitSaveSwitch };
                    }
                    // The successor confirms loading, then the save-bound wait's sleep fails.
                    clock2.throwOnSleep = true;
                    return successor;
                },
                Clock = clock2 });
            throw new Exception("Expected the failing save-bound wait to surface");
        }
        catch (Crash) { }
        Check(successor.killed && successor.reaped, "a failing save-bound wait kills and reaps the successor");
        Check(!File.Exists(LaunchGrant.PathIn(reports)), "a failing save-bound wait leaves no grant");
    }

    // #15: LoadStatus never throws: a lease loss asks the window to retry, other failures are reported as blocked recovery.
    static void LoadStatusNeverThrows(string temp) {
        // Another holder of the lease: a status, not an exception, and the window keeps asking.
        string root = Path.Combine(temp, "status-lease");
        var r = Fixture(root);
        var holder = new MacLauncherBackend(root);
        var backend = new MacLauncherBackend(root);
        using (holder.AcquireLease()) {
            var busy = backend.LoadStatus();
            Check(busy.Error != null && busy.Verdict != null && busy.Verdict.RetryRunning && busy.Record == null,
                "a lease held elsewhere is a retry status");
        }

        // Corrupt recovery metadata: the failure is a status with recovery blocked, never an escape.
        string root2 = Path.Combine(temp, "status-corrupt");
        var r2 = Fixture(root2);
        MacTransaction.Begin(r2, "upgrade", Backup(r2));
        File.WriteAllText(MacTransaction.Journal(root2), "{ not json");
        var broken = new MacLauncherBackend(root2).LoadStatus();
        Check(broken.Error != null, "corrupt recovery metadata is a status");
        Check(broken.RecoveryBlocked && !broken.SetupOffered, "corrupt recovery metadata blocks setup");
    }

    // #16: orphaned legacy backup metadata without install.json blocks recovery instead of offering setup.
    static void OrphanPendingBackup(string temp) {
        string root = Path.Combine(temp, "orphan-pending");
        var r = Fixture(root);
        Fill(r, r.Backup, "previous");
        Atomic.Save(Path.Combine(root, "state", "client-backup.pending.json"), Backup(r));
        File.Delete(Path.Combine(root, "install.json"));
        Refuses(() => MacInstaller.Recover(root));
        Check(File.Exists(Path.Combine(root, "state", "client-backup.pending.json")), "the orphaned pointer is kept");
        Check(Directory.Exists(r.Backup), "the previous copy is kept");
    }

    // #17: retiring a backup copes with an empty shell, but never removes an unmarked non-empty folder.
    static void DeleteBackupShell(string temp) {
        // An interrupted delete left an empty backup folder: it and its record go.
        var r = Fixture(Path.Combine(temp, "backup-shell-empty"));
        Directory.CreateDirectory(r.Backup);
        Atomic.Save(ClientUpgrade.BackupRecordPath(r.Root), Backup(r));
        Check(MacInstaller.DeleteClientBackup(r.Root) == 0, "an empty backup shell retires cleanly");
        Check(!Directory.Exists(r.Backup) && !File.Exists(ClientUpgrade.BackupRecordPath(r.Root)), "the empty shell and its record are gone");

        // A non-empty folder without the ownership marker is not ours to delete.
        var r2 = Fixture(Path.Combine(temp, "backup-shell-unmarked"));
        Fill(r2, r2.Backup, "previous");
        File.Delete(Path.Combine(r2.Backup, InstallRecord.Marker));
        Atomic.Save(ClientUpgrade.BackupRecordPath(r2.Root), Backup(r2));
        Refuses(() => MacInstaller.DeleteClientBackup(r2.Root));
        Check(Directory.Exists(r2.Backup) && File.Exists(ClientUpgrade.BackupRecordPath(r2.Root)),
            "an unmarked non-empty backup is kept");
    }

    // #18: the payload compatibility gate refuses every bundle that cannot prove it may take over, on upgrade and rollback.
    static void PayloadCompatibility(string temp) {
        string saves = Path.Combine(temp, "compat-saves");
        Put(saves, "profile.xml", "<LocalProfileData><Version>3</Version><PackRevealPending>false</PackRevealPending></LocalProfileData>");
        var r = Fixture(Path.Combine(temp, "compat"));
        string problem(string bundle) => MacInstaller.CheckPayloadCompatibility(InstallRecord.Load(r.Root), bundle, saves);
        string noRelease = BundleDir(Path.Combine(temp, "compat-norelease"), "0.6.0", "p", 0);
        Check(problem(noRelease) != null, "a bundle without release.json is refused");
        string invalid = BundleDir(Path.Combine(temp, "compat-invalid"), "0.6.0", "p", 1);
        Put(invalid, "release.json", "{ broken");
        Check(problem(invalid) != null, "a bundle with invalid release.json is refused");
        string mismatched = BundleDir(Path.Combine(temp, "compat-mismatch"), "0.9.0", "p", 1);
        Put(mismatched, "VERSION.txt", "0.6.0");
        Check(problem(mismatched) != null, "a bundle whose VERSION.txt disagrees with release.json is refused");
        string good = BundleDir(Path.Combine(temp, "compat-good"), "0.6.0", "p", 3);
        Check(problem(good) == null, "a proving bundle is accepted");
        string damaged = Path.Combine(temp, "compat-damaged-saves");
        Put(damaged, "profile.xml", "<not-a-profile");
        Check(MacInstaller.CheckPayloadCompatibility(InstallRecord.Load(r.Root), good, damaged) != null,
            "unreadable saves refuse the payload");

        // UpgradeClient refuses a bundle that cannot prove itself, and changes nothing.
        string source = Path.Combine(temp, "compat-source");
        SourceClient(source);
        Refuses(() => MacInstaller.UpgradeClient(r.Root, source, true, true, noRelease, null, CancellationToken.None, new PassedBindings(), saves));
        Check(File.Exists(Path.Combine(r.Client, ClientFacts.MacPinnedFiles[0]))
            && !Directory.Exists(r.Stage) && !File.Exists(MacTransaction.Journal(r.Root))
            && InstallRecord.Load(r.Root).ClientVersion == "old",
            "a refused upgrade leaves the installation untouched");

        // RollbackClient refuses when the older backup could not be brought forward by this bundle.
        var r2 = Fixture(Path.Combine(temp, "compat-rollback"));
        Fill(r2, r2.Backup, "previous");
        var backup = Backup(r2);
        backup.ReleaseVersion = "0.5.0";
        Atomic.Save(ClientUpgrade.BackupRecordPath(r2.Root), backup);
        string payloadless = Path.Combine(temp, "compat-payloadless");
        Directory.CreateDirectory(payloadless);
        Refuses(() => MacInstaller.RollbackClient(r2.Root, payloadless, saves));
        Check(File.ReadAllText(Path.Combine(r2.Client, ClientFacts.MacPinnedFiles[0])) == "old"
            && Directory.Exists(r2.Backup) && !File.Exists(MacTransaction.Journal(r2.Root)),
            "a refused rollback changes nothing");
        // A bundle with a payload that still cannot prove itself is refused too.
        string unprovable = BundleDir(Path.Combine(temp, "compat-unprovable"), "0.6.0", "p", 0);
        Refuses(() => MacInstaller.RollbackClient(r2.Root, unprovable, saves));
        Check(Directory.Exists(r2.Backup) && !File.Exists(MacTransaction.Journal(r2.Root)), "an unprovable rollback bundle changes nothing");
    }

    // #19: a rollback is refused before any transaction opens when the bundle cannot prove it may take over:
    // a payload downgrade against the ORIGINAL installed release, or a corrupt bundled payload.
    static void RollbackRefusals(string temp) {
        string saves = Path.Combine(temp, "rb-saves");
        Put(saves, "profile.xml", "<LocalProfileData><Version>3</Version><PackRevealPending>false</PackRevealPending></LocalProfileData>");
        string plugin = PublicNames.PluginPayloadPath;

        // Installed 0.8.0, backup 0.5.0, bundle 0.6.0: restoring the backup then keeping this bundle would
        // be a downgrade, so the rollback is refused outright and the active copy is untouched.
        string root = Path.Combine(temp, "rb-downgrade");
        var r = Fixture(root);
        r.ReleaseVersion = "0.8.0";
        Atomic.Save(Path.Combine(root, "install.json"), r);
        Fill(r, r.Backup, "previous");
        var backup = Backup(r);
        backup.ReleaseVersion = "0.5.0";
        Atomic.Save(ClientUpgrade.BackupRecordPath(root), backup);
        string bundle = BundleDir(Path.Combine(temp, "rb-downgrade-bundle"), "0.6.0", "bundle-0.6", 3);
        Refuses(() => MacInstaller.RollbackClient(root, bundle, saves));
        Check(!File.Exists(MacTransaction.Journal(root)) && !File.Exists(Path.Combine(root, MacTransaction.Pending)),
            "a refused downgrade rollback opens no transaction");
        Check(InstallRecord.Load(root).ReleaseVersion == "0.8.0", "a refused downgrade keeps the installed release");
        Check(File.ReadAllText(Path.Combine(r.Client, ClientFacts.MacPinnedFiles[0])) == "old", "a refused downgrade leaves the active copy");
        Check(Directory.Exists(r.Backup) && File.Exists(ClientUpgrade.BackupRecordPath(root)), "a refused downgrade keeps the backup");

        // A corrupt bundled payload is refused before the transaction too: the backup record and both copies survive.
        string root2 = Path.Combine(temp, "rb-corrupt-bundle");
        var r2 = Fixture(root2);
        Fill(r2, r2.Backup, "previous");
        Atomic.Save(ClientUpgrade.BackupRecordPath(root2), Backup(r2));
        string bundle2 = BundleDir(Path.Combine(temp, "rb-corrupt-bundle-dir"), "0.6.0", "bundle", 3);
        Put(bundle2, plugin, "corrupt");
        Refuses(() => MacInstaller.RollbackClient(root2, bundle2, saves));
        Check(!File.Exists(MacTransaction.Journal(root2)) && !File.Exists(Path.Combine(root2, MacTransaction.Pending)),
            "a corrupt bundle opens no transaction");
        Check(File.Exists(ClientUpgrade.BackupRecordPath(root2)) && Directory.Exists(r2.Backup),
            "a corrupt bundle keeps the backup record and copy");
        Check(File.ReadAllText(Path.Combine(r2.Client, ClientFacts.MacPinnedFiles[0])) == "old", "a corrupt bundle leaves the active copy");
    }

    // #20: a rollback applies the newer compatible bundled payload inside the transaction itself — on a clean
    // commit and across a crash between incoming-moved and record — leaving it installed and verified, and
    // retires the previous copy only afterwards.
    static void RollbackBundleApply(string temp) {
        string saves = Path.Combine(temp, "rba-saves");
        Put(saves, "profile.xml", "<LocalProfileData><Version>3</Version><PackRevealPending>false</PackRevealPending></LocalProfileData>");
        string plugin = PublicNames.PluginPayloadPath;

        string root = Path.Combine(temp, "rba-clean");
        var r = Fixture(root);
        Fill(r, r.Backup, "previous");
        Atomic.Save(ClientUpgrade.BackupRecordPath(root), Backup(r));
        string bundle = BundleDir(Path.Combine(temp, "rba-bundle"), "0.6.0", "bundled-clean", 3);
        var result = MacInstaller.RollbackClient(root, bundle, saves);
        Check(result.Record.ClientVersion == "old" && result.ReplacedVersion == "old", "the rollback restores the backup copy");
        Check(result.Record.ReleaseVersion == "0.6.0" && File.ReadAllText(Path.Combine(r.Client, plugin)) == "bundled-clean",
            "the rollback installs the bundled payload atomically");
        result.Record.Payload.Verify(r.Client);
        Check(!File.Exists(ClientUpgrade.BackupRecordPath(root)) && !Directory.Exists(r.Backup)
            && !Directory.Exists(r.Client + ".solostone-replacing")
            && !File.Exists(MacTransaction.Journal(root)) && !File.Exists(Path.Combine(root, MacTransaction.Pending)),
            "a completed rollback retires the previous copy and its metadata");

        // The same rollback, interrupted between incoming-moved and record: recovery still lands the newer
        // bundled payload and only then deletes the previous client.
        string root2 = Path.Combine(temp, "rba-crash");
        var r2 = Fixture(root2);
        Fill(r2, r2.Backup, "previous");
        Atomic.Save(ClientUpgrade.BackupRecordPath(root2), Backup(r2));
        string bundle2 = BundleDir(Path.Combine(temp, "rba-bundle-crash"), "0.6.0", "bundled-crash", 3);
        MacTransaction.Checkpoint = at => { if (at == "incoming-moved") throw new Crash(); };
        try { MacInstaller.RollbackClient(root2, bundle2, saves); throw new Exception("Expected the crash"); }
        catch (Crash) { }
        finally { MacTransaction.Checkpoint = null; }
        new MacLauncherBackend(root2).Recover();
        var loaded = InstallRecord.Load(root2);
        Check(loaded.ClientVersion == "old" && loaded.ReleaseVersion == "0.6.0", "recovery finishes the interrupted rollback");
        Check(File.ReadAllText(Path.Combine(loaded.Client, plugin)) == "bundled-crash", "recovery applies the bundled payload");
        loaded.Payload.Verify(loaded.Client);
        Check(!File.Exists(ClientUpgrade.BackupRecordPath(root2)) && !Directory.Exists(r2.Backup)
            && !Directory.Exists(loaded.Client + ".solostone-replacing")
            && !File.Exists(MacTransaction.Journal(root2)) && !File.Exists(Path.Combine(root2, MacTransaction.Pending)),
            "recovery retires the previous copy only after the bundle is verified");
        // A crash after the replacement payload is already copied onto record.Client (and even if tx.BundleDir
        // is later moved or removed!) still prunes backup-only obsolete files and finishes recovery cleanly.
        string root3 = Path.Combine(temp, "rollback-prunes-and-bundle-moved");
        var r3 = Fixture(root3);
        r3.ReleaseVersion = "0.6.0";
        Atomic.Save(Path.Combine(root3, "install.json"), r3);
        var backup3 = Backup(r3);
        backup3.ReleaseVersion = "0.5.0";
        Fill(r3, r3.Backup, "old");
        Put(r3.Backup, "BepInEx/plugins/Obsolete.dll", "obsolete");
        backup3.Payload = new Payload {
            Schema = r3.Payload.Schema, BepInExVersion = r3.Payload.BepInExVersion, DoorstopVersion = r3.Payload.DoorstopVersion,
            SourceRevision = r3.Payload.SourceRevision, EngineSha256 = r3.Payload.EngineSha256, PluginSha256 = r3.Payload.PluginSha256,
            Files = new Dictionary<string, string>(r3.Payload.Files) { ["BepInEx/plugins/Obsolete.dll"] = Hashes.FileHash(Path.Combine(r3.Backup, "BepInEx/plugins/Obsolete.dll")) }
        };
        Atomic.Save(ClientUpgrade.BackupRecordPath(root3), backup3);
        string bundle3 = BundleDir(Path.Combine(temp, "rollback-bundle-moved"), "0.6.0", "bundled-moved", 3);
        MacTransaction.Checkpoint = at => { if (at == "record") throw new Crash(); };
        try { MacInstaller.RollbackClient(root3, bundle3, saves); throw new Exception("expected crash at record"); }
        catch (Crash) { }
        finally { MacTransaction.Checkpoint = null; }
        Directory.Delete(bundle3, true); // Simulate launcher app moved/replaced after payload was already applied
        MacInstaller.Recover(root3);
        Check(!File.Exists(Path.Combine(r3.Client, "BepInEx/plugins/Obsolete.dll")), "rollback prunes backup-only obsolete payload files");
        Check(InstallRecord.Load(root3).ReleaseVersion == "0.6.0", "recovery completes even if original BundleDir moved after payload copy");
    }

    // #21: the compatibility gate refuses missing/empty/unverifiable installed releaseVersion, missing VERSION.txt,
    // missing release.json, and damaged saves (even when scan.Count == 0).
    static void CompatibilityStrict(string temp) {
        string empty = Path.Combine(temp, "strict-saves");
        Directory.CreateDirectory(empty);
        var missingVersion = new InstallRecord { ReleaseVersion = "" };
        var nullVersion = new InstallRecord { ReleaseVersion = null };
        var validRecord = new InstallRecord { ReleaseVersion = "0.6.0" };
        string full = BundleDir(Path.Combine(temp, "strict-full"), "0.6.0", "p", 3);
        string noVersion = BundleDir(Path.Combine(temp, "strict-noversion"), "0.6.0", "p", 3);
        File.Delete(Path.Combine(noVersion, "VERSION.txt"));
        Check(MacInstaller.CheckPayloadCompatibility(validRecord, noVersion, empty) != null, "a bundle without VERSION.txt is refused");
        string noRelease = BundleDir(Path.Combine(temp, "strict-norelease"), "0.6.0", "p", 0);
        Check(MacInstaller.CheckPayloadCompatibility(validRecord, noRelease, empty) != null, "a bundle without release.json is refused");
        string damaged = Path.Combine(temp, "strict-damaged-saves");
        Put(damaged, "profile.xml", "<not-a-profile");
        Check(MacInstaller.CheckPayloadCompatibility(validRecord, full, damaged) != null, "damaged saves refuse the bundle even when scan.Count is 0");
        Check(MacInstaller.CheckPayloadCompatibility(missingVersion, full, empty) != null, "empty installed releaseVersion is refused");
        Check(MacInstaller.CheckPayloadCompatibility(nullVersion, full, empty) != null, "null installed releaseVersion is refused");
        Check(MacInstaller.CheckPayloadCompatibility(validRecord, full, empty) == null, "a proving bundle is accepted for a valid installed record");
    }

    // #22: a crash after abort-invalid (invalid staging persisted not-ready, before the staging is deleted)
    // recovers cleanly on the next pass and never mistakes the intact original client for moved staging.
    static void AbortInvalidCrash(string temp) {
        string root = Path.Combine(temp, "abort-invalid");
        var r = Fixture(root);
        var tx = MacTransaction.Begin(r, "upgrade", Backup(r));
        Fill(r, r.Stage, "new");
        r.ClientVersion = "new";
        MacTransaction.Checkpoint = at => { if (at == "ready") throw new Crash(); };
        try { tx.Commit(r); } catch (Crash) { }
        finally { MacTransaction.Checkpoint = null; }
        Put(r.Stage, ClientFacts.MacPinnedFiles[0], "corrupt");
        MacTransaction.Checkpoint = at => { if (at == "abort-invalid") throw new Crash(); };
        try { MacInstaller.Recover(root); } catch (Crash) { }
        finally { MacTransaction.Checkpoint = null; }
        var journal = Json.Read<MacTransaction>(MacTransaction.Journal(root));
        Check(journal != null && !journal.Ready, "the abort is persisted before the staging is deleted");
        MacInstaller.Recover(root);
        Check(!File.Exists(MacTransaction.Journal(root)) && !File.Exists(Path.Combine(root, MacTransaction.Pending)),
            "the next recovery finishes the aborted cleanup");
        Check(Directory.Exists(r.Client) && File.ReadAllText(Path.Combine(r.Client, ClientFacts.MacPinnedFiles[0])) == "old",
            "the intact original client survives the crashed abort");
        Check(!Directory.Exists(r.Stage) && InstallRecord.Load(root).ClientVersion == "old", "nothing from the aborted staging is published");
    }

    // #23: upgrade recovery refuses a backup whose metadata is missing pinned hashes BEFORE the client is
    // moved aside or install.json is published, so recovery is never stranded.
    static void UpgradeBackupMetadataGate(string temp) {
        string root = Path.Combine(temp, "upgrade-backup-gate");
        var r = Fixture(root);
        var backup = Backup(r);
        backup.Files = new Dictionary<string, string>(backup.Files);
        backup.Files.Remove(ClientFacts.MacPinnedFiles[0]);
        var tx = MacTransaction.Begin(r, "upgrade", backup);
        Fill(r, r.Stage, "new");
        r.ClientVersion = "new";
        Refuses(() => tx.Commit(r));
        Check(Directory.Exists(r.Client) && File.ReadAllText(Path.Combine(r.Client, ClientFacts.MacPinnedFiles[0])) == "old",
            "an unprovable backup never moves the client aside");
        Check(!Directory.Exists(r.Backup), "the client is never moved to an unprovable backup path");
        Check(InstallRecord.Load(root).ClientVersion == "old", "install.json is never published for an unprovable backup");
        Check(File.Exists(MacTransaction.Journal(root)), "recovery metadata is preserved for the refused upgrade");

        // Malformed (non-64-hex) hashes and null Payload.Files are also rejected by ValidateBackupRecord.
        var badHash = Backup(r);
        badHash.Files = new Dictionary<string, string>(badHash.Files) { [ClientFacts.MacPinnedFiles[0]] = "not-a-sha256" };
        Refuses(() => MacTransaction.ValidateBackupRecord(r, badHash));
        var badPayload = Backup(r);
        badPayload.Payload = new Payload { Schema = 1, DoorstopVersion = "4.6.0", SourceRevision = "abc", Files = null };
        Refuses(() => MacTransaction.ValidateBackupRecord(r, badPayload));
        var badIdentity = Backup(r);
        badIdentity.IdentityFiles = new Dictionary<string, string>(badIdentity.IdentityFiles) { [ClientIdentity.Paths[0]] = "not-a-sha256" };
        Refuses(() => MacTransaction.ValidateBackupRecord(r, badIdentity));
        var missingIdentity = Backup(r);
        missingIdentity.IdentityFiles = null;
        Refuses(() => MacTransaction.ValidateBackupRecord(r, missingIdentity));
    }

    // #24: DeleteClientBackup retires a partial-metadata record (null payload, no file hashes) with an empty
    // backup shell, which LoadBackup would silently hide.
    static void DeletePartialBackup(string temp) {
        var r = Fixture(Path.Combine(temp, "delete-partial-backup"));
        Directory.CreateDirectory(r.Backup);
        Atomic.Save(ClientUpgrade.BackupRecordPath(r.Root), new ClientBackupRecord {
            Schema = ClientBackupRecord.CurrentSchema, InstallId = r.InstallId, BackupPath = r.Backup, ClientVersion = "old" });
        Check(ClientUpgrade.LoadBackup(r.Root) == null, "LoadBackup hides a partial-metadata record");
        Check(MacInstaller.DeleteClientBackup(r.Root) == 0, "a partial-metadata record retires cleanly");
        Check(!Directory.Exists(r.Backup) && !File.Exists(ClientUpgrade.BackupRecordPath(r.Root)),
            "the partial record and its empty shell are gone");
    }

    // #25: LoadStatus survives a linked settings.json: the read is a blocked status, never an escape.
    static void LoadStatusSettingsError(string temp) {
        if (!OperatingSystem.IsMacOS()) { Console.WriteLine("Settings link check runs on macOS only."); return; }
        string root = Path.Combine(temp, "status-settings-link");
        var r = Fixture(root);
        string outside = Path.Combine(temp, "outside-settings.json");
        File.WriteAllText(outside, "{}");
        string link = Path.Combine(root, "state", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(link));
        File.CreateSymbolicLink(link, outside);
        var status = new MacLauncherBackend(root).LoadStatus();
        Check(status.Error != null && status.RecoveryBlocked && !status.SetupOffered,
            "a linked settings.json blocks setup instead of throwing");
    }

    // #26: an interrupted save restore stages the new settings inside the client folder, so UpgradeClient and
    // RollbackClient must finish the pending restore before they move or replace the old client — otherwise the
    // staged settings are lost with it and recovery is blocked forever.
    static void RestoreFinishBeforeClientOps(string temp) {
        if (!OperatingSystem.IsMacOS()) { Console.WriteLine("Restore-during-upgrade check runs on macOS only."); return; }
        string saves = Path.Combine(temp, "restore-ops-saves");
        Directory.CreateDirectory(saves);
        string bundle = BundleDir(Path.Combine(temp, "restore-ops-bundle"), "0.6.0", "bundle", 99);
        string source = Path.Combine(temp, "restore-ops-source");
        SourceClient(source);
        // The upgrade signs the staged Hearthstone.app, and codesign refuses unsigned code in the bundle's code
        // slots: real Mach-O binaries, ad-hoc signed, stand in for the game's own signed ones.
        foreach (string binary in new[] { "Hearthstone.app/Contents/MacOS/Hearthstone", "Hearthstone.app/Contents/Frameworks/UnityPlayer.dylib" }) {
            string path = Path.Combine(source, binary);
            // Sign beside the bundle: pointing codesign at a path inside Hearthstone.app signs the bundle instead.
            string aside = Path.Combine(temp, "sign-" + Path.GetFileName(path));
            File.Copy("/usr/bin/true", aside, true);
            var signed = MacHost.RunTool("/usr/bin/codesign", new[] { "--force", "--sign", "-", aside });
            Check(signed.ExitCode == 0, "the fixture binary signs: " + signed.StdErr);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.Move(aside, path, true);
        }
        var r = Fixture(Path.Combine(temp, "restore-ops"));
        var backend = new MacLauncherBackend(r.Root, bundle, new PassedBindings()) { SaveRoot = saves, IdleFailures = () => Array.Empty<string>() };
        var engine = new UpdateEngine(r.Root, new MacUpdateHost(saves, backend.IdleFailures)) { MaxSaveSchema = 23 };
        string profile = Path.Combine(saves, "profile.xml");
        string journal = saves + ".solostone-restore.json";
        void WriteSave(int version) {
            Put(saves, "profile.xml", "<LocalProfileData><Version>" + (version + 13) + "</Version><PackRevealPending>false</PackRevealPending><ClassXp><LocalClassXp><Hero>HERO_08</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_04</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_09</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_01</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_06</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_05</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_03</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_02</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_07</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_10</Hero><Xp>0</Xp></LocalClassXp><LocalClassXp><Hero>HERO_11</Hero><Xp>0</Xp></LocalClassXp></ClassXp><NextCustomDeckId>910000010</NextCustomDeckId>" + PackLedger + "</LocalProfileData>");
            Put(r.Client, "BepInEx/config/player.cfg", "config " + version);
        }
        void InterruptRestoreAt(string backupId) {
            engine.Fault = point => { if (point == "restore:placed") throw new Crash(); };
            using (backend.AcquireLease()) {
                try { engine.RestoreBackup(backupId); throw new Exception("Expected interrupted restore"); } catch (Crash) { }
            }
            engine.Fault = null;
            Check(engine.RestorePending && File.Exists(journal), "the interrupted restore left recovery pending");
            Check(Directory.Exists(Path.Combine(r.Client, "BepInEx", "config.solostone-restore")),
                "the staged settings sit inside the client folder");
        }

        WriteSave(1);
        var one = backend.BackupSaves();
        WriteSave(2);
        backend.BackupSaves();
        WriteSave(3);
        InterruptRestoreAt(one.BackupId);
        Check(File.ReadAllText(profile).Contains("<Version>14"), "the saves are already placed at the fault");
        var upgraded = backend.UpgradeClient(source, true, true, null, default);
        Check(upgraded.Record != null && upgraded.Record.ClientVersion != "old"
            && !engine.RestorePending && !File.Exists(journal)
            && !Directory.Exists(Path.Combine(r.Client, "BepInEx", "config.solostone-restore")),
            "UpgradeClient finishes the pending restore before swapping the client");
        Check(File.ReadAllText(profile).Contains("<Version>14"), "the restored saves survive the upgrade");
        Check(MacInstaller.Recover(r.Root) == null, "no blocked recovery remains after the upgrade");

        WriteSave(4);
        var four = backend.BackupSaves();
        WriteSave(5);
        InterruptRestoreAt(four.BackupId);
        Check(File.ReadAllText(profile).Contains("<Version>17"), "the saves are already placed at the second fault");
        var rolled = backend.RollbackClient();
        Check(rolled.Record != null && rolled.Record.ClientVersion == "old"
            && !engine.RestorePending && !File.Exists(journal)
            && !Directory.Exists(Path.Combine(r.Client, "BepInEx", "config.solostone-restore")),
            "RollbackClient finishes the pending restore before the rollback");
        Check(File.ReadAllText(profile).Contains("<Version>17"), "the restored saves survive the rollback");
        Check(MacInstaller.Recover(r.Root) == null, "no blocked recovery remains after the rollback");
    }

    static void FreeNoticeFooter() {
        var window = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "LauncherWindow.axaml")).Root;
        XNamespace ui = window.Name.Namespace;
        var footer = window.Element(ui + "DockPanel").Elements(ui + "TextBlock")
            .Single(e => (string)e.Attribute("DockPanel.Dock") == "Bottom");
        Check(footer.Elements(ui + "Run").Select(e => (string)e.Attribute("Text"))
            .SequenceEqual(new[] { "{x:Static local:Texts.FreeNoticePrefix}", "{x:Static local:Texts.FreeNoticeSuffix}" }),
            "launcher footer renders the anti-scam notice around the link");
        Check((string)footer.Attribute("AutomationProperties.Name") == "{x:Static local:Texts.FreeNotice}",
            "screen readers get the full anti-scam notice");
        var link = footer.Element(ui + "InlineUIContainer").Element(ui + "HyperlinkButton");
        Check((string)link.Attribute("Content") == "{x:Static local:Texts.ProjectLinkText}"
            && (string)link.Attribute("Click") == "OnOpenProject" && (string)link.Attribute("Focusable") == "True",
            "footer GitHub link is keyboard focusable and wired to OnOpenProject");
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var buttons = window.Descendants(ui + "WrapPanel").Single().Elements(ui + "Button").ToArray();
        var openSaves = buttons.Single(button => (string)button.Attribute(xaml + "Name") == "OpenSavesButton");
        Check((string)openSaves.Attribute("Click") == "OnOpenSaves" && (string)openSaves.Attribute("IsEnabled") == "False",
            "Saves starts disabled while the launcher checks for recovery");
        string windowSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "window-source", "LauncherWindow.axaml.cs"));
        Check(windowSource.Contains("recoveryBlocked = status.RecoveryBlocked;")
            && windowSource.Contains("OpenSavesButton.IsEnabled = CanOpenSaves;")
            && windowSource.Contains("bool CanOpenSaves => !busy && !gameRunning && !recoveryBlocked;"),
            "Saves stays disabled when status blocks recovery even with an installed record");
        int backup = Array.FindIndex(buttons, button => (string)button.Attribute(xaml + "Name") == "BackupSavesButton");
        Check(backup >= 0 && backup + 1 < buttons.Length && (string)buttons[backup + 1].Attribute("Click") == "OnRestoreSaves"
            && (string)buttons[backup + 1].Attribute("IsEnabled") == "False", "Restore saves sits beside Back up saves and starts disabled");
    }

    static int Main(string[] args) {
        string temp = Path.Combine(OperatingSystem.IsMacOS() ? "/private/tmp" : Path.GetTempPath(), "solostone-mac-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        int bundles = MacHost.RequiredMacDataBundles;
        Action traces = MacInstaller.RemoveTraces;
        Func<string, long> freeBytes = MacInstaller.FreeBytes;
        try {
            FreeNoticeFooter();
            // Fast fixtures build two Data/OSX bundles; the release keeps its own thousands.
            MacHost.RequiredMacDataBundles = 2;
            // Uninstall would otherwise clean this machine's real game settings; the tests have none of those.
            MacInstaller.RemoveTraces = () => { };
            assemblyDll = BuildAssembly(temp);
            if (args.Contains("--save-backups")) {
                SaveBackupRestore(temp);
                RestoreFinishBeforeClientOps(temp);
                Console.WriteLine("PASS " + checks + " macOS save backup checks"); return 0;
            }
            LayoutAndRetry(temp); CrashMatrix(temp); EarlyCrashes(temp); OwnershipAndLease(temp); LegacyRecovery(temp);
            RollbackIntegrity(temp); BusyClient(temp); SaveBackupRestore(temp); RestoreFinishBeforeClientOps(temp); ToolChecks(temp); NativeCopy(temp);
            LeaseSpelling(temp); BackupCompleteness(temp); Handshake(temp); SaveSwitchLoop(temp); BusyRecovery(temp);
            ScratchAndUninstall(temp); UninstallSaves(temp); PayloadSync(temp); UpgradeBackupSafety(temp);
            CancelBeforeBackupDelete(temp); RecoveryIncompleteClient(temp); CommitRejectsIncompleteStaging(temp);
            UninstallArbitraryRoot(temp); HandshakeExceptions(temp); LoadStatusNeverThrows(temp);
            OrphanPendingBackup(temp); DeleteBackupShell(temp); PayloadCompatibility(temp);
            RollbackRefusals(temp); RollbackBundleApply(temp); CompatibilityStrict(temp);
            AbortInvalidCrash(temp); UpgradeBackupMetadataGate(temp); DeletePartialBackup(temp);
            LoadStatusSettingsError(temp);
            Console.WriteLine("PASS " + checks + " macOS launcher checks"); return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally {
            MacTransaction.Checkpoint = null;
            MacHost.RequiredMacDataBundles = bundles;
            MacInstaller.RemoveTraces = traces;
            MacInstaller.FreeBytes = freeBytes;
            try { Directory.Delete(temp, true); } catch { }
        }
    }
}
