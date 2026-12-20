using System;
using System.IO;
using System.Linq;

namespace SoloStone
{
    internal sealed class Options
    {
        static string PreviewRoot(string name) {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,Environment.SpecialFolderOption.DoNotVerify);
            if (string.IsNullOrEmpty(local)) throw new InvalidOperationException("Windows could not locate your local application folder.");
            return Path.Combine(local,name);
        }
        internal void ValidatePreviewRoot() {
            var root = Root;
            Safety.NoLinks(root);
            string record = File.Exists(Path.Combine(root,"install.json")) ? "install.json" : "install.pending.json";
            if (File.Exists(Path.Combine(root,record))) {
                var copy = InstallRecord.ReadRecord(root,record);
                SandboxIdentity.CheckCopy(copy, Sandbox, copy.InstallId);
            } else if (File.Exists(Path.Combine(root,"install.pending.json.tmp"))) {
                throw new InvalidOperationException("Preview setup stopped before saving its installation record. Close SoloStone, rename the folder "
                    + FirewallPlan.Quote(root) + " to an unused name, then run SoloStone.exe setup " + InstallRecord.CommandTarget(root,Sandbox)
                    + ". Copy your saves folder back from the renamed folder before playing. No files were removed.");
            } else if (Command != "setup") {
                throw new InvalidOperationException("Run setup with the same preview switch first.");
            } else if (Directory.Exists(root) && Directory.GetFileSystemEntries(root).Any(entry =>
                !new[]{"reports","saves","backups"}.Contains(Path.GetFileName(entry), StringComparer.OrdinalIgnoreCase))) {
                throw new InvalidOperationException("The preview location is already occupied. No files were removed.");
            }
        }

