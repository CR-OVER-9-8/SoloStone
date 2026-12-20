using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace SoloStone
{
    public partial class LauncherWindow : Window
    {
        readonly MacLauncherBackend backend;
        readonly DispatcherTimer retryTimer;
        InstallRecord record;
        Verdict verdict;
        ClientBackupInfo clientBackup;
        MacStatus currentStatus;
        ClientUpgradePlan upgradePlan;
        string offeredVersion;
        bool busy;
        bool gameRunning;
        bool recoveryBlocked;
        bool upgradeChecking;
        bool updatingToggle;
        bool checkedUpdatesOnce;
        CancellationTokenSource updateCheckCts;
        CancellationTokenSource upgradeCts;

        public LauncherWindow() : this(new MacLauncherBackend()) { }

        public LauncherWindow(MacLauncherBackend backend)
        {
            this.backend = backend;
            InitializeComponent();

            retryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            retryTimer.Tick += (_, _) =>
            {
                if (busy || gameRunning || verdict?.RetryRunning != true)
                {
                    retryTimer.Stop();
                    return;
                }
                RefreshStatus(syncPayload: true, checkUpdates: false);
            };

            Closing += OnWindowClosing;
            RefreshStatus(syncPayload: true, checkUpdates: true);
        }

        void OnWindowClosing(object sender, WindowClosingEventArgs e)
        {
            if (gameRunning)
            {
                e.Cancel = true;
                ShowNotice("SoloStone is running. Quit from the game to close this window.", isError: false);
                return;
            }
            if (busy)
            {
                e.Cancel = true;
                ShowNotice("Please wait for the current operation to finish.", isError: false);
                return;
            }
            retryTimer.Stop();
            try { updateCheckCts?.Cancel(); } catch { }
            try { upgradeCts?.Cancel(); } catch { }
        }

        void RefreshStatus(bool syncPayload = false, bool checkUpdates = false)
        {
            busy = true;
            UpdateButtonsEnabled();
            HeadlineText.Text = "Checking installation…";

            Task.Run(() =>
            {
                // Whatever LoadStatus raises, the posted callback always runs: the busy flag is always cleared,
                // the error is shown and the buttons are re-enabled, so the window is never stuck.
                Exception failure = null;
                MacStatus status = null;
                try { status = backend.LoadStatus(syncPayload); }
                catch (Exception ex) { failure = ex; }
                Dispatcher.UIThread.Post(() =>
                {
                    busy = false;
                    if (failure != null)
                    {
                        // An unexpected status error is an unknown state: it must never enable Run Setup.
                        record = null;
                        verdict = null;
                        clientBackup = null;
                        currentStatus = null;
                        recoveryBlocked = true;
                        ShowNotice(failure.Message, isError: true);
                        UpdateButtonsEnabled();
                        return;
                    }
                    record = status.Record;
                    currentStatus = status;
                    verdict = status.Verdict;
                    clientBackup = status.ClientBackup;
                    recoveryBlocked = status.RecoveryBlocked;

                    if (!string.IsNullOrEmpty(status.RecoveryNote))
                        ShowNotice(status.RecoveryNote, isError: false);
                    else if (!string.IsNullOrEmpty(status.SyncedVersion))
                        ShowNotice("Updated SoloStone files to " + status.SyncedVersion + ".", isError: false);

                    if (record == null)
                    {
                        // A missing record is "not set up" only when nothing waits on recovery: an interrupted
                        // transaction or a copy recovery could not finish keeps setup closed (MacStatus.SetupOffered).
                        bool blocked = recoveryBlocked || verdict?.RetryRunning == true;
                        if (verdict?.RetryRunning == true) retryTimer.Start();
                        else retryTimer.Stop();
                        SetPill(blocked ? "Blocked" : "Not set up", "#FF453A");
                        VersionLine.Text = "SoloStone";
                        HeadlineText.Text = status.Error ?? Texts.NotInstalled;
                        DetailText.Text = "";
                        TestedLine.Text = "";
                        YourLine.Text = "";
                        WarningConfirm.IsVisible = false;
                        PlayButton.Content = blocked ? (verdict?.RetryRunning == true ? "Waiting…" : "Blocked") : "Run Setup";
                        UninstallButton.IsVisible = false;
                        UpgradeClientButton.IsVisible = false;
                        BackupSavesButton.IsVisible = false;
                        RollbackButton.IsVisible = false;
                        DeleteBackupButton.IsVisible = false;
                        UpdateBar.IsVisible = false;
                        UpdateButtonsEnabled();
                        return;
                    }

                    VersionLine.Text = Texts.SoloStoneLine(record.ReleaseVersion);
                    TestedLine.Text = Texts.TestedLine(Texts.Version(verdict?.TestedVersion, verdict?.TestedBuild));
                    YourLine.Text = Texts.YourLine(Texts.Version(verdict?.FoundVersion ?? record.ClientVersion, verdict?.FoundBuild));
                    HeadlineText.Text = verdict != null ? Texts.Headline(verdict) : "";
                    DetailText.Text = Texts.Detail(verdict);
                    WarningConfirm.IsVisible = verdict?.Kind == VerdictKind.Warning;
                    if (verdict?.Kind != VerdictKind.Warning) WarningConfirm.IsChecked = false;

                    UninstallButton.IsVisible = true;
                    UpgradeClientButton.IsVisible = true;
                    BackupSavesButton.IsVisible = true;
                    RollbackButton.IsVisible = clientBackup != null && clientBackup.CanRestore;
                    DeleteBackupButton.IsVisible = clientBackup != null;
                    if (clientBackup != null)
                        DeleteBackupButton.Content = "Delete backup (" + ClientUpgrade.Gb(clientBackup.Bytes) + ")";

                    PlayButton.Content = "Play";

                    if (verdict?.Kind == VerdictKind.Allow)
                        SetPill("Ready", "#34C759");
                    else if (verdict?.Kind == VerdictKind.Warning)
                        SetPill("Warning", "#E5A00D");
                    else
                        SetPill("Blocked", "#FF453A");

                    // Upstream-aligned update bar
                    UpdateBar.IsVisible = true;
                    updatingToggle = true;
                    UpdatesToggle.IsVisible = status.UpdatesConfigured;
                    UpdatesToggle.IsChecked = status.UpdatesConfigured && status.CheckForUpdates;
                    updatingToggle = false;

                    if (!status.UpdatesConfigured)
                    {
                        UpdateText.Text = "Updates are not set up in this build.";
                        UpdateOfferButtons.IsVisible = false;
                    }
                    else if (!status.CheckForUpdates)
                    {
                        UpdateText.Text = "Update checks are off.";
                        UpdateOfferButtons.IsVisible = false;
                    }
                    else if (checkUpdates && !checkedUpdatesOnce)
                    {
                        checkedUpdatesOnce = true;
                        StartUpdateCheck();
                    }

                    if (verdict?.RetryRunning == true) retryTimer.Start();
                    else retryTimer.Stop();

                    UpdateButtonsEnabled();
                });
            });
        }

        void StartUpdateCheck()
        {
            try { updateCheckCts?.Cancel(); } catch { }
            updateCheckCts = new CancellationTokenSource();
            var token = updateCheckCts.Token;
            UpdateText.Text = "Checking for updates…";
            UpdateOfferButtons.IsVisible = false;
            offeredVersion = null;

            Task.Run(() =>
            {
                try
                {
                    var result = backend.CheckUpdates(token);
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (token.IsCancellationRequested) return;
                        UpdateText.Text = result.Message ?? "";
                        if (result.State == UpdateState.Available && result.Latest != null)
                        {
                            offeredVersion = result.Latest.Version;
                            UpdateOfferButtons.IsVisible = true;
                        }
                        else
                        {
                            offeredVersion = null;
                            UpdateOfferButtons.IsVisible = false;
                        }
                    });
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        UpdateText.Text = "Couldn't check for updates.";
                        UpdateOfferButtons.IsVisible = false;
                        _ = ex;
                    });
                }
            });
        }

        void ShowNotice(string text, bool isError)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                NoticeText.IsVisible = false;
                return;
            }
            NoticeText.Text = text;
            NoticeText.Foreground = SolidColorBrush.Parse(isError ? "#FF453A" : "#C8C8CC");
            NoticeText.IsVisible = true;
        }

        void SetPill(string label, string hex)
        {
            StatusPillText.Text = label;
            var color = Color.Parse(hex);
            StatusPillText.Foreground = new SolidColorBrush(color);
            StatusPill.Background = new SolidColorBrush(Color.FromArgb(36, color.R, color.G, color.B));
        }

        void UpdateButtonsEnabled()
        {
            bool idle = !busy && !gameRunning;
            bool modalOpen = UninstallPanel.IsVisible || UpgradePanel.IsVisible;

            UninstallButton.IsEnabled = idle && record != null;
            UpgradeClientButton.IsEnabled = idle && record != null;
            OpenSavesButton.IsEnabled = CanOpenSaves;
            BackupSavesButton.IsEnabled = idle && !modalOpen && currentStatus?.CanBackupSaves == true;
            RestoreSavesButton.IsVisible = record != null;
            RestoreSavesButton.IsEnabled = idle && !modalOpen && currentStatus?.CanRestoreSaves == true;
            RollbackButton.IsEnabled = idle && clientBackup != null && clientBackup.CanRestore;
            DeleteBackupButton.IsEnabled = idle && clientBackup != null;
            UpdatesToggle.IsEnabled = idle && record != null;

            if (!idle || modalOpen)
            {
                PlayButton.IsEnabled = false;
            }
            else if (record == null)
            {
                // The window's one rule for a missing record: Run Setup is offered only when nothing waits on recovery.
                PlayButton.IsEnabled = !recoveryBlocked && verdict?.RetryRunning != true;
            }
            else
            {
                PlayButton.IsEnabled = verdict != null
                    && (verdict.Kind == VerdictKind.Allow
                        || (verdict.Kind == VerdictKind.Warning && WarningConfirm.IsChecked == true));
            }

            UpgradeCheckButton.IsEnabled = idle && !upgradeChecking;
            UpgradeGoButton.IsEnabled = idle && UpgradePanel.IsVisible && !upgradeChecking
                && upgradePlan != null && upgradePlan.Ready
                && (!upgradePlan.NeedsWarningConfirmation || UpgradeWarningConfirm.IsChecked == true);
        }

        void OnWarningChanged(object sender, RoutedEventArgs e) => UpdateButtonsEnabled();
        void OnUpgradeWarningChanged(object sender, RoutedEventArgs e) => UpdateButtonsEnabled();

        void OnPlay(object sender, RoutedEventArgs e)
        {
            if (record == null)
            {
                // Blocked recovery never opens the wizard: recovery has to run first, not a second installation.
                if (recoveryBlocked || verdict?.RetryRunning == true) return;
                var wizard = new WizardWindow(backend);
                wizard.Show();
                Close();
                return;
            }

            retryTimer.Stop();
            busy = true;
            gameRunning = true;
            NoticeText.IsVisible = false;
            PlayButton.Content = "Starting SoloStone…";
            SetPill("Running", "#C88A1E");
            UpdateButtonsEnabled();
            bool acceptWarning = WarningConfirm.IsChecked == true;

            Task.Run(() =>
            {
                try
                {
                    int exitCode = backend.Launch(acceptWarning, msg =>
                    {
                        Dispatcher.UIThread.Post(() => PlayButton.Content = msg);
                    });

                    Dispatcher.UIThread.Post(() =>
                    {
                        busy = false;
                        gameRunning = false;
                        PlayButton.Content = "Play";
                        if (exitCode != 0)
                            ShowNotice("SoloStone exited with code " + exitCode + ". Check Logs for details.", isError: true);
                        RefreshStatus(syncPayload: false, checkUpdates: false);
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        busy = false;
                        gameRunning = false;
                        PlayButton.Content = "Play";
                        ShowNotice(ex.Message, isError: true);
                        RefreshStatus(syncPayload: false, checkUpdates: false);
                    });
                }
            });
        }

        // ---- Update check handlers ----

        void OnUpdatesToggleChanged(object sender, RoutedEventArgs e)
        {
            if (updatingToggle || record == null) return;
            bool on = UpdatesToggle.IsChecked == true;
            Task.Run(() =>
            {
                try
                {
                    backend.SetCheckForUpdates(on);
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (on) StartUpdateCheck();
                        else
                        {
                            try { updateCheckCts?.Cancel(); } catch { }
                            UpdateText.Text = "Update checks are off.";
                            UpdateOfferButtons.IsVisible = false;
                        }
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() => ShowNotice(ex.Message, isError: true));
                }
            });
        }

        void OnDownloadUpdate(object sender, RoutedEventArgs e)
        {
            string url = backend.ReleasePageUrl(offeredVersion);
            if (!string.IsNullOrEmpty(url)) MacHost.OpenUrl(url);
        }

        void OnUpdateLater(object sender, RoutedEventArgs e)
        {
            offeredVersion = null;
            UpdateOfferButtons.IsVisible = false;
            UpdateText.Text = "No update this time. SoloStone will ask again next time.";
        }

        void OnSkipUpdateVersion(object sender, RoutedEventArgs e)
        {
            string ver = offeredVersion;
            if (string.IsNullOrEmpty(ver)) return;
            offeredVersion = null;
            UpdateOfferButtons.IsVisible = false;
            Task.Run(() =>
            {
                try
                {
                    backend.SkipUpdateVersion(ver);
                    Dispatcher.UIThread.Post(() =>
                        UpdateText.Text = "Skipped SoloStone " + ver + ". SoloStone will ask again when a newer version is out.");
                }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() => ShowNotice(ex.Message, isError: true));
                }
            });
        }

        // ---- Client copy upgrade & rollback handlers ----

        void OnOpenUpgrade(object sender, RoutedEventArgs e)
        {
            UninstallPanel.IsVisible = false;
            UpgradePanel.IsVisible = true;
            UpgradeWarningConfirm.IsVisible = false;
            UpgradeWarningConfirm.IsChecked = false;
            upgradePlan = null;

            string initial = !string.IsNullOrWhiteSpace(record?.Source) && Directory.Exists(record.Source)
                ? record.Source
                : backend.FindClients().FirstOrDefault() ?? "";
            UpgradeSourceBox.Text = initial;
            UpdateButtonsEnabled();
            if (!string.IsNullOrWhiteSpace(initial))
                CheckUpgradeFolder();
            else
                UpgradeStatusText.Text = "Choose your updated Hearthstone folder, then click Check.";
        }

        void OnCancelUpgrade(object sender, RoutedEventArgs e)
        {
            UpgradePanel.IsVisible = false;
            upgradePlan = null;
            UpdateButtonsEnabled();
        }

        void OnUpgradeSourceChanged(object sender, TextChangedEventArgs e)
        {
            upgradePlan = null;
            UpgradeWarningConfirm.IsVisible = false;
            UpgradeWarningConfirm.IsChecked = false;
            UpdateButtonsEnabled();
        }

        async void OnBrowseUpgrade(object sender, RoutedEventArgs e)
        {
            var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Select your Hearthstone folder",
                AllowMultiple = false,
            });
            if (picked != null && picked.Count > 0)
            {
                string path = picked[0].TryGetLocalPath();
                if (!string.IsNullOrEmpty(path))
                {
                    UpgradeSourceBox.Text = MacHost.NormalizeClientFolder(path);
                    CheckUpgradeFolder();
                }
            }
        }

        void OnCheckUpgrade(object sender, RoutedEventArgs e) => CheckUpgradeFolder();

        void CheckUpgradeFolder()
        {
            string source = UpgradeSourceBox.Text ?? "";
            upgradeChecking = true;
            upgradePlan = null;
            UpgradeStatusText.Text = "Checking Hearthstone folder and disk space…";
            UpgradeWarningConfirm.IsVisible = false;
            UpgradeWarningConfirm.IsChecked = false;
            UpdateButtonsEnabled();

            Task.Run(() =>
            {
                var plan = backend.PlanClientUpgrade(source);
                Dispatcher.UIThread.Post(() =>
                {
                    upgradeChecking = false;
                    upgradePlan = plan;
                    if (plan.Problem != null)
                    {
                        UpgradeStatusText.Text = plan.Problem;
                        UpgradeGoButton.Content = Texts.UpgradeClientGo;
                    }
                    else
                    {
                        string found = plan.SourceVerdict?.FoundVersion ?? "unknown";
                        string lead = plan.NeedsWarningConfirmation
                            ? plan.SourceVerdict.Message + " "
                            : "Ready to update your offline copy to Hearthstone " + found + ". ";
                        if (plan.Space == UpgradeSpaceKind.NoRollbackOnly)
                        {
                            UpgradeStatusText.Text = lead + "Not enough free space to keep a rollback backup (free "
                                + ClientUpgrade.Gb(plan.ExtraBytesForRollback) + " to keep rollback), or update without rollback.";
                            UpgradeGoButton.Content = Texts.UpgradeClientNoRollback;
                        }
                        else
                        {
                            UpgradeStatusText.Text = lead + "Your current " + (plan.CurrentClientVersion ?? "client")
                                + " copy will be kept as a rollback backup. Saves stay untouched.";
                            UpgradeGoButton.Content = Texts.UpgradeClientGo;
                        }
                        UpgradeWarningConfirm.IsVisible = plan.NeedsWarningConfirmation;
                    }
                    UpdateButtonsEnabled();
                });
            });
        }

        void OnRunUpgrade(object sender, RoutedEventArgs e)
        {
            if (upgradePlan == null || !upgradePlan.Ready) return;
            string source = UpgradeSourceBox.Text ?? "";
            bool acceptWarn = UpgradeWarningConfirm.IsChecked == true;
            bool allowNoRollback = upgradePlan.Space == UpgradeSpaceKind.NoRollbackOnly;

            busy = true;
            UpgradePanel.IsVisible = false;
            HeadlineText.Text = "Updating your Hearthstone copy…";
            DetailText.Text = "Your saves stay untouched.";
            SetPill("Updating", "#C88A1E");
            UpdateButtonsEnabled();

            try { upgradeCts?.Cancel(); } catch { }
            upgradeCts = new CancellationTokenSource();
            var token = upgradeCts.Token;

            Task.Run(() =>
            {
                try
                {
                    var result = backend.UpgradeClient(source, acceptWarn, allowNoRollback, msg =>
                    {
                        Dispatcher.UIThread.Post(() => HeadlineText.Text = msg);
                    }, token);

                    Dispatcher.UIThread.Post(() =>
                    {
                        busy = false;
                        string note = "Updated client copy to " + result.Record.ClientVersion + "."
                            + (result.BackupCreated ? " Previous copy kept as rollback backup." : "");
                        ShowNotice(note, isError: false);
                        RefreshStatus(syncPayload: false, checkUpdates: false);
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        busy = false;
                        ShowNotice(ex.Message, isError: true);
                        RefreshStatus(syncPayload: false, checkUpdates: false);
                    });
                }
            });
        }

        void OnRollback(object sender, RoutedEventArgs e)
        {
            busy = true;
            HeadlineText.Text = "Restoring previous client copy…";
            SetPill("Restoring", "#C88A1E");
            UpdateButtonsEnabled();

            Task.Run(() =>
            {
                try
                {
                    var res = backend.RollbackClient();
                    Dispatcher.UIThread.Post(() =>
                    {
                        busy = false;
                        ShowNotice("Restored previous client copy (" + res.RestoredVersion + ").", isError: false);
                        RefreshStatus(syncPayload: false, checkUpdates: false);
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        busy = false;
                        ShowNotice(ex.Message, isError: true);
                        RefreshStatus(syncPayload: false, checkUpdates: false);
                    });
                }
            });
        }

        void OnDeleteBackup(object sender, RoutedEventArgs e)
        {
            busy = true;
            HeadlineText.Text = "Deleting previous client backup…";
            UpdateButtonsEnabled();

            Task.Run(() =>
            {
                try
                {
                    long freed = backend.DeleteClientBackup();
                    Dispatcher.UIThread.Post(() =>
                    {
                        busy = false;
                        ShowNotice("Deleted previous client backup" + (freed > 0 ? " (" + ClientUpgrade.Gb(freed) + ")" : "") + ".", isError: false);
                        RefreshStatus(syncPayload: false, checkUpdates: false);
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        busy = false;
                        ShowNotice(ex.Message, isError: true);
                        RefreshStatus(syncPayload: false, checkUpdates: false);
                    });
                }
            });
        }

        // ---- Utility & uninstall handlers ----

        async void OnBackupSaves(object sender, RoutedEventArgs e)
        {
            if (!BackupSavesButton.IsEnabled) return;
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Back up saves",
                SuggestedFileName = Texts.DefaultBackupFileName(),
                DefaultExtension = "zip",
                ShowOverwritePrompt = true,
                FileTypeChoices = new[] { new FilePickerFileType("SoloStone save backup") { Patterns = new[] { "*.zip" } } }
            });
            if (file?.TryGetLocalPath() is string path && !string.IsNullOrWhiteSpace(path))
                RunSaveOperation("Backing up your saves…", () => backend.BackupSavesToFile(path).Message);
        }

        async void OnRestoreSaves(object sender, RoutedEventArgs e)
        {
            if (!RestoreSavesButton.IsEnabled) return;
            var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = Texts.RestoreSavesTitle,
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("SoloStone backups and saves") { Patterns = new[] { "*.zip", "*.xml" } },
                    new FilePickerFileType("SoloStone save backup") { Patterns = new[] { "*.zip" } },
                    new FilePickerFileType("SoloStone profile") { Patterns = new[] { "*.xml" } }
                }
            });
            if (picked == null || picked.Count == 0 || !(picked[0].TryGetLocalPath() is string path) || string.IsNullOrWhiteSpace(path)) return;

            var confirm = new Button { Content = Texts.RestoreSavesTitle };
            confirm.Classes.Add("primary");
            var cancel = new Button { Content = Texts.Cancel, IsCancel = true };
            var dialog = new Window
            {
                Title = Texts.RestoreSavesTitle, Width = 440, SizeToContent = SizeToContent.Height,
                CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new StackPanel
                {
                    Margin = new Thickness(24), Spacing = 12,
                    Children =
                    {
                        new TextBlock { Text = Path.GetFileName(path), FontWeight = FontWeight.SemiBold },
                        new TextBlock { Text = Texts.RestoreFileWarning(path), TextWrapping = TextWrapping.Wrap },
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8,
                            Children = { cancel, confirm }
                        }
                    }
                }
            };
            confirm.Click += (_, _) => dialog.Close(true);
            cancel.Click += (_, _) => dialog.Close();
            if (await dialog.ShowDialog<bool>(this)) RunSaveOperation(Texts.RestoringSaves, () => backend.RestoreSavesFromFile(path).Message);
        }

        async void RunSaveOperation(string headline, Func<string> operation)
        {
            busy = true;
            HeadlineText.Text = headline;
            UpdateButtonsEnabled();
            try { ShowNotice(await Task.Run(operation), isError: false); }
            catch (Exception ex) { ShowNotice(Messages.Friendly(ex), isError: true); }
            finally { RefreshStatus(); }
        }

        void OnOpenProject(object sender, RoutedEventArgs e) => MacHost.OpenUrl(Texts.ProjectUrl);

        bool CanOpenSaves => !busy && !gameRunning && !recoveryBlocked;

        void OnOpenSaves(object sender, RoutedEventArgs e)
        {
            if (!CanOpenSaves) return;
            try { MacHost.RevealInFinder(backend.PrepareSavesFolder()); }
            catch (Exception ex) when (Messages.Expected(ex)) { ShowNotice(Messages.Friendly(ex), isError: true); }
        }

        void OnOpenLogs(object sender, RoutedEventArgs e)
        {
            string reports = Path.Combine(backend.Root, "reports");
            Directory.CreateDirectory(reports);
            MacHost.RevealInFinder(reports);
        }

        void OnUninstall(object sender, RoutedEventArgs e)
        {
            UpgradePanel.IsVisible = false;
            UninstallPanel.IsVisible = true;
            DeleteSavesCheck.IsChecked = false;
            UpdateButtonsEnabled();
        }

        void OnCancelUninstall(object sender, RoutedEventArgs e)
        {
            UninstallPanel.IsVisible = false;
            UpdateButtonsEnabled();
        }

        void OnConfirmUninstall(object sender, RoutedEventArgs e)
        {
            bool deleteSaves = DeleteSavesCheck.IsChecked == true;
            busy = true;
            UninstallPanel.IsVisible = false;
            HeadlineText.Text = "Removing SoloStone copy…";
            UpdateButtonsEnabled();

            Task.Run(() =>
            {
                try
                {
                    backend.Uninstall(deleteSaves);
                    Dispatcher.UIThread.Post(() =>
                    {
                        busy = false;
                        RefreshStatus(syncPayload: false, checkUpdates: false);
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        busy = false;
                        ShowNotice(ex.Message, isError: true);
                        RefreshStatus(syncPayload: false, checkUpdates: false);
                    });
                }
            });
        }
    }
}
