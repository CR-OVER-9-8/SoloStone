using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SoloStone;

static partial class Program
{
    static void LinuxCliOutput(string temp) {
        static (int Code, string Output, string Error) Invoke(params string[] args) {
            var oldOut=Console.Out; var oldError=Console.Error;
            using var output=new StringWriter(); using var error=new StringWriter();
            try {
                Console.SetOut(output); Console.SetError(error);
                // macOS has no Linux /proc table. Use the same CLI and filesystem with a synthetic idle host there.
                int code=OperatingSystem.IsLinux()?LinuxProgram.Main(args)
                    :LinuxProgram.RunCli(args,prefix=>new FakeHost { Root=prefix.Root, SaveRoot=prefix.SaveRoot });
                return (code,output.ToString(),error.ToString());
            } finally { Console.SetOut(oldOut); Console.SetError(oldError); }
        }

        var help=Invoke("--help");
        Check(help.Code==0 && help.Output.Contains("Usage: solostone") && help.Output.Contains(Texts.FreeNoticeWithUrl)
            && help.Error=="","Linux --help prints the anti-scam notice and project URL");
        Check(help.Output.Contains("list-backups") && help.Output.Contains("restore-backup --id"),"Linux help shows how to find and restore backup IDs");
        if(Path.DirectorySeparatorChar!='/') return; // XDG_CONFIG_HOME expects a Unix absolute path.
        string oldConfig=Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        string oldData=Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        try {
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME",Path.Combine(temp,"no-linux-config"));
            Environment.SetEnvironmentVariable("XDG_DATA_HOME",Path.Combine(temp,"linux-applications-data"));
            foreach(string[] args in new[]{Array.Empty<string>(),new[]{"play"},new[]{"launch"}}) {
                var launch=Invoke(args);
                Check(launch.Code==1 && launch.Output=="" && launch.Error.StartsWith(Texts.FreeNoticeWithUrl+Environment.NewLine)
                    && launch.Error.Contains("not set up yet"),"Linux launch shows the notice before checking setup");
            }
            foreach(string command in new[]{"play","status","check-client"}) {
                var json=Invoke(command,"--json");
                Check(json.Code==1 && json.Output=="" && !json.Error.Contains(Texts.FreeNoticeWithUrl),
                    "--json suppresses the Linux anti-scam notice for "+command);
            }
            string path=Path.Combine(temp,"list-backups-prefix");
            var prefix=new WinePrefix(path,"/usr/bin/wine");
            Directory.CreateDirectory(Path.Combine(path,"drive_c","users","player"));
            Directory.CreateDirectory(Path.Combine(path,"dosdevices"));
            File.CreateSymbolicLink(Path.Combine(path,"dosdevices","c:"),"../drive_c");
            File.CreateSymbolicLink(Path.Combine(path,"dosdevices","z:"),"/");
            File.WriteAllText(Path.Combine(path,"system.reg"),"");
            new LinuxConfig { Prefix=path, Wine="/usr/bin/wine" }.Save();
            var empty=Invoke("list-backups");
            Check(empty.Code==0 && empty.Output.Contains(Texts.NoSaveBackups) && empty.Error=="","Linux reports an empty backup list without starting Wine");

            string client=Path.Combine(prefix.Root,"client");
            string profile=Path.Combine(prefix.SaveRoot,"profile.xml");
            var record=new InstallRecord { Schema=InstallRecord.CurrentSchema, InstallId=Guid.NewGuid().ToString("N"),
                Root=prefix.Root, ClientPath=client, Source=Path.Combine(path,"retail"), ClientVersion="37.0.0",
                ReleaseVersion="0.1.0", Files=new Dictionary<string,string>{{"Hearthstone.exe",new string('A',64)}} };
            WriteRel(client,InstallRecord.Marker,record.InstallId);
            Json.Save(Path.Combine(prefix.Root,"install.json"),record);
            Directory.CreateDirectory(Path.Combine(prefix.Root,"app"));
            Json.Save(Path.Combine(prefix.Root,"app","release.json"),new ReleaseInfo { Schema=1, Version="0.7.0", SaveSchema=23, SourceRevision="test" });
            var backups=new Backups(prefix.Root);
            string CreateBackup(int version) {
                WriteRel(prefix.SaveRoot,"profile.xml",ProfileXml(version));
                WriteRel(client,"BepInEx/config/player.cfg","settings "+version);
                var result=Invoke("backup-saves");
                Check(result.Code==0 && result.Error=="" && result.Output.Contains("backed up to"),"Linux backup-saves reports success");
                var newest=backups.List().First().Id;
                Check(result.Output.Contains(backups.PathOf(newest)),"Linux backup-saves reports its backup folder");
                return newest;
            }
            string older=CreateBackup(14), newer=CreateBackup(15), damaged=CreateBackup(16);
            File.Delete(Path.Combine(backups.PathOf(damaged),"saves","profile.xml"));
            var listed=Invoke("list-backups");
            var rows=listed.Output.Split('\n',StringSplitOptions.RemoveEmptyEntries);
            Check(listed.Code==0 && listed.Error=="" && rows.Length==2 && rows[0].StartsWith(newer+"\t") && rows[1].StartsWith(older+"\t")
                && rows[1].Contains(backups.PathOf(older)),"Linux lists verified backup IDs and folders newest first");
            using (Lease.Open(prefix.Root)) {
                var refusedBackup=Invoke("backup-saves");
                var refusedRestore=Invoke("restore-backup","--id",older);
                Check(refusedBackup.Code==1 && refusedRestore.Code==1 && refusedBackup.Error.Contains("operation is running")
                    && refusedRestore.Error.Contains("operation is running"),"Linux CLI refuses backup and restore while another operation holds the lease");
            }
            Check(File.ReadAllText(profile)==ProfileXml(16) && backups.List().Length==3,"busy CLI leaves saves and backups alone");
            var restored=Invoke("restore-backup","--id",older);
            Check(restored.Code==0 && restored.Error=="" && restored.Output.Contains(older)
                && File.ReadAllText(profile)==ProfileXml(14) && File.ReadAllText(Path.Combine(client,"BepInEx","config","player.cfg"))=="settings 14",
                "Linux restores the selected older ID and its settings");
            string replaced=Directory.GetDirectories(backups.Folder,"replaced-*").Single();
            Check(restored.Output.Contains(replaced) && File.ReadAllText(Path.Combine(replaced,"saves","profile.xml"))==ProfileXml(16)
                && File.ReadAllText(Path.Combine(replaced,"config","player.cfg"))=="settings 16","Linux CLI preserves and reports replaced saves and settings");

            var engine=new UpdateEngine(prefix.Root,new FakeHost { Root=prefix.Root, SaveRoot=prefix.SaveRoot });
            engine.Fault=point=>{ if(point=="restore:aside") throw new SimulatedCrash(); };
            using(Lease.Open(prefix.Root)) {
                Throws<SimulatedCrash>(()=>engine.RestoreBackup(newer),"Linux restore interrupted after moving live saves aside");
                Check(Invoke("uninstall").Code==1 && File.Exists(Path.Combine(prefix.Root,"install.json")) && engine.RestorePending,
                    "Linux uninstall requires the recovery lease");
            }
            var removed=Invoke("uninstall");
            Check(removed.Code==0 && removed.Error=="" && !File.Exists(Path.Combine(prefix.Root,"install.json"))
                && !engine.RestorePending && File.ReadAllText(profile)==ProfileXml(15),
                "Linux uninstall completes the pending restore before removing the installation record");

            // Portable Save-As / Open-File over the CLI.
            var both=Invoke("restore-saves","--id","x","--file",Path.Combine(temp,"a.zip"));
            Check(both.Code==1 && both.Error.Contains("not both"),"Linux restore-saves refuses --file together with --id");
            var missing=Invoke("restore-saves");
            Check(missing.Code==1 && missing.Error.Contains("Use restore-saves --file"),"Linux restore-saves requires --file or --id");
            var wrongOut=Invoke("list-backups","--out",Path.Combine(temp,"x.zip"));
            Check(wrongOut.Code==1 && wrongOut.Error.Contains("--out is only valid with backup-saves"),"Linux --out requires backup-saves");
            var wrongFile=Invoke("list-backups","--file",Path.Combine(temp,"x.zip"));
            Check(wrongFile.Code==1 && wrongFile.Error.Contains("--file is only valid with restore-saves"),"Linux --file requires restore-saves");
            // Uninstall removed the installation record and the copy's marker; the portable commands need both again.
            Json.Save(Path.Combine(prefix.Root,"install.json"),record);
            Directory.CreateDirectory(Path.Combine(prefix.Root,"app"));
            Json.Save(Path.Combine(prefix.Root,"app","release.json"),new ReleaseInfo { Schema=1, Version="0.7.0", SaveSchema=23, SourceRevision="test" });
            WriteRel(client,InstallRecord.Marker,record.InstallId);
            int internalBackups=backups.List().Length;
            string portableZip=Path.Combine(temp,"portable-linux.zip");
            WriteRel(prefix.SaveRoot,"profile.xml",ProfileXml(15));
            var exported=Invoke("backup-saves","--out",portableZip);
            Check(exported.Code==0 && exported.Error=="" && File.Exists(portableZip) && exported.Output.Contains(portableZip)
                && backups.List().Length==internalBackups,"Linux backup-saves --out writes the portable zip with no internal backup; got "+exported.Code+" | "+exported.Error+" | "+exported.Output);
            WriteRel(prefix.SaveRoot,"profile.xml",ProfileXml(16));
            var fileRestored=Invoke("restore-saves","--file",portableZip);
            Check(fileRestored.Code==0 && fileRestored.Error=="" && fileRestored.Output.Contains("portable-linux.zip")
                && File.ReadAllText(profile)==ProfileXml(15),"Linux restore-saves --file restores the portable zip");
            var idRestored=Invoke("restore-saves","--id",older);
            Check(idRestored.Code==0 && idRestored.Error=="" && File.ReadAllText(profile)==ProfileXml(14),"Linux restore-saves --id restores by backup id");
        } finally {
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME",oldConfig);
            Environment.SetEnvironmentVariable("XDG_DATA_HOME",oldData);
            RecordPaths.ToDisk=null; RecordPaths.FromDisk=null;
        }
    }