        internal string Sandbox;
        internal string SaveFolder => Sandbox == null ? PublicNames.SaveRoot(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))
            : Path.Combine(Root, PublicNames.SavesFolder);
        internal string Command="launch", Source, ClientPath, BackupId, UpdatesSwitch, Uninstaller, App, Version, FilePath, Root=DefaultRoot();
        internal int WaitPid; internal bool StartAppAfter, HookBuild, NoSetup, AfterHelper; internal string ClientReference, OutFolder;
        internal static string DefaultRoot() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SoloStone");
        internal bool Quiet, Apply, Remove, DryRun, DeleteSaves, Inno, Json, CheckOnly, AcceptWarning, NoRollback, Prepared, RollbackBackup;
        // The command line a launcher hands its work to. Parse below is the other half; a test round-trips the two.
        internal static string HelperArguments(string command,string root,string version,int waitPid,string source=null,bool acceptWarning=false)
            => command+(version==null?"":" --version "+version)+" --root "+FirewallPlan.Quote(root)+" --wait-pid "+waitPid
                +(source==null?"":" --source "+FirewallPlan.Quote(source))+(acceptWarning?" --accept-warning":"");
        internal static Options Parse(string[] args) {
            var o=new Options(); int i=0;
            Func<string,string> value=name=>{ if(++i>=args.Length) throw new InvalidOperationException(name+" needs a value."); return args[i]; };
            if(args.Length>0 && !args[0].StartsWith("--")) { o.Command=args[0]; i=1; }
            for(;i<args.Length;i++) switch(args[i]) {
                case "--sandbox":
                case "--modded":
                    if (o.Sandbox != null) throw new InvalidOperationException("Choose one preview mode.");
                    o.Sandbox = args[i] == "--sandbox" ? SandboxIdentity.Trial : SandboxIdentity.Mods;
                    break;
                case "--source": o.Source=value("--source"); break;
                case "--client": o.ClientPath=value("--client"); break;
                case "--root": o.Root=value("--root"); break;
                case "--app": o.App=value("--app"); break;
                case "--id": o.BackupId=value("--id"); break;
                case "--updates": o.UpdatesSwitch=value("--updates"); break;
                case "--version": o.Version=value("--version"); break;
                case "--client-reference": o.ClientReference=value("--client-reference"); break;
                case "--hook-build": o.HookBuild=true; break;
                case "--out": o.OutFolder=value("--out"); break;
                case "--file": o.FilePath=value("--file"); break;
                case "--no-setup": o.NoSetup=true; break;
                case "--after-helper": o.AfterHelper=true; break;
                case "--wait-pid": { int pid; if(!int.TryParse(value("--wait-pid"),out pid)) throw new InvalidOperationException("--wait-pid needs a process id."); o.WaitPid=pid; break; }
                case "--quiet": o.Quiet=true; break;
                case "--apply": o.Apply=true; break;
                case "--remove": o.Remove=true; break;
                case "--dry-run": o.DryRun=true; break;
                case "--delete-saves": o.DeleteSaves=true; break;
                case "--inno": o.Inno=true; break;
                case "--json": o.Json=true; o.Quiet=true; break;
                case "--prepared": o.Prepared=true; break;
                case "--check-only": o.CheckOnly=true; break;
                case "--accept-warning": o.AcceptWarning=true; break;
                case "--no-rollback": o.NoRollback=true; break;
                case "--rollback": o.RollbackBackup=true; break;
                default: throw new InvalidOperationException("Unknown option: "+args[i]);
            }
            if(!new[]{"setup","wizard","launch","firewall","uninstall","update","upgrade-client","delete-client-backup","rollback","restore-backup","backup-saves","check-client","status","settings","check-payload","check-release","finish-swap","finish-undo","preflight","preflight-uninstall","recover"}.Contains(o.Command))
                throw new InvalidOperationException("Commands: wizard, launch, setup, recover, firewall, uninstall, update, upgrade-client, delete-client-backup, rollback, restore-backup, backup-saves, check-client, status, settings.");
            if(o.Command=="wizard" && (o.Quiet || o.Json)) throw new InvalidOperationException("The setup wizard is a window. Use setup --quiet --source <folder> from a script.");
            if(o.Source!=null && o.Command!="setup" && o.Command!="check-client" && o.Command!="upgrade-client" && o.Command!="update" && o.Command!="finish-swap") throw new InvalidOperationException("--source requires setup, upgrade-client, update, finish-swap or check-client.");
            if(o.ClientPath!=null && o.Command!="setup") throw new InvalidOperationException("--client is only valid with setup.");
            if(o.App!=null && o.Command!="preflight" && o.Command!="preflight-uninstall" && o.Command!="check-payload") throw new InvalidOperationException("--app requires preflight.");
            if((o.DeleteSaves || o.Inno) && o.Command!="uninstall") throw new InvalidOperationException("Uninstall options require the uninstall command.");
            if((o.Apply || o.Remove || o.DryRun) && o.Command!="firewall") throw new InvalidOperationException("Firewall options require the firewall command.");
            if(o.Json && o.Command!="check-client" && o.Command!="status") throw new InvalidOperationException("--json requires check-client or status.");
            if(o.Prepared && (o.Command!="check-client" || o.Source==null)) throw new InvalidOperationException("--prepared requires check-client --source.");
            if(o.CheckOnly && o.Command!="update") throw new InvalidOperationException("--check-only requires the update command.");
            if(o.AcceptWarning && o.Command!="setup" && o.Command!="launch" && o.Command!="update" && o.Command!="upgrade-client" && o.Command!="finish-swap") throw new InvalidOperationException("--accept-warning requires setup, launch, update, upgrade-client or finish-swap.");
            if(o.NoRollback && o.Command!="upgrade-client") throw new InvalidOperationException("--no-rollback requires upgrade-client.");
            if(o.BackupId!=null && o.Command!="restore-backup") throw new InvalidOperationException("--id requires restore-backup.");
            if(o.FilePath!=null && o.Command!="restore-backup") throw new InvalidOperationException("--file requires restore-backup.");
            if(o.FilePath!=null && (o.BackupId!=null || o.RollbackBackup)) throw new InvalidOperationException("Use restore-backup with --file, or with --id (and optional --rollback), not both.");
            if(o.RollbackBackup && (o.Command!="restore-backup" || o.BackupId==null)) throw new InvalidOperationException("--rollback requires restore-backup --id <id>.");
            if(o.Command=="settings" && o.UpdatesSwitch!="on" && o.UpdatesSwitch!="off") throw new InvalidOperationException("Use settings --updates on or off.");
            if(o.Command=="firewall" && ((o.Apply&&o.Remove) || (!o.Apply&&!o.Remove&&!o.DryRun)))
                throw new InvalidOperationException("Use firewall --apply, --remove or --dry-run.");
            if(o.AfterHelper && o.Command!="launch") throw new InvalidOperationException("--after-helper requires launch.");
            if(o.NoSetup && o.Command!="check-release") throw new InvalidOperationException("--no-setup requires check-release.");
            if(o.OutFolder!=null && o.Command!="check-release" && o.Command!="backup-saves") throw new InvalidOperationException("--out requires check-release or backup-saves.");
            if(o.Command=="check-release" && (o.OutFolder==null || o.Version==null)) throw new InvalidOperationException("Use check-release --out <build folder> --version <version>.");
            if (o.Sandbox != null) {
                if (!new[]{"setup","launch","recover","uninstall"}.Contains(o.Command)
                    || args.Contains("--root") || o.ClientPath != null || o.Inno || o.DeleteSaves || o.AfterHelper)
                    throw new InvalidOperationException("Preview modes use their own copy and saves. Use setup, launch, recover or uninstall without custom paths.");
                o.Root = PreviewRoot(o.Sandbox);
            }
            o.Root=Safety.Canonical(o.Root);
            if (o.Sandbox == null && Path.DirectorySeparatorChar=='\\' && new[]{SandboxIdentity.Trial,SandboxIdentity.Mods}.Any(name =>
                Safety.Within(o.Root, PreviewRoot(name))))
                throw new InvalidOperationException("Use --sandbox or --modded to manage the preview installation.");
            return o;
        }
    }
}
