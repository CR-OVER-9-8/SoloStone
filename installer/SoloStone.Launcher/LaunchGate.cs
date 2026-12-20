using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SoloStone
{
    // A missing choice is the pre-0.6.1 firewall workflow. Keep this outside both
    // install.json (replaced on rollback) and the update preferences.
    internal static class OfflineProtection
    {
        static string PathOf(InstallRecord record) => Path.Combine(record.Root, "state", "appcontainer.id");

        internal static bool Selected(InstallRecord record) {
            string path = PathOf(record);
            Safety.NoLinks(path);
            try {
                using (var stream = File.OpenRead(path)) {
                    if (stream.Length == 32 && Guid.TryParseExact(record.InstallId, "N", out _))
                        using (var reader = new StreamReader(stream))
                            if (reader.ReadToEnd() == record.InstallId) return true;
                }
            } catch (FileNotFoundException) { return false; }
              catch (DirectoryNotFoundException) { return false; }
            throw new InvalidOperationException("The saved offline protection choice is invalid. Choose protection again in the launcher.");
        }

        static void WriteMarker(InstallRecord record, string path) {
            if (!Guid.TryParseExact(record.InstallId, "N", out _)) throw new InvalidOperationException("Invalid installation ID.");
            Safety.NoLinks(path);
            Safety.NoLinks(path + ".tmp");
            if (File.Exists(path + ".tmp")) ConfigRepair.RequireSingleLink(path + ".tmp");
            Atomic.Write(path, System.Text.Encoding.ASCII.GetBytes(record.InstallId));
        }

        internal static void CheckFolders(InstallRecord record, string saves, IEnumerable<string> registered) {
            Safety.Destination(saves, registered);
            var root = PhysicalPaths.Resolve(record.Root);
            var client = PhysicalPaths.Resolve(record.Client);
            // The original client may be on a drive that has been disconnected.
            var source = string.IsNullOrEmpty(record.Source) ? null :
                Directory.Exists(record.Source) ? PhysicalPaths.Resolve(record.Source) : record.Source;
            saves = PhysicalPaths.Resolve(saves);
            var problem = Safety.OverlapProblem(client, root, source, saves);
            if (problem != null) throw new InvalidOperationException(problem);
            if (Safety.Within(root, saves) || (Safety.Within(saves, root) && !Safety.Same(saves, Path.Combine(root, PublicNames.SavesFolder)))
                || (source != null && (Safety.Within(source, saves) || Safety.Within(saves, source))))
                throw new InvalidOperationException("Keep the save folder separate from launcher files and the original Hearthstone folder.");
        }

        // Called with the installation lease held. Never publish a mode until it
        // has passed its own checks. An interrupted write leaves the old mode.
        internal static void Change(InstallRecord record, bool sandbox, Action verify) {
            if (record.Sandbox != null || !Guid.TryParseExact(record.InstallId, "N", out _))
                throw new InvalidOperationException("Choose protection on a standard SoloStone installation.");
            string path = PathOf(record);
            Safety.NoLinks(path);
            verify();
            if (sandbox) WriteMarker(record, path);
            else Atomic.Delete(path);
            if (Selected(record) != sandbox) throw new IOException("Windows could not save the offline protection choice.");
        }
    }

    // A standard install can be shared, but the profile, preferences and saves
    // belong to the launching user. Never take a cleanup path from shared state.
    internal static class SandboxAccessReceipt
    {
        static string PathOf(string root) => Path.Combine(root, "state", "appcontainer.access");

        static byte[] Fingerprint(InstallRecord record, string accountSid, string saves) {
            if (record.Sandbox != null || !Guid.TryParseExact(record.InstallId, "N", out _) || string.IsNullOrWhiteSpace(accountSid))
                throw new InvalidOperationException("Cannot verify the installation or Windows account for AppContainer.");
            string scope = string.Join("\n", "SoloStone.AppContainer.1", record.InstallId, accountSid,
                Safety.Canonical(record.Root), Safety.Canonical(record.Client), Safety.Canonical(saves));
            using (var sha = SHA256.Create())
                return Encoding.ASCII.GetBytes(FsOps.Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(scope))));
        }

        internal static void Begin(InstallRecord record, string accountSid, string saves) {
            var bytes = Fingerprint(record, accountSid, saves);
            string path = PathOf(record.Root);
            Safety.NoLinks(path);
            // Never replace an unresolved grant, even after an interrupted launch.
            string temp = path + "." + Guid.NewGuid().ToString("N");
            Atomic.Write(temp, bytes);
            try { File.Move(temp, path); }
            finally { Atomic.Delete(temp); }
        }

        internal static void Recover(string root, string accountSid, string saves, Action<InstallRecord> remove) {
            string path = PathOf(root);
            Safety.NoLinks(path);
            FileStream stream;
            try { stream = File.OpenRead(path); }
            catch (FileNotFoundException) { return; }
            catch (DirectoryNotFoundException) { return; }
            using (var reader = new BinaryReader(stream)) {
                var record = InstallRecord.Load(root);
                var expected = Fingerprint(record, accountSid, saves);
                if (stream.Length != expected.Length || !Enumerable.SequenceEqual(reader.ReadBytes(expected.Length), expected))
                    throw new InvalidOperationException("Reopen SoloStone with the original Windows account, game folder and save folder.");
                remove(record);
            }
            File.Delete(path);
        }
    }

    [DataContract] public sealed class AcceptedWarnings
    {
        [DataMember(Name="keys")] public List<string> Keys;
    }
    public static class LaunchGate
    {
        internal const string PreviewWarning = " If you accept this version warning, repeat the command with --accept-warning.";
        static string PathOf(string root) => Path.Combine(root,"state","accepted-warnings.json");
        public static bool Accepted(string root,ClientFacts facts,string release) => (Atomic.TryRead<AcceptedWarnings>(PathOf(root))?.Keys??new List<string>()).Contains(Key(facts,release));
        static string Key(ClientFacts facts,string release) => facts.HashSetId()+"|"+(release??"unknown");
        // Returns the grant's verdict word. A Warning needs explicit acceptance. Any client that is not exactly a tested one backs up saves once per client and release,
        // before the game starts: a block in the plugin comes later and leaves the save tree untouched, and only live play finds changed behaviour.
        public static string Admit(string root,Verdict verdict,ClientFacts facts,string release,bool acceptedWarning,Action backup,bool preview=false) {
            if(verdict.Kind==VerdictKind.Block) throw new InvalidOperationException(verdict.Message);
            if(verdict.Kind==VerdictKind.Allow && verdict.Exact) return "allow";
            if(verdict.Kind==VerdictKind.Warning && !acceptedWarning) throw new InvalidOperationException(verdict.Message+(preview?PreviewWarning:" Confirm the warning to play."));
            if(!Accepted(root,facts,release)) {
                backup();
                var state=Atomic.TryRead<AcceptedWarnings>(PathOf(root))??new AcceptedWarnings();
                state.Keys=state.Keys??new List<string>(); state.Keys.Add(Key(facts,release));
                Atomic.Save(PathOf(root),state);
            }
            return verdict.Kind==VerdictKind.Allow?"allow":"warning";
        }
    }
    // What the plugin's own checks said, from reports\client-check.txt. Only this launch's file counts.
    public static class ClientCheckFile
    {
        public const string FileName="client-check.txt";
        static string[] Lines(string reports,string run) {
            try {
                string path=Path.Combine(reports,FileName);
                Safety.NoLinks(path);
                if(!File.Exists(path) || new FileInfo(path).Length>8192) return null;
                var lines=File.ReadAllLines(path);
                return lines.Contains("runId="+run)?lines:null;
            }
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { return null; }
        }
        public static string BlockDetail(string reports,string run) {
            var lines=Lines(reports,run);
            if(lines==null || !lines.Contains("state=refused")) return null;
            string detail=lines.FirstOrDefault(l=>l.StartsWith("detail=",StringComparison.Ordinal))?.Substring(7);
            return string.IsNullOrWhiteSpace(detail)?null:detail;
        }
        public static bool Holding(string reports,string run) => Lines(reports,run)?.Contains("state=held")==true;
    }
    public static class CheckClient
    {
        // check-client with --source reads a folder for the wizard. Without it, the installed copy, which is what a staged launcher checks.
        public static Verdict Run(string root,string source,TestedClient compiled,UpdateConfig config,IBindingCheck binding,IEnumerable<string> safetyFailures,bool prepared=false) {
            var safety=(safetyFailures??new string[0]).ToList();
            string folder=source;
            if(folder==null) {
                try { folder=InstallRecord.Load(root).Client; }
                catch(Exception e) when(e is InvalidOperationException || e is IOException || e is UnauthorizedAccessException) { return ClientPolicy.Blocked(e is InvalidOperationException?e.Message:"The SoloStone installation could not be read.",compiled.Version); }
            }
            try {
                folder=Safety.Canonical(folder);
                if(prepared) {
                    var current=InstallRecord.Load(root);
                    if(!Safety.Same(folder,current.Stage) || !InstallRecord.OwnsCopy(folder,current.InstallId))
                        throw new InvalidOperationException("The prepared client copy does not carry SoloStone's marker.");
                }
                Safety.Tree(folder).Count();
            }
            catch(Exception e) when(e is InvalidOperationException || e is IOException || e is UnauthorizedAccessException) { return ClientPolicy.Blocked(e is InvalidOperationException?e.Message:"That folder could not be read.",compiled.Version); }
            var facts=ClientFacts.Read(folder);
            var verdict=ClientGate.Evaluate(facts,compiled,new ManifestStore(root,config).Current(),binding,safety);
            // The player's own folder, before the Install step: setup would refuse it there, so say so now. Not for the installed copy, which is patched on purpose.
            if(source!=null && !prepared && verdict.Kind!=VerdictKind.Block) {
                string identity=ClientIdentity.SourceProblem(folder);
                if(identity!=null) return ClientPolicy.BlockedWith(identity,compiled.Version,facts.Version);
            }
            return verdict;
        }
    }
    [DataContract] public sealed class StatusReport
    {
        [DataMember(Name="schema")] public int Schema=1;
        [DataMember(Name="installed")] public bool Installed;
        [DataMember(Name="appContainer")] public bool AppContainer;
        [DataMember(Name="protectionProblem")] public string ProtectionProblem;
        [DataMember(Name="installProblem")] public string InstallProblem;
        [DataMember(Name="clientPath")] public string ClientPath;
        [DataMember(Name="clientVersion")] public string ClientVersion;
        [DataMember(Name="testedVersion")] public string TestedVersion;
        [DataMember(Name="releaseVersion")] public string ReleaseVersion;
        [DataMember(Name="previousVersion")] public string PreviousVersion;
        [DataMember(Name="verdict")] public Verdict Verdict;
        [DataMember(Name="updatesConfigured")] public bool UpdatesConfigured;
        [DataMember(Name="checkForUpdates")] public bool CheckForUpdates;
        [DataMember(Name="manifestSeq")] public long ManifestSeq;
        [DataMember(Name="latestVersion")] public string LatestVersion;
        [DataMember(Name="heldVersion")] public string HeldVersion;
        [DataMember(Name="heldReason")] public string HeldReason;
        [DataMember(Name="journalPhase")] public string JournalPhase;
        [DataMember(Name="backups")] public string[] Backups;
        internal string[] RetainedBackupIds;
        internal string RestoreRecoveryProblem { get; set; }
        [DataMember(Name="updateNote")] public string UpdateNote;
        [DataMember(Name="clientSourcePath")] public string ClientSourcePath;
        [DataMember(Name="clientBackupVersion")] public string ClientBackupVersion;
        [DataMember(Name="clientBackupBytes")] public long ClientBackupBytes;
        [DataMember(Name="clientBackupRestorable")] public bool ClientBackupRestorable;
        // Local read only: the launcher window and agents use the same facts. No network.
        public static StatusReport Build(string root,UpdateEngine engine,TestedClient compiled,UpdateConfig config,IBindingCheck binding,IEnumerable<string> safetyFailures) {
            var report=new StatusReport { TestedVersion=compiled.Version, UpdatesConfigured=config.Configured, CheckForUpdates=Settings.Load(root).CheckForUpdates };
            try {
                var record=InstallRecord.Load(root);
                report.Installed=true; report.ClientPath=record.Client; report.ClientSourcePath=record.Source; report.ClientVersion=record.ClientVersion; report.ReleaseVersion=record.ReleaseVersion;
                if (record.Sandbox == null) {
                    try { report.AppContainer = OfflineProtection.Selected(record); }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) {
                        report.ProtectionProblem = ReadError(e);
                    }
                }
                report.Verdict=CheckClient.Run(root,null,compiled,config,binding,safetyFailures);
                report.TestedVersion=report.Verdict.TestedVersion??compiled.Version;
                var clientBackup=ClientUpgrade.BackupInfo(root);
                if(clientBackup!=null) { report.ClientBackupVersion=clientBackup.ClientVersion; report.ClientBackupBytes=clientBackup.Bytes; report.ClientBackupRestorable=clientBackup.CanRestore; }
            } catch(Exception e) when(e is InvalidOperationException || e is IOException || e is UnauthorizedAccessException) { report.InstallProblem=ReadError(e); }
            var manifest=new ManifestStore(root,config).Current();
            report.ManifestSeq=manifest?.Seq??0; report.LatestVersion=manifest?.Latest.Version;
            report.UpdateNote=engine.LastNote()?.Message;
            var held=engine.Held();
            report.HeldVersion=held?.Version; report.HeldReason=held?.Reason;
            report.JournalPhase=engine.Journal?.Phase; report.PreviousVersion=engine.PreviousVersion();
            report.Backups=engine.ListSaveBackups().Select(b=>b.Id).ToArray();
            report.RetainedBackupIds=new Backups(root).List().Select(b=>b.Id).ToArray();
            return report;
        }
        static string ReadError(Exception e) => e is InvalidOperationException?e.Message:"The SoloStone installation could not be read.";
        public string ToJson() => System.Text.Encoding.UTF8.GetString(JsonBytes.ToBytes(this));
    }
    public enum UpdateState { NotConfigured, Off, UpToDate, Available, Held, Busy, Failed }
    public sealed class UpdateStatus
    {
        public UpdateState State; public string Installed, Message; public LatestRelease Latest;
    }
    // All network use happens here, before play. A failure never blocks the game.
    public sealed class UpdateService
    {
        readonly string root; readonly UpdateConfig config; readonly IHttp http; readonly UpdateEngine engine; readonly bool afterHelper;
        public UpdateService(string root,UpdateConfig config,IHttp http,UpdateEngine engine,bool afterHelper=false) { this.root=root; this.config=config; this.http=http; this.engine=engine; this.afterHelper=afterHelper; }
        // Null means offer it. Otherwise, why not.
        public static string OfferProblem(LatestRelease latest,string installed,HeldUpdate held) {
            if(!SemVer.Valid(installed)) return "The installed version is unknown.";
            if(!SemVer.Newer(latest.Version,installed)) return "SoloStone is up to date.";
            if(held!=null && SemVer.Valid(held.Version) && !SemVer.Newer(latest.Version,held.Version) && held.BlocksAt(DateTime.UtcNow)) return "SoloStone "+held.Version+" is on hold.";
            return null;
        }
        UpdateClient NewClient() => new UpdateClient(http,config.Repo);
        public UpdateStatus Check(CancellationToken cancel) {
            string installed=null;
            try { installed=InstallRecord.Load(root).ReleaseVersion; }
            catch(Exception e) when(e is InvalidOperationException || e is IOException || e is UnauthorizedAccessException) { }
            if(!config.Configured) return new UpdateStatus { State=UpdateState.NotConfigured, Installed=installed, Message=UpdateConfig.NotConfigured };
            if(!Settings.Load(root).CheckForUpdates) return new UpdateStatus { State=UpdateState.Off, Installed=installed, Message="Update checks are off." };
            // A release still waiting for its first start must not block a newer, possibly fixed one. Only a swap cut short does.
            if(engine.JournalActive && engine.Journal?.Phase!=SwapJournal.Swapped) return new UpdateStatus { State=UpdateState.Busy, Installed=installed, Message="The last update is still finishing." };
            var store=new ManifestStore(root,config);
            ReleaseManifest manifest;
            try {
                var client=NewClient();
                // Optional: a repo with no rotation has no such file, and a failure here must not stop the check.
                try { store.AcceptStatement(client.FetchSigned(SigningStatement.FileName,SigningStatement.MaxBytes,cancel)); }
                catch(Exception e) when(!(e is OperationCanceledException)) { }
                var fetched=client.FetchSigned(ReleaseManifest.FileName,ReleaseManifest.MaxBytes,cancel);
                manifest=store.Accept(fetched.File,fetched.Signature,()=>client.FetchSigned(SigningStatement.FileName,SigningStatement.MaxBytes,cancel));
            }
            catch(OperationCanceledException) { throw; }
            catch(Exception e) {
                InstallerLog.Write(root,"Update check failed: "+Tls.Describe(e));
                // A forged, replayed or revoked file must not read like being offline. A WebException is an InvalidOperationException too, but it is the network.
                bool refused=e is InvalidOperationException && !(e is System.Net.WebException);
                return new UpdateStatus { State=UpdateState.Failed, Installed=installed, Message=refused?"Update refused: "+e.Message:"Couldn't check for updates." };
            }
            var held=engine.Held();
            string problem=OfferProblem(manifest.Latest,installed,held);
            // The swap ran in a helper and failed, and the helper opened this launcher. Offering it again here would loop. A start by the player is a new attempt, so a note never stops updates.
            var note=afterHelper?engine.LastNote():null;
            if(problem==null && note!=null && note.Version==manifest.Latest.Version) return new UpdateStatus { State=UpdateState.Failed, Installed=installed, Latest=manifest.Latest, Message=note.Message };
            // Failed twice: wait, and say until when. The update line shows this on every start, so updates never stop silently, and the day ends by itself.
            var attempts=engine.Attempts();
            var until=problem==null && attempts!=null && attempts.Version==manifest.Latest.Version && attempts.From==installed?attempts.WaitsUntil(DateTime.UtcNow):null;
            if(until!=null) return new UpdateStatus { State=UpdateState.Held, Installed=installed, Latest=manifest.Latest, Message="SoloStone "+manifest.Latest.Version+" could not be installed twice, so SoloStone tries again after "+until.Value.ToLocalTime().ToString("g",System.Globalization.CultureInfo.CurrentCulture)+". Your version keeps working." };
            if(problem==null) return new UpdateStatus { State=UpdateState.Available, Installed=installed, Latest=manifest.Latest, Message="SoloStone "+manifest.Latest.Version+" is available" };
            bool isHeld=held!=null && SemVer.Valid(installed) && SemVer.Newer(manifest.Latest.Version,installed);
            return new UpdateStatus { State=isHeld?UpdateState.Held:UpdateState.UpToDate, Installed=installed, Latest=manifest.Latest, Message=problem };
        }
        public UpdateResult Apply(bool acceptWarning,CancellationToken cancel,string offeredVersion=null,Action committing=null,string source=null) {
            var status=Check(cancel);
            if(status.State!=UpdateState.Available) return new UpdateResult { Outcome=status.State==UpdateState.Held?UpdateOutcome.Held:UpdateOutcome.Nothing, Message=status.Message };
            var latest=status.Latest;
            // The player agreed to one version. A newer release that appeared since is offered, not installed.
            if(offeredVersion!=null && latest.Version!=offeredVersion) return new UpdateResult { Outcome=UpdateOutcome.NewerOffered, Version=latest.Version, Message=status.Message };
            try {
                string zip=engine.AssetPath(latest.Version);
                if(!File.Exists(zip) || new FileInfo(zip).Length!=latest.Asset.Size || !Safety.Same(Hashes.FileHash(zip),latest.Asset.Sha256))
                    NewClient().Download(latest.Version,latest.Asset,zip,cancel);
                engine.Stage(zip,latest,cancel);
                return engine.Apply(latest,acceptWarning,cancel,committing,source);
            }
            catch(OperationCanceledException) { throw; }
            catch(Exception e) when(e is InvalidOperationException || e is IOException || e is UnauthorizedAccessException || e is System.Net.WebException || e is System.ComponentModel.Win32Exception) {
                return new UpdateResult { Outcome=UpdateOutcome.Failed, Version=latest.Version, Message="The update did not install. The current version keeps working. "+Tls.Describe(e) };
            }
        }
    }
}
