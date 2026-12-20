using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SoloStone;

sealed class FakeHost : IUpdateHost
{
    public string SaveRoot { get; set; }
    public string Busy; public Verdict Staged=new Verdict { KindName="Allow", TestedVersion="37.0.0", FoundVersion="37.0.0", Reasons=new string[0], Message="ok" };
    public int StagedRuns; public string LastStaged; public Action DuringStagedCheck;
    public Func<string,Verdict> StagedSource; public Verdict Prepared; public string LastSource; public long? FreeClientBytes;
    public string IdleProblem() => Busy;
    public IEnumerable<string> RegisteredFolders() => new string[0];
    // The real host starts another process and this one exits. Here the "other process" runs in place, with its own view of where it runs.
    public string Root; public bool InApp=true; public Action<string> Fault; public Func<string,string,bool> SameVolume; public Func<string,bool> IsMountPoint; public UpdateResult HelperResult; public int HandOffs; public string LastHelper;
    public bool RunningFrom(string folder) => InApp;
    UpdateEngine Child() { var engine=new UpdateEngine(Root,this) { Fault=Fault, FreeClientBytes=FreeClientBytes }; if(SameVolume!=null) engine.SameVolume=SameVolume; if(IsMountPoint!=null) engine.IsMountPoint=IsMountPoint; return engine; }
    void AsHelper(Action run) { HandOffs++; bool was=InApp; InApp=false; try { run(); } finally { InApp=was; } }
    public void HandOffSwap(string stagedApp,string version,string source=null,bool acceptWarning=false) { LastHelper=stagedApp; AsHelper(()=>HelperResult=Child().FinishSwap(version,source,acceptWarning)); }
    public void HandOffUndo(string helperFolder) { LastHelper=helperFolder; if(!File.Exists(Path.Combine(helperFolder,"SoloStone.exe"))) throw new Exception("helper has no launcher"); AsHelper(()=>Child().FinishUndo()); }
    public Verdict CheckStaged(string stagedApp,string root,string source=null,bool prepared=false) {
        if(prepared && Prepared!=null) return Prepared;
        if(source!=null) { LastSource=source; return StagedSource(source); }
        StagedRuns++; LastStaged=stagedApp; DuringStagedCheck?.Invoke(); if(Staged==null) throw new IOException("staged launcher would not start"); return Staged; }
}
sealed class SimulatedCrash : Exception { }
static partial class Program
{
    sealed class Fixture
    {
        public string Base, Root, App, Client, Saves; public FakeHost Host; public InstallRecord Record;
        public UpdateEngine Engine(Action<string> fault=null) { Host.Fault=fault; var engine=new UpdateEngine(Root,Host) { Fault=fault, FreeClientBytes=Host.FreeClientBytes }; if(Host.SameVolume!=null) engine.SameVolume=Host.SameVolume; if(Host.IsMountPoint!=null) engine.IsMountPoint=Host.IsMountPoint; return engine; }
        public string Code => TreeHash(App)+"|"+PayloadHash()+"|"+Hashes.FileHash(Path.Combine(Root,"install.json"));
        string PayloadHash() { var lines=Directory.GetFiles(Client,"*",SearchOption.AllDirectories).Where(p=>!p.Contains("Hearthstone_Data")).OrderBy(p=>p,StringComparer.Ordinal).Select(p=>p.Substring(Client.Length)+"="+Hashes.FileHash(p)); return string.Join(",",lines); }
    }
    // Representative launcher fixtures. Gameplay rules are tested in the plugin suites.
    static readonly string PackLedger=
        "<PackCounters><LocalPackProgress><PackType>LEGACY</PackType><Counters><PacksOpened>0</PacksOpened><PacksSinceLegendary>0</PacksSinceLegendary><PacksSinceEpic>0</PacksSinceEpic><FirstLegendaryReceived>false</FirstLegendaryReceived></Counters></LocalPackProgress><LocalPackProgress><PackType>STANDARD</PackType><Counters><PacksOpened>0</PacksOpened><PacksSinceLegendary>0</PacksSinceLegendary><PacksSinceEpic>0</PacksSinceEpic><FirstLegendaryReceived>false</FirstLegendaryReceived></Counters></LocalPackProgress><LocalPackProgress><PackType>SET_A</PackType><Counters><PacksOpened>0</PacksOpened><PacksSinceLegendary>0</PacksSinceLegendary><PacksSinceEpic>0</PacksSinceEpic><FirstLegendaryReceived>false</FirstLegendaryReceived></Counters></LocalPackProgress></PackCounters>";
    static readonly string MandatoryProfileFields=
        "<ClassXp>"+string.Concat(new[]{"HERO_08","HERO_04","HERO_09","HERO_01","HERO_06","HERO_05","HERO_03","HERO_02","HERO_07","HERO_10","HERO_11"}
            .Select(h=>"<LocalClassXp><Hero>"+h+"</Hero><Xp>0</Xp></LocalClassXp>"))+"</ClassXp><NextCustomDeckId>910000010</NextCustomDeckId>"+PackLedger;
    static string ProfileXml(int version,string pending="",string reward="",string pack="false",string extra="",string rootAttr="")
        => "<LocalProfileData"+rootAttr+"><Version>"+version+"</Version>"
            +(string.IsNullOrEmpty(pending)?"":"<Pending>"+pending+"</Pending>")
            +(string.IsNullOrEmpty(reward)?"":"<PendingRewardPresentationId>"+reward+"</PendingRewardPresentationId>")
            +"<PackRevealPending>"+pack+"</PackRevealPending>"+MandatoryProfileFields+extra+"</LocalProfileData>";
    // A valid interrupted-match record (LocalProfile.ValidateMatch), so Pending fixtures hold what the game itself accepts.
    static string PendingXml(string id="6f9619ff-8b86-d011-b42d-00c04fc964ff")
        => "<Id>"+id+"</Id><Deck>deck</Deck><Opponent>opponent</Opponent><Seed>1</Seed><StartedUtc>2026-01-01T00:00:00.0000000Z</StartedUtc>"
            +"<RewardVersion>7</RewardVersion><GrindTier>standard</GrindTier><RewardFacts><MinimumHealth>30</MinimumHealth></RewardFacts>";
    // A valid profile-options.xml (the same the plugin writes for a default save) and a valid profiles.xml cataloguing
    // the given slot ids, so fixtures represent a real multi-slot SoloStone install.
    static string OptionsXml() => "<ProfileOptions><Version>1</Version><MetaId>violet-hold</MetaId></ProfileOptions>";
    static string CatalogXml(params string[] ids) {
        var slots=new System.Text.StringBuilder();
        for(int i=0;i<ids.Length;i++) slots.Append("<ProfileSlot><Id>"+ids[i]+"</Id><Name>Save "+(i+1)+"</Name><CreatedUtc>2026-01-0"+(i%9+1)+"T00:00:00.0000000Z</CreatedUtc></ProfileSlot>");
        return "<?xml version=\"1.0\" encoding=\"utf-8\"?><ProfileCatalogData><Version>1</Version><SelectedId>"+ids[0]+"</SelectedId><Slots>"+slots+"</Slots></ProfileCatalogData>";
    }
    static void WriteRel(string folder,string relative,string text) { string file=Path.Combine(folder,relative.Replace('/',Path.DirectorySeparatorChar)); Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file,text); }
    static readonly string[] CorePayload={"winhttp.dll","doorstop_config.ini","client.config","BepInEx/unstripped_corlib/mscorlib.dll","BepInEx/core/BepInEx.dll","BepInEx/core/BepInEx.Preloader.dll","BepInEx/core/0Harmony.dll","BepInEx/plugins/SoloStone.Plugin.dll","BepInEx/plugins/SabberStoneCore.dll"};
    // Writes a launcher folder: exe, libraries, release.json, payload.json and payload\.
    static Payload WriteAppTree(string app,string version,int saveSchema,string pluginText,string[] extraApp,string[] extraPayload) {
        WriteRel(app,"SoloStone.exe","launcher "+version); WriteRel(app,"BouncyCastle.Cryptography.dll","same library in every release");
        foreach(string extra in extraApp??new string[0]) WriteRel(app,extra,"app extra "+version);
        File.WriteAllText(Path.Combine(app,"release.json"),"{\"schema\":1,\"version\":\""+version+"\",\"saveSchema\":"+saveSchema+",\"sourceRevision\":\"rev-"+version+"\"}");
        var payload=new Payload { Schema=1, BepInExVersion="f", DoorstopVersion="f", SourceRevision="rev", Files=new Dictionary<string,string>() };
        foreach(string file in CorePayload) WriteRel(app,"payload/"+file,file.EndsWith("SoloStone.Plugin.dll")?pluginText:"unchanged "+file);
        foreach(string file in extraPayload??new string[0]) WriteRel(app,"payload/"+file,"extra "+version);
        foreach(string file in Safety.Tree(Path.Combine(app,"payload"))) payload.Files[file.Substring(Path.Combine(app,"payload").Length+1).Replace(Path.DirectorySeparatorChar,'/')]=Hashes.FileHash(file);
        payload.PluginSha256=payload.Files["BepInEx/plugins/SoloStone.Plugin.dll"]; payload.EngineSha256=payload.Files["BepInEx/plugins/SabberStoneCore.dll"];
        Json.Save(Path.Combine(app,"payload.json"),payload);
        return payload;
    }
    static int fixtures;
    static readonly ConcurrentDictionary<string,(string Dir,TestedClient Tested)> FakeClientCache=new ConcurrentDictionary<string,(string,TestedClient)>(StringComparer.Ordinal);
    static readonly object FakeClientLock=new object();
    // Building a fake Assembly-CSharp with PersistedAssemblyBuilder + reading it back with ClientFacts is identical per
    // (temp, version). Generate each version once and copy its 6 small files into each fixture's isolated source folder.
    static TestedClient CachedFakeClient(string temp,string folder,string version) {
        string key=temp+"|"+version;
        if(!FakeClientCache.TryGetValue(key,out var cached)) {
            lock(FakeClientLock) {
                if(!FakeClientCache.TryGetValue(key,out cached)) {
                    string dir=Path.Combine(temp,"fake-client-"+version);
                    var tested=FakeClient(dir,version);
                    cached=(dir,tested);
                    FakeClientCache[key]=cached;
                }
            }
        }
        Directory.CreateDirectory(folder);
        foreach(string file in Safety.Tree(cached.Dir)) {
            string rel=file.Substring(cached.Dir.Length+1);
            string dst=Path.Combine(folder,rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(file,dst);
        }
        return new TestedClient { Schema=cached.Tested.Schema, Version=cached.Tested.Version, Build=cached.Tested.Build, Files=new Dictionary<string,string>(cached.Tested.Files) };
    }
    static Fixture NewFixture(string temp,bool separateClient=true,string profile=null,int saveSchema=15,string clientVersion="37.2.0") {
        string b=Path.Combine(temp,"e"+Interlocked.Increment(ref fixtures)); Directory.CreateDirectory(b);
        var f=new Fixture { Base=b, Root=Path.Combine(b,"root"), Saves=Path.Combine(b,"saves") };
        f.App=Path.Combine(f.Root,"app"); f.Client=separateClient?Path.Combine(b,"elsewhere","copy"):Path.Combine(f.Root,"client");
        f.Host=new FakeHost { SaveRoot=f.Saves, Root=f.Root };
        var payload=WriteAppTree(f.App,"1.0.0",saveSchema,"plugin 1.0.0",new[]{"OldOnly.dll","sub/old.txt"},new[]{"BepInEx/plugins/oldextra.dll"});
        WriteRel(f.App,"unins000.exe","inno uninstaller"); WriteRel(f.App,".solostone-app","owner");
        string source=Path.Combine(b,"game"); var tested=CachedFakeClient(temp,source,clientVersion);
        var files=new Dictionary<string,string>(tested.Files);
        foreach(string file in Safety.Tree(source)) { string rel=file.Substring(source.Length+1).Replace(Path.DirectorySeparatorChar,'/'); string t=Path.Combine(f.Client,rel.Replace('/',Path.DirectorySeparatorChar)); Directory.CreateDirectory(Path.GetDirectoryName(t)); File.Copy(file,t); }
        foreach(var row in payload.Files) { string t=Safety.Child(f.Client,row.Key); Directory.CreateDirectory(Path.GetDirectoryName(t)); File.Copy(Safety.Child(Path.Combine(f.App,"payload"),row.Key),t); }
        WriteRel(f.Client,"BepInEx/config/player.cfg","player settings");
        // A real install carries the patch and its recorded hashes, so every swap, undo and rollback in these tests carries them too.
        f.Record=new InstallRecord { Schema=2, InstallId=Guid.NewGuid().ToString("N"), Root=f.Root, Source=source, ClientPath=f.Client, ClientVersion=clientVersion, ReleaseVersion="1.0.0", Files=files, Payload=payload, IdentityFiles=ClientIdentity.Apply(f.Client) };
        File.WriteAllText(Path.Combine(f.Client,InstallRecord.Marker),f.Record.InstallId);
        File.WriteAllText(Path.Combine(f.App,".solostone-app"),f.Record.InstallId);
        Json.Save(Path.Combine(f.Root,"install.json"),f.Record);
        Directory.CreateDirectory(f.Saves); File.WriteAllText(Path.Combine(f.Saves,"profile.xml"),profile??ProfileXml(15));
        string slotId=Guid.NewGuid().ToString("N");
        WriteRel(f.Saves,"profiles/"+slotId+"/profile.xml",ProfileXml(14));
        WriteRel(f.Saves,"profiles/"+slotId+"/profile-options.xml",OptionsXml());
        WriteRel(f.Saves,"profiles.xml",CatalogXml("legacy",slotId));
        return f;
    }
    static LatestRelease BuildRelease(Fixture f,string version,int saveSchema=15,Action<string> tamper=null) {
        string work=Path.Combine(f.Base,"build-"+version); FsOps.DeleteTree(work);
        WriteAppTree(work,version,saveSchema,"plugin "+version,new[]{"NewOnly.dll"},new[]{"BepInEx/plugins/newextra.dll"});
        tamper?.Invoke(work);
        string zip=Path.Combine(f.Base,"release-"+version+".zip"); if(File.Exists(zip)) File.Delete(zip);
        ZipFile.CreateFromDirectory(work,zip);
        return Latest(zip,version,saveSchema);
    }
    static LatestRelease Latest(string zip,string version,int saveSchema=15) => new LatestRelease { Version=version, SaveSchema=saveSchema, Asset=new ReleaseAsset { Name="SoloStone-"+version+".zip", Size=new FileInfo(zip).Length, Sha256=Hashes.FileHash(zip) } };
    static string ZipOf(Fixture f,string version) => Path.Combine(f.Base,"release-"+version+".zip");
    static (string Zip,LatestRelease Release) BuildSharedRelease(string temp,string tag,string version,int saveSchema=15,Action<string> tamper=null) {
        string dir=Path.Combine(temp,"shared-"+tag+"-"+Interlocked.Increment(ref fixtures)); Directory.CreateDirectory(dir);
        string work=Path.Combine(dir,"work");
        WriteAppTree(work,version,saveSchema,"plugin "+version,new[]{"NewOnly.dll"},new[]{"BepInEx/plugins/newextra.dll"});
        tamper?.Invoke(work);
        string zip=Path.Combine(dir,"release-"+version+".zip");
        ZipFile.CreateFromDirectory(work,zip);
        return (zip,Latest(zip,version,saveSchema));
    }
    static UpdateResult Update(Fixture f,string zip,LatestRelease latest,UpdateEngine engine=null,bool accept=false) {
        engine=engine??f.Engine();
        engine.Stage(zip,latest);
        f.Host.HelperResult=null;
        var result=engine.Apply(latest,accept);
        return f.Host.HelperResult??result;
    }
    static UpdateResult Update(Fixture f,string version,int saveSchema=15,UpdateEngine engine=null,bool accept=false) {
        var latest=BuildRelease(f,version,saveSchema);
        return Update(f,ZipOf(f,version),latest,engine,accept);
    }
    // The shortcut's target exists and is one whole launcher at this very moment. Asked at every step of swap, undo and restore.
    static void ExeInPlace(Fixture f) {
        string exe=Path.Combine(f.App,"SoloStone.exe");
        if(!File.Exists(exe)) throw new Exception("the shortcut's SoloStone.exe is missing mid-swap");
        string text=File.ReadAllText(exe);
        if(!text.StartsWith("launcher ",StringComparison.Ordinal)) throw new Exception("the shortcut's SoloStone.exe is not a whole launcher: "+text);
    }
    // The app tree without its per-install marker, so two fixtures compare.
    static string AppHash(Fixture f) {
        string marker=Path.Combine(f.App,".solostone-app"), id=File.ReadAllText(marker);
        File.WriteAllText(marker,"same");
        try { return TreeHash(f.App); } finally { File.WriteAllText(marker,id); }
    }
    enum AfterCrash { ShortcutResume, SetupRerun, Uninstall }
    // Crash at every fault point, then recover the way a player would: the shortcut, setup again, or uninstall.
    static void CrashMatrix(string temp,bool sameVolume,AfterCrash after) {
        var shared=BuildSharedRelease(temp,"crash","2.0.0");
        int totalPoints=0;
        var clean=NewFixture(temp); // Same shape, used to learn the exact new app tree and fault-point count once.
        if(!sameVolume) clean.Host.SameVolume=(a,b)=>false;
        var e=clean.Engine(label=>{ ExeInPlace(clean); totalPoints++; });
        e.Stage(shared.Zip,shared.Release);
        var cleanResult=e.Apply(shared.Release,false);
        if(cleanResult.Outcome!=UpdateOutcome.Swapped || clean.Host.HelperResult?.Outcome!=UpdateOutcome.Swapped) throw new Exception("unexpected: "+cleanResult.Message);
        string newApp=AppHash(clean);
        FsOps.DeleteTree(clean.Base);
        Parallel.For(0,totalPoints,point=>{
            var f=NewFixture(temp);
            string oldCode=f.Code, savesBefore=TreeHash(f.Saves);
            int seen=0; bool crashed=false;
            Action<string> fault=label=>{ ExeInPlace(f); if(seen++==point) { crashed=true; throw new SimulatedCrash(); } };
            if(!sameVolume) f.Host.SameVolume=(a,b)=>false;
            var engine=f.Engine(fault);
            engine.Stage(shared.Zip,shared.Release);
            try {
                var result=engine.Apply(shared.Release,false);
                if(result.Outcome!=UpdateOutcome.Swapped || f.Host.HelperResult?.Outcome!=UpdateOutcome.Swapped) throw new Exception("unexpected: "+result.Message);
            } catch(SimulatedCrash) { }
            Check(crashed,"crash matrix hit point "+point);
            ExeInPlace(f);
            Check(File.Exists(Path.Combine(f.App,"unins000.exe")) && File.Exists(Path.Combine(f.App,".solostone-app")),"uninstaller and app marker never move, point "+point);
            if(after==AfterCrash.Uninstall) {
                Installer.Preflight(f.Root,f.App,new string[0],true);
                Installer.Uninstall(f.Root,new string[0]);
                Check(!File.Exists(Path.Combine(f.Root,"install.json")) && !Directory.Exists(f.Client) && !Directory.Exists(Path.Combine(f.Root,"updates")) && !Directory.Exists(Path.Combine(f.Root,"releases")),"uninstall works mid-swap, point "+point);
                Check(TreeHash(f.Saves)==savesBefore,"uninstall mid-swap keeps saves, point "+point);
                FsOps.DeleteTree(f.Base);
                return;
            }
            if(after==AfterCrash.SetupRerun) {
                // Setup's temporary launcher runs outside the app folder.
                f.Host.InApp=false;
                f.Engine().Resume();
                f.Host.InApp=true;
                RejectsBecause(()=>Installer.Preflight(f.Root,f.App,new string[0],false),"already contains","setup again after a kill says it is installed, point "+point);
            }
            else {
                // A second crash during recovery: resume must still converge from there.
                int resumeSeen=0, resumeAt=point%7;
                var second=f.Engine(label=>{ ExeInPlace(f); if(resumeSeen++==resumeAt) throw new SimulatedCrash(); });
                try { second.Resume(); } catch(SimulatedCrash) { }
                ExeInPlace(f);
                f.Engine().Resume();
            }
            var recovered=f.Engine();
            if(AppHash(f)==newApp) {
                Check(recovered.Journal?.Phase==SwapJournal.Swapped && recovered.Journal.Health=="pending","new tree after a crash waits for its health check, point "+point);
                var done=InstallRecord.Load(f.Root);
                Check(done.ReleaseVersion=="2.0.0","record names the new version, point "+point);
                done.Payload.Verify(f.Client);
                Check(File.ReadAllText(Path.Combine(f.App,"SoloStone.exe"))=="launcher 2.0.0","new launcher in place, point "+point);
            } else {
                Check(f.Code==oldCode,"old tree exactly restored after a crash at point "+point+" ("+(sameVolume?"same":"cross")+" volume)");
                Check(!recovered.JournalActive && !Directory.Exists(Path.Combine(f.Root,"releases","1.0.0")),"undo clears journal and release, point "+point);
                Check(InstallRecord.Load(f.Root).ReleaseVersion=="1.0.0","record names the old version, point "+point);
            }
            Check(TreeHash(f.Saves)==savesBefore,"saves untouched by a crash at point "+point);
            Check(File.ReadAllText(Path.Combine(f.Client,"BepInEx","config","player.cfg"))=="player settings","player config never moves, point "+point);
            FsOps.DeleteTree(f.Base);
        });
        Check(totalPoints>40,"crash matrix covered every move and phase: "+totalPoints);
    }
    // A release whose launcher bytes did not change has no replace, so the phase alone is the commit point.
    static void IdenticalLauncher(string temp) {
        var shared=BuildSharedRelease(temp,"identical","2.0.0",15,work=>File.WriteAllText(Path.Combine(work,"SoloStone.exe"),"launcher same"));
        int totalPoints=0;
        var clean=NewFixture(temp);
        File.WriteAllText(Path.Combine(clean.App,"SoloStone.exe"),"launcher same");
        var cleanEngine=clean.Engine(label=>{ ExeInPlace(clean); totalPoints++; });
        cleanEngine.Stage(shared.Zip,shared.Release);
        cleanEngine.Apply(shared.Release,false);
        FsOps.DeleteTree(clean.Base);
        Check(totalPoints>20,"identical-launcher matrix covered: "+totalPoints);
        Parallel.For(0,totalPoints,point=>{
            var f=NewFixture(temp);
            File.WriteAllText(Path.Combine(f.App,"SoloStone.exe"),"launcher same");
            string oldCode=f.Code;
            int seen=0; bool crashed=false;
            var engine=f.Engine(label=>{ ExeInPlace(f); if(seen++==point) { crashed=true; throw new SimulatedCrash(); } });
            engine.Stage(shared.Zip,shared.Release);
            try { engine.Apply(shared.Release,false); } catch(SimulatedCrash) { }
            Check(crashed,"identical launcher hit point "+point);
            f.Engine().Resume();
            bool isNew=InstallRecord.Load(f.Root).ReleaseVersion=="2.0.0";
            Check(isNew?f.Engine().Journal?.Phase==SwapJournal.Swapped && File.Exists(Path.Combine(f.App,"NewOnly.dll")):f.Code==oldCode,"identical launcher converges, point "+point);
            FsOps.DeleteTree(f.Base);
        });
    }
    // #186 follow-up (review round): a player following the old advice sets client.config read-only. That must not
    // break a later cross-volume update: the swap clears the read-only attribute on every file it deletes or
    // replaces, on both ends of a cross-volume move. The committed refusal now recommends the tracker exclusion.
    static void ReadOnlyConfigUpdate(string temp) {
        var f=NewFixture(temp); f.Host.SameVolume=(a,b)=>false; // force the copy+delete path of MoveFile
        string config=Path.Combine(f.Client,"client.config");
        // The delete helper itself: a read-only file goes, and only that file.
        string victim=Path.Combine(temp,"read-only-victim-"+Guid.NewGuid().ToString("N"));
        File.WriteAllText(victim,"locked"); File.SetAttributes(victim,FileAttributes.ReadOnly);
        Check(new FileInfo(victim).IsReadOnly,"the fixture really is read-only (Unix maps the attribute to a write bit)");
        Atomic.DeleteWritable(victim);
        Check(!File.Exists(victim),"a read-only file is deleted after its attribute is cleared");
        Atomic.DeleteWritable(Path.Combine(temp,"absent-"+Guid.NewGuid().ToString("N")));
        Check(true,"deleting an absent file is a no-op");
        // A cross-volume swap whose new payload rewrites client.config, over the read-only old one.
        string work=Path.Combine(f.Base,"build-ro");
        var payload=WriteAppTree(work,"2.0.0",15,"plugin 2.0.0",new[]{"NewOnly.dll"},new[]{"BepInEx/plugins/newextra.dll"});
        File.WriteAllText(Path.Combine(work,"payload","client.config"),"rewritten by the new release");
        payload.Files["client.config"]=Hashes.FileHash(Path.Combine(work,"payload","client.config"));
        Json.Save(Path.Combine(work,"payload.json"),payload);
        string zip=Path.Combine(f.Base,"release-ro.zip");
        if(File.Exists(zip)) File.Delete(zip);
        ZipFile.CreateFromDirectory(work,zip);
        var latest=Latest(zip,"2.0.0");
        File.SetAttributes(config,FileAttributes.ReadOnly);
        Check(new FileInfo(config).IsReadOnly,"the installed client.config is read-only before the update");
        var engine=f.Engine(); engine.Stage(zip,latest); f.Host.HelperResult=null;
        var result=engine.Apply(latest,false); result=f.Host.HelperResult??result;
        Check(result.Outcome==UpdateOutcome.Swapped,"a read-only client.config does not stop a cross-volume update: "+result.Message);
        var after=new FileInfo(config);
        Check(File.ReadAllText(config)=="rewritten by the new release" && !after.IsReadOnly,"the new client.config is in place and writable again");
        Check(InstallRecord.Load(f.Root).ReleaseVersion=="2.0.0","the record names the new version");
        FsOps.DeleteTree(f.Base);
    }
    // #review: a crash immediately after the cross-volume copy leaves the swap temp read-only (File.Copy carries the
    // read-only attribute of the installed client.config, #186). The rollback deletes that temp by name, and Windows
    // refuses to delete a read-only file, so every swap/rollback temp cleanup clears the attribute first.
    static void ReadOnlyTempRollback(string temp) {
        var f=NewFixture(temp); f.Host.SameVolume=(a,b)=>false; // force the copy+delete path of MoveFile
        string config=Path.Combine(f.Client,"client.config");
        File.SetAttributes(config,FileAttributes.ReadOnly);
        string oldCode=f.Code, savesBefore=TreeHash(f.Saves);
        var staleTemp=Path.Combine(f.Root,"releases","1.0.0","client","client.config.solostone-tmp");
        var release=BuildRelease(f,"2.0.0");
        // Immediately after CopyFresh of the read-only installed client.config. The app payload's own client.config
        // move carries the same label, so the temp's presence tells the two apart (the app copy is not read-only).
        var engine=f.Engine(label=>{ if(label=="move:client.config:copied" && File.Exists(staleTemp)) throw new SimulatedCrash(); });
        engine.Stage(ZipOf(f,"2.0.0"),release);
        try { engine.Apply(release,false); }
        catch(SimulatedCrash) { }
        Check(File.Exists(staleTemp) && new FileInfo(staleTemp).IsReadOnly,"the interrupted cross-volume copy left a read-only swap temp (Unix maps the attribute to a write bit)");
        // The rollback's first act on that move is deleting the reverse temp by name; a read-only one must not stop it.
        f.Engine().Resume();
        Check(f.Code==oldCode && TreeHash(f.Saves)==savesBefore && !f.Engine().JournalActive,"the rollback finishes over the read-only temp and restores the old tree");
        Check(!File.Exists(staleTemp),"the read-only swap temp is deleted, not refused");
        FsOps.DeleteTree(f.Base);
    }
    // Who may do what after a kill: the app folder's launcher hands off, and refuses plainly when nothing can help.
    static void HandOffRules(string temp) {
        // Old launcher, swap cut short: the staged launcher finishes the undo.
        var f=NewFixture(temp); string oldCode=f.Code; var release=BuildRelease(f,"2.0.0");
        var engine=f.Engine(label=>{ if(label.StartsWith("start:",StringComparison.Ordinal) && label.EndsWith(":10",StringComparison.Ordinal)==false && label=="start:12") throw new SimulatedCrash(); });
        engine.Stage(ZipOf(f,"2.0.0"),release);
        Throws<SimulatedCrash>(()=>engine.Apply(release,false),"kill mid-swap");
        int before=f.Host.HandOffs;
        Check(f.Engine().Resume()==ResumeOutcome.HandedOff && f.Host.HandOffs==before+1 && f.Host.LastHelper==f.Engine().StagedApp("2.0.0"),"the shortcut's launcher hands the undo to the staged launcher");
        Check(f.Code==oldCode && !f.Engine().JournalActive,"the handed-off undo restored the old tree");
        // Staged launcher gone, old launcher in place: nothing else can do it, and the old exe need not change, so it undoes in place.
        f=NewFixture(temp); oldCode=f.Code; release=BuildRelease(f,"2.0.0");
        engine=f.Engine(label=>{ if(label=="start:12") throw new SimulatedCrash(); });
        engine.Stage(ZipOf(f,"2.0.0"),release);
        Throws<SimulatedCrash>(()=>engine.Apply(release,false),"second kill");
        File.Delete(Path.Combine(f.Engine().StagedApp("2.0.0"),"SoloStone.exe"));
        // The undo needs the staged files it copied back to nothing: copies are only deleted.
        Check(f.Engine().Resume()==ResumeOutcome.Undone && f.Code==oldCode,"with no helper the old launcher undoes in place");
        // Restore cut short with the new launcher in place and its helper gone: refused in words, nothing half done.
        f=NewFixture(temp); Check(Update(f,"2.0.0").Outcome==UpdateOutcome.Swapped,"swap");
        var failing=f.Engine(label=>{ if(label=="helper:ready") throw new SimulatedCrash(); });
        Throws<SimulatedCrash>(()=>failing.ReportHealth(HealthOutcome.Failed,"exit 42"),"kill as the restore starts");
        FsOps.DeleteTree(Path.Combine(f.Root,"updates","undo-helper"));
        RejectsBecause(()=>f.Engine().Resume(),"restore files are gone","no helper for a committed restore is refused");
        ExeInPlace(f);
        // A launcher outside the app folder can still do it: setup's, or the next release's.
        f.Host.InApp=false; f.Engine().Resume(); f.Host.InApp=true;
        Check(InstallRecord.Load(f.Root).ReleaseVersion=="1.0.0" && File.ReadAllText(Path.Combine(f.App,"SoloStone.exe"))=="launcher 1.0.0","setup's launcher finishes that restore");
        // Refusals from the helper reach the next window.
        f=NewFixture(temp); release=BuildRelease(f,"2.0.0"); engine=f.Engine(); engine.Stage(ZipOf(f,"2.0.0"),release);
        f.Host.Busy=null;
        var note=new UpdateEngine(f.Root,f.Host); f.Host.InApp=false; f.Host.Busy="Quit Battle.net.";
        var refused=note.FinishSwap("2.0.0");
        Check(refused.Outcome==UpdateOutcome.Refused && note.LastNote().Message.Contains("Battle.net"),"a refusal in the helper leaves a note");
        var report=StatusReport.Build(f.Root,note,TestedClient.Compiled(),UpdateConfig.From("","","",0),new NoBindingManifest(),null);
        Check(report.UpdateNote.Contains("Battle.net"),"the status report carries the note");
        var model=new SoloStone.LauncherModel(); model.ApplyReport(report); model.ShowStartNote(report);
        Check(model.Notice.Contains("Battle.net") && model.NoticeIsProblem,"the launcher window shows the note");
        note.ClearNote(); Check(note.LastNote()==null,"the note clears");
        Check(note.FinishSwap("../evil").Outcome==UpdateOutcome.Failed,"a helper takes only a valid version");
    }
    static void SaveScanTests(string temp) {
        string saves=Path.Combine(temp,"scan"); Directory.CreateDirectory(saves);
        Check(Saves.Scan(Path.Combine(temp,"no-saves")).Problem==null && Saves.Scan(Path.Combine(temp,"no-saves")).MaxVersion==0,"no save tree is idle");
        File.WriteAllText(Path.Combine(saves,"profile.xml"),ProfileXml(12));
        string slot=Path.Combine(saves,"profiles",Guid.NewGuid().ToString("N")); Directory.CreateDirectory(slot);
        File.WriteAllText(Path.Combine(slot,"profile.xml"),ProfileXml(15));
        var scan=Saves.Scan(saves); Check(scan.Problem==null && scan.MaxVersion==15 && scan.Count==2,"root and slot saves scanned");
        WriteRel(saves,"profiles/.deleted/x/profile.xml",ProfileXml(99,pending:PendingXml())); WriteRel(saves,"profiles/.creating-1/profile.xml","garbage");
        Check(Saves.Scan(saves).MaxVersion==15 && Saves.Scan(saves).Problem==null,"soft-deleted and half-created slots are not live saves");
        Func<string,SaveScan> with=xml=>{ File.WriteAllText(Path.Combine(slot,"profile.xml"),xml); return Saves.Scan(saves); };
        // #149: a stored <Pending> match is settled by the game itself on its next start, so it is idle
        // for the launcher; rewards and pack reveals have no such settle path and still wait.
        Check(with(ProfileXml(15,pending:PendingXml())).Problem==null,"stored pending match without a lock is idle");
        string lockPath=Path.Combine(slot,"profile.xml.lock");
        using(var held=new FileStream(lockPath,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
            var locked=Saves.Scan(saves);
            Check(locked.Pending!=null && locked.Pending.Contains("running game"),"a held save lock still refuses: a running game is using the save");
        }
        File.Delete(lockPath);
        Check(with(ProfileXml(15,pending:PendingXml())).Problem==null,"a leftover lock nobody holds is idle again");
        Check(with(ProfileXml(15,reward:"6F9619FF-8B86-D011-B42D-00C04FC964FF",extra:SettledXml())).Pending!=null,"pending reward presentation refused");
        Check(with(ProfileXml(15,pack:"true",extra:"<LastPack />")).Pending!=null,"pending pack reveal refused");
        string SettledXml(string edit="") => "<Matches><LocalMatchRecord><Id>6F9619FF-8B86-D011-B42D-00C04FC964FF</Id><Deck>d</Deck><Opponent>o</Opponent><Seed>7</Seed><FirstPlayer>2</FirstPlayer>"
            +"<StartedUtc>2026-01-01T00:00:00.0000000Z</StartedUtc><SettledUtc>2026-01-01T00:10:00.0000000Z</SettledUtc><Result>Won</Result><Turns>12</Turns><RewardVersion>7</RewardVersion>"
            +"<RewardFacts><MinimumHealth>30</MinimumHealth><ActiveTurns>4</ActiveTurns></RewardFacts></LocalMatchRecord></Matches>"+edit;
        Check(with(ProfileXml(15).Replace("<Version>15</Version>","<Version> 23 </Version>")).Problem==null,"a padded Version reads");
        Check(with(ProfileXml(15).Replace("<Version>15</Version>","<Version>023</Version>")).Problem==null,"a zero-padded Version reads");
        Check(with(ProfileXml(15).Replace("<Version>15</Version>","<Version>2 3</Version>")).Unreadable!=null,"a Version with an inner space is refused");
        Check(with(ProfileXml(15,pack:" 1 ",extra:"<LastPack />")).Pending!=null,"numeric pack flag blocks restore");
        Check(with(ProfileXml(15,pack:" 0 ")).Problem==null,"numeric idle pack flag");
        Check(with(ProfileXml(15,extra:"<SeasonCashIns><FutureReceipt /></SeasonCashIns>")).Problem==null,
            "gameplay extensions do not prevent a backup");
        // Pending receipts (LocalProfile.ValidateCurrent): a pending reveal needs a LastPack element, and a
        // PackBatch exists only while the reveal is pending.
        Check(with(ProfileXml(15,pack:"true")).Unreadable!=null,"PackRevealPending true without LastPack unreadable");
        // (a pending reveal is itself reported as pending, so these assert only that the save is readable)
        Check(with(ProfileXml(15,pack:"true",extra:"<LastPack />")).Unreadable==null,"a pending reveal with a LastPack element reads");
        Check(with(ProfileXml(15,extra:"<PackBatch><LocalPackResult /></PackBatch>")).Unreadable!=null,"a PackBatch row while no reveal is pending unreadable");
        Check(with(ProfileXml(15,pack:"true",extra:"<LastPack /><PackBatch><LocalPackResult /></PackBatch>")).Unreadable==null,"a PackBatch row while the reveal is pending reads");
        string rewardId="6F9619FF-8B86-D011-B42D-00C04FC964FF";
        Check(with(ProfileXml(15,reward:rewardId)).Unreadable.Contains("invalid pending reward presentation"),"a reward id naming no match unreadable");
        Check(with(ProfileXml(15,reward:rewardId,extra:SettledXml().Replace("<Result>Won</Result>","<Result>Abandoned</Result>"))).Unreadable.Contains("invalid pending reward presentation"),"a reward id naming an Abandoned match unreadable");
        var presented=with(ProfileXml(15,reward:rewardId,extra:SettledXml()));
        Check(presented.Unreadable==null && presented.Pending!=null,"a reward id naming one settled RewardVersion 7 Won match reads and is reported pending");
        string twoMatches=SettledXml().Replace("</Matches>","")+SettledXml().Replace("<Matches>","");
        Check(with(ProfileXml(15,reward:rewardId,extra:twoMatches)).Unreadable.Contains("invalid pending reward presentation"),
            "two complete matches cannot both carry the same pending presentation");
        Check(with(ProfileXml(15,reward:rewardId,pending:PendingXml(),extra:SettledXml())).Unreadable.Contains("invalid pending reward presentation"),"a reward id beside a Pending record unreadable");
        foreach(string bad in new[]{"garbage","<Other/>","<LocalProfileData/>","<LocalProfileData><Version>x</Version><PackRevealPending>false</PackRevealPending></LocalProfileData>",
            "<LocalProfileData><Version>15</Version></LocalProfileData>","<LocalProfileData><Version>15</Version><PackRevealPending>maybe</PackRevealPending></LocalProfileData>",
            "<LocalProfileData><Version>15</Version><Version>16</Version><PackRevealPending>false</PackRevealPending></LocalProfileData>",
            "<!DOCTYPE x [<!ENTITY e \"y\">]><LocalProfileData><Version>15</Version><PackRevealPending>false</PackRevealPending></LocalProfileData>"})
            Check(with(bad).Unreadable!=null,"unreadable save refused: "+bad.Substring(0,Math.Min(30,bad.Length)));
        // One unreadable save must not swallow a later healthy save's own state: its pending rewards still block a
        // restore, and its Count/version still land in the scan.
        File.WriteAllText(Path.Combine(saves,"profile.xml"),"garbage");
        File.WriteAllText(Path.Combine(slot,"profile.xml"),ProfileXml(15,reward:"6F9619FF-8B86-D011-B42D-00C04FC964FF",extra:SettledXml()));
        var mixed=Saves.Scan(saves);
        Check(mixed.Unreadable!=null && mixed.Pending!=null && mixed.Count==1 && mixed.MaxVersion==15,
            "an unreadable save no longer hides a healthy save's pending rewards and version");
        // Version and PackRevealPending follow the same scalar-leaf rule as every other field: a nested child or a
        // nil is a save the game's serializer refuses, even though InnerText would hide it.
        File.WriteAllText(Path.Combine(saves,"profile.xml"),ProfileXml(12));
        Check(with("<LocalProfileData><Version><value>23</value></Version><PackRevealPending>false</PackRevealPending>"+MandatoryProfileFields+"</LocalProfileData>")
            .Unreadable.Contains("unknown version"),"nested Version element refused");
        Check(with(ProfileXml(15).Replace("<PackRevealPending>false</PackRevealPending>","<PackRevealPending><x>true</x></PackRevealPending>"))
            .Unreadable.Contains("unknown pack state"),"nested PackRevealPending element refused");
        Check(with("<LocalProfileData><Version xsi:nil=\"true\"/><PackRevealPending>false</PackRevealPending>"+MandatoryProfileFields+"</LocalProfileData>")
            .Unreadable!=null,"nil Version refused");
        Check(with(ProfileXml(15)).Problem==null,"plain Version and PackRevealPending still read");
        // Per-save isolation: an exception thrown while reading ONE save (here Safety.NoLinks refusing a symlinked
        // root profile.xml, read first) no longer stops the scan; the save listed after it still records its Count,
        // versions and error, first-error-wins.
        File.WriteAllText(Path.Combine(slot,"profile.xml"),ProfileXml(15));
        File.Delete(Path.Combine(saves,"profile.xml"));
        string linkTarget=Path.Combine(temp,"scan-link-target"); Directory.CreateDirectory(linkTarget); File.WriteAllText(Path.Combine(linkTarget,"profile.xml"),ProfileXml(12));
        if(LinkFile(Path.Combine(saves,"profile.xml"),Path.Combine(linkTarget,"profile.xml"),"per-save isolation on a linked save")) {
            var isolated=Saves.Scan(saves);
            Check(isolated.Unreadable!=null && isolated.Count==1 && isolated.MinVersion==15 && isolated.MaxVersion==15,
                "an exception on one save no longer hides the save listed after it");
        }
        // A listing that fails (a profiles folder that cannot be listed) must not lose the saves found before it: the
        // root save is still read and still reports its pending rewards beside the listing error.
        string lockedSaves=Path.Combine(temp,"scan-locked-listing"); Directory.CreateDirectory(lockedSaves);
        File.WriteAllText(Path.Combine(lockedSaves,"profile.xml"),ProfileXml(15,reward:rewardId,extra:SettledXml()));
        string lockedSlots=Path.Combine(lockedSaves,"profiles"); Directory.CreateDirectory(Path.Combine(lockedSlots,"slot-a"));
        if(OperatingSystem.IsWindows() || RunsAsRoot()) Skip("a profiles folder that cannot be listed: it needs Unix permissions and a non-root user");
        else {
            File.SetUnixFileMode(lockedSlots,UnixFileMode.UserWrite|UnixFileMode.UserExecute);   // no read: the listing throws
            try {
                var listed=Saves.Scan(lockedSaves);
                Check(listed.Pending!=null && listed.Unreadable!=null,"a failed slot listing still reports the root save's pending rewards");
            } finally { File.SetUnixFileMode(lockedSlots,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute); }
        }
        if(File.Exists(Path.Combine(saves,"profile.xml"))) File.Delete(Path.Combine(saves,"profile.xml")); // removes the symlink itself, not its target
        File.WriteAllText(Path.Combine(saves,"profile.xml"),ProfileXml(12));
        File.WriteAllText(Path.Combine(slot,"profile.xml"),ProfileXml(15));
        // The .lock probe runs before the size limit: a save a running game holds is reported as in use, never as
        // "too large", even while the game is writing it past MaxProfile.
        string busySlot=Path.Combine(saves,"profiles",Guid.NewGuid().ToString("N")); Directory.CreateDirectory(busySlot);
        string busyProfile=Path.Combine(busySlot,"profile.xml");
        File.WriteAllText(busyProfile,ProfileXml(15)+new string('x',32*1024*1024));
        string busyLock=busyProfile+".lock";
        using(var held=new FileStream(busyLock,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
            var busy=Saves.Scan(saves);
            Check(busy.Pending!=null && busy.Pending.Contains("running game") && busy.Unreadable==null,"a locked save being written past MaxProfile is pending, not too large");
        }
        File.Delete(busyLock);
        Check(Saves.Scan(saves).Unreadable!=null,"once unlocked the oversized save is refused as too large");
        File.Delete(busyProfile); Directory.Delete(busySlot);
        File.WriteAllText(Path.Combine(slot,"profile.xml"),ProfileXml(15));
        File.WriteAllText(Path.Combine(slot,"profile.xml"),ProfileXml(15));
        string target=Path.Combine(temp,"scan-target"); Directory.CreateDirectory(target); File.WriteAllText(Path.Combine(target,"profile.xml"),ProfileXml(15));
        File.Delete(Path.Combine(slot,"profile.xml")); if(LinkFile(Path.Combine(slot,"profile.xml"),Path.Combine(target,"profile.xml"),"linked save refused"))
            Check(Saves.Scan(saves).Unreadable!=null,"linked save refused");
    }
    static void StageRefusals(string temp) {
        var f=NewFixture(temp); string code=f.Code;
        Func<LatestRelease,string,Action> stage=(latest,version)=>()=>f.Engine().Stage(ZipOf(f,version),latest);
        var good=BuildRelease(f,"2.0.0");
        // Tampered zip: size and hash.
        var wrongHash=new LatestRelease { Version="2.0.0", SaveSchema=15, Asset=new ReleaseAsset { Name=good.Asset.Name, Size=good.Asset.Size, Sha256=new string('A',64) } };
        RejectsBecause(stage(wrongHash,"2.0.0"),"hash check","tampered zip refused by hash");
        var wrongSize=new LatestRelease { Version="2.0.0", SaveSchema=15, Asset=new ReleaseAsset { Name=good.Asset.Name, Size=good.Asset.Size+1, Sha256=good.Asset.Sha256 } };
        RejectsBecause(stage(wrongSize,"2.0.0"),"hash check","tampered zip refused by size");
        // Malformed archives.
        Func<string,Action<ZipArchive>,Action> crafted=(name,write)=>{
            string work=Path.Combine(f.Base,"build-crafted"); FsOps.DeleteTree(work);
            WriteAppTree(work,"3.0.0",15,"plugin 3",null,null);
            string zip=ZipOf(f,"3.0.0"); if(File.Exists(zip)) File.Delete(zip);
            ZipFile.CreateFromDirectory(work,zip);
            using(var archive=ZipFile.Open(zip,ZipArchiveMode.Update)) write(archive);
            var latest=Latest(zip,"3.0.0");
            return ()=>f.Engine().Stage(zip,latest);
        };
        foreach(string evil in new[]{"../evil.txt","sub/../../evil.txt","/abs/evil.txt","C:/evil.txt","sub\\evil.txt","a:b.txt","sub//x.txt","NUL.txt","trailing./x.txt"}) {
            Refuses(crafted(evil,a=>{ using(var w=new StreamWriter(a.CreateEntry(evil).Open())) w.Write("x"); }),"zip entry refused: "+evil);
            Check(!File.Exists(Path.Combine(f.Root,"evil.txt")) && !File.Exists(Path.Combine(f.Base,"evil.txt")) && !File.Exists("/abs/evil.txt"),"zip-slip wrote nothing: "+evil);
        }
        RejectsBecause(crafted("link",a=>{ var e=a.CreateEntry("link.dll"); e.ExternalAttributes=unchecked((int)(0xA1FF0000)); using(var w=new StreamWriter(e.Open())) w.Write("/etc/passwd"); }),"link","symlink entry refused");
        RejectsBecause(crafted("dup",a=>{ using(var w=new StreamWriter(a.CreateEntry("SOLOSTONE.EXE").Open())) w.Write("x"); }),"twice","case-duplicate entry refused");
        Refuses(crafted("many",a=>{ for(int i=0;i<UpdateEngine.MaxEntries+1;i++) a.CreateEntry("f"+i); }),"too many entries refused");
        // Payload rules on a well-formed archive.
        Func<Action<string>,string,Action> tampered=(edit,version)=>{ var latest=BuildRelease(f,version,15,edit); return ()=>f.Engine().Stage(ZipOf(f,version),latest); };
        Action<string,string,string> addPayload=(work,rel,text)=>{ WriteRel(work,"payload/"+rel,text); var p=Json.Read<Payload>(Path.Combine(work,"payload.json")); p.Files[rel]=Hashes.FileHash(Safety.Child(Path.Combine(work,"payload"),rel)); Json.Save(Path.Combine(work,"payload.json"),p); };
        RejectsBecause(tampered(w=>addPayload(w,"tool.exe","x"),"3.0.1"),"program","exe in payload refused");
        RejectsBecause(tampered(w=>addPayload(w,"Hearthstone.exe","x"),"3.0.2"),"program","client exe in payload refused");
        RejectsBecause(tampered(w=>addPayload(w,"UnityPlayer.dll","x"),"3.0.3"),"client file","client DLL in payload refused");
        RejectsBecause(tampered(w=>addPayload(w,"Hearthstone_Data/Managed/Assembly-CSharp.dll","x"),"3.0.4"),"client file","client managed DLL in payload refused");
        RejectsBecause(tampered(w=>addPayload(w,"Hearthstone_Data/foo.bin","x"),"3.0.5"),"client file","client folder in payload refused");
        RejectsBecause(tampered(w=>addPayload(w,"Hearthstone_Data/globalgamemanagers","x"),"3.0.13"),"client file","a file setup patches can't ride in a payload: globalgamemanagers");
        RejectsBecause(tampered(w=>addPayload(w,"Hearthstone_Data/app.info","x"),"3.0.14"),"client file","a file setup patches can't ride in a payload: app.info");
        RejectsBecause(tampered(w=>WriteRel(w,"payload/unlisted.dll","x"),"3.0.6"),"mod list","payload file outside its manifest refused");
        RejectsBecause(tampered(w=>File.WriteAllText(Path.Combine(w,"payload","winhttp.dll"),"changed"),"3.0.7"),"File check","payload file changed after its manifest refused");
        RejectsBecause(tampered(w=>File.WriteAllText(Path.Combine(w,"release.json"),"{\"schema\":1,\"version\":\"9.9.9\",\"saveSchema\":15,\"sourceRevision\":\"r\"}"),"3.0.8"),"release file","release.json version mismatch refused");
        RejectsBecause(tampered(w=>File.Delete(Path.Combine(w,"SoloStone.exe")),"3.0.9"),"launcher","update without its launcher refused");
        RejectsBecause(tampered(w=>WriteRel(w,"Assembly-CSharp.dll","x"),"3.0.10"),"client file","client file beside the launcher refused");
        RejectsBecause(tampered(w=>WriteRel(w,"unins000.exe","x"),"3.0.11"),"manages itself","uninstaller in an update refused");
        RejectsBecause(tampered(w=>WriteRel(w,"helper.exe","x"),"3.0.12"),"unexpected program","second program in an update refused");
        Check(f.Code==code && !f.Engine().JournalActive,"no refused update touched the running version");
        Check(PayloadRules.IsClientFile("Blizzard.T5.Core.dll") && PayloadRules.IsClientFile("sub/UnityEngine.CoreModule.dll") && PayloadRules.IsClientFile("x.unity3d") && !PayloadRules.IsClientFile("BepInEx/core/BepInEx.dll") && !PayloadRules.IsClientFile("BepInEx/plugins/SoloStone.Plugin.dll"),"known Blizzard names only");
    }
    static void HoldAndGateTests(string temp) {
        // Block holds; not retried; a newer version is offered again.
        var f=NewFixture(temp); string code=f.Code;
        f.Host.Staged=ClientPolicy.Blocked("The new version needs Hearthstone 38.");
        var result=Update(f,"2.0.0");
        var engine=f.Engine();
        Check(result.Outcome==UpdateOutcome.Held && f.Host.LastStaged.EndsWith(Path.Combine("2.0.0","app"),StringComparison.Ordinal),"staged launcher decides, and a Block holds");
        Check(f.Code==code && !Directory.Exists(Path.Combine(f.Root,"updates","2.0.0")),"held update leaves the current version running");
        Check(engine.Held().Version=="2.0.0" && engine.Held().Reason.Contains("Hearthstone 38"),"held.json records version and reason");
        Check(UpdateService.OfferProblem(new LatestRelease { Version="2.0.0" },"1.0.0",engine.Held())!=null,"held version not retried");
        f.Host.Staged=new FakeHost().Staged;
        result=Update(f,"2.0.1");
        Check(result.Outcome==UpdateOutcome.Swapped && engine.Held()==null,"newer version installs and clears the hold");
        // A check that could not run says nothing about the release: no hold, no Allow, and the next start tries again.
        f=NewFixture(temp); code=f.Code; f.Host.Staged=null;
        var transient=Update(f,"2.0.0");
        Check(transient.Outcome==UpdateOutcome.Failed && f.Code==code && f.Engine().Held()==null && !f.Engine().JournalActive,"a staged check that could not run holds nothing");
        f.Host.Staged=new FakeHost().Staged;
        Check(Update(f,"2.0.0").Outcome==UpdateOutcome.Swapped,"the same version installs on the next try");
        // A launcher that started and crashed is a verdict: WindowsUpdateHost reports it as a Block.
        f=NewFixture(temp); code=f.Code; f.Host.Staged=ClientPolicy.Blocked("The new version's launcher failed its client check (exit 3).");
        Check(Update(f,"2.0.0").Outcome==UpdateOutcome.Held && f.Code==code && f.Engine().Held().Version=="2.0.0","a crashed staged launcher holds");
        Check(Verdict.TryParse("garbage")==null && Verdict.TryParse(ClientPolicy.Blocked("x").ToJson()).Kind==VerdictKind.Block,"unreadable output is no verdict");
        // Warning asks. Acceptance installs.
        f=NewFixture(temp); code=f.Code;
        f.Host.Staged=new Verdict { KindName="Warning", TestedVersion="37.4.0", FoundVersion="37.0.0", Reasons=new string[0], Message="untested" };
        result=Update(f,"2.0.0");
        Check(result.Outcome==UpdateOutcome.NeedsConfirmation && f.Code==code && Directory.Exists(f.Engine().StagedApp("2.0.0")),"warning waits for confirmation with the stage intact");
        Check(f.Engine().Apply(BuildRelease(f,"2.0.0"),true).Outcome==UpdateOutcome.Swapped,"confirmed warning installs");
        // Idle gate.
        f=NewFixture(temp); code=f.Code; f.Host.Busy="A game client is already running.";
        result=Update(f,"2.0.0"); Check(result.Outcome==UpdateOutcome.Refused && result.Message.Contains("already running") && f.Code==code,"running client refuses the swap");
        Check(new Backups(f.Root).List().Length==0,"refusal makes no backup");
        f.Host.Busy=null; string slotProfile=Directory.GetFiles(Path.Combine(f.Saves,"profiles"),"profile.xml",SearchOption.AllDirectories).Single();
        File.WriteAllText(slotProfile,"garbage");
        result=f.Engine().Apply(BuildRelease(f,"2.0.0"),false); Check(result.Outcome==UpdateOutcome.Refused && result.Message.Contains("cannot be read") && f.Code==code,"unreadable save refuses the swap with a reason");
        // #149: a stored pending match no longer refuses the update; the game settles it on its next start.
        File.WriteAllText(slotProfile,ProfileXml(15,pending:PendingXml()));
        Check(Update(f,"2.0.0").Outcome==UpdateOutcome.Swapped,"a stored pending match in any slot updates without a refusal");
        // An actively held save lock is a running game and still refuses.
        var g=NewFixture(temp); string gCode=g.Code; g.Host.Busy="busy"; Update(g,"2.0.0"); g.Host.Busy=null;
        using(var held=new FileStream(Path.Combine(g.Saves,"profile.xml.lock"),FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
            var refused=g.Engine().Apply(BuildRelease(g,"2.0.0"),false);
            Check(refused.Outcome==UpdateOutcome.Refused && refused.Message.Contains("running game") && g.Code==gCode,"an actively held save lock still refuses the swap");
        }
        File.Delete(Path.Combine(g.Saves,"profile.xml.lock"));
        // Never not-newer.
        f=NewFixture(temp); code=f.Code;
        foreach(string version in new[]{"1.0.0","0.9.0"}) {
            var latest=BuildRelease(f,version); var e=f.Engine(); e.Stage(ZipOf(f,version),latest);
            Refuses(()=>e.Apply(latest,false),"downgrade or same version refused by the engine: "+version);
        }
        Check(f.Code==code,"downgrade attempts change nothing");
    }
    static void BackupTests(string temp) {
        var f=NewFixture(temp); string saves=TreeHash(f.Saves);
        var backups=new Backups(f.Root);
        string config=Path.Combine(f.Client,"BepInEx","config");
        string first=backups.Create(f.Saves,config,"1.0.0");
        Check(TreeHash(f.Saves)==saves && Directory.GetFiles(f.Saves).Length==2,"backup never writes inside the save tree");
        var manifest=backups.Verified(first);
        Check(manifest.SaveSchema==15 && manifest.From=="1.0.0" && manifest.Files.Keys.Count(k=>k.StartsWith("saves/"))==4 && manifest.Files.ContainsKey("config/player.cfg"),"backup holds saves, config and a hash manifest");
        Check(File.ReadAllText(Path.Combine(backups.PathOf(first),"saves","profile.xml"))==ProfileXml(15),"backup copied the save");
        File.WriteAllText(Path.Combine(backups.PathOf(first),"saves","profile.xml"),"bitrot");
        Refuses(()=>backups.Verified(first),"damaged backup refused");
        for(int i=0;i<4;i++) backups.Create(f.Saves,config,"1.0."+i);
        Check(backups.List().Length==Backups.Keep && !Directory.Exists(backups.PathOf(first)),"keeps the newest three");
        Check(backups.List().Select(b=>b.From).SequenceEqual(new[]{"1.0.3","1.0.2","1.0.1"}),"newest first");
        foreach(string bad in new[]{"../x","20260101T000000000Z-../../x","x",null}) Refuses(()=>backups.PathOf(bad),"backup id refused: "+bad);
    }
    static void HealthTests(string temp) {
        Check(Health.Classify(true,false,null)==HealthOutcome.Confirmed,"plugin marker confirms");
        Check(Health.Classify(false,false,40)==HealthOutcome.Failed && Health.Classify(false,false,42)==HealthOutcome.Failed,"exit 40 and 42 fail");
        Check(Health.Classify(false,true,null)==HealthOutcome.RetryLater,"a marker timeout retries later");
        foreach(int crash in new[]{1,-1,unchecked((int)0xC0000005),44,45}) Check(Health.Classify(false,false,crash)==HealthOutcome.RetryLater,"a crash-like exit retries later: "+crash);
        foreach(int refusal in new[]{0,41,46,Health.ExitFirewallRefused,Health.ExitRefused}) Check(Health.Classify(false,false,refusal)==HealthOutcome.NoEvidence,"this exit says nothing about the release: "+refusal);
        Check(Health.Classify(false,false,null)==HealthOutcome.NoEvidence,"no exit code is no evidence");
        // A timeout restores and holds for a day, so the restart cannot loop; one more try, then a permanent hold.
        var slow=NewFixture(temp); string slowBefore=slow.Code;
        Check(Update(slow,"2.0.0").Outcome==UpdateOutcome.Swapped,"swap for timeout");
        var slowHealth=slow.Engine().ReportHealth(HealthOutcome.RetryLater,"The game did not confirm the mod in time.");
        var slowHeld=slow.Engine().Held();
        Check(slowHealth.Restored && slow.Code==slowBefore && slowHeld!=null && slowHeld.Version=="2.0.0" && slowHeld.Retries==1 && slowHeld.RetryAfter!=null,"a timeout restores and holds with a retry time");
        Check(UpdateService.OfferProblem(new LatestRelease { Version="2.0.0" },"1.0.0",slowHeld)!=null,"the restart right after a timeout does not offer that version again");
        Check(slowHeld.BlocksAt(DateTime.UtcNow.AddHours(23)) && !slowHeld.BlocksAt(DateTime.UtcNow.AddHours(25)),"the retry opens after a day");
        Check(UpdateService.OfferProblem(new LatestRelease { Version="2.0.0" },"1.0.0",new HeldUpdate { Version="2.0.0", Reason="x", RetryAfter=DateTime.UtcNow.AddHours(-1).ToString("o") })==null,"an expired retry time offers the version once more");
        Check(UpdateService.OfferProblem(new LatestRelease { Version="3.0.0" },"1.0.0",slowHeld)==null,"a newer release is not held by the timeout");
        Check(new HeldUpdate { Version="2.0.0" }.BlocksAt(DateTime.UtcNow.AddYears(5)),"a hold without a retry time is permanent");
        // Confirmed keeps the previous release for rollback and clears the journal.
        var f=NewFixture(temp); string oldCode=f.Code;
        Check(Update(f,"2.0.0").Outcome==UpdateOutcome.Swapped,"swap");
        var engine=f.Engine(); string newCode=f.Code;
        Check(engine.Resume()==ResumeOutcome.HealthPending && engine.Journal.Health=="pending" && f.Code==newCode,"next start finds a pending health check");
        Check(!engine.ReportHealth(HealthOutcome.NoEvidence,null).Restored && engine.JournalActive,"no evidence leaves the check pending");
        Check(!engine.ReportHealth(HealthOutcome.Confirmed,null).Restored && !engine.JournalActive && engine.Resume()==ResumeOutcome.Nothing,"plugin confirmation clears the journal");
        Check(engine.PreviousVersion()=="1.0.0" && File.Exists(Path.Combine(f.Root,"releases","1.0.0","app","SoloStone.exe")) && File.Exists(Path.Combine(f.Root,"releases","1.0.0","client","winhttp.dll")),"previous release kept");
        Check(!Directory.Exists(Path.Combine(f.Root,"updates","2.0.0")),"staged files consumed");
        // Only the previous release stays.
        Check(Update(f,"3.0.0").Outcome==UpdateOutcome.Swapped,"second swap");
        Check(Directory.GetDirectories(Path.Combine(f.Root,"releases")).Select(Path.GetFileName).SequenceEqual(new[]{"2.0.0"}),"keeps only the previous release");
        f.Engine().ReportHealth(HealthOutcome.Confirmed,null);
        // Failed health restores, holds, reports. Each crash point during the restore still converges.
        var sharedRestore=BuildSharedRelease(temp,"health","2.0.0");
        int restorePoints=0;
        {
            var g=NewFixture(temp); string before=g.Code, savesBefore=TreeHash(g.Saves);
            Check(Update(g,sharedRestore.Zip,sharedRestore.Release).Outcome==UpdateOutcome.Swapped,"swap for health failure");
            var health=g.Engine(label=>{ ExeInPlace(g); restorePoints++; }).ReportHealth(HealthOutcome.Failed,"The game exited 42.");
            Check(health.Restored && health.Message.Contains("1.0.0") && !health.Message.Contains("42"),"failed health reports the restore; the exit code stays in the hold reason");
            Check(g.Code==before && !g.Engine().JournalActive && TreeHash(g.Saves)==savesBefore,"failed health restores exactly the old tree");
            var held=g.Engine().Held();
            Check(held!=null && held.Version=="2.0.0" && held.Reason.Contains("42"),"failed version is held");
            FsOps.DeleteTree(g.Base);
        }
        Check(restorePoints>10,"restore crash matrix covered: "+restorePoints);
        Parallel.For(0,restorePoints,point=>{
            var g=NewFixture(temp); string before=g.Code, savesBefore=TreeHash(g.Saves);
            Check(Update(g,sharedRestore.Zip,sharedRestore.Release).Outcome==UpdateOutcome.Swapped,"swap for health failure");
            int seen=0; bool crashed=false;
            var failing=g.Engine(label=>{ ExeInPlace(g); if(seen++==point) { crashed=true; throw new SimulatedCrash(); } });
            try {
                var health=failing.ReportHealth(HealthOutcome.Failed,"The game exited 42.");
                Check(health.Restored && health.Message.Contains("1.0.0") && !health.Message.Contains("42"),"failed health reports the restore; the exit code stays in the hold reason");
            } catch(SimulatedCrash) {
                g.Engine().Resume();
                // Killed before the restore began: the release is still the one in place, and the next failed start restores it.
                if(g.Engine().Journal?.Phase==SwapJournal.Swapped) { ExeInPlace(g); g.Engine().ReportHealth(HealthOutcome.Failed,"The game exited 42."); }
            }
            Check(crashed,"restore crash matrix hit point "+point);
            Check(g.Code==before && !g.Engine().JournalActive && TreeHash(g.Saves)==savesBefore,"failed health restores exactly the old tree, point "+point);
            var held=g.Engine().Held();
            Check(held!=null && held.Version=="2.0.0" && held.Reason.Contains("42"),"failed version is held, point "+point);
            FsOps.DeleteTree(g.Base);
        });
    }
    static void RunningExeTests(string temp) {
        // Windows will rename the running launcher but not delete it. The restore must still finish and report.
        var f=NewFixture(temp); string before=f.Code;
        Check(Update(f,"2.0.0").Outcome==UpdateOutcome.Swapped,"swap");
        var locked=f.Engine(label=>{ if(label=="undo:staged") throw new IOException("in use"); });
        var health=locked.ReportHealth(HealthOutcome.Failed,"exit 42");
        Check(health.Restored && f.Code==before && !locked.JournalActive && locked.Held().Version=="2.0.0","restore finishes when the running exe cannot be deleted");
        Directory.CreateDirectory(f.Engine().StagedApp("2.0.0"));
        var next=BuildRelease(f,"2.0.1"); var e=f.Engine(); e.Stage(ZipOf(f,"2.0.1"),next);
        Check(!Directory.Exists(Path.Combine(f.Root,"updates","2.0.0")),"next stage clears the leftover");
        // A real failure mid-swap (not a crash) undoes in-process and reports.
        var g=NewFixture(temp); string code=g.Code; int seen=0;
        var latest=BuildRelease(g,"2.0.0"); var failing=g.Engine(label=>{ if(label.StartsWith("start:",StringComparison.Ordinal) && seen++==20) throw new IOException("sharing violation"); });
        failing.Stage(ZipOf(g,"2.0.0"),latest);
        failing.Apply(latest,false);
        var failed=g.Host.HelperResult;
        Check(failed.Outcome==UpdateOutcome.Failed && g.Code==code && !failing.JournalActive,"file error mid-swap restores the old version in-process");
    }
    static void RollbackTests(string temp) {
        // No previous release.
        var f=NewFixture(temp);
        Check(f.Engine().Rollback().Outcome==RollbackOutcome.NoPrevious,"no previous release");
        string oldCode=f.Code;
        Check(Update(f,"2.0.0",saveSchema:16).Outcome==UpdateOutcome.Swapped,"swap");
        // Manual rollback while the health check is still pending.
        var r=f.Engine().Rollback();
        Check(r.Outcome==RollbackOutcome.Done && f.Code==oldCode && f.Engine().Held().Version=="2.0.0","rollback during pending health restores and holds that version");
        Check(f.Engine().PreviousVersion()==null,"nothing older remains");
        f.Host.Busy=null;
        // Rollback after confirmation, with every crash point.
        var sharedRollback=BuildSharedRelease(temp,"rollback","2.0.0");
        int rollbackPoints=0;
        {
            var g=NewFixture(temp); string before=g.Code, savesBefore=TreeHash(g.Saves);
            Check(Update(g,sharedRollback.Zip,sharedRollback.Release).Outcome==UpdateOutcome.Swapped,"swap for rollback");
            g.Engine().ReportHealth(HealthOutcome.Confirmed,null);
            var result=g.Engine(label=>{ ExeInPlace(g); rollbackPoints++; }).Rollback();
            Check(result.Outcome==RollbackOutcome.Done && result.Version=="1.0.0" && result.Message.Contains("1.0.0"),"manual rollback");
            Check(g.Code==before && TreeHash(g.Saves)==savesBefore,"rollback yields exactly the old tree");
            FsOps.DeleteTree(g.Base);
        }
        Check(rollbackPoints>10,"rollback crash matrix covered: "+rollbackPoints);
        Parallel.For(0,rollbackPoints,point=>{
            var g=NewFixture(temp); string before=g.Code, savesBefore=TreeHash(g.Saves);
            Check(Update(g,sharedRollback.Zip,sharedRollback.Release).Outcome==UpdateOutcome.Swapped,"swap for rollback");
            g.Engine().ReportHealth(HealthOutcome.Confirmed,null);
            string after=g.Code;
            int seen=0; bool crashed=false;
            var engine=g.Engine(label=>{ ExeInPlace(g); if(seen++==point) { crashed=true; throw new SimulatedCrash(); } });
            try {
                var result=engine.Rollback();
                Check(result.Outcome==RollbackOutcome.Done && result.Version=="1.0.0" && result.Message.Contains("1.0.0"),"manual rollback");
            } catch(SimulatedCrash) {
                g.Engine().Resume();
                // Killed before the restore began: nothing moved, so the player simply rolls back again.
                if(InstallRecord.Load(g.Root).ReleaseVersion=="2.0.0") { ExeInPlace(g); Check(g.Code==after,"a rollback killed before it began changed nothing, point "+point); g.Engine().Rollback(); }
            }
            Check(crashed,"rollback crash matrix hit point "+point);
            Check(g.Code==before && TreeHash(g.Saves)==savesBefore,"rollback yields exactly the old tree, point "+point);
            FsOps.DeleteTree(g.Base);
        });
        // Refused while busy or holding a save lock; a stored pending match alone no longer refuses (#149).
        var h=NewFixture(temp);
        Check(Update(h,"2.0.0").Outcome==UpdateOutcome.Swapped,"swap"); h.Engine().ReportHealth(HealthOutcome.Confirmed,null);
        string code=h.Code;
        h.Host.Busy="running"; Check(h.Engine().Rollback().Outcome==RollbackOutcome.NotIdle && h.Code==code,"rollback refused while a client runs"); h.Host.Busy=null;
        File.WriteAllText(Path.Combine(h.Saves,"profile.xml"),ProfileXml(15,pending:PendingXml()));
        Check(h.Engine().Rollback().Outcome==RollbackOutcome.Done,"a stored pending match no longer refuses a rollback: the game settles it on next start");
        // A fresh install for the lock, schema and restore chain below.
        h=NewFixture(temp);
        Check(Update(h,"2.0.0").Outcome==UpdateOutcome.Swapped,"swap"); h.Engine().ReportHealth(HealthOutcome.Confirmed,null);
        code=h.Code;
        using(var held=new FileStream(Path.Combine(h.Saves,"profile.xml.lock"),FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
            var lockRefused=h.Engine().Rollback();
            Check(lockRefused.Outcome==RollbackOutcome.NotIdle && lockRefused.Message.Contains("running game") && h.Code==code,"rollback refused while a save lock is held");
        }
        File.Delete(Path.Combine(h.Saves,"profile.xml.lock"));
        // Refused by schema, then restore path. The save moved to a version the previous plugin cannot read.
        File.WriteAllText(Path.Combine(h.Saves,"profile.xml"),ProfileXml(16));
        string newer=TreeHash(h.Saves);
        var refused=h.Engine().Rollback();
        Check(new Backups(h.Root).Verified(refused.BackupId).SaveSchema==15,"the offered backup is one the previous version can read");
        Check(refused.Outcome==RollbackOutcome.SaveSchemaTooNew && refused.OffersBackup && refused.BackupId!=null && refused.Message.Contains("progress since the update is lost") && h.Code==code,"schema refusal offers the backup and says what is lost");
        Check(TreeHash(h.Saves)==newer,"refused rollback leaves saves alone");
        var engineH=h.Engine();
        h.Host.Busy="running"; Refuses(()=>engineH.RestoreBackup(refused.BackupId),"restore refused while a client runs"); h.Host.Busy=null;
        using(var heldRestore=new FileStream(Path.Combine(h.Saves,"profile.xml.lock"),FileMode.CreateNew,FileAccess.Write,FileShare.None))
            Refuses(()=>engineH.RestoreBackup(refused.BackupId),"restore refused while a save lock is held");
        File.Delete(Path.Combine(h.Saves,"profile.xml.lock"));
        // #149: a stored pending match no longer refuses a restore either; the game settles it on its next start.
        File.WriteAllText(Path.Combine(h.Saves,"profile.xml"),ProfileXml(16,pending:PendingXml()));
        string pendingTree=TreeHash(h.Saves);
        File.WriteAllText(Path.Combine(h.Client,"BepInEx","config","player.cfg"),"changed after backup");
        var restored=engineH.RestoreBackup(refused.BackupId);
        Check(restored.Message.Contains(restored.MovedAsideTo),"restore with a stored pending match proceeds and reports where the replaced saves are kept");
        Check(File.ReadAllText(Path.Combine(h.Saves,"profile.xml"))==ProfileXml(15),"backup back in the save tree");
        Check(File.ReadAllText(Path.Combine(restored.MovedAsideTo,"saves","profile.xml"))==ProfileXml(16,pending:PendingXml()) && TreeHash(Path.Combine(restored.MovedAsideTo,"saves"))==pendingTree,"current saves moved aside, never deleted");
        Check(File.ReadAllText(Path.Combine(h.Client,"BepInEx","config","player.cfg"))=="player settings" && File.ReadAllText(Path.Combine(restored.MovedAsideTo,"config","player.cfg"))=="changed after backup","config restored, the replaced one kept");
        Check(Path.GetDirectoryName(restored.MovedAsideTo)==new Backups(h.Root).Folder && new Backups(h.Root).List().Length==1,"replaced tree is not a pruned backup");
        var now=h.Engine().Rollback();
        Check(now.Outcome==RollbackOutcome.Done,"rollback possible after restoring the pre-update saves");
        // Merely changing the preferred Play format writes a profile the V18 build cannot read.
        var classic=NewFixture(temp,profile:ProfileXml(18),saveSchema:18);
        Check(Update(classic,"2.0.0",19).Outcome==UpdateOutcome.Swapped,"swap from V18 to Classic");
        classic.Engine().ReportHealth(HealthOutcome.Confirmed,null);
        string classicPath=Path.Combine(classic.Saves,"profile.xml");
        string classicProfile=ProfileXml(19).Replace("</LocalProfileData>","<PlayMode>classic</PlayMode></LocalProfileData>");
        File.WriteAllText(classicPath,classicProfile);
        var classicRollback=classic.Engine().Rollback();
        Check(classicRollback.Outcome==RollbackOutcome.SaveSchemaTooNew && classicRollback.OffersBackup
            && new Backups(classic.Root).Verified(classicRollback.BackupId).SaveSchema==18
            && File.ReadAllText(classicPath)==classicProfile,"Classic preference blocks rollback and offers pre-update V18 save");
        classic.Engine().RestoreBackup(classicRollback.BackupId);
        Check(classic.Engine().Rollback().Outcome==RollbackOutcome.Done,"Classic rollback succeeds after restoring V18");

        // The launcher reads the schema before the V20 plugin can encounter any Arena v2 state.
        var arena=NewFixture(temp,profile:ProfileXml(20),saveSchema:20);
        Check(Update(arena,"2.0.0",21).Outcome==UpdateOutcome.Swapped,"swap from V20 to Arena v2");
        arena.Engine().ReportHealth(HealthOutcome.Confirmed,null);
        string arenaPath=Path.Combine(arena.Saves,"profile.xml");
        const string v2Receipt="<ArenaReceipts><ArenaReceipt><RulesVersion>2</RulesVersion></ArenaReceipt></ArenaReceipts>";
        string arenaBackup=null;
        foreach (var (state, body) in new[] {
            ("active draft", "<ArenaRun><Phase>Drafting</Phase><RulesVersion>2</RulesVersion></ArenaRun>"),
            ("pending chest", "<ArenaRun><Phase>RewardPending</Phase><RulesVersion>2</RulesVersion></ArenaRun>"+v2Receipt),
            ("claimed receipt", v2Receipt)
        }) {
            string arenaProfile=ProfileXml(21).Replace("</LocalProfileData>",body+"</LocalProfileData>");
            File.WriteAllText(arenaPath,arenaProfile);
            var arenaRollback=arena.Engine().Rollback();
            Check(arenaRollback.Outcome==RollbackOutcome.SaveSchemaTooNew && arenaRollback.OffersBackup
                && new Backups(arena.Root).Verified(arenaRollback.BackupId).SaveSchema==20
                && File.ReadAllText(arenaPath)==arenaProfile,"Arena v2 "+state+" blocks rollback and offers the pre-update V20 backup");
            arenaBackup=arenaRollback.BackupId;
        }
        arena.Engine().RestoreBackup(arenaBackup);
        Check(arena.Engine().Rollback().Outcome==RollbackOutcome.Done,"Arena rollback succeeds after restoring V20");

        // Auto-rollback on a failed first start must also refuse to downgrade V19 binaries over a migrated V19 save.
        var autoClassic=NewFixture(temp,profile:ProfileXml(18),saveSchema:18);
        Check(Update(autoClassic,"2.0.0",19).Outcome==UpdateOutcome.Swapped,"swap from V18 to V19 before first start");
        string v19Code=autoClassic.Code;
        string autoSavePath=Path.Combine(autoClassic.Saves,"profile.xml");
        string autoV19Profile=ProfileXml(19).Replace("</LocalProfileData>","<PlayMode>classic-ranked</PlayMode></LocalProfileData>");
        File.WriteAllText(autoSavePath,autoV19Profile);
        var autoTimeout=autoClassic.Engine().ReportHealth(HealthOutcome.RetryLater,"The game did not confirm the mod in time.");
        Check(!autoTimeout.Restored && autoTimeout.Message!=null && autoTimeout.Message.Contains("cannot read your current saves")
            && autoClassic.Code==v19Code && File.ReadAllText(autoSavePath)==autoV19Profile
            && autoClassic.Engine().JournalActive && autoClassic.Engine().Held()==null,
            "first-start timeout after V18->V19 migration refuses auto-rollback and keeps V19 binaries and save");
        var autoFailed=autoClassic.Engine().ReportHealth(HealthOutcome.Failed,"exit 42");
        Check(!autoFailed.Restored && autoClassic.Code==v19Code && autoClassic.Engine().JournalActive && autoClassic.Engine().Held()==null,
            "first-start fatal exit after V18->V19 migration also refuses auto-rollback");
        var manualAfterAuto=autoClassic.Engine().Rollback();
        Check(manualAfterAuto.Outcome==RollbackOutcome.SaveSchemaTooNew && manualAfterAuto.OffersBackup
            && new Backups(autoClassic.Root).Verified(manualAfterAuto.BackupId).SaveSchema==18,
            "manual rollback after refused auto-rollback still offers the pre-update V18 backup");
        autoClassic.Engine().RestoreBackup(manualAfterAuto.BackupId);
        Check(autoClassic.Engine().Rollback().Outcome==RollbackOutcome.Done,
            "manual rollback succeeds once the pre-update V18 backup is restored");

        // Wild saves are V22: main's V21 Arena v2 release cannot read Wild play modes, ladders or pack state.
        // A save Wild has written must stop a rollback to V21, on a failed first start and by hand alike,
        // and the pre-update V21 backup must still be the way back.
        var wildAuto=NewFixture(temp,profile:ProfileXml(21),saveSchema:21);
        Check(Update(wildAuto,"2.0.0",22).Outcome==UpdateOutcome.Swapped,"swap from main's V21 to Wild V22");
        string wildCode=wildAuto.Code, wildSavePath=Path.Combine(wildAuto.Saves,"profile.xml");
        string wildProfile=ProfileXml(22).Replace("</LocalProfileData>","<PlayMode>wild</PlayMode><WildLadderState><StarIndex>2</StarIndex></WildLadderState></LocalProfileData>");
        File.WriteAllText(wildSavePath,wildProfile);
        var wildTimeout=wildAuto.Engine().ReportHealth(HealthOutcome.RetryLater,"The game did not confirm the mod in time.");
        Check(!wildTimeout.Restored && wildTimeout.Message!=null && wildTimeout.Message.Contains("cannot read your current saves")
            && wildAuto.Code==wildCode && File.ReadAllText(wildSavePath)==wildProfile && wildAuto.Engine().JournalActive,
            "first-start timeout after a Wild V22 save refuses auto-rollback and keeps the Wild binaries and save");
        var wildManual=wildAuto.Engine().Rollback();
        Check(wildManual.Outcome==RollbackOutcome.SaveSchemaTooNew && wildManual.OffersBackup
            && new Backups(wildAuto.Root).Verified(wildManual.BackupId).SaveSchema==21
            && wildAuto.Code==wildCode && File.ReadAllText(wildSavePath)==wildProfile,
            "manual rollback to V21 over a Wild V22 save is refused and offers the pre-update V21 backup");
        wildAuto.Engine().RestoreBackup(wildManual.BackupId);
        Check(wildAuto.Engine().Rollback().Outcome==RollbackOutcome.Done,
            "rollback to V21 succeeds once the pre-update V21 backup is restored");
        var bonus = NewFixture(temp, profile:ProfileXml(22), saveSchema:22);
        Check(Update(bonus, "2.0.0", 23).Outcome == UpdateOutcome.Swapped, "swap from V22 to bonus rewards V23");
        string bonusCode = bonus.Code, bonusPath = Path.Combine(bonus.Saves, "profile.xml");
        string bonusSave = ProfileXml(23).Replace("</LocalProfileData>",
            "<OwnedCardBacks><int>0</int><int>1</int></OwnedCardBacks>"
            + "<Matches><LocalMatchRecord><Id>6f9619ff-8b86-d011-b42d-00c04fc964ff</Id><Deck>d</Deck><Opponent>o</Opponent>"
            + "<StartedUtc>2026-01-01T00:00:00.0000000Z</StartedUtc><BonusCardBackId>1</BonusCardBackId><Result>Won</Result><Turns>12</Turns><RewardVersion>7</RewardVersion><RewardFacts><MinimumHealth>30</MinimumHealth></RewardFacts></LocalMatchRecord></Matches></LocalProfileData>");
        File.WriteAllText(bonusPath, bonusSave);
        var bonusTimeout = bonus.Engine().ReportHealth(HealthOutcome.RetryLater, "First start timed out.");
        Check(!bonusTimeout.Restored && bonus.Code == bonusCode && File.ReadAllText(bonusPath) == bonusSave
            && bonus.Engine().JournalActive, "V23 bonus save blocks first-start rollback to V22");
        var bonusRollback = bonus.Engine().Rollback();
        Check(bonusRollback.Outcome == RollbackOutcome.SaveSchemaTooNew && bonusRollback.OffersBackup
            && new Backups(bonus.Root).Verified(bonusRollback.BackupId).SaveSchema == 22
            && bonus.Code == bonusCode && File.ReadAllText(bonusPath) == bonusSave,
            "V23 bonus save blocks manual rollback and offers pre-update V22 backup");
        bonus.Engine().RestoreBackup(bonusRollback.BackupId);
        Check(File.ReadAllText(bonusPath) == ProfileXml(22) && bonus.Engine().Rollback().Outcome == RollbackOutcome.Done,
            "restoring V22 save permits rollback to V22");

        var season=NewFixture(temp,profile:ProfileXml(23),saveSchema:23);
        Check(Update(season,"2.0.0",24).Outcome==UpdateOutcome.Swapped,"swap from V23 to season resets V24");
        string seasonCode=season.Code, seasonPath=Path.Combine(season.Saves,"profile.xml");
        string resetSave=ProfileXml(24).Replace("</LocalProfileData>",
            "<StandardSeason>2</StandardSeason><StandardSeasonResetMatch>1</StandardSeasonResetMatch>"
            +"<SeasonCashIns><LocalSeasonCashIn><Season>2</Season><ResetMatchCount>1</ResetMatchCount></LocalSeasonCashIn></SeasonCashIns></LocalProfileData>");
        File.WriteAllText(seasonPath,resetSave);
        var timeout=season.Engine().ReportHealth(HealthOutcome.RetryLater,"First start timed out.");
        Check(!timeout.Restored && season.Engine().JournalActive && season.Code==seasonCode && File.ReadAllText(seasonPath)==resetSave,
            "a V24 reset blocks automatic rollback to V23");
        var rollback=season.Engine().Rollback();
        Check(rollback.Outcome==RollbackOutcome.SaveSchemaTooNew && rollback.OffersBackup
            && new Backups(season.Root).Verified(rollback.BackupId).SaveSchema==23
            && season.Code==seasonCode && File.ReadAllText(seasonPath)==resetSave,
            "manual rollback offers the V23 backup and leaves the V24 save intact");
        season.Engine().RestoreBackup(rollback.BackupId);
        Check(File.ReadAllText(seasonPath)==ProfileXml(23) && season.Engine().Rollback().Outcome==RollbackOutcome.Done,
            "the original V23 backup allows rollback");

        var chapters=NewFixture(temp,profile:ProfileXml(24),saveSchema:24);
        Check(Update(chapters,"2.0.0",25).Outcome==UpdateOutcome.Swapped,"swap from V24 to chapter saves V25");
        string chapterPath=Path.Combine(chapters.Saves,"profile.xml");
        string chapterSave=ProfileXml(25).Replace("</LocalProfileData>",
            "<Runs><LocalRunSlot><Run><ChapterId>second</ChapterId></Run><ClearedChapters><string>first</string></ClearedChapters></LocalRunSlot></Runs></LocalProfileData>");
        File.WriteAllText(chapterPath,chapterSave);
        Check(!chapters.Engine().ReportHealth(HealthOutcome.RetryLater,"First start timed out.").Restored
            && chapters.Engine().JournalActive,"a V25 chapter save blocks automatic rollback to V24");
        var chapterRollback=chapters.Engine().Rollback();
        Check(chapterRollback.Outcome==RollbackOutcome.SaveSchemaTooNew && chapterRollback.OffersBackup
            && new Backups(chapters.Root).Verified(chapterRollback.BackupId).SaveSchema==24
            && File.ReadAllText(chapterPath)==chapterSave,"manual rollback preserves chapters and offers the V24 backup");
        chapters.Engine().RestoreBackup(chapterRollback.BackupId);
        Check(File.ReadAllText(chapterPath)==ProfileXml(24) && chapters.Engine().Rollback().Outcome==RollbackOutcome.Done,
            "restoring the original V24 backup permits rollback");

        // The same number on both sides is what lets a rollback through: two releases sharing V21 roll back over each other's save.
        var sameNumber=NewFixture(temp,profile:ProfileXml(21),saveSchema:21);
        Check(Update(sameNumber,"2.0.0",21).Outcome==UpdateOutcome.Swapped,"swap between two V21 releases");
        sameNumber.Engine().ReportHealth(HealthOutcome.Confirmed,null);
        File.WriteAllText(Path.Combine(sameNumber.Saves,"profile.xml"),wildProfile.Replace("<Version>22</Version>","<Version>21</Version>"));
        Check(sameNumber.Engine().Rollback().Outcome==RollbackOutcome.Done,"two releases that share V21 roll back over each other's save, which is why Wild took V22");

        // Arena mode slots and lifetime wins require V22 after the first successful save.
        var arenaModes=NewFixture(temp,profile:ProfileXml(19),saveSchema:19);
        Check(Update(arenaModes,"2.0.0",22).Outcome==UpdateOutcome.Swapped,"swap from V19 to Arena V22");
        string arenaModesCode=arenaModes.Code;
        string arenaModesSavePath=Path.Combine(arenaModes.Saves,"profile.xml");
        string arenaModesProfile=ProfileXml(22).Replace("</LocalProfileData>",
            "<RegularArenaLifetimeWins>7</RegularArenaLifetimeWins></LocalProfileData>");
        File.WriteAllText(arenaModesSavePath,arenaModesProfile);
        var arenaModesFailed=arenaModes.Engine().ReportHealth(HealthOutcome.Failed,"exit 42");
        Check(!arenaModesFailed.Restored && arenaModes.Code==arenaModesCode && arenaModes.Engine().JournalActive
            && File.ReadAllText(arenaModesSavePath)==arenaModesProfile,"failed first start preserves Arena V22 saves and binaries");
        var arenaModesRollback=arenaModes.Engine().Rollback();
        Check(arenaModesRollback.Outcome==RollbackOutcome.SaveSchemaTooNew && arenaModesRollback.OffersBackup
            && new Backups(arenaModes.Root).Verified(arenaModesRollback.BackupId).SaveSchema==19
            && File.ReadAllText(arenaModesSavePath)==arenaModesProfile,"Arena V22 blocks rollback and offers pre-update V19 save");
        arenaModes.Engine().RestoreBackup(arenaModesRollback.BackupId);
        Check(arenaModes.Engine().Rollback().Outcome==RollbackOutcome.Done
            && File.ReadAllText(arenaModesSavePath)==ProfileXml(19),"Arena rollback succeeds after restoring V19");

        // An unreadable save during a failed first start also blocks auto-rollback (fail closed).
        var unreadableAuto=NewFixture(temp,profile:ProfileXml(18),saveSchema:18);
        Check(Update(unreadableAuto,"2.0.0",19).Outcome==UpdateOutcome.Swapped,"swap before unreadable save test");
        string unreadableCode=unreadableAuto.Code;
        File.WriteAllText(Path.Combine(unreadableAuto.Saves,"profile.xml"),"<damaged");
        var unreadableHealth=unreadableAuto.Engine().ReportHealth(HealthOutcome.RetryLater,"timed out");
        Check(!unreadableHealth.Restored && unreadableHealth.Message!=null && unreadableHealth.Message.Contains("could not be checked")
            && unreadableAuto.Code==unreadableCode && unreadableAuto.Engine().JournalActive,
            "unreadable save blocks auto-rollback instead of downgrading blindly");

        // A locked save during a failed first start also blocks auto-rollback because its schema cannot be read.
        var lockedAuto=NewFixture(temp,profile:ProfileXml(18),saveSchema:18);
        Check(Update(lockedAuto,"2.0.0",19).Outcome==UpdateOutcome.Swapped,"swap before locked save test");
        string lockedCode=lockedAuto.Code;
        using(new FileStream(Path.Combine(lockedAuto.Saves,"profile.xml.lock"),FileMode.Create,FileAccess.ReadWrite,FileShare.None)) {
            var lockedHealth=lockedAuto.Engine().ReportHealth(HealthOutcome.RetryLater,"timed out");
            Check(!lockedHealth.Restored && lockedHealth.Message!=null && lockedHealth.Message.Contains("could not be checked")
                && lockedAuto.Code==lockedCode && lockedAuto.Engine().JournalActive,
                "locked save blocks auto-rollback when schema cannot be read");
        }

        // A subsequent failed replacement update after a refused V18->V19 rollback keeps V19 instead of undoing to V18.
        var replaceFail=NewFixture(temp,profile:ProfileXml(18),saveSchema:18);
        Check(Update(replaceFail,"2.0.0",19).Outcome==UpdateOutcome.Swapped,"swap to V19 before replacement update test");
        string replaceV19Code=replaceFail.Code;
        string replaceSavePath=Path.Combine(replaceFail.Saves,"profile.xml");
        File.WriteAllText(replaceSavePath,ProfileXml(19).Replace("</LocalProfileData>","<PlayMode>classic</PlayMode></LocalProfileData>"));
        Check(!replaceFail.Engine().ReportHealth(HealthOutcome.RetryLater,"timed out").Restored && replaceFail.Engine().JournalActive,
            "V19 kept after first-start timeout");
        var rel201=BuildRelease(replaceFail,"2.0.1",19);
        replaceFail.Engine().Stage(ZipOf(replaceFail,"2.0.1"),rel201);
        Directory.Delete(Path.Combine(replaceFail.Engine().StagedApp("2.0.1"),"payload"),true);
        var failedReplace=replaceFail.Engine().FinishSwap("2.0.1");
        Check(failedReplace.Outcome==UpdateOutcome.Failed && replaceFail.Code==replaceV19Code
            && !replaceFail.Engine().JournalActive && File.ReadAllText(replaceSavePath).Contains("<Version>19</Version>"),
            "failed replacement update keeps compatible V19 installation instead of reverting binaries to V18");

        // Newest backup too new for the previous version: the older one is offered, and with none left nothing is.
        var k=NewFixture(temp); Check(Update(k,"2.0.0").Outcome==UpdateOutcome.Swapped,"swap"); k.Engine().ReportHealth(HealthOutcome.Confirmed,null);
        string oldest=new Backups(k.Root).List().Single().Id;
        File.WriteAllText(Path.Combine(k.Saves,"profile.xml"),ProfileXml(16));
        new Backups(k.Root).Create(k.Saves,Path.Combine(k.Client,"BepInEx","config"),"2.0.0");
        var filtered=k.Engine().Rollback();
        Check(filtered.Outcome==RollbackOutcome.SaveSchemaTooNew && filtered.BackupId==oldest,"a newer backup than the previous version can read is not offered");
        FsOps.DeleteTree(new Backups(k.Root).PathOf(oldest));
        var noBackup=k.Engine().Rollback();
        Check(noBackup.Outcome==RollbackOutcome.SaveSchemaTooNew && !noBackup.OffersBackup && noBackup.BackupId==null && !noBackup.Message.Contains("Restoring"),"with no readable backup nothing is offered");
        // A refused plan spends no backup.
        var n=NewFixture(temp); var same=BuildRelease(n,"1.0.0"); var ne=n.Engine(); ne.Stage(ZipOf(n,"1.0.0"),same);
        Refuses(()=>ne.Apply(same,false),"same version refused");
        Check(new Backups(n.Root).List().Length==0,"a plan that refuses makes no backup");
        // Journals name only places SoloStone owns, whatever a damaged file says.
        var j=NewFixture(temp); Check(Update(j,"2.0.0").Outcome==UpdateOutcome.Swapped,"swap"); j.Engine().ReportHealth(HealthOutcome.Confirmed,null);
        string saved=Path.Combine(j.Root,"releases","1.0.0","rollback.json"); var journal=JsonBytes.Parse<SwapJournal>(File.ReadAllBytes(saved));
        string goodDst=journal.Moves[0].Dst; journal.Moves[0].Dst=Path.Combine(j.Saves,"profile.xml"); File.WriteAllBytes(saved,JsonBytes.ToBytes(journal));
        Check(j.Engine().Rollback().Outcome==RollbackOutcome.NoPrevious && File.Exists(Path.Combine(j.Saves,"profile.xml")),"rollback journal aimed outside SoloStone refused");
        File.WriteAllBytes(Path.Combine(j.Root,"updates","journal.json"),JsonBytes.ToBytes(journal));
        Refuses(()=>j.Engine().Resume(),"active journal aimed outside SoloStone refused");
        File.WriteAllText(Path.Combine(j.Root,"updates","journal.json"),"garbage");
        Refuses(()=>j.Engine().Resume(),"damaged journal refused");
        File.Delete(Path.Combine(j.Root,"updates","journal.json"));
        SaveBackupRestoreTests(temp);
        RollbackBackupHealthTests(temp);
        PortableRestoreTests(temp);
    }

    static void RollbackBackupHealthTests(string temp) {
        // A backup whose profile cannot be read (its manifest may even record SaveSchema 0) must never be offered
        // or accepted for rollback ahead of an older backup the previous version can read.
        var f=NewFixture(temp);
        Check(Update(f,"2.0.0").Outcome==UpdateOutcome.Swapped,"swap"); f.Engine().ReportHealth(HealthOutcome.Confirmed,null);
        var backups=new Backups(f.Root);
        string goodId=backups.List().Single().Id;
        File.WriteAllText(Path.Combine(f.Saves,"profile.xml"),ProfileXml(16));
        string live16=TreeHash(f.Saves);
        string badId=backups.Create(f.Saves,Path.Combine(f.Client,"BepInEx","config"),"2.0.0");
        string badDir=backups.PathOf(badId);
        File.WriteAllText(Path.Combine(badDir,"saves","profile.xml"),"damaged");
        var bad=JsonBytes.Parse<BackupManifest>(File.ReadAllBytes(Path.Combine(badDir,"backup.json")));
        bad.Files["saves/profile.xml"]=Hashes.FileHash(Path.Combine(badDir,"saves","profile.xml"));
        bad.SaveSchema=0;
        File.WriteAllBytes(Path.Combine(badDir,"backup.json"),JsonBytes.ToBytes(bad));
        Check(backups.Verified(badId).Id==badId,"the damaged-profile backup still verifies against its own hashes");
        var offer=f.Engine().Rollback();
        Check(offer.Outcome==RollbackOutcome.SaveSchemaTooNew && offer.BackupId==goodId,
            "a newer backup holding an unreadable profile is skipped for an older valid one");
        RejectsBecause(()=>f.Engine().RestoreRollbackBackup(badId),"no longer available for rollback","rollback restore refuses the damaged backup");
        Check(TreeHash(f.Saves)==live16,"refused rollback restore leaves saves alone");
        // A backup whose schema fits the previous version but whose save catalog or slot options are damaged is
        // skipped too; an intentional empty backup stays compatible.
        var g=NewFixture(temp);
        Check(Update(g,"2.0.0").Outcome==UpdateOutcome.Swapped,"swap"); g.Engine().ReportHealth(HealthOutcome.Confirmed,null);
        var gb=new Backups(g.Root);
        string gGood=gb.List().Single().Id;
        File.WriteAllText(Path.Combine(g.Saves,"profile.xml"),ProfileXml(16));
        string gCatalog=Path.Combine(g.Saves,"profiles.xml"), gGoodCatalog=File.ReadAllText(gCatalog);
        string gSlot=Directory.GetDirectories(Path.Combine(g.Saves,"profiles")).Select(Path.GetFileName).Single();
        string gOptions=Path.Combine(g.Saves,"profiles",gSlot,"profile-options.xml"), gGoodOptions=File.ReadAllText(gOptions);
        // A candidate created from the live tree carries schema 16; pull its recorded root profile back to 15 so
        // only the damaged catalog or options can exclude it.
        void ForceSchema15(string id) {
            string dir=gb.PathOf(id);
            File.WriteAllText(Path.Combine(dir,"saves","profile.xml"),ProfileXml(15));
            var m=JsonBytes.Parse<BackupManifest>(File.ReadAllBytes(Path.Combine(dir,"backup.json")));
            m.Files["saves/profile.xml"]=Hashes.FileHash(Path.Combine(dir,"saves","profile.xml")); m.SaveSchema=15;
            File.WriteAllBytes(Path.Combine(dir,"backup.json"),JsonBytes.ToBytes(m));
        }
        File.WriteAllText(gCatalog,"<ProfileCatalogData>broken");
        string gBadCatalogId=gb.Create(g.Saves,Path.Combine(g.Client,"BepInEx","config"),"2.0.0");
        ForceSchema15(gBadCatalogId);
        File.WriteAllText(gCatalog,gGoodCatalog);
        var gCatalogOffer=g.Engine().Rollback();
        Check(gCatalogOffer.Outcome==RollbackOutcome.SaveSchemaTooNew && gCatalogOffer.BackupId==gGood,
            "a backup with a damaged save catalog is skipped for rollback");
        RejectsBecause(()=>g.Engine().RestoreRollbackBackup(gBadCatalogId),"no longer available for rollback","rollback restore refuses a damaged-catalog backup");
        File.WriteAllText(gOptions,"<ProfileOptions>broken");
        string gBadOptionsId=gb.Create(g.Saves,Path.Combine(g.Client,"BepInEx","config"),"2.0.0");
        ForceSchema15(gBadOptionsId);
        File.WriteAllText(gOptions,gGoodOptions);
        var gOptionsOffer=g.Engine().Rollback();
        Check(gOptionsOffer.Outcome==RollbackOutcome.SaveSchemaTooNew && gOptionsOffer.BackupId==gGood,
            "a backup with damaged slot options is skipped for rollback");
        RejectsBecause(()=>g.Engine().RestoreRollbackBackup(gBadOptionsId),"no longer available for rollback","rollback restore refuses a damaged-options backup");
        FsOps.DeleteTree(g.Base);
        // An intentional empty backup (no saves at all) stays a valid rollback choice.
        FsOps.DeleteTree(backups.PathOf(goodId));
        FsOps.DeleteTree(f.Saves);
        string emptyId=backups.Create(f.Saves,Path.Combine(f.Client,"BepInEx","config"),"2.0.0");
        Directory.CreateDirectory(f.Saves);
        File.WriteAllText(Path.Combine(f.Saves,"profile.xml"),ProfileXml(16));
        Check(!backups.Verified(emptyId).HasSavePayload && backups.Verified(emptyId).SaveSchema==0,"the empty backup carries no profiles");
        var emptyOffer=f.Engine().Rollback();
        Check(emptyOffer.Outcome==RollbackOutcome.SaveSchemaTooNew && emptyOffer.BackupId==emptyId && emptyOffer.Message.Contains("no saves"),
            "an empty backup is still offered for rollback");
        f.Engine().RestoreRollbackBackup(emptyId);
        Check(!Directory.GetFiles(f.Saves).Any() && f.Engine().Rollback().Outcome==RollbackOutcome.Done,
            "rollback to the empty backup is accepted and allows the downgrade");
        // The CLI must also finish a pending restore before any client or release mutation, and expose rollback restore.
        var rollbackRestore=Options.Parse(new[]{"restore-backup","--id",emptyId,"--rollback"});
        Check(rollbackRestore.Command=="restore-backup" && rollbackRestore.BackupId==emptyId && rollbackRestore.RollbackBackup,
            "CLI parses restore-backup --id <id> --rollback");
        Refuses(()=>Options.Parse(new[]{"restore-backup","--rollback"}),"--rollback requires --id");
        Refuses(()=>Options.Parse(new[]{"rollback","--rollback"}),"--rollback requires restore-backup");
        string windowsProgram=Source("Program.cs").Replace("\r\n","\n");
        Check(new[]{"engine.FinishRestore(); // A pending restore must finish before release files move.",
            "if(o.Command==\"upgrade-client\") {\n                    WindowsHost.RequireIdle(o.Root);\n                    engine.FinishRestore();",
            "if(o.Command==\"delete-client-backup\") {\n                    WindowsHost.RequireIdle(o.Root,maintenance:true);\n                    engine.FinishRestore();",
            "if(o.Command==\"rollback\") {\n                    engine.FinishRestore();",
            "\" Run restore-backup --id \"+result.BackupId+\" --rollback to continue.\"",
            "o.RollbackBackup?engine.RestoreRollbackBackup(o.BackupId):engine.RestoreBackup(o.BackupId)"}
            .All(call=>windowsProgram.Contains(call)),
            "CLI gates mutations on FinishRestore, prints rollback backup id, and routes --rollback to RestoreRollbackBackup");
        FsOps.DeleteTree(f.Base);
    }

    static void SaveBackupRestoreTests(string temp) {
        // Damaged backup refused before anything moves.
        var d=NewFixture(temp); Check(Update(d,"2.0.0").Outcome==UpdateOutcome.Swapped,"swap"); d.Engine().ReportHealth(HealthOutcome.Confirmed,null);
        var id=new Backups(d.Root).List().Single().Id; string live=TreeHash(d.Saves);
        File.WriteAllText(Path.Combine(new Backups(d.Root).PathOf(id),"saves","profile.xml"),"bitrot");
        Refuses(()=>d.Engine().RestoreBackup(id),"damaged backup refused"); Check(TreeHash(d.Saves)==live,"damaged backup leaves saves alone");
        Refuses(()=>d.Engine().RestoreBackup("20200101T000000000Z-absent"),"unknown backup refused");
        // Cross-volume restore is refused before publishing a journal so recovery is never stranded.
        var cross=NewFixture(temp); var crossBackup=cross.Engine().BackupSaves(cross.Record);
        string crossConfig=Path.Combine(cross.Client,"BepInEx","config");
        File.WriteAllText(Path.Combine(cross.Saves,"profile.xml"),ProfileXml(16));
        WriteRel(crossConfig,"player.cfg","live settings");
        string crossSavesHash=TreeHash(cross.Saves), crossConfigHash=TreeHash(crossConfig);
        cross.Host.SameVolume=(a,b)=>false;
        RejectsBecause(()=>cross.Engine().RestoreBackup(crossBackup.BackupId),"same drive","cross-volume restore refused before journaling");
        Check(!cross.Engine().RestorePending && !File.Exists(cross.Saves+".solostone-restore.json")
            && !Directory.Exists(cross.Saves+".solostone-restore")
            && TreeHash(cross.Saves)==crossSavesHash && TreeHash(crossConfig)==crossConfigHash,
            "cross-volume refusal leaves no pending restore and preserves live saves and settings");
        Check(UpdateEngine.DefaultSameVolume(cross.Saves,Path.Combine(new Backups(cross.Root).Folder,"replaced-probe")),
            "DefaultSameVolume confirms same-volume restore paths");
        if(Path.DirectorySeparatorChar=='/' && Directory.Exists("/dev"))
            Check(!UpdateEngine.DefaultSameVolume(cross.Saves,"/dev/solostone-probe"),
                "DefaultSameVolume rejects distinct Unix filesystems despite shared root /");
        // Mounted live saves or settings directories (e.g. Linux bind mounts) must be rejected before journaling.
        cross.Host.SameVolume=null;
        cross.Host.IsMountPoint=path=>Safety.Same(path,cross.Saves);
        RejectsBecause(()=>cross.Engine().RestoreBackup(crossBackup.BackupId),"mounted saves folder","mounted saves folder refused before journaling");
        Check(!cross.Engine().RestorePending && !File.Exists(cross.Saves+".solostone-restore.json")
            && TreeHash(cross.Saves)==crossSavesHash && TreeHash(crossConfig)==crossConfigHash,
            "mounted saves refusal leaves no pending restore and preserves live trees");
        cross.Host.IsMountPoint=path=>Safety.Same(path,crossConfig);
        RejectsBecause(()=>cross.Engine().RestoreBackup(crossBackup.BackupId),"mounted settings folder","mounted settings folder refused before journaling");
        Check(!cross.Engine().RestorePending && !File.Exists(cross.Saves+".solostone-restore.json")
            && TreeHash(cross.Saves)==crossSavesHash && TreeHash(crossConfig)==crossConfigHash,
            "mounted settings refusal leaves no pending restore and preserves live trees");
        Check(UpdateEngine.IsMountedInInfo("/mnt/Solo Stone/saves",
            new[]{"42 29 8:1 /bind /mnt/Solo\\040Stone/saves rw,relatime - ext4 /dev/sda1 rw"}),
            "mountinfo parser unescapes spaces and detects bind mounts");
        Check(UpdateEngine.IsMountedInInfo("/mnt/Solo Stone/config",
            new[]{"42 29 8:1 /bind /mnt/Solo\\040Stone/config/nested rw,relatime - ext4 /dev/sda1 rw"}),
            "mountinfo parser detects nested descendant mounts");
        Check(!UpdateEngine.IsMountedInInfo("/mnt/Solo Stone/other",
            new[]{"42 29 8:1 /bind /mnt/Solo\\040Stone/saves rw,relatime - ext4 /dev/sda1 rw"}),
            "mountinfo parser ignores non-matching paths");
        Check(!UpdateEngine.IsMountedInInfo("/mnt/Solo Stone/config",
            new[]{"42 29 8:1 /bind /mnt/Solo\\040Stone/config-extra rw,relatime - ext4 /dev/sda1 rw"}),
            "mountinfo parser requires a directory boundary for descendant checks");
        // Nested mount under config keeps mounted contents intact and leaves no pending restore.
        string nestedMountFile=Path.Combine(crossConfig,"nested","mounted.cfg");
        WriteRel(crossConfig,"nested/mounted.cfg","mounted data");
        string withNestedHash=TreeHash(crossConfig);
        cross.Host.IsMountPoint=path=>UpdateEngine.IsMountedInInfo(path.Replace('\\','/'),
            new[]{"42 29 8:1 /bind "+Path.GetFullPath(Path.Combine(crossConfig,"nested")).Replace('\\','/').Replace(" ","\\040")+" rw,relatime - ext4 /dev/sda1 rw"});
        RejectsBecause(()=>cross.Engine().RestoreBackup(crossBackup.BackupId),"mounted settings folder","nested mount under config refused before journaling");
        Check(!cross.Engine().RestorePending && !File.Exists(cross.Saves+".solostone-restore.json")
            && File.ReadAllText(nestedMountFile)=="mounted data" && TreeHash(crossConfig)==withNestedHash && TreeHash(cross.Saves)==crossSavesHash,
            "nested mount refusal leaves no pending restore and preserves mounted contents");
        // Regular files occupying saveRoot or config must be rejected before staging or journaling.
        cross.Host.IsMountPoint=null;
        FsOps.DeleteTree(crossConfig);
        File.WriteAllText(crossConfig,"blocking config file");
        RejectsBecause(()=>cross.Engine().RestoreBackup(crossBackup.BackupId),"file exists at the settings folder path","regular file at config path refused before staging");
        Check(!cross.Engine().RestorePending && !File.Exists(cross.Saves+".solostone-restore.json")
            && !Directory.Exists(cross.Saves+".solostone-restore")
            && File.ReadAllText(crossConfig)=="blocking config file" && TreeHash(cross.Saves)==crossSavesHash,
            "file-at-config refusal leaves no pending restore and preserves live data");
        File.Delete(crossConfig); Directory.CreateDirectory(crossConfig); WriteRel(crossConfig,"player.cfg","live settings");
        string restoredConfigHash=TreeHash(crossConfig);
        FsOps.DeleteTree(cross.Saves);
        File.WriteAllText(cross.Saves,"blocking saves file");
        RejectsBecause(()=>cross.Engine().RestoreBackup(crossBackup.BackupId),"file exists at the saves folder path","regular file at saveRoot refused before staging");
        Check(!cross.Engine().RestorePending && !File.Exists(cross.Saves+".solostone-restore.json")
            && !Directory.Exists(cross.Saves+".solostone-restore")
            && File.ReadAllText(cross.Saves)=="blocking saves file" && TreeHash(crossConfig)==restoredConfigHash,
            "file-at-saves refusal leaves no pending restore and preserves live data");
        // Pre-existing stray config.solostone-restore-old is never touched or deleted by restore.
        File.Delete(cross.Saves); Directory.CreateDirectory(cross.Saves);
        File.WriteAllText(Path.Combine(cross.Saves,"profile.xml"),ProfileXml(16));
        string strayOld=crossConfig+".solostone-restore-old";
        WriteRel(strayOld,"keep.txt","unrelated");
        // Mounted staging folder must not be deleted during FinishRestore or Restore cleanup.
        string mountedConfigStage=crossConfig+".solostone-restore";
        WriteRel(mountedConfigStage,"mounted/keep.txt","stay");
        cross.Host.IsMountPoint=path=>Safety.Same(path,mountedConfigStage);
        RejectsBecause(()=>cross.Engine().RestoreBackup(crossBackup.BackupId),"mounted restore staging folder","mounted config staging folder is not deleted");
        Check(File.ReadAllText(Path.Combine(mountedConfigStage,"mounted","keep.txt"))=="stay" && !cross.Engine().RestorePending,
            "mounted config staging refusal preserves mounted contents and leaves no pending restore");
        string mountedSaveStage=cross.Saves+".solostone-restore";
        WriteRel(mountedSaveStage,"mounted/keep.txt","stay-save");
        cross.Host.IsMountPoint=path=>Safety.Same(path,mountedSaveStage);
        RejectsBecause(()=>cross.Engine().FinishRestore(),"mounted restore staging folder","mounted save staging folder is not deleted");
        Check(File.ReadAllText(Path.Combine(mountedSaveStage,"mounted","keep.txt"))=="stay-save",
            "mounted save staging refusal preserves mounted contents");
        cross.Host.IsMountPoint=null;
        FsOps.DeleteTree(mountedConfigStage); FsOps.DeleteTree(mountedSaveStage);
        cross.Engine().RestoreBackup(crossBackup.BackupId);
        Check(File.ReadAllText(Path.Combine(strayOld,"keep.txt"))=="unrelated"
            && !Directory.GetDirectories(Path.GetDirectoryName(crossConfig),"config.solostone-restore-old-*").Any(),
            "transaction-specific old-config path leaves stray config.solostone-restore-old untouched and cleans up its own");
        FsOps.DeleteTree(cross.Base);
        // No prior save tree, crash part-way through the stage: the partial stage is never promoted.
        var bare=NewFixture(temp); Check(Update(bare,"2.0.0").Outcome==UpdateOutcome.Swapped,"swap"); bare.Engine().ReportHealth(HealthOutcome.Confirmed,null);
        string bareId=new Backups(bare.Root).List().Single().Id;
        FsOps.DeleteTree(bare.Saves);
        int bareSeen=0; var bareCrash=bare.Engine(label=>{ if(label=="restore:file" && bareSeen++==1) throw new SimulatedCrash(); });
        Throws<SimulatedCrash>(()=>bareCrash.RestoreBackup(bareId),"crash inside the stage copy");
        Check(Directory.Exists(bare.Saves+".solostone-restore"),"partial stage on disk");
        bare.Engine().Resume();
        Check(!Directory.Exists(bare.Saves) && !Directory.Exists(bare.Saves+".solostone-restore"),"a partial stage never becomes the save tree");
        var bareDone=bare.Engine(label=>{ if(label=="restore:aside") throw new SimulatedCrash(); });
        Throws<SimulatedCrash>(()=>bareDone.RestoreBackup(bareId),"crash after a whole stage");
        bare.Engine().Resume();
        Check(File.Exists(Path.Combine(bare.Saves,"profile.xml")) && !File.Exists(bare.Saves+".solostone-restore.verified"),"a verified stage is finished on the next start");
        // Every interruption leaves a recoverable pair, including repeated failures after the settings rename.
        foreach(string point in new[]{"restore:file","restore:staged","restore:preserve-config","restore:verified",
            "restore:aside","restore:placed","restore:config-aside","restore:config-placed","restore:cleanup"}) {
            var c=NewFixture(temp); var backup=c.Engine().BackupSaves(c.Record);
            string config=Path.Combine(c.Client,"BepInEx","config");
            File.WriteAllText(Path.Combine(c.Saves,"profile.xml"),ProfileXml(16));
            WriteRel(config,"player.cfg","updated settings"); WriteRel(config,"nested/added.cfg","keep me");
            string changedSaves=TreeHash(c.Saves), changedConfig=TreeHash(config);
            var crashing=c.Engine(label=>{ if(label==point) throw new SimulatedCrash(); });
            Throws<SimulatedCrash>(()=>crashing.RestoreBackup(backup.BackupId),"restore interrupted at "+point);
            bool committed=c.Engine().RestorePending;
            Check(committed==(point!="restore:file" && point!="restore:staged" && point!="restore:preserve-config"),"recovery marker at "+point);
            if(point=="restore:config-aside") {
                Check(!Directory.Exists(config),"settings promotion has not happened");
                var failing=c.Engine(label=>{ if(label=="restore:config-aside") throw new IOException("settings rename failed"); });
                Throws<IOException>(()=>failing.FinishRestore(),"a second settings failure leaves recovery active");
                Check(c.Engine().RestorePending,"marker remains after failed recovery");
            }
            Check(c.Engine().Resume()==ResumeOutcome.Nothing,"restore resumes on the next start");
            Check(TreeHash(c.Saves)==(committed?TreeHash(Path.Combine(backup.BackupDirectory,"saves")):changedSaves)
                && TreeHash(config)==(committed?TreeHash(Path.Combine(backup.BackupDirectory,"config")):changedConfig),"saves and settings recover to the same snapshot at "+point);
            if(committed) {
                string replaced=Directory.GetDirectories(new Backups(c.Root).Folder,"replaced-*").Single();
                Check(TreeHash(Path.Combine(replaced,"saves"))==changedSaves && TreeHash(Path.Combine(replaced,"config"))==changedConfig,"replaced trees stay intact at "+point);
            }
            Check(!c.Engine().RestorePending && !Directory.Exists(c.Saves+".solostone-restore")
                && !Directory.Exists(config+".solostone-restore")
                && !Directory.GetDirectories(Path.GetDirectoryName(config),"config.solostone-restore-old*").Any(),"restore stages and marker clear at "+point);
            FsOps.DeleteTree(c.Base);
        }

        var lostStage=NewFixture(temp);
        var lostStageBackup=lostStage.Engine().BackupSaves(lostStage.Record);
        string lostConfig=Path.Combine(lostStage.Client,"BepInEx","config"), configStage=lostConfig+".solostone-restore";
        string configFile=Path.Combine(lostConfig,"player.cfg"), saveFile=Path.Combine(lostStage.Saves,"profile.xml");
        File.WriteAllText(saveFile,ProfileXml(16));
        File.WriteAllText(configFile,"old settings");
        var lostStageEngine=lostStage.Engine(label=>{ if(label=="restore:placed") throw new SimulatedCrash(); });
        Throws<SimulatedCrash>(()=>lostStageEngine.RestoreBackup(lostStageBackup.BackupId),"interrupted after promoting saves");
        string parkedStage=Path.Combine(lostStage.Base,"parked-config-stage");
        Directory.Move(configStage,parkedStage);
        var recovery=lostStage.Engine();
        RejectsBecause(()=>recovery.FinishRestore(),"save restore could not finish","missing settings stage cannot pass off old live settings");
        Check(recovery.RestorePending && File.ReadAllText(configFile)=="old settings","settings mismatch keeps recovery pending");
        Directory.Move(parkedStage,configStage);
        File.WriteAllText(saveFile,ProfileXml(16));
        RejectsBecause(()=>recovery.FinishRestore(),"save restore could not finish","promoted saves must also match the backup");
        Check(recovery.RestorePending && Directory.Exists(configStage),"save mismatch leaves the settings stage intact");
        File.Copy(Path.Combine(lostStageBackup.BackupDirectory,"saves","profile.xml"),saveFile,true);
        recovery.FinishRestore();
        Check(!recovery.RestorePending && TreeHash(lostConfig)==TreeHash(Path.Combine(lostStageBackup.BackupDirectory,"config")),
            "recovery clears once both restored trees verify");

        string windowsProgram=Source("Program.cs");
        int uninstallRecovery=windowsProgram.IndexOf("if(o.Command==\"uninstall\" && engine.RestorePending) engine.FinishRestore();",StringComparison.Ordinal);
        Check(uninstallRecovery>windowsProgram.IndexOf("using(var lease=OpenLease(o.Root",StringComparison.Ordinal)
            && uninstallRecovery<windowsProgram.IndexOf("return UninstallAppOnly(o,progress);",StringComparison.Ordinal)
            && uninstallRecovery<windowsProgram.IndexOf("Installer.Uninstall(o.Root,",StringComparison.Ordinal),
            "Windows uninstall recovers saves under the command lease before app or copy removal");

        // #313: the launcher's on-demand backup. Same format as the update path's, verified before success is
        // reported, and the save tree is only ever read.
        var manual=NewFixture(temp,saveSchema:17);
        string manualLive=TreeHash(manual.Saves), manualCode=manual.Code;
        var manualEngine=manual.Engine();
        Check(manualEngine.ListSaveBackups().Length==0,"an empty listing has no restore choices");
        RejectsBecause(()=>manualEngine.RestoreBackup(),"no verified backup","restoring without backups gives a clear refusal");
        Check(TreeHash(manual.Saves)==manualLive,"an empty restore leaves the live tree alone");
        var emptyRestore=NewFixture(temp); var emptyEngine=emptyRestore.Engine();
        FsOps.DeleteTree(emptyRestore.Saves);
        var emptyBackups=new Backups(emptyRestore.Root);
        string emptyId=emptyBackups.Create(emptyRestore.Saves,null,"1.0.0");
        Check(Update(emptyRestore,"2.0.0").Outcome==UpdateOutcome.Swapped,"update backs up a config-only install");
        emptyEngine.ReportHealth(HealthOutcome.Confirmed,null);
        string configOnlyId=emptyBackups.List().First().Id;
        WriteRel(emptyRestore.Saves,"profile.xml",ProfileXml(16));
        string active=TreeHash(emptyRestore.Saves);
        Check(emptyEngine.ListSaveBackups().Length==0,"empty and config-only automatic backups are hidden from manual restore");
        RejectsBecause(()=>emptyEngine.RestoreBackup(),"no verified backup","implicit manual restore skips both empty backups");
        foreach(string skipped in new[]{emptyId,configOnlyId})
            RejectsBecause(()=>emptyEngine.RestoreBackup(skipped),"contains no saves","explicit manual restore refuses an empty save payload");
        Check(TreeHash(emptyRestore.Saves)==active,"refusals preserve live saves");
        var emptyOffer=emptyEngine.Rollback();
        Check(emptyOffer.BackupId==configOnlyId && DateTimeOffset.TryParse(emptyOffer.Backup.Utc,out _),"rollback offers the verified empty state with its timestamp");
        var emptyRolledBack=emptyEngine.RestoreRollbackBackup(emptyOffer.BackupId);
        Check(!Directory.GetFiles(emptyRestore.Saves).Any()
            && TreeHash(Path.Combine(emptyRolledBack.MovedAsideTo,"saves"))==active
            && emptyEngine.Rollback().Outcome==RollbackOutcome.Done,"explicit rollback restore preserves replaced saves and allows downgrade to the empty state");
        var manualResult=manualEngine.BackupSaves(manual.Record);
        var manualBackups=new Backups(manual.Root);
        Check(manualBackups.Verified(manualResult.BackupId).Id==manualResult.BackupId,"the on-demand backup verifies");
        Check(manualResult.BackupDirectory==manualBackups.PathOf(manualResult.BackupId)
            && File.Exists(Path.Combine(manualResult.BackupDirectory,"saves","profile.xml"))
            && File.Exists(Path.Combine(manualResult.BackupDirectory,"config","player.cfg"))
            && manualResult.Message.Contains(manualResult.BackupDirectory),"the on-demand backup reports its saved folder");
        Check(TreeHash(manual.Saves)==manualLive && manual.Code==manualCode,"a manual backup never touches saves or installation");
        File.WriteAllText(Path.Combine(manual.Saves,"profile.xml"),ProfileXml(16));
        var newerBackup=manualEngine.BackupSaves(manual.Record);
        File.WriteAllText(Path.Combine(manual.Saves,"profile.xml"),ProfileXml(17));
        var damaged=manualEngine.BackupSaves(manual.Record);
        File.WriteAllText(Path.Combine(damaged.BackupDirectory,"saves","profile.xml"),"changed after backup");
        string liveBeforeRestore=TreeHash(manual.Saves);
        var listed=manualEngine.ListSaveBackups();
        Check(listed.Select(b=>b.Id).SequenceEqual(new[]{newerBackup.BackupId,manualResult.BackupId})
            && listed[1].Path==manualResult.BackupDirectory && DateTimeOffset.TryParse(listed[1].Utc,out _)
            && listed[1].From==manual.Record.ReleaseVersion,"verified listing skips damage and includes newest-first IDs, time, release and folder");
        var report=StatusReport.Build(manual.Root,manualEngine,TestedClient.Compiled(),UpdateConfig.From("","","",0),new NoBindingManifest(),null);
        Check(report.Backups.SequenceEqual(listed.Select(b=>b.Id)),"status advertises only verified restore choices");
        manual.Host.Busy=ClientPolicy.GameRunning;
        RejectsBecause(()=>manualEngine.RestoreBackup(manualResult.BackupId),ClientPolicy.GameRunning,"manual restore refuses while Hearthstone runs");
        manual.Host.Busy=null;
        Refuses(()=>manualEngine.RestoreBackup(damaged.BackupId),"restore independently verifies the selected backup");
        Check(TreeHash(manual.Saves)==liveBeforeRestore,"busy or damaged restore leaves active saves alone");
        var selected=manualEngine.RestoreBackup(manualResult.BackupId);
        Check(selected.BackupId==manualResult.BackupId && TreeHash(manual.Saves)==manualLive
            && TreeHash(Path.Combine(selected.MovedAsideTo,"saves"))==liveBeforeRestore,"restore uses the selected older backup and preserves the replaced saves");
        // A running game, a held save lock and an unfinished pack reveal each refuse before anything is written.
        var busyBackup=NewFixture(temp); busyBackup.Host.Busy="Hearthstone is running.";
        Refuses(()=>busyBackup.Engine().BackupSaves(busyBackup.Record),"busy");
        Check(new Backups(busyBackup.Root).List().Length==0,"a refused backup makes nothing");
        var lockedBackup=NewFixture(temp);
        using(new FileStream(Path.Combine(lockedBackup.Saves,"profile.xml.lock"),FileMode.Create,FileAccess.ReadWrite,FileShare.None)) {
            Refuses(()=>lockedBackup.Engine().BackupSaves(lockedBackup.Record),"locked save");
        }
        Check(new Backups(lockedBackup.Root).List().Length==0,"a locked save makes no backup");
        // An unlistable slot tree can hide a locked save. Both entry points must stop before moving anything.
        var inaccessible=NewFixture(temp);
        var inaccessibleEngine=inaccessible.Engine();
        string good=inaccessibleEngine.BackupSaves(inaccessible.Record).BackupId;
        string goodZip=Path.Combine(inaccessible.Base,"good.zip");
        inaccessibleEngine.BackupSavesToFile(inaccessible.Record,goodZip);
        string slotsPath=Path.Combine(inaccessible.Saves,"profiles");
        Directory.Move(slotsPath,slotsPath+".saved");
        File.WriteAllText(slotsPath,"not a directory");
        string unchanged=TreeHash(inaccessible.Saves);
        var blocked=Saves.Scan(inaccessible.Saves);
        Check(blocked.Pending==null && blocked.RestoreBlock!=null,"slot listing failed without a pending root save");
        RejectsBecause(()=>inaccessibleEngine.RestoreBackup(good),blocked.RestoreBlock,"internal restore needs a complete scan");
        RejectsBecause(()=>inaccessibleEngine.RestoreSavesFromFile(goodZip),blocked.RestoreBlock,"file restore needs a complete scan");
        Check(TreeHash(inaccessible.Saves)==unchanged && !inaccessibleEngine.RestorePending,"failed listing leaves saves intact");
        var creating=NewFixture(temp);
        var creatingEngine=creating.Engine();
        string creatingId=creatingEngine.BackupSaves(creating.Record).BackupId;
        File.Delete(Path.Combine(creating.Saves,"profile.xml"));
        foreach(string lease in new[]{"profile.xml.lock","profiles.xml.lock","profiles/new/profile.xml.lock"}) {
            string lockFile=Path.Combine(creating.Saves,lease);
            Directory.CreateDirectory(Path.GetDirectoryName(lockFile));
            using(new FileStream(lockFile,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)) {
                RejectsBecause(()=>creatingEngine.RestoreBackup(creatingId),"running game","internal restore respects "+lease);
                RejectsBecause(()=>creatingEngine.RestoreSavesFromFile(goodZip),"running game","file restore respects "+lease);
                Check(!creatingEngine.RestorePending && !File.Exists(Path.Combine(creating.Saves,"profile.xml")),"no pending transaction under "+lease);
            }
            Check(Saves.Scan(creating.Saves).RestoreBlock==null,"stale lease is harmless "+lease);
        }
        var pendingBackup=NewFixture(temp);
        File.WriteAllText(Path.Combine(pendingBackup.Saves,"profile.xml"),ProfileXml(15,pack:"true",extra:"<LastPack />"));
        Refuses(()=>pendingBackup.Engine().BackupSaves(pendingBackup.Record),"pending pack reveal");
        // Nothing to protect yet: no empty success.
        var noSaves=NewFixture(temp); FsOps.DeleteTree(noSaves.Saves);
        Refuses(()=>noSaves.Engine().BackupSaves(noSaves.Record),"no saves");
        Check(!Directory.Exists(new Backups(noSaves.Root).Folder),"no backup folder appears without saves");
        string sidecarSlot=Guid.NewGuid().ToString("N");
        foreach(string[] sidecars in new[]{
            new[]{"profiles.xml.lock"}, new[]{"profiles.xml","profile.xml.tmp","profiles/"+sidecarSlot+"/profile-options.xml","profiles/.deleted/old/profile.xml"}
        }) {
            var sidecarOnly=NewFixture(temp);
            FsOps.DeleteTree(sidecarOnly.Saves);
            foreach(string path in sidecars) WriteRel(sidecarOnly.Saves,path,ProfileXml(15));
            var sidecarEngine=sidecarOnly.Engine();
            var sidecarBackups=new Backups(sidecarOnly.Root);
            RejectsBecause(()=>sidecarEngine.BackupSaves(sidecarOnly.Record),"no saves to back up","manual backup requires a live profile");
            Check(sidecarBackups.List().Length==0,"refusing sidecars creates no backup");
            string sidecarId=sidecarBackups.Create(sidecarOnly.Saves,null,"1.0.0");
            WriteRel(sidecarOnly.Saves,"profiles/"+sidecarSlot+"/profile.xml",ProfileXml(15));
            WriteRel(sidecarOnly.Saves,"profiles/"+sidecarSlot+"/profile-options.xml",OptionsXml());
            WriteRel(sidecarOnly.Saves,"profiles.xml",CatalogXml(sidecarSlot));
            string current=TreeHash(sidecarOnly.Saves);
            Check(sidecarEngine.ListSaveBackups().Length==0,"manual listing hides backups with only sidecars");
            RejectsBecause(()=>sidecarEngine.RestoreBackup(),"no verified backup","implicit restore skips sidecars");
            RejectsBecause(()=>sidecarEngine.RestoreBackup(sidecarId),"contains no saves","explicit restore refuses sidecars");
            Check(TreeHash(sidecarOnly.Saves)==current,"sidecar-only backup cannot replace an active slot");
            var slotBackup=sidecarEngine.BackupSaves(sidecarOnly.Record);
            Check(sidecarEngine.ListSaveBackups().Single().Id==slotBackup.BackupId,"slot profile qualifies for backup and manual restore");
        }
        // Backups keep 3: a manual backup prunes only the oldest, never more.
        var prune=NewFixture(temp);
        var kept=new string[3];
        for(int i=0;i<3;i++) kept[i]=prune.Engine().BackupSaves(prune.Record).BackupId;
        Check(new Backups(prune.Root).List().Select(b=>b.Id).SequenceEqual(kept.Reverse()),"three manual backups all stay");
        string fourth=prune.Engine().BackupSaves(prune.Record).BackupId;
        var afterPrune=new Backups(prune.Root).List().Select(b=>b.Id).ToArray();
        Check(afterPrune.Length==3 && !afterPrune.Contains(kept[0]) && afterPrune.Contains(kept[1]) && afterPrune.Contains(kept[2]) && afterPrune.Contains(fourth),
            "a fourth manual backup prunes only the oldest");
    }
    static string ContentHash(string content) {
        using(var sha=System.Security.Cryptography.SHA256.Create()) return FsOps.Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(content)));
    }
    static string PortableManifest(string id,Dictionary<string,string> files) => Encoding.UTF8.GetString(JsonBytes.ToBytes(
        new BackupManifest { Schema=1, Id=id, From="1.0.0", Utc=DateTime.UtcNow.ToString("o"), SaveSchema=15, Files=files }));
    static void WritePortableZip(string path,Dictionary<string,string> entries) {
        if(File.Exists(path)) File.Delete(path);
        using(var stream=new FileStream(path,FileMode.CreateNew))
        using(var archive=new ZipArchive(stream,ZipArchiveMode.Create))
            foreach(var row in entries) {
                var entry=archive.CreateEntry(row.Key);
                using(var output=entry.Open()) { byte[] bytes=Encoding.UTF8.GetBytes(row.Value); output.Write(bytes,0,bytes.Length); }
            }
    }
    static void PortableRestoreTests(string temp) {
        // Portable round trip: Save-As to a chosen zip, then Open-File restore, with no internal backup involved.
        var f=NewFixture(temp);
        string config=Path.Combine(f.Client,"BepInEx","config");
        string zip=Path.Combine(f.Base,"portable.zip");
        var engine=f.Engine();
        Check(engine.ListSaveBackups().Length==0,"a fresh install has no internal backups");
        var saved=engine.BackupSavesToFile(f.Record,zip);
        Check(File.Exists(zip) && new Backups(f.Root).List().Length==0 && !Directory.Exists(new Backups(f.Root).Folder),
            "the portable backup is a zip outside the install, with no internal backup folder");
        Check(saved.BackupId!=null && saved.BackupDirectory==zip && saved.Message.Contains(zip),"the portable backup reports the file");
        File.WriteAllText(Path.Combine(f.Saves,"profile.xml"),ProfileXml(16));
        WriteRel(f.Saves,"profiles/slot/profile.xml",ProfileXml(16));
        File.WriteAllText(Path.Combine(config,"player.cfg"),"changed settings");
        string liveSaves=TreeHash(f.Saves), liveConfig=TreeHash(config);
        var restored=engine.RestoreSavesFromFile(zip);
        Check(File.ReadAllText(Path.Combine(f.Saves,"profile.xml"))==ProfileXml(15)
            && !Directory.Exists(Path.Combine(f.Saves,"profiles","slot"))
            && File.ReadAllText(Path.Combine(config,"player.cfg"))=="player settings"
            && restored.Message.Contains("saves and settings") && restored.Message.Contains("portable.zip"),
            "the portable zip restores both trees");
        string replaced=Directory.GetDirectories(new Backups(f.Root).Folder,"replaced-*").Single();
        Check(TreeHash(Path.Combine(replaced,"saves"))==liveSaves && TreeHash(Path.Combine(replaced,"config"))==liveConfig,
            "the replaced trees are kept whole in the backups folder");
        FsOps.DeleteTree(f.Base);
        // A bare profile .xml restores the saves and never touches the settings (and preserves a sibling profile-options.xml).
        var g=NewFixture(temp);
        string gConfig=Path.Combine(g.Client,"BepInEx","config");
        string xmlDir=Path.Combine(g.Base,"bare-xml"); Directory.CreateDirectory(xmlDir);
        string xml=Path.Combine(xmlDir,"profile.xml");
        File.WriteAllText(xml,ProfileXml(15));
        File.WriteAllText(Path.Combine(g.Saves,"profile.xml"),ProfileXml(15));
        string gConfigBefore=TreeHash(gConfig), gSavesBefore=TreeHash(g.Saves);
        File.SetAttributes(xml,File.GetAttributes(xml)|FileAttributes.ReadOnly);
        RestoreResult gRestored;
        try {
            gRestored=g.Engine().RestoreSavesFromFile(xml);
            Check(new FileInfo(xml).IsReadOnly && !new FileInfo(Path.Combine(g.Saves,"profile.xml")).IsReadOnly,
                "imported profile is writable and the original is still read-only");
        } finally { File.SetAttributes(xml,FileAttributes.Normal); }
        Check(File.ReadAllText(Path.Combine(g.Saves,"profile.xml"))==ProfileXml(15) && TreeHash(gConfig)==gConfigBefore
            && gRestored.Message.Contains("Your saves were restored from profile.xml"),
            "a bare profile restores saves and leaves BepInEx/config untouched");
        Check(TreeHash(Path.Combine(Directory.GetDirectories(new Backups(g.Root).Folder,"replaced-*").Single(),"saves"))==gSavesBefore,
            "the xml restore moves the old saves aside");
        // Sandbox bare profile without sibling profile-options.xml is rejected; with sibling options it restores into a
        // catalogued slot so ProfileCatalog.OptionsForProfile reads the options instead of returning defaults.
        string sandboxDir=Path.Combine(g.Base,"sandbox-xml"); Directory.CreateDirectory(sandboxDir);
        string sandboxXml=Path.Combine(sandboxDir,"profile.xml");
        string sandboxBody=ProfileXml(15,extra:"<PurchaseSequence>1</PurchaseSequence><Purchases><LocalPurchaseReceipt><RequestId>sandbox:all-decks:mage</RequestId></LocalPurchaseReceipt></Purchases>");
        File.WriteAllText(sandboxXml,sandboxBody);
        RejectsBecause(()=>g.Engine().RestoreSavesFromFile(sandboxXml),"sandbox options","standalone sandbox xml without profile-options.xml is refused");
        // Malformed or mismatched sibling profile-options.xml is rejected before committing.
        File.WriteAllText(Path.Combine(sandboxDir,"profile-options.xml"),"<ProfileOptions>broken");
        RejectsBecause(()=>g.Engine().RestoreSavesFromFile(sandboxXml),"options file is damaged","damaged sibling profile-options.xml is refused");
        File.WriteAllText(Path.Combine(sandboxDir,"profile-options.xml"),"<ProfileOptions><Version>1</Version><MetaId>wrong-meta</MetaId><AllDecks>true</AllDecks></ProfileOptions>");
        RejectsBecause(()=>g.Engine().RestoreSavesFromFile(sandboxXml),"different SoloStone meta","wrong MetaId sibling options is refused");
        File.WriteAllText(Path.Combine(sandboxDir,"profile-options.xml"),"<ProfileOptions><Version>1</Version><MetaId>violet-hold</MetaId><UnknownFlag>true</UnknownFlag><AllDecks>true</AllDecks></ProfileOptions>");
        RejectsBecause(()=>g.Engine().RestoreSavesFromFile(sandboxXml),"unknown setting","unknown element in sibling options is refused");
        File.WriteAllText(Path.Combine(sandboxDir,"profile-options.xml"),"<ProfileOptions><Version>1</Version><MetaId>violet-hold</MetaId><StartLegendOne>false</StartLegendOne><LegendRating>1800</LegendRating><AllDecks>true</AllDecks></ProfileOptions>");
        RejectsBecause(()=>g.Engine().RestoreSavesFromFile(sandboxXml),"inconsistent LegendRating","inconsistent LegendRating is refused");
        File.WriteAllText(Path.Combine(sandboxDir,"profile-options.xml"),"<ProfileOptions><Version>1</Version><MetaId>violet-hold</MetaId><AllDecks>false</AllDecks></ProfileOptions>");
        RejectsBecause(()=>g.Engine().RestoreSavesFromFile(sandboxXml),"does not enable AllDecks","mismatched AllDecks=false sibling options is refused");
        File.WriteAllText(Path.Combine(sandboxDir,"profile-options.xml"),"<ProfileOptions><Version>1</Version><MetaId>violet-hold</MetaId><AllDecks>true</AllDecks></ProfileOptions>");
        g.Engine().RestoreSavesFromFile(sandboxXml);
        string activeSlot=ProfileCatalog.ResolveActiveProfile(Path.Combine(g.Saves,"profile.xml"));
        Check(activeSlot!=Path.Combine(g.Saves,"profile.xml") && File.Exists(activeSlot)
            && ProfileCatalog.OptionsForProfile(Path.Combine(g.Saves,"profile.xml"),activeSlot).AllDecks,
            "bare xml restore with sibling profile-options.xml creates a catalogued slot whose options ProfileCatalog reads");
        // Options reads mirror the serializer: bool flags accept true/false/1/0 with surrounding whitespace and
        // Version is int.Parse (a sign and leading zeros accepted), not the strict text comparisons.
        string serDir=Path.Combine(g.Base,"serializer-options"); Directory.CreateDirectory(serDir);
        File.WriteAllText(Path.Combine(serDir,"profile.xml"),ProfileXml(15));
        File.WriteAllText(Path.Combine(serDir,"profile-options.xml"),
            "<ProfileOptions><Version>+1</Version><MetaId>violet-hold</MetaId><AllCards>1</AllCards><InfiniteGold> false </InfiniteGold></ProfileOptions>");
        g.Engine().RestoreSavesFromFile(Path.Combine(serDir,"profile.xml"));
        File.WriteAllText(Path.Combine(serDir,"profile-options.xml"),
            "<ProfileOptions><Version>01</Version><MetaId>violet-hold</MetaId><AllCards>true</AllCards></ProfileOptions>");
        g.Engine().RestoreSavesFromFile(Path.Combine(serDir,"profile.xml"));
        // The backup catalog's Version is int.Parse too.
        string serSlot=Guid.NewGuid().ToString("N");
        var serContents=new Dictionary<string,string> {
            { "saves/profiles.xml", "<?xml version=\"1.0\" encoding=\"utf-8\"?><ProfileCatalogData><Version>+1</Version><SelectedId>"+serSlot+"</SelectedId><Slots><ProfileSlot><Id>"+serSlot+"</Id><Name>Main</Name><CreatedUtc>2026-12-18T00:00:00Z</CreatedUtc></ProfileSlot></Slots></ProfileCatalogData>" },
            { "saves/profiles/"+serSlot+"/profile.xml", ProfileXml(15) },
            { "saves/profiles/"+serSlot+"/profile-options.xml", OptionsXml() }
        };
        string serZip=Path.Combine(g.Base,"serializer-catalog.zip");
        WritePortableZip(serZip,serContents.Concat(new[]{new KeyValuePair<string,string>("backup.json",
            PortableManifest("serializer-catalog",serContents.ToDictionary(row=>row.Key,row=>ContentHash(row.Value))))}).ToDictionary(row=>row.Key,row=>row.Value));
        g.Engine().RestoreSavesFromFile(serZip);
        // ZIP restore also validates staged catalog + per-slot options (rejects damaged options or missing catalog).
        string slotId=Guid.NewGuid().ToString("N");
        string catalogXml="<?xml version=\"1.0\" encoding=\"utf-8\"?><ProfileCatalogData><Version>1</Version><SelectedId>"+slotId+"</SelectedId><Slots><ProfileSlot><Id>"+slotId+"</Id><Name>Main</Name><CreatedUtc>2026-12-18T00:00:00Z</CreatedUtc></ProfileSlot></Slots></ProfileCatalogData>";
        var badSlotContents=new Dictionary<string,string> {
            { "saves/profiles.xml", catalogXml },
            { "saves/profiles/"+slotId+"/profile.xml", ProfileXml(15) },
            { "saves/profiles/"+slotId+"/profile-options.xml", "<ProfileOptions>broken" }
        };
        string badSlotZip=Path.Combine(g.Base,"bad-slot-options.zip");
        WritePortableZip(badSlotZip,badSlotContents.Concat(new[]{new KeyValuePair<string,string>("backup.json",
            PortableManifest("bad-slot",badSlotContents.ToDictionary(row=>row.Key,row=>ContentHash(row.Value))))}).ToDictionary(row=>row.Key,row=>row.Value));
        RejectsBecause(()=>g.Engine().RestoreSavesFromFile(badSlotZip),"options file is damaged","ZIP with damaged slot profile-options.xml is refused");
        var noCatalogContents=new Dictionary<string,string> {
            { "saves/profiles/"+slotId+"/profile.xml", ProfileXml(15) }
        };
        string noCatalogZip=Path.Combine(g.Base,"missing-catalog.zip");
        WritePortableZip(noCatalogZip,noCatalogContents.Concat(new[]{new KeyValuePair<string,string>("backup.json",
            PortableManifest("no-cat",noCatalogContents.ToDictionary(row=>row.Key,row=>ContentHash(row.Value))))}).ToDictionary(row=>row.Key,row=>row.Value));
        RejectsBecause(()=>g.Engine().RestoreSavesFromFile(noCatalogZip),"missing its save catalog","ZIP with slot dirs but missing profiles.xml is refused");
        // StartLegendOne profile requires matching sibling options with StartLegendOne=true and LegendRating > 0.
        string legendDir=Path.Combine(g.Base,"legend-xml"); Directory.CreateDirectory(legendDir);
        string legendXml=Path.Combine(legendDir,"profile.xml");
        File.WriteAllText(legendXml,ProfileXml(15,extra:"<MilestoneCatchUp><Id>creation:v1</Id></MilestoneCatchUp>"));
        RejectsBecause(()=>g.Engine().RestoreSavesFromFile(legendXml),"sandbox options","standalone StartLegendOne xml without options is refused");
        File.WriteAllText(Path.Combine(legendDir,"profile-options.xml"),"<ProfileOptions><Version>1</Version><MetaId>violet-hold</MetaId><StartLegendOne>true</StartLegendOne><LegendRating>1800</LegendRating></ProfileOptions>");
        g.Engine().RestoreSavesFromFile(legendXml);
        string legendSlot=ProfileCatalog.ResolveActiveProfile(Path.Combine(g.Saves,"profile.xml"));
        Check(ProfileCatalog.OptionsForProfile(Path.Combine(g.Saves,"profile.xml"),legendSlot).StartLegendOne,
            "StartLegendOne profile with valid sibling options restores cleanly into a catalogued slot");
        // Missing release metadata fails closed instead of bypassing upper schema checks.
        string noReleaseXml=Path.Combine(g.Base,"no-release.xml"); File.WriteAllText(noReleaseXml,ProfileXml(15));
        string releaseJson=Path.Combine(g.App,"release.json"), savedRelease=File.ReadAllText(releaseJson);
        File.Delete(releaseJson);
        RejectsBecause(()=>g.Engine().RestoreSavesFromFile(noReleaseXml),"could not verify","missing release.json fails closed for portable restore");
        File.WriteAllText(releaseJson,savedRelease);
        // Unsupported save versions (<13 or >installed release SaveSchema) are rejected on both .xml and .zip.
        string oldXml=Path.Combine(g.Base,"old-v10.xml"); File.WriteAllText(oldXml,ProfileXml(10));
        RejectsBecause(()=>g.Engine().RestoreSavesFromFile(oldXml),"older unsupported","schema < 13 xml is refused");
        string newXml=Path.Combine(g.Base,"new-v99.xml"); File.WriteAllText(newXml,ProfileXml(99));
        RejectsBecause(()=>g.Engine().RestoreSavesFromFile(newXml),"newer SoloStone version","schema > release SaveSchema xml is refused");
        // Corrupt live save is refused by BackupSavesToFile without overwriting an existing good zip. The live tree
        // here is the catalogued slot the legend restore left, so touch its profile, not an uncatalogued root one.
        string keepZip=Path.Combine(g.Base,"existing.zip");
        string gSlotProfile=ProfileCatalog.ResolveActiveProfile(Path.Combine(g.Saves,"profile.xml"));
        File.WriteAllText(gSlotProfile,ProfileXml(15));
        g.Engine().BackupSavesToFile(g.Record,keepZip);
        string keepZipHash=Hashes.FileHash(keepZip);
        File.WriteAllText(gSlotProfile,"corrupt xml");
        RejectsBecause(()=>g.Engine().BackupSavesToFile(g.Record,keepZip),"cannot be read","corrupt live save is refused by BackupSavesToFile");
        Check(Hashes.FileHash(keepZip)==keepZipHash,"refused portable backup preserves existing destination zip");
        // And RestoreSavesFromFile can still restore over a corrupt live save!
        g.Engine().RestoreSavesFromFile(keepZip);
        Check(File.ReadAllText(gSlotProfile)==ProfileXml(15),"portable zip restores cleanly over a corrupt live save");
        // The temp file next to a user-chosen zip carries a random suffix, so a stranger's .solostone-tmp is never
        // deleted and two backups never race on one name.
        string guardedZip=Path.Combine(g.Base,"temp-guard.zip");
        string stranger=guardedZip+".solostone-tmp";
        File.WriteAllText(stranger,"keep me");
        g.Engine().BackupSavesToFile(g.Record,guardedZip);
        Check(File.Exists(guardedZip) && File.ReadAllText(stranger)=="keep me"
            && !Directory.EnumerateFiles(g.Base,Path.GetFileName(guardedZip)+".solostone-tmp-*").Any(),
            "the portable backup leaves a stranger's .solostone-tmp alone and no random temp behind");
        FsOps.DeleteTree(g.Base);
        // Rejections, every one before anything live moves.
        var r=NewFixture(temp);
        string rConfig=Path.Combine(r.Client,"BepInEx","config");
        var rEngine=r.Engine();
        string goodZip=Path.Combine(r.Base,"good.zip");
        rEngine.BackupSavesToFile(r.Record,goodZip);
        string rSaves=TreeHash(r.Saves), rConf=TreeHash(rConfig);
        string corrupt=Path.Combine(r.Base,"corrupt.zip"); File.WriteAllText(corrupt,"not a zip at all");
        RejectsBecause(()=>rEngine.RestoreSavesFromFile(corrupt),"not a readable zip","a corrupt zip is refused");
        var contents=new Dictionary<string,string> { { "saves/profile.xml",ProfileXml(15) }, { "config/player.cfg","player settings" } };
        var hashes=contents.ToDictionary(row=>row.Key,row=>ContentHash(row.Value));
        string tampered=Path.Combine(r.Base,"tampered.zip");
        WritePortableZip(tampered,new Dictionary<string,string>(contents) { ["saves/profile.xml"]=ProfileXml(15)+"tampered" }
            .Concat(new[] { new KeyValuePair<string,string>("backup.json",PortableManifest("tampered",hashes)) })
            .ToDictionary(row=>row.Key,row=>row.Value));
        RejectsBecause(()=>rEngine.RestoreSavesFromFile(tampered),"hash check","a tampered zip is refused");
        string slip=Path.Combine(r.Base,"slip.zip");
        WritePortableZip(slip,new Dictionary<string,string> { { "saves/../../evil.txt","x" }, { "backup.json","{}" } });
        RejectsBecause(()=>rEngine.RestoreSavesFromFile(slip),"unsafe file path","a zip-slip entry is refused");
        string noManifest=Path.Combine(r.Base,"no-manifest.zip");
        WritePortableZip(noManifest,new Dictionary<string,string> { { "saves/profile.xml",ProfileXml(15) } });
        RejectsBecause(()=>rEngine.RestoreSavesFromFile(noManifest),"missing its backup.json","a zip without backup.json is refused");
        string configOnly=Path.Combine(r.Base,"config-only.zip");
        WritePortableZip(configOnly,new Dictionary<string,string> {
            { "config/player.cfg","player settings" }, { "backup.json",PortableManifest("empty",new Dictionary<string,string> { { "config/player.cfg",hashes["config/player.cfg"] } }) } });
        RejectsBecause(()=>rEngine.RestoreSavesFromFile(configOnly),"missing or damaged","a zip with no save payload is refused");
        string brokenXml=Path.Combine(r.Base,"broken.xml"); File.WriteAllText(brokenXml,"<damaged");
        RejectsBecause(()=>rEngine.RestoreSavesFromFile(brokenXml),"not a readable SoloStone profile","an invalid profile is refused");
        RejectsBecause(()=>rEngine.RestoreSavesFromFile(Path.Combine(r.Base,"notes.txt")),"Choose a SoloStone backup","an unsupported extension is refused");
        RejectsBecause(()=>rEngine.RestoreSavesFromFile(Path.Combine(r.Base,"absent.zip")),"Choose a SoloStone backup","a missing file is refused");
        RejectsBecause(()=>rEngine.BackupSavesToFile(r.Record,Path.Combine(r.Saves,"out.zip")),"outside your saves","a zip inside the saves folder is refused");
        RejectsBecause(()=>rEngine.BackupSavesToFile(r.Record,Path.Combine(rConfig,"out.zip")),"outside your saves","a zip inside the settings folder is refused");
        RejectsBecause(()=>rEngine.BackupSavesToFile(r.Record,Path.Combine(new Backups(r.Root).Folder,"out.zip")),"outside your saves","a zip inside the backups folder is refused");
        RejectsBecause(()=>rEngine.BackupSavesToFile(r.Record,null),"Choose a file name","a null zip path is refused");
        RejectsBecause(()=>rEngine.BackupSavesToFile(r.Record,"  "),"Choose a file name","a blank zip path is refused");
        r.Host.Busy="Hearthstone is running.";
        RejectsBecause(()=>rEngine.RestoreSavesFromFile(goodZip),"Hearthstone is running","a file restore refuses while the game runs");
        RejectsBecause(()=>rEngine.BackupSavesToFile(r.Record,Path.Combine(r.Base,"busy.zip")),"Hearthstone is running","a portable backup refuses while the game runs");
        r.Host.Busy=null;
        Check(TreeHash(r.Saves)==rSaves && TreeHash(rConfig)==rConf && !File.Exists(Path.Combine(r.Base,"busy.zip"))
            && !r.Engine().RestorePending && !File.Exists(r.Saves+".solostone-restore.json"),
            "every portable refusal leaves the live trees, the install and no marker behind");
        FsOps.DeleteTree(r.Base);
        // Crash at restore:placed: the journal is published, and the next start finishes the restore.
        foreach(bool useZip in new[]{true,false}) {
            var c=NewFixture(temp);
            string cConfig=Path.Combine(c.Client,"BepInEx","config");
            string sourceFile;
            if(useZip) { sourceFile=Path.Combine(c.Base,"crash.zip"); c.Engine().BackupSavesToFile(c.Record,sourceFile); }
            else { sourceFile=Path.Combine(c.Base,"crash-profile.xml"); File.WriteAllText(sourceFile,ProfileXml(15)); }
            File.WriteAllText(Path.Combine(c.Saves,"profile.xml"),ProfileXml(16));
            File.WriteAllText(Path.Combine(cConfig,"player.cfg"),"replaced settings");
            var crashing=c.Engine(label=>{ if(label=="restore:placed") throw new SimulatedCrash(); });
            Throws<SimulatedCrash>(()=>crashing.RestoreSavesFromFile(sourceFile),"restore interrupted after promoting saves ("+(useZip?"zip":"xml")+")");
            Check(c.Engine().RestorePending,"recovery marker after the crash ("+(useZip?"zip":"xml")+")");
            c.Engine().Resume();
            Check(!c.Engine().RestorePending && File.ReadAllText(Path.Combine(c.Saves,"profile.xml"))==ProfileXml(15),
                "resume finishes the restore ("+(useZip?"zip":"xml")+")");
            if(useZip) Check(File.ReadAllText(Path.Combine(cConfig,"player.cfg"))=="player settings","the zip resume also restores settings");
            else Check(File.ReadAllText(Path.Combine(cConfig,"player.cfg"))=="replaced settings","the xml resume leaves settings alone");
            Check(Directory.GetDirectories(new Backups(c.Root).Folder,"replaced-*").Length==1,"the replaced trees are kept ("+(useZip?"zip":"xml")+")");
            FsOps.DeleteTree(c.Base);
        }
        // CLI parsing for the portable commands.
        var outParse=Options.Parse(new[]{"backup-saves","--out","saves.zip"});
        Check(outParse.Command=="backup-saves" && outParse.OutFolder=="saves.zip","CLI parses backup-saves --out");
        Check(Options.Parse(new[]{"backup-saves"}).OutFolder==null,"CLI parses plain backup-saves");
        var fileParse=Options.Parse(new[]{"restore-backup","--file","backup.zip"});
        Check(fileParse.Command=="restore-backup" && fileParse.FilePath=="backup.zip","CLI parses restore-backup --file");
        RejectsBecause(()=>Options.Parse(new[]{"restore-backup","--file","a.zip","--id","b"}),"not both","--file and --id are exclusive");
        RejectsBecause(()=>Options.Parse(new[]{"restore-backup","--file","a.zip","--rollback"}),"not both","--file and --rollback are exclusive");
        RejectsBecause(()=>Options.Parse(new[]{"rollback","--file","a.zip"}),"--file requires restore-backup","--file requires restore-backup");
        RejectsBecause(()=>Options.Parse(new[]{"backup-saves","--out","x.zip","--dry-run"}),"require the firewall command","backup-saves keeps the other options' gates");
        // Catalogs, slot options, and backup eligibility.
        var s=NewFixture(temp);
        string sCatalog=Path.Combine(s.Saves,"profiles.xml");
        string goodCatalog=File.ReadAllText(sCatalog);
        string sSlot=Directory.GetDirectories(Path.Combine(s.Saves,"profiles")).Select(Path.GetFileName).Single();
        string sZip=Path.Combine(s.Base,"probe.zip");
        s.Engine().BackupSavesToFile(s.Record,sZip); // The fixture catalog is itself valid.
        string SlotXml(string id,string name="Save",string created="2026-01-01T00:00:00.0000000Z")
            => "<ProfileSlot><Id>"+id+"</Id><Name>"+name+"</Name><CreatedUtc>"+created+"</CreatedUtc></ProfileSlot>";
        string CatalogWith(string inner,string selected="legacy",string rootOpen="<ProfileCatalogData>")
            => "<?xml version=\"1.0\" encoding=\"utf-8\"?>"+rootOpen+"<Version>1</Version>"
                +(selected==null?"":"<SelectedId>"+selected+"</SelectedId>")+"<Slots>"+inner+"</Slots></ProfileCatalogData>";
        void RefuseCatalog(string xml,string why,string label) {
            File.WriteAllText(sCatalog,xml);
            RejectsBecause(()=>s.Engine().BackupSavesToFile(s.Record,sZip),why,label);
            File.WriteAllText(sCatalog,goodCatalog);
        }
        // Catalog names: blank, surrounding whitespace, control/'<'/'>' characters, and case-insensitive duplicates.
        RefuseCatalog(CatalogWith(SlotXml("legacy",name:" ")+SlotXml(sSlot)),"invalid save slot","a blank slot name is refused");
        RefuseCatalog(CatalogWith(SlotXml("legacy",name:" Save ")+SlotXml(sSlot)),"invalid save slot","a padded slot name is refused");
        RefuseCatalog(CatalogWith(SlotXml("legacy",name:"a&#9;b")+SlotXml(sSlot)),"invalid save slot","a control character in a name is refused");
        RefuseCatalog(CatalogWith(SlotXml("legacy",name:"a&lt;b")+SlotXml(sSlot)),"invalid save slot","a '<' in a name is refused");
        RefuseCatalog(CatalogWith(SlotXml("legacy",name:"same")+SlotXml(sSlot,name:"SAME")),"invalid save slot","a case-insensitive duplicate name is refused");
        RefuseCatalog(CatalogWith(SlotXml("legacy",created:"not-a-date")+SlotXml(sSlot)),"invalid save slot","a malformed CreatedUtc is refused");
        RefuseCatalog(CatalogWith(string.Join("",Enumerable.Range(0,21).Select(i=>SlotXml(i.ToString("x32"))))),"no usable list of save slots","more than 20 slots are refused");
        // Structure: unknown elements, attributes, nodes and duplicates; a nested leaf; version and selection rules.
        RefuseCatalog(goodCatalog.Replace("</ProfileCatalogData>","<Bogus/></ProfileCatalogData>"),"unknown element (Bogus)","an unknown root element is refused");
        RefuseCatalog(CatalogWith(SlotXml("legacy"),selected:"legacy").Replace("<ProfileCatalogData>","<ProfileCatalogData who=\"1\">"),"unknown attribute","an unknown root attribute is refused");
        RefuseCatalog(CatalogWith(SlotXml("legacy")).Replace("</ProfileCatalogData>","<!-- note --></ProfileCatalogData>"),"unknown node","a comment node is refused");
        RefuseCatalog(CatalogWith(SlotXml("legacy")).Replace("<Version>1</Version>","<Version>1</Version><Version>1</Version>"),"unknown element (Version)","a duplicate Version is refused");
        RefuseCatalog(CatalogWith(SlotXml("legacy")).Replace("<Version>1</Version>","<Version>2</Version>"),"unsupported version","version 2 is refused");
        RefuseCatalog(CatalogWith(SlotXml("legacy")).Replace("<Slots>","<Slots><Other/>"),"unknown slot entry","a non-slot entry inside Slots is refused");
        RefuseCatalog(CatalogWith(SlotXml("legacy")).Replace("<CreatedUtc>2026-01-01T00:00:00.0000000Z</CreatedUtc>","<CreatedUtc><Deep/></CreatedUtc>"),"invalid CreatedUtc","a nested leaf element is refused");
        RefuseCatalog(CatalogWith(SlotXml("legacy"),selected:"zz"),"selects an unknown save slot","an unknown SelectedId is refused");
        RefuseCatalog(CatalogWith(SlotXml("legacy"),selected:""),"selects an unknown save slot","an empty SelectedId is refused");
        RefuseCatalog(CatalogWith(SlotXml("legacy",name:"Save 1")+SlotXml("legacy",name:"Save 2"),selected:"legacy"),"invalid save slot","a slot id listed twice is refused");
        File.WriteAllText(sCatalog,new string(' ',70000));
        RejectsBecause(()=>s.Engine().BackupSavesToFile(s.Record,sZip),"larger than SoloStone allows","a catalog over 64 KiB is refused");
        File.WriteAllText(sCatalog,goodCatalog);
        // A cleared selection is an omitted <SelectedId>; a present one must name a slot. xsi:nil deserializes as ""
        // (Mono XmlSerializer on a string), which ProfileCatalog refuses, so any attribute on SelectedId is invalid.
        File.WriteAllText(sCatalog,CatalogWith(SlotXml("legacy",name:"Save 1")+SlotXml(sSlot,name:"Save 2"),selected:null));
        s.Engine().BackupSavesToFile(s.Record,sZip);
        File.WriteAllText(sCatalog,CatalogWith(SlotXml("legacy",name:"Save 1")+SlotXml(sSlot,name:"Save 2"),selected:null,
                rootOpen:"<ProfileCatalogData xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">")
            .Replace("<Version>1</Version>","<Version>1</Version><SelectedId xsi:nil=\"true\"/>"));
        RejectsBecause(()=>s.Engine().BackupSavesToFile(s.Record,sZip),"unknown attribute","a nil SelectedId is refused");
        File.WriteAllText(sCatalog,goodCatalog);
        // Coverage: every live slot dir and a mixed legacy root profile.xml must be in the catalog.
        RefuseCatalog(CatalogWith(SlotXml("legacy")),"save slot missing from its save catalog","a live slot dir omitted from the catalog is refused");
        RefuseCatalog(CatalogWith(SlotXml(sSlot),selected:sSlot),"root profile.xml missing from its save catalog","a root profile.xml omitted from the catalog is refused");
        File.WriteAllText(sCatalog,goodCatalog);
        File.Delete(sCatalog);
        RejectsBecause(()=>s.Engine().BackupSavesToFile(s.Record,sZip),"missing its save catalog","a mixed legacy install without profiles.xml is refused");
        File.WriteAllText(sCatalog,goodCatalog);
        // A damaged slot options file refuses a backup and never overwrites a good zip.
        string sZipHash=Hashes.FileHash(sZip);
        string sOptions=Path.Combine(s.Saves,"profiles",sSlot,"profile-options.xml");
        string goodOptions=File.ReadAllText(sOptions);
        File.WriteAllText(sOptions,"<ProfileOptions>broken");
        RejectsBecause(()=>s.Engine().BackupSavesToFile(s.Record,sZip),"profile options file is damaged","damaged slot options refuse a portable backup");
        Check(Hashes.FileHash(sZip)==sZipHash,"a refused portable backup never overwrites a good zip");
        File.WriteAllText(sOptions,goodOptions);
        // Options strictness via a bare profile.xml restore with a sibling profile-options.xml.
        string optDir=Path.Combine(s.Base,"opt"); Directory.CreateDirectory(optDir);
        string optProfile=Path.Combine(optDir,"profile.xml"); File.WriteAllText(optProfile,ProfileXml(15));
        string optOptions=Path.Combine(optDir,"profile-options.xml");
        File.WriteAllText(optOptions,"<ProfileOptions><Version>1</Version><MetaId>violet-hold</MetaId><AllCards>true</AllCards><AllCards>true</AllCards></ProfileOptions>");
        RejectsBecause(()=>s.Engine().RestoreSavesFromFile(optProfile),"lists AllCards twice","duplicate option elements are refused");
        File.WriteAllText(optOptions,"<ProfileOptions><Version>1</Version><MetaId>violet-hold</MetaId><!-- note --><AllCards>true</AllCards></ProfileOptions>");
        RejectsBecause(()=>s.Engine().RestoreSavesFromFile(optProfile),"unknown setting","a comment node in options is refused");
        File.WriteAllText(optOptions,"<ProfileOptions><Version>1</Version><MetaId>violet-hold</MetaId><AllCards><Deep/></AllCards></ProfileOptions>");
        RejectsBecause(()=>s.Engine().RestoreSavesFromFile(optProfile),"invalid AllCards setting","a nested option element is refused");
        File.WriteAllText(optOptions,"<ProfileOptions><Version>1</Version><MetaId>violet-hold</MetaId><StartLegendOne>false</StartLegendOne><LegendRating></LegendRating></ProfileOptions>");
        RejectsBecause(()=>s.Engine().RestoreSavesFromFile(optProfile),"invalid LegendRating","an empty LegendRating element is refused");
        // Listing and explicit restore run the same gates: unsupported schema, damaged catalog, damaged options.
        var sBackups=new Backups(s.Root);
        File.WriteAllText(Path.Combine(s.Saves,"profile.xml"),ProfileXml(99));
        string futureId=sBackups.Create(s.Saves,Path.Combine(s.Client,"BepInEx","config"),"1.0.0");
        File.WriteAllText(Path.Combine(s.Saves,"profile.xml"),ProfileXml(15));
        Check(!s.Engine().ListSaveBackups().Any(b=>b.Id==futureId),"listing hides a backup with an unsupported save schema");
        RejectsBecause(()=>s.Engine().RestoreBackup(futureId),"newer SoloStone version","an explicit restore refuses an unsupported save schema");
        File.Delete(sCatalog);
        string missingCatalogId=sBackups.Create(s.Saves,Path.Combine(s.Client,"BepInEx","config"),"1.0.0");
        File.WriteAllText(sCatalog,goodCatalog);
        Check(!s.Engine().ListSaveBackups().Any(b=>b.Id==missingCatalogId),"listing hides a backup without its catalog");
        RejectsBecause(()=>s.Engine().RestoreBackup(missingCatalogId),"missing its save catalog","an explicit restore refuses a missing catalog");
        File.WriteAllText(sOptions,"<ProfileOptions>broken");
        string badOptionsId=sBackups.Create(s.Saves,Path.Combine(s.Client,"BepInEx","config"),"1.0.0");
        File.WriteAllText(sOptions,goodOptions);
        Check(!s.Engine().ListSaveBackups().Any(b=>b.Id==badOptionsId),"listing hides a backup with damaged slot options");
        RejectsBecause(()=>s.Engine().RestoreBackup(badOptionsId),"profile options file is damaged","an explicit restore refuses damaged slot options");
        // Internal backup gates (#5): an unsupported schema, damaged catalog or damaged options refuse before any
        // backup is created, so nothing unreadable is written and no older good backup is pruned.
        int sBefore=new Backups(s.Root).List().Length;
        File.WriteAllText(Path.Combine(s.Saves,"profile.xml"),ProfileXml(99));
        RejectsBecause(()=>s.Engine().BackupSaves(s.Record),"newer SoloStone version","internal backup refuses an unsupported schema");
        Check(new Backups(s.Root).List().Length==sBefore,"a refused internal backup creates no backup folder");
        File.WriteAllText(Path.Combine(s.Saves,"profile.xml"),ProfileXml(15));
        File.WriteAllText(sCatalog,"<ProfileCatalogData>broken");
        RejectsBecause(()=>s.Engine().BackupSaves(s.Record),"save catalog is damaged","internal backup refuses a damaged catalog");
        File.WriteAllText(sCatalog,goodCatalog);
        File.WriteAllText(sOptions,"<ProfileOptions>broken");
        RejectsBecause(()=>s.Engine().BackupSaves(s.Record),"profile options file is damaged","internal backup refuses damaged slot options");
        Check(new Backups(s.Root).List().Length==sBefore,"refused internal backups never prune existing ones");
        File.WriteAllText(sOptions,goodOptions);
        // Manual ID restore of an empty-manifest backup (#2): an unlisted saves/profile.xml dropped into the backup
        // folder must never make it pass, because only manifest files are staged and validated.
        string emptySaves=Path.Combine(s.Base,"empty-saves"); Directory.CreateDirectory(emptySaves);
        string emptyId=new Backups(s.Root).Create(emptySaves,Path.Combine(s.Client,"BepInEx","config"),"1.0.0");
        string emptyBackup=new Backups(s.Root).PathOf(emptyId);
        Directory.CreateDirectory(Path.Combine(emptyBackup,"saves"));
        File.WriteAllText(Path.Combine(emptyBackup,"saves","profile.xml"),ProfileXml(15));
        Check(!s.Engine().ListSaveBackups().Any(b=>b.Id==emptyId),"listing hides an empty-manifest backup with an unlisted save");
        RejectsBecause(()=>s.Engine().RestoreBackup(emptyId),"contains no saves","a manual restore refuses an empty-manifest backup with an unlisted save");
        FsOps.DeleteTree(emptyBackup);
        // Export target names (#7): only .zip (any casing) may be written, and a refusal writes nothing.
        string sTxt=Path.Combine(s.Base,"backup.txt");
        RejectsBecause(()=>s.Engine().BackupSavesToFile(s.Record,sTxt),"Choose a .zip file name","a non-.zip export name is refused");
        Check(!File.Exists(sTxt),"a refused export name writes no file");
        RejectsBecause(()=>s.Engine().BackupSavesToFile(s.Record,Path.Combine(s.Base,"backup")),"Choose a .zip file name","an extensionless export name is refused");
        Check(!File.Exists(Path.Combine(s.Base,"backup")),"an extensionless export writes no file");
        string sUpper=Path.Combine(s.Base,"backup.ZIP");
        s.Engine().BackupSavesToFile(s.Record,sUpper);
        Check(File.Exists(sUpper),"an upper-case .ZIP export name is accepted");
        File.Delete(sUpper);
        void BadScalar(string field,string label) {
            string body=ProfileXml(15,extra:field,rootAttr:" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"");
            // Live tree: backup and portable backup refuse.
            File.WriteAllText(Path.Combine(s.Saves,"profile.xml"),body);
            RejectsBecause(()=>s.Engine().BackupSaves(s.Record),"cannot be read","internal backup refuses "+label);
            RejectsBecause(()=>s.Engine().BackupSavesToFile(s.Record,sZip),"cannot be read","portable backup refuses "+label);
            // Hash-valid backup copy: hidden from listing and refused by an explicit restore.
            string badId=sBackups.Create(s.Saves,Path.Combine(s.Client,"BepInEx","config"),"1.0.0");
            File.WriteAllText(Path.Combine(s.Saves,"profile.xml"),ProfileXml(15));
            Check(!s.Engine().ListSaveBackups().Any(b=>b.Id==badId),"listing hides a backup holding "+label);
            RejectsBecause(()=>s.Engine().RestoreBackup(badId),"cannot be read","an explicit restore refuses "+label);
            FsOps.DeleteTree(sBackups.PathOf(badId));
        }
        BadScalar("<PendingRewardPresentationId></PendingRewardPresentationId>","an empty PendingRewardPresentationId");
        BadScalar("<PendingRewardPresentationId xsi:nil=\"true\" />","a nil PendingRewardPresentationId");
        // Missing mandatory V13+ progression/deck-library fields (ClassXp / NextCustomDeckId) are refused.
        File.WriteAllText(Path.Combine(s.Saves,"profile.xml"),"<LocalProfileData><Version>15</Version><PackRevealPending>false</PackRevealPending></LocalProfileData>");
        RejectsBecause(()=>s.Engine().BackupSavesToFile(s.Record,sZip),"cannot be read","a V15 profile without ClassXp/NextCustomDeckId is refused");
        // A new game field is opaque to the launcher. Export and restore must preserve it byte for byte.
        string extended=ProfileXml(15,extra:"<SeasonCashIns><LocalSeasonCashIn><Season>2</Season></LocalSeasonCashIn></SeasonCashIns>");
        File.WriteAllText(Path.Combine(s.Saves,"profile.xml"),extended);
        s.Engine().BackupSavesToFile(s.Record,sZip);
        File.WriteAllText(Path.Combine(s.Saves,"profile.xml"),ProfileXml(15));
        s.Engine().RestoreSavesFromFile(sZip);
        Check(File.ReadAllText(Path.Combine(s.Saves,"profile.xml"))==extended,"portable restore preserves new game fields");
        File.WriteAllText(Path.Combine(s.Saves,"profile.xml"),ProfileXml(15));
        // SandboxPortraitGrants requires AllCosmetics=true in profile-options.xml.
        string cosDir=Path.Combine(s.Base,"cos"); Directory.CreateDirectory(cosDir);
        string cosProfile=Path.Combine(cosDir,"profile.xml"), cosOptions=Path.Combine(cosDir,"profile-options.xml");
        File.WriteAllText(cosProfile,ProfileXml(15,extra:"<SandboxPortraitGrants><string>HERO_01a</string></SandboxPortraitGrants>"));
        File.WriteAllText(cosOptions,OptionsXml());
        RejectsBecause(()=>s.Engine().RestoreSavesFromFile(cosProfile),"does not enable AllCosmetics","SandboxPortraitGrants requires AllCosmetics=true");
        File.WriteAllText(cosOptions,"<ProfileOptions><Version>1</Version><MetaId>violet-hold</MetaId><AllCosmetics>true</AllCosmetics></ProfileOptions>");
        s.Engine().RestoreSavesFromFile(cosProfile);
        // Unresolved catalog recovery (.tmp or .bak beside missing profiles.xml) is refused instead of treated as pure legacy.
        var rec=NewFixture(temp);
        FsOps.DeleteTree(Path.Combine(rec.Saves,"profiles"));
        File.Delete(Path.Combine(rec.Saves,"profiles.xml"));
        File.WriteAllText(Path.Combine(rec.Saves,"profiles.xml.bak"),"damaged");
        RejectsBecause(()=>rec.Engine().BackupSavesToFile(rec.Record,Path.Combine(rec.Base,"rec.zip")),"catalog write was interrupted","missing profiles.xml beside profiles.xml.bak is refused");
        File.Delete(Path.Combine(rec.Saves,"profiles.xml.bak"));
        File.WriteAllText(Path.Combine(rec.Saves,"profiles.xml.tmp"),"damaged");
        RejectsBecause(()=>rec.Engine().BackupSavesToFile(rec.Record,Path.Combine(rec.Base,"rec.zip")),"catalog write was interrupted","missing profiles.xml beside profiles.xml.tmp is refused");
        FsOps.DeleteTree(rec.Base);
        // Rollback refuses an incomplete save tree (catalog with missing profiles, no SavePayload) rather than treating it as empty.
        var rb=NewFixture(temp);
        Check(Update(rb,"2.0.0").Outcome==UpdateOutcome.Swapped,"swap for incomplete-rollback check");
        rb.Engine().ReportHealth(HealthOutcome.Confirmed,null);
        var rbBackups=new Backups(rb.Root);
        string rbGood=rbBackups.List().Single().Id;
        FsOps.DeleteTree(rb.Saves);
        WriteRel(rb.Saves,"profiles.xml",CatalogXml("legacy"));
        string rbIncomplete=rbBackups.Create(rb.Saves,Path.Combine(rb.Client,"BepInEx","config"),"2.0.0");
        WriteRel(rb.Saves,"profile.xml",ProfileXml(16));
        var rbOffer=rb.Engine().Rollback();
        Check(rbOffer.Outcome==RollbackOutcome.SaveSchemaTooNew && rbOffer.BackupId==rbGood,"rollback skips an incomplete catalog-only backup");
        RejectsBecause(()=>rb.Engine().RestoreRollbackBackup(rbIncomplete),"no longer available for rollback","rollback restore refuses an incomplete catalog-only backup");
        FsOps.DeleteTree(rb.Base);
        // Cross-platform case-colliding config folder paths (config/Foo/a + config/foo/b) must fail before publishing
        // the restore journal on case-insensitive filesystems, leaving live saves untouched.
        if(OperatingSystem.IsMacOS() || OperatingSystem.IsWindows()) {
            var ci=NewFixture(temp);
            string ciLive=TreeHash(ci.Saves);
            string ciZip=Path.Combine(ci.Base,"case-collide.zip");
            string ciProfile=ProfileXml(15);
            var ciEntries=new Dictionary<string,string> {
                {"saves/profile.xml",ciProfile}, {"config/Foo/a.cfg","alpha"}, {"config/foo/b.cfg","beta"}
            };
            var ciHashes=ciEntries.ToDictionary(kv=>kv.Key,kv=>ContentHash(kv.Value));
            ciEntries["backup.json"]=PortableManifest("20260101T000000000Z-1.0.0",ciHashes);
            WritePortableZip(ciZip,ciEntries);
            RejectsBecause(()=>ci.Engine().RestoreSavesFromFile(ciZip),"does not match its manifest on this filesystem","case-colliding config dirs refuse before publishing the journal");
            Check(!ci.Engine().RestorePending && TreeHash(ci.Saves)==ciLive,"a refused case-collision restore leaves no pending journal and touches no live saves");
            FsOps.DeleteTree(ci.Base);
        }
        // Legacy root profiles run only with default, non-sandbox options (#4): sandbox receipts refuse a pure
        // legacy root profile.xml and the catalogued "legacy" slot, for export, internal backup and restore.
        string SandboxBody()=>ProfileXml(15,extra:"<SandboxPortraitGrants><string>CARD_BACK</string></SandboxPortraitGrants>");
        string PortableZipOf(Backups backups,string backupId,string outPath) {
            string dir=backups.PathOf(backupId);
            using(var archive=System.IO.Compression.ZipFile.Open(outPath,System.IO.Compression.ZipArchiveMode.Create))
                foreach(string file in Safety.Tree(dir))
                    archive.CreateEntryFromFile(file,file.Substring(dir.Length+1).Replace(Path.DirectorySeparatorChar,'/'));
            return outPath;
        }
        var l=NewFixture(temp);
        FsOps.DeleteTree(Path.Combine(l.Saves,"profiles"));
        File.Delete(Path.Combine(l.Saves,"profiles.xml"));
        string lZip=Path.Combine(l.Base,"legacy.zip");
        File.WriteAllText(Path.Combine(l.Saves,"profile.xml"),SandboxBody());
        RejectsBecause(()=>l.Engine().BackupSavesToFile(l.Record,lZip),"cannot be restored as a legacy root profile","export refuses a sandboxed pure legacy root profile");
        RejectsBecause(()=>l.Engine().BackupSaves(l.Record),"cannot be restored as a legacy root profile","internal backup refuses a sandboxed pure legacy root profile");
        string lId=new Backups(l.Root).Create(l.Saves,Path.Combine(l.Client,"BepInEx","config"),"1.0.0");
        RejectsBecause(()=>l.Engine().RestoreBackup(lId),"cannot be restored as a legacy root profile","ID restore refuses a sandboxed pure legacy root profile");
        RejectsBecause(()=>l.Engine().RestoreSavesFromFile(PortableZipOf(new Backups(l.Root),lId,Path.Combine(l.Base,"legacy-sandbox.zip"))),"cannot be restored as a legacy root profile","zip restore refuses a sandboxed pure legacy root profile");
        // The same pure legacy tree without sandbox receipts still restores whole.
        File.WriteAllText(Path.Combine(l.Saves,"profile.xml"),ProfileXml(15));
        string lGoodZip=l.Engine().BackupSavesToFile(l.Record,lZip).BackupDirectory;
        l.Engine().RestoreSavesFromFile(lGoodZip);
        Check(File.ReadAllText(Path.Combine(l.Saves,"profile.xml"))==ProfileXml(15),"a clean pure legacy zip restores");
        // Catalogued "legacy" slot: same refusal for the root profile behind the catalog.
        var cat=NewFixture(temp);
        string catZip=Path.Combine(cat.Base,"catalogued.zip");
        File.WriteAllText(Path.Combine(cat.Saves,"profile.xml"),SandboxBody());
        RejectsBecause(()=>cat.Engine().BackupSavesToFile(cat.Record,catZip),"cannot be restored as a legacy root profile","export refuses a sandboxed catalogued legacy slot");
        string catId=new Backups(cat.Root).Create(cat.Saves,Path.Combine(cat.Client,"BepInEx","config"),"1.0.0");
        RejectsBecause(()=>cat.Engine().RestoreBackup(catId),"cannot be restored as a legacy root profile","ID restore refuses a sandboxed catalogued legacy slot");
        FsOps.DeleteTree(l.Base); FsOps.DeleteTree(cat.Base);
        FsOps.DeleteTree(s.Base);
    }

    static void ServiceTests(string temp) {
        var rootKey=new TestKey(); var signing=new TestKey();
        var config=UpdateConfig.From(rootKey.Public,signing.Public,"owner/repo",0);
        var f=NewFixture(temp);
        var latest=BuildRelease(f,"2.0.0");
        string zip=ZipOf(f,"2.0.0");
        var http=new FakeHttp();
        Action<string,long> publish=(json,seq)=>{ http.Add(RawBase+"release-manifest.json",Utf8(json)); http.Add(RawBase+"release-manifest.json.minisig",SignManifest(signing,json,seq)); };
        string manifest=ManifestJson(1,"2.0.0","SoloStone-2.0.0.zip",latest.Asset.Size,latest.Asset.Sha256,15);
        publish(manifest,1);
        http.Redirect("https://github.com/owner/repo/releases/download/v2.0.0/SoloStone-2.0.0.zip","https://objects.githubusercontent.com/asset");
        http.Add("https://objects.githubusercontent.com/asset",File.ReadAllBytes(zip));
        var engine=f.Engine(); var service=new UpdateService(f.Root,config,http,engine);
        var none=CancellationToken.None;
        // Not configured / off: no request at all.
        var off=new UpdateService(f.Root,UpdateConfig.From("","","",0),http,engine).Check(none);
        Check(off.State==UpdateState.NotConfigured && off.Message==UpdateConfig.NotConfigured && http.Requests.Count==0,"unconfigured build never touches the network");
        Settings.Save(f.Root,new Settings { CheckForUpdates=false });
        Check(service.Check(none).State==UpdateState.Off && service.Apply(false,none).Outcome==UpdateOutcome.Nothing && http.Requests.Count==0,"off switch: no request");
        Settings.Save(f.Root,new Settings { CheckForUpdates=true });
        // Full path.
        var status=service.Check(none);
        Check(status.State==UpdateState.Available && status.Latest.Version=="2.0.0" && status.Installed=="1.0.0","newer signed version offered");
        Check(status.Message=="SoloStone 2.0.0 is available","the signed release offer has no trailing period");
        var result=service.Apply(false,none);
        Check(result.Outcome==UpdateOutcome.Swapped && InstallRecord.Load(f.Root).ReleaseVersion=="2.0.0" && File.ReadAllText(Path.Combine(f.App,"SoloStone.exe"))=="launcher 2.0.0","signed update installs end to end");
        Check(http.Requests.All(u=>u.StartsWith("https://",StringComparison.Ordinal)) && http.Requests.All(u=>UpdateClient.PinnedHosts.Contains(new Uri(u).Host)),"every request stayed on the pinned hosts");
        Check(service.Check(none).State==UpdateState.UpToDate,"a pending health check blocks nothing, and the same version is not offered");
        engine.ReportHealth(HealthOutcome.Confirmed,null);
        Check(service.Check(none).State==UpdateState.UpToDate,"same version not offered again");
        // Failures keep the last verified values and never throw.
        var s=new ManifestStore(f.Root,config);
        Check(s.Current().Seq==1,"last verified kept");
        http.Routes.Remove(RawBase+"release-manifest.json");
        var failed=service.Check(none); Check(failed.State==UpdateState.Failed && s.Current().Seq==1,"offline keeps the last verified manifest");
        http.Routes[RawBase+"release-manifest.json"]=()=>throw new System.Net.WebException("no route");
        var offline=service.Check(none); Check(offline.State==UpdateState.Failed && offline.Message=="Couldn't check for updates.","network exception becomes a status, read as offline");
        http.Add(RawBase+"release-manifest.json",Utf8(ManifestJson(1,"9.0.0")));
        var forged=service.Check(none);
        Check(forged.State==UpdateState.Failed && s.Current().Latest.Version=="2.0.0","bad signature changes nothing");
        // A forged file must not read like being offline (lab flow 2026-11-07: the reason had been dropped).
        Check(forged.Message.StartsWith("Update refused: ") && forged.Message.ToLowerInvariant().Contains("signature"),"a bad signature says the update was refused and why: "+forged.Message);
        // A revocation reaches a store that still trusts the compiled key, without any rotation.
        var fresh=NewFixture(temp); var freshHttp=new FakeHttp(); var freshConfig=UpdateConfig.From(rootKey.Public,signing.Public,"owner/repo",0);
        string revokeJson=ManifestJson(2,"2.0.0"); freshHttp.Add(RawBase+"release-manifest.json",Utf8(revokeJson)); freshHttp.Add(RawBase+"release-manifest.json.minisig",SignManifest(signing,revokeJson,2));
        var freshService=new UpdateService(fresh.Root,freshConfig,freshHttp,fresh.Engine());
        Check(freshService.Check(none).State==UpdateState.Available,"no statement published: the compiled key works");
        var revoke=Statement(rootKey,new TestKey(),1,signing.IdHex);
        freshHttp.Add(RawBase+"signing-key.json",revoke.File); freshHttp.Add(RawBase+"signing-key.json.minisig",revoke.Signature);
        string afterRevoke=ManifestJson(3,"2.0.0"); freshHttp.Add(RawBase+"release-manifest.json",Utf8(afterRevoke)); freshHttp.Add(RawBase+"release-manifest.json.minisig",SignManifest(signing,afterRevoke,3));
        var revokedCheck=freshService.Check(none);
        Check(revokedCheck.State==UpdateState.Failed && revokedCheck.Message.StartsWith("Update refused: ") && File.ReadAllText(InstallerLog.PathOf(fresh.Root)).Contains("revoked"),"a revoked compiled key is refused as soon as the statement is published");
        // Replay and downgrade through the service.
        publish(ManifestJson(5,"3.0.0"),5); service.Check(none);
        publish(ManifestJson(4,"9.0.0"),4);
        Check(service.Check(none).State==UpdateState.Failed && s.Current().Seq==5,"seq replay refused through the service");
        publish(ManifestJson(6,"1.5.0"),6);
        Check(service.Check(none).State==UpdateState.UpToDate,"signed older version is never offered");
        // Tampered asset: the download fails, the install stays.
        string code=f.Code;
        publish(ManifestJson(7,"3.0.0","SoloStone-3.0.0.zip",9,new string('A',64)),7);
        http.Add("https://github.com/owner/repo/releases/download/v3.0.0/SoloStone-3.0.0.zip",Utf8("evil data"));
        var evil=service.Apply(false,none);
        Check(evil.Outcome==UpdateOutcome.Failed && f.Code==code,"tampered asset leaves the install alone");
        // Status report: local facts for the launcher window.
        var report=StatusReport.Build(f.Root,engine,TestedClient.Compiled(),config,new NoBindingManifest(),null);
        Check(report.Installed && report.ReleaseVersion=="2.0.0" && report.PreviousVersion=="1.0.0" && report.ClientPath==f.Client && report.LatestVersion=="3.0.0" && report.UpdatesConfigured && report.Backups.Length==1,"status report");
        Check(report.Verdict.Kind==VerdictKind.Allow && !report.Verdict.Exact && report.Verdict.TestedVersion=="37.2.0","status includes the live verdict: "+report.Verdict.Message);
        var parsed=JsonBytes.Parse<StatusReport>(Encoding.UTF8.GetBytes(report.ToJson()));
        Check(parsed.ReleaseVersion=="2.0.0" && parsed.Verdict.Kind==VerdictKind.Allow,"status --json round trip");
        var empty=StatusReport.Build(Path.Combine(temp,"status-none"),new UpdateEngine(Path.Combine(temp,"status-none"),new FakeHost { SaveRoot=Path.Combine(temp,"status-saves") }),TestedClient.Compiled(),config,new NoBindingManifest(),null);
        Check(!empty.Installed && empty.InstallProblem!=null,"status without an install");
        // check-client: installed copy, explicit folder, broken record.
        var viaRoot=CheckClient.Run(f.Root,null,TestedClient.Compiled(),config,new NoBindingManifest(),null);
        Check(viaRoot.Kind==VerdictKind.Allow && !viaRoot.Exact && viaRoot.Provisional,"check-client reads the installed copy");
        Check(CheckClient.Run(f.Root,f.Client,TestedClient.Compiled(),config,new NoBindingManifest(),new[]{"Quit Battle.net"}).Kind==VerdictKind.Block,"wizard check blocks on a safety failure");
        Check(CheckClient.Run(Path.Combine(temp,"status-none"),null,TestedClient.Compiled(),config,new NoBindingManifest(),null).Kind==VerdictKind.Block,"check-client without an install blocks");
        // Signed list reaches the gate through a real manifest.
        var facts=ClientFacts.Read(f.Client);
        var signed=ManifestJson(8,"3.0.0",tested:"{\"version\":\"37.2.0\",\"files\":{"+string.Join(",",facts.Files.Select(r=>"\""+r.Key+"\":\""+r.Value+"\""))+"}}");
        publish(signed,8); service.Check(none);
        Check(CheckClient.Run(f.Root,null,TestedClient.Compiled(),config,new NoBindingManifest(),null).Exact,"signed tested list makes this client exactly tested");
        var blocked=ManifestJson(9,"3.0.0",knownBad:"{\"files\":{"+string.Join(",",facts.Files.Select(r=>"\""+r.Key+"\":\""+r.Value+"\""))+"}}");
        publish(blocked,9); service.Check(none);
        Check(CheckClient.Run(f.Root,null,TestedClient.Compiled(),config,new NoBindingManifest(),null).Kind==VerdictKind.Block,"signed known-bad list blocks this exact client");
        // Rotation through the service.
        var newKey=new TestKey(); string rotated=ManifestJson(10,"3.0.0");
        http.Add(RawBase+"release-manifest.json",Utf8(rotated)); http.Add(RawBase+"release-manifest.json.minisig",SignManifest(newKey,rotated,10));
        var statement=Statement(rootKey,newKey,1,signing.IdHex);
        http.Add(RawBase+"signing-key.json",statement.File); http.Add(RawBase+"signing-key.json.minisig",statement.Signature);
        service.Check(none); Check(s.Current().Seq==10,"rotated signing key fetched and verified through the service");
    }
    static (Fixture Fixture,LatestRelease Release,string Source) CoupledFixture(string temp) {
        var f=NewFixture(temp);
        string source=Path.Combine(f.Base,"retail update");
        FakeClient(source,"38.0.0");
        f.Host.FreeClientBytes=100*1024L*1024*1024;
        f.Host.Staged=ClientPolicy.Blocked("The existing copy has incompatible bindings.");
        f.Host.Staged.ClientMismatch=true;
        f.Host.StagedSource=folder=>ClientVersion.Read(folder)=="38.0.0"
            ? new Verdict { KindName="Allow", FoundVersion="38.0.0", Message="Matches staged release" }
            : ClientPolicy.Blocked("This folder does not match the staged release.");
        var release=BuildRelease(f,"2.0.0");
        f.Engine().Stage(ZipOf(f,"2.0.0"),release);
        return (f,release,source);
    }
    static ClientUpgradeOptions StandaloneUpgrade(Fixture f,string version) {
        string source=Path.Combine(f.Base,"standalone retail");
        var tested=FakeClient(source,version);
        return new ClientUpgradeOptions { Root=f.Root, Source=source, Bundle=f.App, SaveRoot=f.Saves,
            Check=Policy(tested), FreeBytesOverride=100*1024L*1024*1024 };
    }

    static void ClientThenReleaseRollback(string temp) {
        var f=NewFixture(temp,clientVersion:"37.0.0");
        var options=StandaloneUpgrade(f,"37.2.0");
        Check(Update(f,"2.0.0").Outcome==UpdateOutcome.Swapped,"transition app update keeps the 37.0 copy");
        var engine=f.Engine();
        string before=f.Code;
        RejectsBecause(()=>ClientUpgrade.Upgrade(options),"finish its update","an unconfirmed app update protects its client");
        Check(f.Code==before && engine.Journal.Phase==SwapJournal.Swapped,"standalone refusal keeps the unconfirmed app pair");
        engine.ReportHealth(HealthOutcome.Confirmed,null);
        Check(engine.PreviousVersion()=="1.0.0","37.0 pair can initially roll back its app release");
        ClientUpgrade.Upgrade(options);
        Check(engine.PreviousVersion()==null && engine.Rollback().Outcome==RollbackOutcome.NoPrevious
            && ClientUpgrade.BackupInfo(f.Root)?.CanRestore==true,"standalone 37.0 backup goes before the app rollback");
        var restored=ClientUpgrade.RestoreBackup(f.Root,new string[0]);
        Check(restored.Record.ReleaseVersion=="2.0.0" && restored.Record.ClientVersion=="37.0.0"
            && engine.PreviousVersion()=="1.0.0","restoring 37.0 re-enables archived app rollback");
        Check(engine.Rollback().Outcome==RollbackOutcome.Done && InstallRecord.Load(f.Root).ReleaseVersion=="1.0.0"
            && ClientVersion.Read(f.Client)=="37.0.0","second rollback restores the original app on 37.0");

        var low=NewFixture(temp,clientVersion:"37.0.0");
        var tight=StandaloneUpgrade(low,"37.2.0");
        Update(low,"2.0.0");
        var lowEngine=low.Engine();
        lowEngine.ReportHealth(HealthOutcome.Confirmed,null);
        tight.FreeBytesOverride=Installer.SourceFiles(tight.Source).Sum(file=>new FileInfo(file).Length)+TargetCheck.Headroom-1;
        tight.AllowNoRollback=true;
        Check(!ClientUpgrade.Upgrade(tight).BackupCreated && lowEngine.PreviousVersion()==null
            && lowEngine.Rollback().Outcome==RollbackOutcome.NoPrevious,"low-space client replacement invalidates the old app rollback");

        var (coupled,release,source)=CoupledFixture(temp);
        var coupledEngine=coupled.Engine();
        coupledEngine.Apply(release,false,source:source);
        coupledEngine.ReportHealth(HealthOutcome.Confirmed,null);
        Check(coupledEngine.PreviousVersion()=="1.0.0","confirmed coupled rollback initially has its full backup");
        ClientUpgrade.Upgrade(StandaloneUpgrade(coupled,"38.0.1"));
        Check(coupledEngine.PreviousVersion()==null && ClientUpgrade.BackupInfo(coupled.Root)?.CanRestore==true,
            "a newer standalone backup takes the reused backup path");
        ClientUpgrade.RestoreBackup(coupled.Root,new string[0]);
        Check(ClientVersion.Read(coupled.Client)=="38.0.0" && !Directory.Exists(coupled.Record.Backup)
            && coupledEngine.PreviousVersion()==null && coupledEngine.Rollback().Outcome==RollbackOutcome.NoPrevious,
            "the paired rollback stays unavailable after its old backup was replaced and consumed");

        var stale=NewFixture(temp,clientVersion:"37.0.0");
        ClientUpgrade.Upgrade(StandaloneUpgrade(stale,"37.2.0"));
        Update(stale,"2.0.0");
        var staleEngine=stale.Engine();
        Check(ClientUpgrade.BackupInfo(stale.Root)?.CanRestore==false,"a standalone restore cannot change the pending app pair");
        staleEngine.ReportHealth(HealthOutcome.Confirmed,null);
        Check(staleEngine.PreviousVersion()=="1.0.0" && ClientUpgrade.BackupInfo(stale.Root)?.CanRestore==false,
            "standalone backup from an older app release remains deletable but does not displace a valid app rollback");
        RejectsBecause(()=>ClientUpgrade.RestoreBackup(stale.Root,new string[0]),"different SoloStone release",
            "direct restore cannot install an older release's payload into a newer app");
        Check(staleEngine.Rollback().Outcome==RollbackOutcome.Done && ClientUpgrade.BackupInfo(stale.Root)?.CanRestore==true,
            "returning to the previous app release makes its standalone backup usable again");
    }

    static void CoupledTests(string temp) {
        ClientThenReleaseRollback(temp);
        var (f,release,source)=CoupledFixture(temp);
        var engine=f.Engine();
        string oldClient=TreeHash(f.Client), oldApp=TreeHash(f.App), saved=TreeHash(f.Saves), retail=TreeHash(source);
        var offer=engine.Apply(release,false);
        Check(offer.Outcome==UpdateOutcome.NeedsClientUpgrade && engine.Held()==null && Directory.Exists(engine.StagedApp(release.Version)),
            "staged binding mismatch offers combined upgrade and keeps stage");
        Check(!engine.PlanClientUpgrade(release.Version,f.Record.Source).Ready,"old retail folder refused by new launcher");
        Check(engine.PlanClientUpgrade(release.Version,source).Ready && f.Host.LastSource==source,"source checked by staged launcher");
        WriteRel(source,"extra.exe","additional program");
        Check(!engine.PlanClientUpgrade(release.Version,source).Ready,"new executable cannot inherit a missing firewall rule");
        File.Delete(Path.Combine(source,"extra.exe"));
        Check(engine.Apply(release,false,source:source).Outcome==UpdateOutcome.Swapped && f.Host.HelperResult.Outcome==UpdateOutcome.Swapped,
            "both upgrades run in one helper");
        var installed=InstallRecord.Load(f.Root);
        Check(installed.ReleaseVersion=="2.0.0" && installed.ClientVersion=="38.0.0" && ClientVersion.Read(f.Client)=="38.0.0",
            "coupled commit publishes release and client");
        Check(TreeHash(installed.Backup)==oldClient && TreeHash(f.Saves)==saved && TreeHash(source)==retail,
            "coupled commit retains old client and preserves saves and retail source");
        Check(File.ReadAllText(Safety.Child(f.Client,"BepInEx/plugins/SoloStone.Plugin.dll"))=="plugin 2.0.0","new client carries the staged payload");
        engine.ReportHealth(HealthOutcome.Confirmed,null);
        Check(engine.Rollback().Outcome==RollbackOutcome.Done && TreeHash(f.Client)==oldClient && TreeHash(f.App)==oldApp
            && InstallRecord.Load(f.Root).ReleaseVersion=="1.0.0" && TreeHash(f.Saves)==saved,
            "manual rollback restores both old trees after health confirmation");

        var (tight,tightRelease,tightSource)=CoupledFixture(temp);
        tight.Host.FreeClientBytes=0;
        var tightEngine=tight.Engine();
        string tightCode=tight.Code;
        Check(tightEngine.PlanClientUpgrade(tightRelease.Version,tightSource).Space==UpgradeSpaceKind.Insufficient
            && tightEngine.Apply(tightRelease,false,source:tightSource).Outcome==UpdateOutcome.Refused && tight.Host.HandOffs==0
            && tight.Code==tightCode && !tightEngine.JournalActive,"coupled upgrade never discards the old copy to make space");
        var partialStage=tight.Record.Stage;
        WriteRel(partialStage,InstallRecord.Marker,tight.Record.InstallId);
        WriteRel(partialStage,"partial.dat",new string('x',4096));
        tight.Host.FreeClientBytes=tightEngine.PlanClientUpgrade(tightRelease.Version,tightSource).RequiredBytes-4096;
        tightEngine=tight.Engine();
        Check(tightEngine.PlanClientUpgrade(tightRelease.Version,tightSource).Ready && Directory.Exists(partialStage),
            "retry can reclaim its abandoned staging copy while leaving read-only preflight intact");
        tight.Host.FreeClientBytes=100*1024L*1024*1024;
        tight.Host.Busy=ClientPolicy.BattleRunning;
        Check(tightEngine.Apply(tightRelease,false,source:tightSource).Outcome==UpdateOutcome.Refused
            && tight.Code==tightCode && tight.Host.HandOffs==0,"running Battle.net refuses a combined upgrade");
        tight.Host.Busy=null;
        tightEngine=tight.Engine();
        var sourceCheck=tight.Host.StagedSource;
        tight.Host.StagedSource=folder=>new Verdict { KindName="Allow", Provisional=true };
        Check(!tightEngine.PlanClientUpgrade(tightRelease.Version,tightSource).Ready,"unproven bindings refuse a coupled upgrade");
        tight.Host.StagedSource=sourceCheck;
        tight.Host.Prepared=ClientPolicy.Blocked("A copied DLL is incompatible.");
        tightEngine.Apply(tightRelease,false,source:tightSource);
        Check(tight.Host.HelperResult.Outcome==UpdateOutcome.Failed && tight.Code==tightCode && !tightEngine.JournalActive
            && !Directory.Exists(tight.Record.Stage),"prepared binding check stops before live pair changes");
        tight.Host.HandOffs=0;
        tight.Host.Staged=ClientPolicy.Blocked("Unsafe client folder.");
        Check(tightEngine.Apply(tightRelease,false).Outcome==UpdateOutcome.Held && tight.Host.HandOffs==0,
            "a non-binding safety block never offers a client upgrade");

        foreach(string point in new[]{"client:start:1","client:moved:1","client:start:2","client:moved:2","record:saved","exe:replaced"}) {
            var (broken,update,updatedSource)=CoupledFixture(temp);
            string before=broken.Code;
            var crashing=broken.Engine(at=> { if(at==point) throw new SimulatedCrash(); });
            Throws<SimulatedCrash>(()=>crashing.Apply(update,false,source:updatedSource),"combined upgrade can crash at "+point);
            var recovered=broken.Engine();
            recovered.Resume();
            if(point=="exe:replaced") {
                Check(InstallRecord.Load(broken.Root).ClientVersion=="38.0.0" && recovered.Journal.Phase==SwapJournal.Swapped,
                    "recovery finishes the coupled commit after launcher replacement");
                recovered.ReportHealth(HealthOutcome.Failed,"failed first launch");
            }
            Check(broken.Code==before && !recovered.JournalActive && !Directory.Exists(broken.Record.Backup),
                "recovery restores exact old pair after "+point);
        }

        foreach(string point in new[]{"client:start:0","client:moved:0","client:retire-prior","client:retired-prior","client:retired-prior-record"}) {
            var (broken,update,updatedSource)=CoupledFixture(temp);
            var prior=new ClientBackupRecord { Schema=ClientBackupRecord.CurrentSchema, InstallId=broken.Record.InstallId,
                ClientVersion="37.0.0", BackupPath=broken.Record.Backup, Files=broken.Record.Files, Payload=broken.Record.Payload };
            WriteRel(prior.BackupPath,InstallRecord.Marker,broken.Record.InstallId);
            WriteRel(prior.BackupPath,"previous.txt","prior backup");
            Atomic.Save(ClientUpgrade.BackupRecordPath(broken.Root),prior);
            string backupHash=TreeHash(prior.BackupPath), before=broken.Code;
            var crashing=broken.Engine(at=> { if(at==point) throw new SimulatedCrash(); });
            Throws<SimulatedCrash>(()=>crashing.Apply(update,false,source:updatedSource),"existing backup crash at "+point);
            var recovered=broken.Engine();
            recovered.Resume();
            if(point.StartsWith("client:retir",StringComparison.Ordinal)) {
                Check(recovered.Journal.Phase==SwapJournal.Swapped && ClientUpgrade.LoadBackup(broken.Root)==null
                    && ClientVersion.Read(prior.BackupPath)=="37.2.0","committed recovery retires only the older backup");
                recovered.ReportHealth(HealthOutcome.Failed,"failed first launch");
                Check(broken.Code==before,"committed rollback still restores the immediate previous pair");
            } else {
                Check(broken.Code==before && TreeHash(prior.BackupPath)==backupHash && ClientUpgrade.LoadBackup(broken.Root)?.ClientVersion=="37.0.0",
                    "precommit undo restores the previously retained backup and metadata");
            }
            Check(!Directory.Exists(ClientUpgrade.PriorBackup(broken.Record)),"temporary backup path cleaned during recovery");
        }

        var (damaged,damagedRelease,damagedSource)=CoupledFixture(temp);
        var damagedEngine=damaged.Engine();
        damagedEngine.Apply(damagedRelease,false,source:damagedSource);
        string updated=damaged.Code;
        WriteRel(damaged.Record.Backup,"Hearthstone.exe","broken");
        RejectsBecause(()=>damagedEngine.ReportHealth(HealthOutcome.Failed,"first launch failed"),"previous client copy is missing or damaged",
            "damaged backup refuses automatic rollback");
        Check(damaged.Code==updated && damagedEngine.Journal.Phase==SwapJournal.Swapped,
            "refused automatic rollback keeps the current pair intact");
    }

    static void EngineTests(string temp) {
        Atomic.FlushToDisk=false;
        SaveScanTests(temp);
        StageRefusals(temp);
        CoupledTests(temp);
        HoldAndGateTests(temp);
        BackupTests(temp);
        CrashMatrix(temp,true,AfterCrash.ShortcutResume);
        CrashMatrix(temp,false,AfterCrash.ShortcutResume);
        CrashMatrix(temp,true,AfterCrash.SetupRerun);
        CrashMatrix(temp,true,AfterCrash.Uninstall);
        IdenticalLauncher(temp);
        ReadOnlyConfigUpdate(temp);
        ReadOnlyTempRollback(temp);
        HandOffRules(temp);
        PendingHealthTests(temp);
        HealthTests(temp);
        RunningExeTests(temp);
        var fixture=NewFixture(temp);
        var release=BuildRelease(fixture,"2.0.0");
        var engine=fixture.Engine();
        engine.Stage(ZipOf(fixture,"2.0.0"),release);
        using(var cancel=new CancellationTokenSource()) {
            fixture.Host.DuringStagedCheck=cancel.Cancel;
            Throws<OperationCanceledException>(()=>engine.Apply(release,false,cancel.Token),"cancel while checking the staged launcher");
            Check(fixture.Host.HandOffs==0 && !engine.JournalActive,"cancel during the staged check leaves the installation alone");
        }
        fixture.Host.DuringStagedCheck=null;
        using(var cancel=new CancellationTokenSource()) {
            Throws<OperationCanceledException>(()=>engine.Apply(release,false,cancel.Token,cancel.Cancel),"cancel queued at the handoff boundary");
            Check(fixture.Host.HandOffs==0 && !engine.JournalActive,"late cancel wins before handing off the swap");
        }
        RollbackTests(temp);
        ServiceTests(temp);
    }
}
