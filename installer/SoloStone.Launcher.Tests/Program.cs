using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SoloStone;

static partial class Program
{
    static int count;
    static readonly List<string> skipped=new List<string>();
    // Visible in the summary, and fatal with SOLOSTONE_REQUIRE_ALL=1 (installer/test-all.sh sets it).
    static void Skip(string what) { skipped.Add(what); Console.WriteLine("SKIP "+what); }
    static void Check(bool value, string name) { if (!value) throw new Exception(name); System.Threading.Interlocked.Increment(ref count); }
    static void Refuses(Action action, string name) {
        try { action(); } catch (InvalidOperationException) { System.Threading.Interlocked.Increment(ref count); return; }
        throw new Exception("Did not refuse: " + name);
    }
    static void LinkDirectory(string link,string target) {
        if (!OperatingSystem.IsWindows()) { Directory.CreateSymbolicLink(link,target); return; }
        using(var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",
            "/d /c mklink /J \""+link+"\" \""+target+"\"") { UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true })) {
            process.StandardOutput.ReadToEnd(); process.StandardError.ReadToEnd(); process.WaitForExit();
            if(process.ExitCode!=0) throw new Exception("Could not create test junction (exit "+process.ExitCode+")");
        }
    }
    // A file symlink (there is no junction for files). Windows creates one only in Developer Mode or from an elevated prompt;
    // without that the check is skipped, with the reason, and false is returned. Off Windows it always links.
    static bool? fileLinks;
    static bool LinkFile(string link,string target,string what) {
        if (fileLinks==null) {
            string probe=Path.Combine(Path.GetTempPath(),"solostone-link-probe-"+Guid.NewGuid().ToString("N"));
            try { File.CreateSymbolicLink(probe,target); File.Delete(probe); fileLinks=true; }
            catch (Exception e) when (OperatingSystem.IsWindows() && (e is IOException || e is UnauthorizedAccessException)) { fileLinks=false; }
        }
        if (fileLinks==false) { Skip(what+": Windows creates file symlinks only in Developer Mode or from an elevated prompt"); return false; }
        File.CreateSymbolicLink(link,target); return true;
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern bool CreateHardLink(string link,string target,IntPtr security);
    static Func<ClientFacts,Verdict> Policy(TestedClient tested) => facts=>ClientPolicy.Decide(facts,tested,null,null,BindingResult.NotAvailable,null);
    static SetupOptions SetupOf(string source,string root,string bundle,TestedClient tested,string saves,string client=null,bool accept=false) => new SetupOptions {
        Source=source, Root=root, ClientPath=client, Bundle=bundle, SaveRoot=saves, Check=Policy(tested), AcceptedWarning=accept };
    static int Main(string[] args) {
        if (args.Length > 0 && args[0] == "tool") return Tool(args.Skip(1).ToArray());
        string temp = Path.Combine(OperatingSystem.IsMacOS()?"/private/tmp":Path.GetTempPath(), "solostone-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try {
            Atomic.FlushToDisk=false; // A flush per journal save is what makes a swap slow on a Mac, and tests simulate crashes by exception.
            // Fast loop for this swap work: dotnet run -- --retry
            if (args.Contains("--retry")) { EarlyFailures(temp); ReusedBackups(temp); LastSmallRound(temp); FailingSwaps(temp); FinalRoundRelease(temp); KillThenRetry(temp); BusyFiles(temp); Console.WriteLine("PASS " + count + " retry checks"); return 0; }
            if (args.Contains("--preflight")) { AppOnlyPreflight(temp); Console.WriteLine("PASS " + count + " app preflight checks"); return 0; }
            if (args.Contains("--text")) { LocalizedTextTests(temp); Console.WriteLine("PASS " + count + " localized card text checks"); return 0; }
            if (args.Contains("--policy")) { ClientPolicyTests(temp); Console.WriteLine("PASS " + count + " policy checks"); return 0; }
            // Fast loop for window work: dotnet run -- --gui
            if (args.Contains("--gui")) { GuiTests(); HookTests(temp); GuiBoundaryTests(); Console.WriteLine("PASS " + count + " window checks"); return 0; }
            if (args.Contains("--save-backups")) { SaveBackupRestoreTests(temp); PortableRestoreTests(temp); LinuxCliOutput(temp); GuiTests(); Console.WriteLine("PASS " + count + " save backup and window checks"); return 0; }
            if (args.Contains("--upgrade")) { ClientUpgradeTests(temp); CoupledTests(temp); Console.WriteLine("PASS " + count + " client upgrade checks"); return 0; }
            ClientUpgradeTests(temp);
            EarlyFailures(temp);
            ReusedBackups(temp);
            LastSmallRound(temp);
            FailingSwaps(temp);
            KillThenRetry(temp);
            BusyFiles(temp);
            FinalRoundRelease(temp);
            FinalRoundRegistry(temp);
            FinalRoundRecovery(temp);
            FinalRoundHealth(temp);
            LastRoundTests(temp);
            LinuxTests(temp);
            ElevationSourceRegressions();
            LaunchHandshakeTests(temp);
            ConfigRepairTests(temp);
            PreflightRegressions(temp);
            AppOnlyPreflight(temp);
            PhysicalPathRegressions(temp);
            string source = Path.Combine(temp, "源 client"), root = Path.Combine(temp, "install å"), saves = Path.Combine(temp,"HearthstoneOffline");
            var supported = FakeClient(source,"37.0.0");
            Check(Discovery.Find(new[]{Path.Combine(temp,"absent"), source}).Single() == source, "discovery fake folders");
            Safety.Pair(source, root, new string[0]);
            Refuses(()=>Safety.Pair(source, source, new string[0]), "same");
            Refuses(()=>Safety.Pair(source, Path.Combine(source,"child"), new string[0]), "target inside source");
            Refuses(()=>Safety.Pair(source, temp, new string[0]), "source inside target");
            Refuses(()=>Safety.Pair(source, root, new[]{temp}), "registered destination");
            Refuses(()=>Safety.Canonical("relative"), "relative path");
            Refuses(()=>Safety.Canonical(@"D:\Battle"+@"Net\Hearthstone"), "forbidden real install");
            Refuses(()=>Safety.Canonical(@"C:\Us"+@"ers\HSOffline"+@"Probe\AppData\Local\HearthstoneOffline"), "accepted save");
            Hashes.Verify(source,supported.Files);
            string gameFile=Path.Combine(source,"Hearthstone.exe"), originalGame=File.ReadAllText(gameFile);
            File.WriteAllText(gameFile,"wrong");
            Refuses(()=>Hashes.Verify(source,supported.Files), "hash mismatch");
            Check(!Directory.Exists(root), "hash failure makes no target");
            File.WriteAllText(gameFile,originalGame);
            string link = Path.Combine(temp,"junction"); LinkDirectory(link,source);
            Refuses(()=>Safety.Pair(link,root,new string[0]), "junction source");
            Refuses(()=>Safety.Pair(source,Path.Combine(link,"nested"),new string[0]), "junction target ancestor");
            LinkDirectory(Path.Combine(source,"link"), source);
            Refuses(()=>Safety.Tree(source), "nested link"); Directory.Delete(Path.Combine(source,"link"));
            Directory.CreateDirectory(root); Directory.CreateDirectory(Path.Combine(root,"client"));
            var install = new InstallRecord { Schema=InstallRecord.CurrentSchema, InstallId=Guid.NewGuid().ToString("N"), Root=root,
                Source=source, ClientPath=Installer.DefaultClient(root), ClientVersion="37.0.0", Files=new Dictionary<string,string>(supported.Files) };
            Json.Save(Path.Combine(root,"install.json"), install);
            Refuses(()=>InstallRecord.Load(root), "marker missing");
            File.WriteAllText(Path.Combine(root,"client",InstallRecord.Marker), "wrong");
            Refuses(()=>InstallRecord.Load(root), "marker wrong");
            File.WriteAllText(Path.Combine(root,"client",InstallRecord.Marker),install.InstallId);
            Check(InstallRecord.Load(root).ClientVersion=="37.0.0", "schema round trip");
            install.Schema=1; Json.Save(Path.Combine(root,"install.json"),install);
            Refuses(()=>InstallRecord.Load(root), "schema 1 record dropped"); install.Schema=InstallRecord.CurrentSchema; Json.Save(Path.Combine(root,"install.json"),install);
            string exe=Path.Combine(root,"client","Hearthstone.exe"); File.Copy(gameFile,exe);
            install.Files=new Dictionary<string,string>{{"Hearthstone.exe",supported.Files["Hearthstone.exe"]}}; Json.Save(Path.Combine(root,"install.json"),install);
            var commands=FirewallPlan.Create(install,true);
            Check(commands.Length==1 && commands[0].Contains("dir=out") && commands[0].Contains("action=block") && commands[0].Contains(exe), "firewall outbound copy only");
            FirewallRegressions(install,source);
            Check(FirewallPlan.Create(install,false)[0].Contains("delete rule"), "firewall remove");
            Directory.CreateDirectory(saves); File.WriteAllText(Path.Combine(saves,"profile.xml"),"keep");
            Installer.Uninstall(root,new string[0]);
            Check(!Directory.Exists(Path.Combine(root,"client")) && File.ReadAllText(Path.Combine(saves,"profile.xml"))=="keep", "uninstall copy only keeps saves");
            Check(File.ReadAllText(gameFile)==originalGame, "source untouched");
            string bundle=Path.Combine(temp,"bundle"); Directory.CreateDirectory(bundle);
            var payload=new Payload { Schema=1, BepInExVersion="fake", DoorstopVersion="fake", SourceRevision="test", Files=new Dictionary<string,string>() };
            foreach(string relative in new[]{"winhttp.dll","doorstop_config.ini","client.config","BepInEx/unstripped_corlib/mscorlib.dll","BepInEx/core/BepInEx.dll","BepInEx/core/BepInEx.Preloader.dll","BepInEx/core/0Harmony.dll","BepInEx/plugins/SoloStone.Plugin.dll","BepInEx/plugins/SabberStoneCore.dll"}) {
                string file=Path.Combine(bundle,"payload",relative); Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file,"fake "+relative); payload.Files[relative]=Hashes.FileHash(file);
            }
            payload.PluginSha256=payload.Files["BepInEx/plugins/SoloStone.Plugin.dll"];
            payload.EngineSha256=payload.Files["BepInEx/plugins/SabberStoneCore.dll"];
            Json.Save(Path.Combine(bundle,"payload.json"),payload);
            // #186: client.config is the one file a third-party tool rewrites; its refusal names the file,
            // the likely tools and the way out. Every other file keeps the generic integrity message. The way
            // out is the tracker exclusion (#review): advising a read-only file only trades this refusal for
            // update trouble later.
            string payloadFolder=Path.Combine(bundle,"payload");
            string configPath=Path.Combine(payloadFolder,"client.config"), configOriginal=File.ReadAllText(configPath);
            File.WriteAllText(configPath,"a deck tracker rewrote me");
            string configProblem=null;
            try { payload.Verify(payloadFolder); } catch(InvalidOperationException e) { configProblem=e.Message; }
            Check(configProblem!=null && configProblem.Contains("client.config") && configProblem.Contains("Hearthstone Deck Tracker")
                && configProblem.Contains("Firestone") && configProblem.Contains("NetEase Toolbox") && configProblem.Contains("exclude the SoloStone folder")
                && !configProblem.Contains("read-only") && configProblem.Contains("setup again"),
                "a changed client.config names the file, the likely tools and the fixes");
            Check(configProblem.IndexOf("reinstall",StringComparison.OrdinalIgnoreCase)<0,"the client.config refusal keeps the honest setup steps");
            File.WriteAllText(configPath,configOriginal);
            string loaderPath=Path.Combine(payloadFolder,"doorstop_config.ini"), loaderOriginal=File.ReadAllText(loaderPath);
            File.WriteAllText(loaderPath,"changed");
            RejectsBecause(()=>payload.Verify(payloadFolder),"File check failed: doorstop_config.ini. Only the supported, unchanged client","another payload file keeps the generic message");
            File.WriteAllText(loaderPath,loaderOriginal);
            payload.Verify(payloadFolder); Check(true,"the restored payload verifies again");
            RecoveryRegressions(temp,source,bundle,supported,payload,saves);
            ClientIdentityTests(temp,bundle);
            ClientIdentityUninstallTests(temp);
            string endToEnd=Path.Combine(temp,"end to end");
            var wrongClient=new TestedClient { Schema=1, Version="38.0.0", Files=supported.Files };
            Refuses(()=>Installer.Setup(SetupOf(source,endToEnd,bundle,wrongClient,saves)),"setup other major");
            Check(!Directory.Exists(endToEnd),"setup block no destination");
            var otherHashes=new TestedClient { Schema=1, Version="37.1.0", Files=supported.Files.ToDictionary(r=>r.Key,r=>new string('A',64)) };
            Refuses(()=>Installer.Setup(SetupOf(source,endToEnd,bundle,otherHashes,saves)),"setup warning needs acceptance");
            foreach(var flag in new[]{"--modded","--sandbox"}) {
                var preview=SetupOf(source,endToEnd,bundle,otherHashes,saves);
                preview.Sandbox=Options.Parse(new[]{"setup",flag}).Sandbox;
                RejectsBecause(()=>Installer.Setup(preview),"--accept-warning",flag+" setup explains how to accept a version warning");
                foreach(var command in new[]{"setup","launch"})
                    Check(Options.Parse(new[]{command,flag,"--accept-warning"}).AcceptWarning,command+" "+flag+" accepts the suggested option");
            }
            Check(!Directory.Exists(endToEnd),"setup unaccepted warning no destination");
            Directory.CreateDirectory(Path.Combine(source,"BepInEx","plugins")); File.WriteAllText(Path.Combine(source,"BepInEx","plugins","other.dll"),"unsafe source mod");
            File.WriteAllText(Path.Combine(source,"client.config"),"retail config");
            File.WriteAllText(Path.Combine(source,"winhttp.dll"),"other loader");
            string sourceHash=TreeHash(source);
            var installed=Installer.Setup(SetupOf(source,endToEnd,bundle,supported,saves));
            Check(InstallRecord.Load(endToEnd).InstallId==installed.InstallId,"complete setup record and marker");
            Check(!File.Exists(Path.Combine(installed.Client,"BepInEx","plugins","other.dll")),"other mods excluded");
            Check(File.ReadAllText(Path.Combine(installed.Client,"winhttp.dll"))=="fake winhttp.dll","fresh verified loader");
            Check(TreeHash(source)==sourceHash,"setup leaves the player's Hearthstone folder byte-identical");
            installed.Payload.Verify(installed.Client);
            Check(OfflineGuard.IsIsolated(@"TESTPC\HSNative"+"UIProbe","TESTPC",@"C:\hs-native-ui-"+@"prototype\client\Hearthstone.exe",@"C:\Us"+@"ers\HSNative"+@"UIProbe\AppData\Local"),"lab guard still accepts its account");
            Check(!OfflineGuard.IsIsolated(@"TESTPC\player","TESTPC",executable: null, localData: null),"lab guard still rejects player");
            GuardDiagnosisRegressions();
#if SOLOSTONE_INSTALLER
            RuntimeAdmission(installed,endToEnd,source);
#endif
            Refuses(()=>Installer.Setup(SetupOf(source,endToEnd,bundle,supported,saves)),"repeat setup refuses overwrite");
            File.WriteAllText(Path.Combine(installed.Client,InstallRecord.Marker),"wrong");
            Refuses(()=>Installer.Uninstall(endToEnd,new string[0]),"uninstall wrong marker");
            Check(File.Exists(Path.Combine(installed.Client,"Hearthstone.exe")),"uninstall wrong marker preserves copy");
            File.WriteAllText(Path.Combine(installed.Client,InstallRecord.Marker),installed.InstallId);
            Installer.Uninstall(endToEnd,new string[0]);
            string switchFile=Path.Combine(temp,"profile-switch.xml"), run=Guid.NewGuid().ToString("D"), token=Guid.NewGuid().ToString("N");
            File.WriteAllText(switchFile,"<ProfileSwitchRequest><Version>1</Version><RunId>"+run+"</RunId><Token>"+token+"</Token><TargetId>legacy</TargetId></ProfileSwitchRequest>");
            Check(Relaunch.Read(switchFile,run,DateTime.UtcNow)==token,"exit 46 token");
            Refuses(()=>Relaunch.Read(switchFile,Guid.NewGuid().ToString("D"),DateTime.UtcNow),"foreign run token");
            File.SetLastWriteTimeUtc(switchFile,DateTime.UtcNow.AddMinutes(-10));
            Refuses(()=>Relaunch.Read(switchFile,run,DateTime.UtcNow),"stale switch request");
            Refuses(()=>Safety.Child(root,"../escape"),"payload traversal");
            Refuses(()=>Safety.Child(root,"/absolute"),"absolute payload");
            LayoutTests(temp,source,bundle,supported,payload);
            ClientPolicyTests(temp);
            MinisignTests(temp);
            ManifestTests(temp);
            NetworkTests(temp);
            EngineTests(temp);
            PluginSubsetTests(temp);
            LanguageTests(temp);
            TouchUiTests();
            LocalizedTextTests(temp);
            OptionsPanelTests();
            NativeStringsTests(temp);
            DeckStatsTests();
            ClientCheckTests(temp);
            Round2Tests(temp,source,bundle,supported,saves);
            BoundaryTests();
            GuiTests();
            HookTests(temp);
            if(skipped.Count!=0 && Environment.GetEnvironmentVariable("SOLOSTONE_REQUIRE_ALL")=="1") { Console.Error.WriteLine("FAIL: skipped with SOLOSTONE_REQUIRE_ALL=1: "+string.Join("; ",skipped)); return 1; }
            Console.WriteLine("PASS "+count+" installer checks, "+skipped.Count+" skipped"+(skipped.Count==0?"":" ("+string.Join("; ",skipped)+")")); return 0;
        } catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { DeleteTemp(temp); }
    }
    // Some checks load the fixture libraries they craft (Assembly.LoadFile), and the default load context keeps them mapped until
    // this process exits. Windows cannot delete a mapped file, so there the rest is removed and the folder is left with a note.
    static void DeleteTemp(string temp) {
        try { Directory.Delete(temp,true); }
        catch(Exception e) when(OperatingSystem.IsWindows() && (e is IOException || e is UnauthorizedAccessException)) {
            Console.WriteLine("NOTE "+temp+" is left behind: a library the checks loaded is still open ("+e.Message+")");
        }
    }
    // #186 follow-up: the launch repairs the one payload file another tool rewrites or deletes (ConfigRepair, which RunGame calls
    // after the copy is proven ours and before the payload hash check). Every refusal must leave the client untouched, and a repair
    // must put the bytes both manifests verified, atomically, keeping what it replaced in the reports folder.
    static void ConfigRepairTests(string temp) {
        Payload Of(string hash) => new Payload { Files=new Dictionary<string,string>{{ConfigRepair.FileName,hash}} };
        // The agreement itself is pure: one well-formed hash, named by both manifests.
        Payload agrees=Of(new string('a',64));
        Check(ConfigRepair.Agreement(agrees,agrees)==new string('a',64),"the manifests agree on one hash");
        Check(ConfigRepair.Agreement(agrees,Of(new string('A',64)))!=null,"hash agreement ignores case");
        Check(ConfigRepair.Agreement(agrees,Of(new string('b',64)))==null && ConfigRepair.Agreement(agrees,null)==null
            && ConfigRepair.Agreement(null,agrees)==null && ConfigRepair.Agreement(Of("short"),Of("short"))==null,
            "a missing, disagreeing or malformed manifest entry is not repairable");
        // A full install shape: client copy, shipped bundle, reports folder.
        string Setup(string name,string installed,out string client,out string bundle,out string root) {
            root=Path.Combine(temp,"config-repair-"+name);
            client=Path.Combine(root,"client"); bundle=Path.Combine(root,"bundle");
            Directory.CreateDirectory(client); Directory.CreateDirectory(Path.Combine(bundle,"payload"));
            File.WriteAllText(Path.Combine(bundle,"payload",ConfigRepair.FileName),"verified config");
            string hash=Hashes.FileHash(Path.Combine(bundle,"payload",ConfigRepair.FileName));
            if(installed!=null) File.WriteAllText(Path.Combine(client,ConfigRepair.FileName),installed);
            return hash;
        }
        var said=new List<string>();
        // A changed file is repaired from the verified shipped bytes, and what the other tool wrote survives in reports.
        string client,bundle,root,config,hash=Setup("changed","a deck tracker rewrote me",out client,out bundle,out root);
        Payload both=Of(hash);
        Check(ConfigRepair.Apply(client,bundle,both,both,root,said.Add),"a changed client.config is repaired");
        config=Path.Combine(client,ConfigRepair.FileName);
        Check(File.ReadAllText(config)=="verified config" && File.ReadAllText(Path.Combine(bundle,"payload",ConfigRepair.FileName))=="verified config",
            "the verified shipped bytes are in place, and the shipped file itself is untouched");
        Check(File.ReadAllText(Path.Combine(root,"reports",ConfigRepair.BackupName))=="a deck tracker rewrote me",
            "what the other tool wrote is kept outside the client, in reports");
        Check(said.Any(message=>message.Contains("changed client.config")),"the repair says what it is doing");
        // A matching file is not touched at all: not its bytes, not its read-only flag, not its timestamp, and no backup appears.
        hash=Setup("matching","verified config",out client,out bundle,out root); both=Of(hash);
        config=Path.Combine(client,ConfigRepair.FileName);
        File.SetAttributes(config,FileAttributes.ReadOnly); DateTime written=File.GetLastWriteTimeUtc(config);
        said.Clear();
        Check(!ConfigRepair.Apply(client,bundle,both,both,root,said.Add),"a matching client.config needs no repair");
        Check(new FileInfo(config).IsReadOnly && File.GetLastWriteTimeUtc(config)==written && File.ReadAllText(config)=="verified config"
            && !File.Exists(Path.Combine(root,"reports",ConfigRepair.BackupName)) && said.Count==0,
            "a matching read-only client.config is left completely alone");
        // A read-only changed file is replaced with writable verified bytes.
        hash=Setup("read-only-changed","tracker config",out client,out bundle,out root); both=Of(hash);
        config=Path.Combine(client,ConfigRepair.FileName); File.SetAttributes(config,FileAttributes.ReadOnly);
        Check(ConfigRepair.Apply(client,bundle,both,both,root,null),"a read-only changed client.config is repaired");
        Check(File.ReadAllText(config)=="verified config" && !new FileInfo(config).IsReadOnly,"and the repaired file is writable");
        // A missing file is restored, with nothing to back up.
        hash=Setup("missing",null,out client,out bundle,out root); both=Of(hash);
        Check(ConfigRepair.Apply(client,bundle,both,both,root,null),"a missing client.config is restored");
        Check(File.ReadAllText(Path.Combine(client,ConfigRepair.FileName))=="verified config"
            && !File.Exists(Path.Combine(root,"reports",ConfigRepair.BackupName)),"nothing was backed up because nothing was replaced");
        // A tracker can recreate or rewrite the file after the launcher's last read.
        foreach (bool missing in new[]{true,false}) {
            hash=Setup(missing?"recreated":"rewritten",missing?null:"first edit",out client,out bundle,out root);
            both=Of(hash);
            config=Path.Combine(client,ConfigRepair.FileName);
            string backup=Path.Combine(root,"reports",ConfigRepair.BackupName);
            Atomic.PublishFault=target=>{ if(Safety.Same(target,config)) File.WriteAllText(config,"last edit"); };
            try {
                if(missing) {
                    RejectsBecause(()=>ConfigRepair.Apply(client,bundle,both,both,root,null),"retry","a reappearing file stops repair");
                    Check(File.ReadAllText(config)=="last edit" && !File.Exists(backup),"a recreated config survives");
                } else {
                    Check(ConfigRepair.Apply(client,bundle,both,both,root,null) && File.ReadAllText(config)=="verified config"
                        && File.ReadAllText(backup)=="last edit","the backup holds the bytes actually replaced");
                }
            } finally { Atomic.PublishFault=null; }
            Check(Directory.GetFiles(client).Length==1,"no temporary client files after repair");
        }
        // If reports cannot accept the backup, name the retained file and keep the last good report.
        hash=Setup("backup-failed","latest edit",out client,out bundle,out root); both=Of(hash);
        string reports=Directory.CreateDirectory(Path.Combine(root,"reports")).FullName;
        string prior=Path.Combine(reports,ConfigRepair.BackupName);
        File.WriteAllText(prior,"prior report");
        Atomic.PublishFault=target=>{ if(Safety.Same(target,prior)) throw new InvalidOperationException("reports unavailable"); };
        try {
            try { ConfigRepair.Apply(client,bundle,both,both,root,null); throw new Exception("Expected backup failure"); }
            catch(InvalidOperationException e) {
                string retained=Directory.GetFiles(client,"*.previous").Single();
                Check(e.Message.Contains(retained) && File.ReadAllText(retained)=="latest edit"
                    && File.ReadAllText(Path.Combine(client,ConfigRepair.FileName))=="verified config"
                    && File.ReadAllText(prior)=="prior report" && File.Exists(prior+".pending")
                    && !Directory.GetFiles(reports,"*.tmp").Any(),
                    "the last edit is recoverable at the reported path and the prior report survives");
            }
        } finally { Atomic.PublishFault=null; }
        Check(!ConfigRepair.Apply(client,bundle,both,both,root,null) && File.ReadAllText(prior)=="latest edit"
            && !File.Exists(prior+".pending") && Directory.GetFiles(client).Length==1,
            "retry finishes the interrupted backup even though the config already matches");
        // An invalid bundle: the shipped bytes no longer hash to what both manifests name.
        hash=Setup("invalid-bundle","tracker config",out client,out bundle,out root); both=Of(hash);
        File.WriteAllText(Path.Combine(bundle,"payload",ConfigRepair.FileName),"tampered in the app folder");
        RejectsBecause(()=>ConfigRepair.Apply(client,bundle,both,both,root,null),"does not match its manifest","a shipped client.config that fails its hash refuses");
        Check(File.ReadAllText(Path.Combine(client,ConfigRepair.FileName))=="tracker config"
            && !File.Exists(Path.Combine(root,"reports",ConfigRepair.BackupName)),"the refusal changed nothing");
        // Disagreeing manifests: the installed record and the shipped payload name different bytes.
        hash=Setup("disagree","tracker config",out client,out bundle,out root);
        RejectsBecause(()=>ConfigRepair.Apply(client,bundle,Of(hash),Of(new string('c',64)),root,null),"do not agree","disagreeing manifests refuse");
        RejectsBecause(()=>ConfigRepair.Apply(client,bundle,new Payload { Files=new Dictionary<string,string>() },Of(hash),root,null),"do not agree","a record payload without the file refuses");
        var otherBuild=Of(hash);
        otherBuild.Files["winhttp.dll"]=new string('b',64);
        RejectsBecause(()=>ConfigRepair.Apply(client,bundle,Of(hash),otherBuild,root,null),"versions differ","different loader versions cannot repair the copy");
        Check(File.ReadAllText(Path.Combine(client,ConfigRepair.FileName))=="tracker config","and the file is untouched");
        // A locked file: the atomic replace fails, and the refusal leaves the file's bytes and no temp behind.
        hash=Setup("locked","tracker config",out client,out bundle,out root); both=Of(hash);
        config=Path.Combine(client,ConfigRepair.FileName);
        File.SetAttributes(config,FileAttributes.ReadOnly);
        int delay=Atomic.RetryDelayMs; Atomic.RetryDelayMs=1;
        Atomic.PublishFault=held=>{ if(Safety.Same(held,config)) throw new IOException("held by another process"); };
        try { RejectsBecause(()=>ConfigRepair.Apply(client,bundle,both,both,root,null),"could not be restored","a locked client.config fails safely"); }
        finally { Atomic.PublishFault=null; Atomic.RetryDelayMs=delay; }
        Check(File.ReadAllText(config)=="tracker config" && new FileInfo(config).IsReadOnly && !Directory.GetFiles(client,"*.tmp").Any(),"the locked file kept its bytes and no temp was left");
        Check(ConfigRepair.Apply(client,bundle,both,both,root,null)
            && File.ReadAllText(Path.Combine(root,"reports",ConfigRepair.BackupName))=="tracker config"
            && !File.Exists(Path.Combine(root,"reports",ConfigRepair.BackupName+".pending")),
            "a retry after a refused replacement safely restarts repair");
        // Linked paths: a symlink or a hard link is refused, and the link's target is never touched.
        hash=Setup("links","tracker config",out client,out bundle,out root); both=Of(hash);
        config=Path.Combine(client,ConfigRepair.FileName);
        string elsewhere=Path.Combine(root,"elsewhere.txt"); File.WriteAllText(elsewhere,"precious");
        File.Delete(config);
        if(LinkFile(config,elsewhere,"a symlinked client.config is refused")) {
            RejectsBecause(()=>ConfigRepair.Apply(client,bundle,both,both,root,null),"Linked","a symlinked client.config is refused");
            Check(File.ReadAllText(elsewhere)=="precious","the symlink's target is untouched");
            File.Delete(config);
        }
        File.WriteAllText(config,"tracker config");
        if (OperatingSystem.IsWindows()) {
            string alias=Path.Combine(root,"hard-link.txt");
            Check(CreateHardLink(alias,config,IntPtr.Zero),"test hard link created");
            RejectsBecause(()=>ConfigRepair.Apply(client,bundle,both,both,root,null),"shares its bytes","a hard-linked client.config is refused");
            Check(File.ReadAllText(alias)=="tracker config","the original bytes survive");
            File.Delete(alias);
        }
        File.Delete(Path.Combine(bundle,"payload",ConfigRepair.FileName));
        if(LinkFile(Path.Combine(bundle,"payload",ConfigRepair.FileName),elsewhere,"a symlinked shipped client.config is refused"))
            RejectsBecause(()=>ConfigRepair.Apply(client,bundle,both,both,root,null),"Linked","a symlinked shipped client.config is refused");
    }
}