    const string NetDevHeader="Inter-|   Receive                                                |  Transmit\n"
        +" face |bytes    packets errs drop fifo frame compressed multicast|bytes    packets errs drop fifo colls carrier compressed\n";
    static void LinuxTests(string temp) {
        LinuxCliOutput(temp);
        // The isolation the Linux launcher gives the game: /proc/net/dev lists loopback only. (The no-route canary is the plugin's, in OfflineProbe.)
        string loopback=NetDevHeader+"    lo:       0       0    0    0    0     0          0         0        0       0    0    0    0     0       0          0\n";
        string networked=loopback+"enp13s0: 21758956135 15679490    0  208    0     0          0     45313 5235610294 1811851    0    0    0     0       0          0\n";
        NetworkIsolation.Check(loopback); NetworkIsolation.Check(loopback.Replace("\n","\r\n"));
        Check(string.Join(",",NetworkIsolation.Interfaces(networked))=="lo,enp13s0","interface names read from /proc/net/dev");
        RejectsBecause(()=>NetworkIsolation.Check(networked),"enp13s0","an interface besides loopback is refused and named");
        foreach(string junk in new[]{null,"","lo: 0 0\n",NetDevHeader,NetDevHeader+"  eth0: 1 2\n",NetDevHeader+"no colon here\n"})
            RejectsBecause(()=>NetworkIsolation.Check(junk),"could not read","unreadable or loopback-less /proc/net/dev refused: "+(junk??"null").Replace("\n","|"));
        Check(!NetworkIsolation.UnderWine,"the test host is not Wine");
        // Off Wine there is no /proc to read through Wine's paths, so the Wine protection refuses: it can never pass by accident.
        RejectsBecause(NetworkIsolation.Verify,"could not read","isolation check off Wine refuses");

        // install.json keeps the game's spelling; the Linux launcher maps it to the prefix's folders and back.
        var prefix=new WinePrefix("/x/prefix","/usr/bin/wine");
        if(Path.DirectorySeparatorChar=='/') {
            Check(prefix.ToWine("/x/prefix/drive_c/profiles/a/AppData/Local/SoloStone")==@"C:\profiles\a\AppData\Local\SoloStone","prefix path is the C: drive");
            Check(prefix.ToWine("/x/prefix/drive_c")==@"C:\","drive_c itself is C:\\");
            Check(prefix.ToWine("/mnt/a/games/Hearthstone")==@"Z:\mnt\a\games\Hearthstone","any other path is Z:");
            Check(prefix.ToWine("/x/prefix/drive_cx/y")==@"Z:\x\prefix\drive_cx\y","a sibling of drive_c is not C:");
            Check(prefix.FromWine(@"C:\profiles\a\AppData\Local\SoloStone")=="/x/prefix/drive_c/profiles/a/AppData/Local/SoloStone","C: maps back into the prefix");
            Check(prefix.FromWine(@"c:\users")=="/x/prefix/drive_c/users","drive letters in any case");
            Check(prefix.FromWine(@"Z:\mnt\a\games\Hearthstone")=="/mnt/a/games/Hearthstone","Z: maps back to /");
            foreach(string bad in new[]{null,"",@"D:\games",@"C:\users\..\..\..\etc",@"C:\.\x","relative",@"\\server\share",@"C:/profiles/a",@"C:"})
                Refuses(()=>prefix.FromWine(bad),"record path the Linux launcher can't map: "+(bad??"null"));

            string root=Path.Combine(temp,"linux-record","drive_c","profiles","a","AppData","Local","SoloStone");
            var mapped=new WinePrefix(Path.Combine(temp,"linux-record"),"/usr/bin/wine");
            Directory.CreateDirectory(root);
            var record=new InstallRecord { Schema=InstallRecord.CurrentSchema, InstallId=Guid.NewGuid().ToString("N"), Root=root, Source="/mnt/a/games/Hearthstone",
                ClientPath=Path.Combine(root,"client"), ClientVersion="37.0.0", Files=new Dictionary<string,string>{{"Hearthstone.exe",new string('A',64)}} };
            try {
                RecordPaths.ToDisk=mapped.ToWine; RecordPaths.FromDisk=mapped.FromWine;
                string file=Path.Combine(root,"install.json");
                RecordPaths.ToDisk=path=>path==record.Source ? throw new IOException("injected path conversion failure") : mapped.ToWine(path);
                bool failed=false;
                try { Json.Save(file,record); } catch(Exception ex) when(ex.GetBaseException() is IOException) { failed=true; }
                Check(failed && record.Root==root && record.Source=="/mnt/a/games/Hearthstone" && record.ClientPath==Path.Combine(root,"client"),"failed serialization preserves host paths for retry");
                RecordPaths.ToDisk=mapped.ToWine;
                Json.Save(file,record);
                string text=Encoding.UTF8.GetString(File.ReadAllBytes(file));
                Check(text.Contains(@"C:\\profiles\\a\\AppData\\Local\\SoloStone\\client") && text.Contains(@"Z:\\mnt\\a\\games\\Hearthstone") && !text.Contains(temp),"install.json holds the game's spelling");
                Check(record.Root==root && record.Source=="/mnt/a/games/Hearthstone","saving leaves the launcher's own record in host paths");
                var read=InstallRecord.FromBytes(File.ReadAllBytes(file));
                Check(read.Root==root && read.ClientPath==Path.Combine(root,"client") && read.Source=="/mnt/a/games/Hearthstone","the plain reader maps back");
                var parsed=Json.Read<InstallRecord>(file);
                Check(parsed.Root==root && parsed.ClientPath==Path.Combine(root,"client"),"the data contract reader maps back (update journal)");
            } finally { RecordPaths.ToDisk=path=>path; RecordPaths.FromDisk=path=>path; }
        }
        // DXVK goes into the prefix only, and is switched on by the DLL overrides of the game's launch.
        Check(prefix.Variables(true,true)["WINEDLLOVERRIDES"].EndsWith(";winhttp=n,b;d3d11,dxgi=n,b") && !prefix.Variables(true)["WINEDLLOVERRIDES"].Contains("d3d11"),"DXVK overrides only when DXVK is on");
        Check(!prefix.Variables(false)["WINEDLLOVERRIDES"].Contains("winhttp") && prefix.Variables(false)["WINEDLLOVERRIDES"].Contains("winemenubuilder.exe=d"),"no loader outside the game; no menu entries from Wine");
        string dxvkBundle=Path.Combine(temp,"linux-bundle"), dxvkPrefix=Path.Combine(temp,"linux-prefix");
        Directory.CreateDirectory(Path.Combine(dxvkBundle,"dxvk")); Directory.CreateDirectory(Path.Combine(dxvkPrefix,"drive_c","windows","system32"));
        var dxvkHost=new WinePrefix(dxvkPrefix,"/usr/bin/wine");
        Check(!dxvkHost.InstallDxvk(dxvkBundle),"no DXVK in the download: Wine's own Direct3D");
        foreach(string name in WinePrefix.DxvkFiles) File.WriteAllText(Path.Combine(dxvkBundle,"dxvk",name),"dxvk "+name);
        File.WriteAllText(Path.Combine(dxvkPrefix,"drive_c","windows","system32","dxgi.dll"),"wine's own");
        Check(dxvkHost.InstallDxvk(dxvkBundle) && WinePrefix.DxvkFiles.All(name=>File.ReadAllText(Path.Combine(dxvkPrefix,"drive_c","windows","system32",name))=="dxvk "+name),"DXVK replaces Wine's DLLs in the prefix");
        Check(dxvkHost.InstallDxvk(dxvkBundle),"installing again is a no-op that still says DXVK is on");
        // The IMGUI font goes into the prefix's Fonts folder, which a new prefix may not have yet.
        string prefixFont=Path.Combine(dxvkPrefix,"drive_c","windows","Fonts",WinePrefix.ImguiFont);
        Check(!dxvkHost.InstallImguiFont(dxvkBundle) && !File.Exists(prefixFont),"no font in the download: nothing installed");
        Directory.CreateDirectory(Path.Combine(dxvkBundle,"fonts")); File.WriteAllText(Path.Combine(dxvkBundle,"fonts",WinePrefix.ImguiFont),"font v1");
        Check(dxvkHost.InstallImguiFont(dxvkBundle) && File.ReadAllText(prefixFont)=="font v1","the font goes into the prefix's Fonts folder");
        File.WriteAllText(Path.Combine(dxvkBundle,"fonts",WinePrefix.ImguiFont),"font v2");
        Check(dxvkHost.InstallImguiFont(dxvkBundle) && File.ReadAllText(prefixFont)=="font v2","a newer download replaces it");

        // A new prefix runs "wine wineboot --init" with Wine's own Direct3D: with two params overloads, "wineboot" once became the DXVK log.
        try {
            Sandbox.Command=new[]{"sandbox","--"};
            var boot=prefix.CreateStart();
            Check(boot.FileName=="sandbox" && boot.ArgumentList.SequenceEqual(new[]{"--","/usr/bin/wine","wineboot","--init"}) && (!boot.Environment.TryGetValue("DXVK_LOG_PATH",out string bootLog) || bootLog!="wineboot")
                && !boot.Environment["WINEDLLOVERRIDES"].Contains("d3d11"),"prefix creation runs wineboot --init without DXVK");
            var game=prefix.Start("/x/client",true,@"C:\reports",new[]{"Hearthstone.exe","-x"});
            Check(game.ArgumentList.SequenceEqual(new[]{"--","/usr/bin/wine","Hearthstone.exe","-x"}) && game.Environment["DXVK_LOG_PATH"]==@"C:\reports" && game.Environment["WINEDLLOVERRIDES"].Contains("d3d11"),"the game's start takes the DXVK log folder");
            var plain=prefix.Start("/x",false,"winecfg","/v");
            Check(plain.ArgumentList.SequenceEqual(new[]{"--","/usr/bin/wine","winecfg","/v"}) && !plain.Environment["WINEDLLOVERRIDES"].Contains("d3d11"),"string arguments never bind to the DXVK overload");
        } finally { Sandbox.Command=null; }

        // The shared install code names the Windows launcher's commands; the Linux launcher shows its own.
        string step=LinuxMessages.Adapt(InstallRecord.RecoveryStep("/x/prefix/drive_c/profiles/a/AppData/Local/SoloStone"));
        Check(step.StartsWith("Run solostone recover. ") && !step.Contains("SoloStone.exe") && !step.Contains("--root"),"recovery advice names solostone recover");
        Check(LinuxMessages.Adapt(InstallRecord.MoveAside("/test/SoloStone")).Contains("Run solostone setup again"),"Linux setup after moving an unowned copy");
        Check(LinuxMessages.Adapt("Committed client integrity failed. No files were changed. Run SoloStone.exe uninstall --root \"/r\". Saves stay. Then rerun the installer.")
            =="Committed client integrity failed. No files were changed. Run solostone uninstall. Saves stay. Then run solostone setup again.","uninstall advice names solostone uninstall");
        Check(LinuxMessages.Adapt(Installer.RecoveryComplete).EndsWith("solostone play"),"recovery uses the Linux launch command");
        Check(LinuxMessages.Adapt(InstallRecord.StartOver)=="Run solostone uninstall (your saves stay), then run solostone setup again.","StartOver names solostone uninstall instead of Windows Settings");
        Check(!LinuxMessages.Adapt(Messages.Friendly(new UnauthorizedAccessException())).Contains("Windows") && LinuxMessages.Adapt("Copying files…")=="Copying files…","other messages pass through");

        // Missing or user-less prefixes never throw from HasInstall, so setup can recover after a manual prefix delete.
        Check(!new WinePrefix(Path.Combine(temp,"missing-prefix"),"/usr/bin/wine").HasInstall(),"missing prefix has no install");
        string emptyPrefix=Path.Combine(temp,"empty-prefix"); Directory.CreateDirectory(emptyPrefix); File.WriteAllText(Path.Combine(emptyPrefix,"system.reg"),"");
        Check(!new WinePrefix(emptyPrefix,"/usr/bin/wine").HasInstall(),"prefix without user folder has no install");
        string fullPrefix=Path.Combine(temp,"full-prefix"); string fullRoot=Path.Combine(fullPrefix,"drive_c","users","player","AppData","Local","SoloStone");
        Directory.CreateDirectory(fullRoot); File.WriteAllText(Path.Combine(fullPrefix,"system.reg"),"");
        Check(!new WinePrefix(fullPrefix,"/usr/bin/wine").HasInstall(),"prefix without install.json has no install");
        File.WriteAllText(Path.Combine(fullRoot,"install.json"),"{}");
        Check(new WinePrefix(fullPrefix,"/usr/bin/wine").HasInstall(),"prefix with install.json reports installed");

        // IdleFailures blocks retail Hearthstone as well as Battle.net, Agent and our own wineserver.
        Check(LinuxHost.IdleFailures(new HashSet<string>(StringComparer.Ordinal),false,"srv").Length==0,"no running programs: idle");
        Check(LinuxHost.IdleFailures(new HashSet<string>(StringComparer.Ordinal){"hearthstone.exe"},false,"srv").SequenceEqual(new[]{ClientPolicy.GameRunning}),"running retail Hearthstone is refused");
        Check(LinuxHost.IdleFailures(new HashSet<string>(StringComparer.Ordinal){"hearthstone.exe"},true,"srv").SequenceEqual(new[]{"srv"}),"our own prefix wineserver takes precedence over generic game-running");
        Check(LinuxHost.IdleFailures(new HashSet<string>(StringComparer.Ordinal){"battle.net.exe","agent.exe"},false,"srv").SequenceEqual(new[]{ClientPolicy.BattleRunning}),"Battle.net takes precedence over Agent");

        // The game's console output goes to a log, not the launcher's terminal; arguments, environment and exit code pass through.
        if(File.Exists("/bin/sh")) {
            string log=Path.Combine(temp,"wine output.log"); File.WriteAllText(log,"earlier\n");
            var inner=new System.Diagnostics.ProcessStartInfo("/bin/sh") { UseShellExecute=false, WorkingDirectory=temp };
            foreach(string part in new[]{"-c","echo \"$1|$2|$SOLO_TEST|$(pwd)\"; echo err >&2; exit 46","sh","a b","$HOME \"q\""}) inner.ArgumentList.Add(part);
            inner.Environment["SOLO_TEST"]="set";
            var wrapped=WinePrefix.OutputTo(inner,log); wrapped.RedirectStandardOutput=true; wrapped.RedirectStandardError=true;
            using(var run=System.Diagnostics.Process.Start(wrapped)) {
                string shown=run.StandardOutput.ReadToEnd()+run.StandardError.ReadToEnd(); run.WaitForExit();
                Check(run.ExitCode==46 && shown=="","exit code passes through; nothing reaches the terminal");
            }
            Check(File.ReadAllText(log)=="earlier\na b|$HOME \"q\"|set|"+temp+"\nerr\n","output and errors are appended to the log, arguments and environment intact");
        }

        // The applications-menu entry starts this launcher wherever the player unpacked it, quoted as the Desktop Entry spec asks.
        Check(DesktopEntry.Quote("/mnt/a b/SoloStone/solostone")=="\"/mnt/a b/SoloStone/solostone\"","a path with a space is quoted");
        // Quoting escapes come after the key file's string escapes, so the file holds two backslashes per quoting backslash.
        Check(DesktopEntry.Quote("/x/$HOME`\"\\y")==@"""/x/\\$HOME\\`\\""\\\\y""","$ ` \" and \\ are escaped for both layers");
        RejectsBecause(()=>DesktopEntry.Quote("/games/100%f/solostone"),"holds %","a path with % is refused: GLib and KDE can't start it, %% or not");
        string entry=DesktopEntry.Text("/opt/solo stone/solostone","/opt/solo stone/solostone.png");
        Check(entry.StartsWith("[Desktop Entry]\n") && entry.Contains("\nExec=\"/opt/solo stone/solostone\" play --desktop\n") && entry.Contains("\nIcon=/opt/solo stone/solostone.png\n") && entry.Contains("\nTerminal=false\n"),"desktop entry runs play --desktop with no terminal");
        Check(entry.Contains("\nComment=Play Hearthstone offline against computer opponents. "+Texts.FreeNoticeWithUrl+"\n")
            && entry.Contains("\nActions=project;\n\n[Desktop Action project]\nName=SoloStone on GitHub\nExec=xdg-open "+Texts.ProjectUrl+"\n"),
            "desktop entry shows the anti-scam notice and offers the official project link");

        // Without a terminal, errors and client warnings go to kdialog on KDE and zenity elsewhere, with the message as one argument.
        string tricky="Path <C:\\a & b> \"q\" $HOME";
        var kde=Desktop.Dialogs("error",tricky,true); var gnome=Desktop.Dialogs("confirm",tricky,false);
        Check(kde[0][0]=="kdialog" && kde[1][0]=="zenity" && gnome[0][0]=="zenity" && gnome[1][0]=="kdialog","the desktop's own dialog program first, the other as fallback");
        Check(kde[0].SequenceEqual(new[]{"kdialog","--title","SoloStone","--error",tricky}) && gnome[1].Contains("--warningcontinuecancel"),"kdialog error and continue/cancel dialogs");
        Check(kde[1].Contains("--no-markup") && kde[1].Contains("--text="+tricky) && gnome[0].Contains("--question") && gnome[0].Contains("--no-markup"),"zenity shows < and & as text, not markup");
        if(Path.DirectorySeparatorChar=='/') {
            string oldState=Environment.GetEnvironmentVariable("XDG_STATE_HOME");
            try {
                Environment.SetEnvironmentVariable("XDG_STATE_HOME",Path.Combine(temp,"state"));
                Check(Desktop.LogPath==Path.Combine(temp,"state","solostone","launcher.log"),"the launcher log follows XDG_STATE_HOME");
                Directory.CreateDirectory(Path.GetDirectoryName(Desktop.LogPath)); File.WriteAllText(Desktop.LogPath,"last start\n");
                var log=Desktop.OpenLog(); log("Starting SoloStone…");
                string logged=File.ReadAllText(Desktop.LogPath);
                Check(logged.StartsWith("last start\n") && logged.EndsWith(" Starting SoloStone…\n"),"a second start appends, so it can't wipe the running game's log; lines are time-stamped");
                File.WriteAllText(Desktop.LogPath,new string('x',(int)Desktop.LogLimit+1));
                Desktop.OpenLog()("fresh");
                Check(new FileInfo(Desktop.LogPath+".old").Length==Desktop.LogLimit+1 && File.ReadAllText(Desktop.LogPath).EndsWith(" fresh\n") && new FileInfo(Desktop.LogPath).Length<100,"past the limit the log moves to launcher.log.old");
                Environment.SetEnvironmentVariable("XDG_STATE_HOME","relative/state");
                Check(Desktop.LogPath.EndsWith("/.local/state/solostone/launcher.log"),"a relative XDG_STATE_HOME is ignored, as the spec says");
            } finally { Environment.SetEnvironmentVariable("XDG_STATE_HOME",oldState); }
        }
        Check(!DesktopEntry.Text("/x/solostone",null).Contains("Icon="),"no icon line without an icon");
        Check(InstallRecord.FromBytes(Encoding.UTF8.GetBytes("{\"schema\":2,\"root\":\"/r\",\"clientPath\":\"/r/client\"}")).Root=="/r","unmapped by default");
    }
}
