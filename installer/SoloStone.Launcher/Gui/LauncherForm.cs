using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SoloStone
{
    // The window behind the shortcut: versions, update status, Play, Roll back, the updates switch and Uninstall.
    internal sealed class LauncherForm : Form
    {
        readonly WindowsLauncherOps ops; readonly LauncherModel model; readonly LauncherRunner runner;
        readonly Stack stack = new Stack("launcher.body");
        readonly Label title = new Label { Name = "launcher.title", Text = Texts.AppName, AutoSize = true, UseMnemonic = false };
        readonly WrapText tested = new WrapText("launcher.tested"), yours = new WrapText("launcher.yours"), release = new WrapText("launcher.release");
        readonly WrapText headline = new WrapText("launcher.verdict"), detail = new WrapText("launcher.detail");
        readonly CheckBox accept = Ui.Check("launcher.accept", Texts.PlayWarning);
        readonly WrapText update = new WrapText("launcher.update") { MaxHeight = 160 };
        readonly Font updateStatusFont, updateOfferFont;
        readonly ProgressBar bar = new ProgressBar { Name = "launcher.progress", Style = ProgressBarStyle.Marquee, Height = 16 };
        readonly Button skip = Ui.Button("launcher.skip", Texts.Skip), installUpdate = Ui.Button("launcher.update-confirm", Texts.InstallUpdate),
            updateNow = Ui.Button("launcher.update-now", Texts.UpdateNow), later = Ui.Button("launcher.update-later", Texts.Later), skipVersion = Ui.Button("launcher.update-skip-version", Texts.SkipVersion);
        readonly FlowLayoutPanel updateButtons = new FlowLayoutPanel { Name = "launcher.update-buttons", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
        readonly WrapText notice = new WrapText("launcher.message") { MaxHeight = 240 };
        readonly WrapText protection = new WrapText("launcher.protection");
        readonly Button changeProtection = Ui.Button("launcher.change-protection", Texts.UseSandbox);
        readonly CheckBox switchBox = Ui.Check("launcher.updates-switch", Texts.UpdatesSwitch);
        readonly Row upgradeRow = new Row("upgrade.path", "upgrade.browse", Texts.FolderBrowse);
        readonly Button upgradeRecheck = Ui.Button("upgrade.recheck", Texts.Recheck);
        readonly WrapText upgradeStatus = new WrapText("upgrade.status") { MaxHeight = 200 };
        readonly CheckBox upgradeAccept = Ui.Check("upgrade.accept", Texts.AcceptWarning);
        readonly FlowLayoutPanel upgradeButtons = new FlowLayoutPanel { Name = "upgrade.buttons", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
        readonly Button upgradeGo = Ui.Button("upgrade.go", Texts.UpgradeClientGo), upgradeCancel = Ui.Button("upgrade.cancel", Texts.Cancel);
        readonly WrapText uninstallText = new WrapText("uninstall.text") { Visible = false };
        readonly CheckBox deleteSaves = Ui.Check("uninstall.delete-saves", Texts.UninstallSaves);
        readonly FlowLayoutPanel uninstallButtons = new FlowLayoutPanel { Name = "uninstall.buttons", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
        readonly Button uninstallGo = Ui.Button("uninstall.go", Texts.UninstallGo), uninstallKeep = Ui.Button("uninstall.keep", Texts.UninstallKeep);
        readonly FlowLayoutPanel footer = Ui.Footer("launcher.footer");
        readonly Button play = Ui.Button("launcher.play", Texts.Play), rollback = Ui.Button("launcher.rollback", Texts.RollBack), restore = Ui.Button("launcher.restore-backup", Texts.RestoreBackup),
            backupSaves = Ui.Button("launcher.backup-saves", Texts.BackUpSaves), restoreSaves = Ui.Button("launcher.restore-saves", Texts.RestoreSaves),
            upgradeClient = Ui.Button("launcher.upgrade-client", Texts.UpgradeClient), deleteClientBackup = Ui.Button("launcher.delete-backup", Texts.DeleteClientBackup),
            firewall = Ui.Button("launcher.firewall", Texts.FixFirewall), uninstall = Ui.Button("launcher.uninstall", Texts.Uninstall);
        readonly System.Windows.Forms.Timer retryTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        readonly CancellationTokenSource skipUpdate = new CancellationTokenSource();
        CancellationTokenSource applying, upgrading;
        bool updating, confirmingUninstall, retrying;
        internal string UninstallerPath;
        internal bool DeleteSavesChosen;
        internal int ExitCode => model.ExitCode;

        internal LauncherForm(WindowsLauncherOps ops, bool warningPreAccepted) {
            this.ops = ops;
            model = new LauncherModel(warningPreAccepted);
            runner = new LauncherRunner(model, ops, a => Ui.Post(this, () => { a(); Render(); }));
            Icon = Ui.AppIcon(); Name = "launcher"; Text = Texts.AppName; StartPosition = FormStartPosition.CenterScreen; ClientSize = new Size(560, 520); MinimumSize = new Size(480, 420);
            AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96F, 96F); Font = SystemFonts.MessageBoxFont; MaximizeBox = false;
            title.Font = new Font(Font.FontFamily, Font.Size * 1.6f, FontStyle.Bold);
            var header = new Panel { Name = "launcher.header", Dock = DockStyle.Top, Height = 72, Padding = new Padding(20, 12, 20, 12) };
            var logo = new PictureBox { Name = "launcher.icon", Image = Icon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(44, 44), Location = new Point(20, 12) };
            title.Location = new Point(76, 20); header.Controls.Add(logo); header.Controls.Add(title);
            headline.Font = new Font(Font, FontStyle.Bold);
            updateStatusFont = new Font(Font.FontFamily, Font.Size * 0.9f);
            updateOfferFont = new Font(Font.FontFamily, Font.Size * 1.35f, FontStyle.Bold);
            play.AutoSize = false; play.Size = new Size(180, 48); play.MinimumSize = play.Size;
            play.Font = new Font(Font.FontFamily, Font.Size * 1.15f, FontStyle.Bold); play.FlatStyle = FlatStyle.Flat;
            play.BackColor = Color.FromArgb(35, 97, 169); play.ForeColor = Color.White; play.UseVisualStyleBackColor = false;
            uninstall.FlatStyle = FlatStyle.Flat; uninstall.FlatAppearance.BorderSize = 0; uninstall.ForeColor = Color.FromArgb(65, 90, 120);
            uninstall.MinimumSize = Size.Empty; uninstall.Padding = Padding.Empty;
            updateButtons.Controls.AddRange(new Control[] { skip, updateNow, later, skipVersion, installUpdate });
            upgradeButtons.Controls.AddRange(new Control[] { upgradeGo, upgradeRecheck, upgradeCancel });
            uninstallButtons.Controls.AddRange(new Control[] { uninstallGo, uninstallKeep });
            var fanNotice = new WrapText("launcher.fan-notice") { ForeColor = SystemColors.GrayText, Font = new Font(Font.FontFamily, Font.Size * 0.9f) }; fanNotice.SetText(Texts.FanNotice);
            var freeNotice = new LinkLabel {
                Name = "launcher.free-notice", Text = Texts.FreeNotice, Dock = DockStyle.Bottom, AutoSize = true,
                UseMnemonic = false, Padding = new Padding(16, 0, 16, 12), ForeColor = SystemColors.GrayText,
                Font = fanNotice.Font, MaximumSize = new Size(ClientSize.Width, 0),
                LinkArea = new LinkArea(Texts.FreeNoticePrefix.Length, Texts.ProjectLinkText.Length)
            };
            freeNotice.LinkClicked += (s, e) => {
                try { Process.Start(new ProcessStartInfo(Texts.ProjectUrl) { UseShellExecute = true })?.Dispose(); }
                catch (Win32Exception) {
                    model.Info("Could not open the browser. Visit " + Texts.ProjectUrl);
                    Render();
                }
            };
            ClientSizeChanged += (s, e) => freeNotice.MaximumSize = new Size(ClientSize.Width, 0);
            stack.Controls.AddRange(new Control[] { headline, tested, yours, release, detail, accept, play, update, bar, updateButtons, notice, protection, changeProtection, upgradeRow, upgradeStatus, upgradeAccept, upgradeButtons, switchBox, uninstall, uninstallText, deleteSaves, uninstallButtons, fanNotice });
            foreach (var button in new[] { firewall, backupSaves, restoreSaves, restore, deleteClientBackup, upgradeClient, rollback }) footer.Controls.Add(button);
            stack.Dock = DockStyle.Fill; Controls.Add(stack); Controls.Add(footer); Controls.Add(freeNotice); Controls.Add(header);
            AcceptButton = play;
            retryTimer.Tick += (s, e) => {
                retryTimer.Stop();
                if (!model.ShouldRetryStatus) return;
                retrying = true;
                Task.Run(() => {
                    StatusReport report = null;
                    try { report = runner.RefreshStatus(); } catch (Exception) { }
                    Ui.Post(this, () => { retrying = false; if (model.ShouldRetryStatus && report != null) model.ApplyReport(report); Render(); });
                });
            };
            FormClosed += (s, e) => retryTimer.Dispose();
            Wire();
            FormClosing += (s, e) => { if (!model.CanClose || model.Phase == LauncherPhase.Running) { e.Cancel = true; if (model.Phase == LauncherPhase.Running) { model.Info("SoloStone is running. Quit from the game to close this window."); Render(); } } };
            Shown += (s, e) => { Activate(); AttachHooks(); Render(); BeginStart(); };
        }
        void AttachHooks() {
#if SOLOSTONE_TEST_HOOKS
            TestControl.Attach(this, () => model.Snapshot().ToJson());
#endif
        }
        // A background failure must reach the window; an unobserved task exception would leave it stuck.
        void Background(Action work) {
            Task.Run(() => {
                try { work(); }
                catch (Exception e) { string message = Messages.Friendly(e); Ui.Post(this, () => { model.Failure(message); model.Ready(); Render(); }); }
            });
        }
        void Wire() {
            accept.CheckedChanged += (s, e) => { if (!updating) { model.ConfirmWarning(accept.Checked); Render(); } };
            skip.Click += (s, e) => { (model.Update == UpdateUi.Applying ? applying : skipUpdate).Cancel(); skip.Enabled = false; };
            installUpdate.Click += (s, e) => {
                if (model.CanConfirmUpdate) BeginApply(runner.ConfirmUpdate);
            };
            updateNow.Click += (s, e) => {
                if (model.CanOffer) BeginApply(runner.UpdateNow);
            };
            later.Click += (s, e) => { if (model.CanOffer) { runner.Later(); } };
            skipVersion.Click += (s, e) => { if (model.CanSkipVersion) { model.Busy("Saving your choice…"); Render(); Background(() => runner.SkipVersion()); } };
            play.Click += (s, e) => Play();
            rollback.Click += (s, e) => { if (model.CanRollback) { model.Busy("Rolling back…"); Render(); Background(() => runner.RollBack()); } };
            restore.Click += (s, e) => {
                if (!model.CanRestoreBackup) return;
                string id = model.BackupId;
                if (MessageBox.Show(this, model.RollbackRestoreConfirmation,
                    Texts.RestoreBackup, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.OK)
                    RestoreSelectedBackup(id, rollback: true);
            };
            backupSaves.Click += (s, e) => {
                if (!model.CanBackupSaves) return;
                using (var dialog = new SaveFileDialog {
                    Title = "Back up saves", Filter = "SoloStone save backup (*.zip)|*.zip", DefaultExt = "zip",
                    AddExtension = true, OverwritePrompt = true, FileName = Texts.DefaultBackupFileName()
                }) {
                    if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dialog.FileName)) return;
                    model.Busy("Backing up your saves…"); Render();
                    Background(() => runner.BackupSavesToFile(dialog.FileName));
                }
            };
            restoreSaves.Click += (s, e) => {
                if (!model.CanRestoreSaves) return;
                using (var dialog = new OpenFileDialog {
                    Title = Texts.RestoreSavesTitle,
                    Filter = "SoloStone backups and saves (*.zip;*.xml)|*.zip;*.xml|SoloStone save backup (*.zip)|*.zip|SoloStone profile (*.xml)|*.xml",
                    CheckFileExists = true, Multiselect = false
                }) {
                    if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dialog.FileName)) return;
                    if (MessageBox.Show(this, System.IO.Path.GetFileName(dialog.FileName) + "\r\n\r\n" + Texts.RestoreFileWarning(dialog.FileName),
                        Texts.RestoreSavesTitle, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
                    model.Busy(Texts.RestoringSaves); Render();
                    Background(() => runner.RestoreSavesFromFile(dialog.FileName));
                }
            };
            upgradeClient.Click += (s, e) => {
                if (!model.CanUpgradeClient) return;
                confirmingUninstall = false;
                model.OpenUpgrade();
                upgradeRow.Box.Text = model.UpgradeSource;
                Render();
                CheckUpgradeFolder();
            };
            upgradeRow.Box.TextChanged += (s, e) => { if (!updating && model.UpgradeOpen) { model.EditUpgradeSource(upgradeRow.Box.Text); Render(); } };
            upgradeRow.Action.Click += (s, e) => {
                using (var picker = new FolderBrowserDialog { Description = Texts.FolderHelp, ShowNewFolderButton = false, SelectedPath = System.IO.Directory.Exists(upgradeRow.Box.Text) ? upgradeRow.Box.Text : "" }) {
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    upgradeRow.Box.Text = picker.SelectedPath;
                    CheckUpgradeFolder();
                }
            };
            upgradeRecheck.Click += (s, e) => { if (model.UpgradeOpen && !model.UpgradeChecking) CheckUpgradeFolder(); };
            upgradeAccept.CheckedChanged += (s, e) => { if (!updating) { model.ConfirmUpgradeWarning(upgradeAccept.Checked); Render(); } };
            upgradeCancel.Click += (s, e) => { if (model.UpgradeOpen) { model.CloseUpgrade(); Render(); } };
            upgradeGo.Click += (s, e) => {
                if (!model.CanRunClientUpgrade) return;
                if (model.UpgradePlan.SameBuild && MessageBox.Show(this,
                    "The build is unchanged. Recopy the entire client for repair or language changes? Any previous rollback copy will be replaced."
                    + (model.UpgradePlan.NeedsNoRollbackConfirmation ? "\r\nThe current copy cannot be kept for rollback." : ""),
                    Texts.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                string source = upgradeRow.Box.Text;
                bool acceptWarn = model.UpgradeWarningConfirmed, noRollback = model.UpgradePlan?.Space == UpgradeSpaceKind.NoRollbackOnly;
                upgrading?.Dispose(); upgrading = new CancellationTokenSource();
                var token = upgrading.Token;
                model.Busy(model.CoupledRelease == null ? "Updating your client copy…" : "Preparing the SoloStone and client update…"); Render();
                Background(() => runner.UpgradeClient(source, acceptWarn, noRollback, token));
            };
            deleteClientBackup.Click += (s, e) => { if (model.CanDeleteClientBackup) { model.Busy("Deleting previous client backup copy…"); Render(); Background(() => runner.DeleteClientBackup()); } };
            changeProtection.Click += (s, e) => {
                if (!model.CanChangeProtection || confirmingUninstall) return;
                bool enable = !model.AppContainer;
                model.Busy(enable ? "Checking AppContainer protection…" : "Checking Windows Firewall…");
                Render();
                Background(() => runner.SetProtection(enable));
            };
            firewall.Click += (s, e) => { if (model.CanFixFirewall) { model.Busy("Windows will ask for permission…"); Render(); Background(() => runner.RepairFirewall()); } };
            switchBox.CheckedChanged += (s, e) => { if (!updating && model.CanSwitch) { bool on = switchBox.Checked; Background(() => runner.SetUpdates(on)); } };
            uninstall.Click += (s, e) => { if (model.CanUninstall) { confirmingUninstall = true; Render(); } };
            uninstallKeep.Click += (s, e) => { confirmingUninstall = false; deleteSaves.Checked = false; Render(); };
            uninstallGo.Click += (s, e) => Uninstall();
        }
        void RestoreSelectedBackup(string id, bool rollback = false) {
            model.Busy(Texts.RestoringSaves); Render();
            Background(() => runner.RestoreBackup(id, rollback));
        }
        void CheckUpgradeFolder() {
            string source = upgradeRow.Box.Text;
            Background(() => runner.CheckClientUpgrade(source));
        }
        void BeginStart() {
            Background(() => { runner.Start(skipUpdate.Token); });
        }
        void BeginApply(Func<CancellationToken, Action, bool> apply) {
            applying?.Dispose();
            applying = new CancellationTokenSource();
            var token = applying.Token;
            model.Busy("Installing the update…"); Render();
            // Close the cancellation window on the UI thread before the helper can take over.
            Background(() => apply(token, () => Invoke(new Action(() => {
                if (!token.IsCancellationRequested) { model.UpdateCommitting(); Render(); }
            }))));
        }
        void Play() {
            if (!model.CanPlay) return;
            bool acceptWarning = model.WarningConfirmed;
            Background(() => {
                runner.Play(acceptWarning);
                Ui.Post(this, () => { if (model.Phase == LauncherPhase.Closing) Close(); });
            });
        }
        void Uninstall() {
            if (!confirmingUninstall || !model.CanUninstall) return;
            bool saves = deleteSaves.Checked;
            model.Busy("Removing SoloStone…"); confirmingUninstall = false; Render();
            Background(() => {
                string failure = null, path = null;
                try { path = ops.Uninstall(saves, message => Ui.Post(this, () => { model.Info(message); Render(); })); }
                catch (Exception e) when (Messages.Expected(e)) { failure = Messages.Friendly(e); }
                Ui.Post(this, () => {
                    if (failure != null) { model.Failure(failure); Render(); return; }
                    UninstallerPath = path; DeleteSavesChosen = saves;
                    model.Info(path == null ? "SoloStone was removed." : "Opening the SoloStone uninstaller…");
                    model.Ready(); Close();
                });
            });
        }
        void Render() {
            if (IsDisposed) return;
            updating = true;
            try {
                if (!retrying && model.ShouldRetryStatus) { if (!retryTimer.Enabled) retryTimer.Start(); }
                else retryTimer.Stop();
                bool installed = model.Installed;
                tested.Visible = installed; yours.Visible = installed; release.Visible = installed;
                tested.SetText(model.TestedLine); yours.SetText(model.YourLine); release.SetText(model.VersionLine);
                headline.Visible = model.Phase != LauncherPhase.Starting || installed;
                headline.SetText(model.Phase == LauncherPhase.NotInstalled ? (model.Report?.InstallProblem ?? Texts.NotInstalled) : model.Headline);
                headline.ForeColor = WrapText.VerdictColor(model.Kind);
                bool showUpgrade = model.UpgradeOpen && installed;
                detail.Visible = installed && !showUpgrade && model.Detail.Length != 0; detail.SetText(model.Detail);
                accept.Visible = !showUpgrade && model.ShowWarning; accept.Enabled = model.CanConfirmWarning; accept.Checked = model.WarningConfirmed;
                bool offeringUpdate = !showUpgrade && model.CanOffer;
                update.Font = offeringUpdate ? updateOfferFont : updateStatusFont;
                update.ForeColor = offeringUpdate
                    ? (SystemInformation.HighContrast ? SystemColors.ControlText : Color.FromArgb(24, 104, 59))
                    : SystemColors.GrayText;
                update.GapAfter = offeringUpdate ? 2 : (int?)null;
                update.Visible = !showUpgrade && model.UpdateText.Length != 0; update.SetText(model.UpdateText);
                bar.Visible = model.UpdateBusy;
                updateButtons.Visible = !showUpgrade && (model.CanSkip || model.CanConfirmUpdate || offeringUpdate);
                skip.Visible = model.CanSkip; skip.Enabled = model.CanSkip && !(model.Update == UpdateUi.Applying ? applying : skipUpdate).IsCancellationRequested;
                updateNow.Visible = offeringUpdate; updateNow.Enabled = offeringUpdate;
                later.Visible = offeringUpdate; later.Enabled = offeringUpdate;
                skipVersion.Visible = offeringUpdate; skipVersion.Enabled = model.CanSkipVersion;
                installUpdate.Visible = model.CanConfirmUpdate; installUpdate.Enabled = model.CanConfirmUpdate;
                notice.Visible = model.Notice.Length != 0; notice.SetText(model.Notice);
                notice.ForeColor = model.NoticeIsProblem ? Color.Firebrick : SystemColors.ControlText;
                upgradeRow.Visible = showUpgrade; upgradeStatus.Visible = showUpgrade; upgradeButtons.Visible = showUpgrade;
                upgradeAccept.Visible = showUpgrade && model.UpgradePlan?.NeedsWarningConfirmation == true;
                upgradeAccept.Checked = model.UpgradeWarningConfirmed; upgradeAccept.Enabled = model.Idle && !model.UpgradeChecking;
                if (showUpgrade) {
                    if (upgradeRow.Box.Text.Length == 0 && model.UpgradeSource.Length != 0) upgradeRow.Box.Text = model.UpgradeSource;
                    upgradeStatus.SetText(model.UpgradeStatusText);
                    upgradeStatus.ForeColor = model.UpgradePlan?.Problem != null ? Color.Firebrick : SystemColors.ControlText;
                    upgradeGo.Text = model.UpgradeGoText;
                }
                upgradeRow.Box.Enabled = upgradeRow.Action.Enabled = showUpgrade && model.Idle && !model.UpgradeChecking;
                upgradeGo.Enabled = model.CanRunClientUpgrade; upgradeRecheck.Enabled = showUpgrade && model.Idle && !model.UpgradeChecking; upgradeCancel.Enabled = showUpgrade && model.Idle;
                switchBox.Visible = installed && !showUpgrade && model.Report.UpdatesConfigured; switchBox.Enabled = model.CanSwitch; switchBox.Checked = model.UpdatesOn;
                uninstallText.Visible = confirmingUninstall; uninstallText.SetText(Texts.UninstallAskFor(model.Report?.ClientPath));
                deleteSaves.Visible = confirmingUninstall; uninstallButtons.Visible = confirmingUninstall;
                bool free = !confirmingUninstall && !showUpgrade;
                play.Enabled = model.CanPlay && free; rollback.Visible = model.CanRollback || (installed && (!string.IsNullOrEmpty(model.Report.PreviousVersion) || model.Report.ClientBackupRestorable)); rollback.Enabled = model.CanRollback && free;
                upgradeClient.Visible = installed && free; upgradeClient.Enabled = model.CanUpgradeClient && free;
                deleteClientBackup.Visible = model.HasClientBackup; deleteClientBackup.Text = Texts.DeleteClientBackupText(model.ClientBackupBytes); deleteClientBackup.Enabled = model.CanDeleteClientBackup && free;
                restore.Visible = model.OffersBackup; restore.Enabled = model.CanRestoreBackup && free;
                backupSaves.Visible = installed && free; backupSaves.Enabled = model.CanBackupSaves && free;
                restoreSaves.Visible = installed && free; restoreSaves.Enabled = model.CanRestoreSaves && free;
                protection.Visible = changeProtection.Visible = installed && free;
                protection.SetText(model.Report?.ProtectionProblem ?? (model.AppContainer
                    ? "Offline protection: AppContainer (Beta). " + Texts.SandboxHelp
                    : "Offline protection: Windows Firewall. AppContainer needs no admin prompt and only protects games started through SoloStone."));
                changeProtection.Text = model.AppContainer ? Texts.UseFirewall : Texts.UseSandbox;
                changeProtection.Enabled = model.CanChangeProtection && free;
                firewall.Visible = (model.FirewallProblem || model.Report?.ProtectionProblem != null) && !model.AppContainer; firewall.Enabled = model.CanFixFirewall && free;
                uninstall.Visible = installed && !showUpgrade; uninstall.Enabled = model.CanUninstall && free;
                play.Visible = !showUpgrade && model.Phase != LauncherPhase.NotInstalled;
            } finally { updating = false; }
            stack.PerformLayout();
        }
        protected override void Dispose(bool disposing) {
            if (disposing) { skipUpdate.Dispose(); applying?.Dispose(); upgrading?.Dispose(); }
            base.Dispose(disposing);
            if (disposing) { updateStatusFont?.Dispose(); updateOfferFont?.Dispose(); }
        }
    }
}
