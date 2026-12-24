using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using VlcUpdater.Services;
using VlcUpdater.Views;

namespace VlcUpdater;

/// <summary>
/// The window's state and wiring. The actual work is split by topic, one file each:
///   One topic per file in Window/: Chrome, Check, Install, SelfUpdate, Gate, Background, Vlc, Changes,
///   Undo, FirstRun, Setup, Comfort, Admin, Snow, YtDlp, Ui (dialogs, activity, highlighting).
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly UpdateService _updates = new();
    private readonly CancellationTokenSource _cts = new();   // the window: cancelled when it closes
    private CancellationTokenSource? _opCts;                  // one action: cancelled by the Cancel button too
    private readonly AppState _state = StateStore.Load();

    private readonly DispatcherTimer _autoCheckTimer = new();
    private DispatcherTimer? _retryTimer;

    private BuildInfo? _pending;        // an update waiting for the user to press "Update now"
    private BuildInfo? _latest;         // newest build found by the last check
    private SelfUpdateInfo? _selfUpdate;
    private VlcArch _target = ArchInfo.Native;
    private bool _pendingIsSwitch;  // the waiting update changes CPU type (can't be skipped)
    private bool _busy, _started, _closed;

    private CancellationToken Ct => _opCts?.Token ?? _cts.Token;

    public MainWindow()
    {
        InitializeComponent();
        Title = AppConfig.AppName;
        SetupWindow();
        ApplyAccent();
        ApplyBackdrop();

        _state.CacheKeep = Math.Clamp(_state.CacheKeep, AppConfig.CacheKeepChoices.Min(), AppConfig.CacheKeepChoices.Max());
        Settings.Load(_state);
        SelfUpdater.CleanupStale();
        Builds.Refresh();
        Builds.SetHistory(_state.History);
        Builds.SetActivity(ActivityLog.Load());
        Tiles.SetInstalled(_state.InstalledBuild, ArchInfo.ParseKey(_state.InstalledArch));
        Actions.SetLastChecked(_state.LastChecked);
        RefreshUndo();
        Builds.SetSkipped(_state.SkippedBuild);
        _state.AutoCheckHours = Math.Clamp(_state.AutoCheckHours, AppConfig.AutoCheckChoices.Min(), AppConfig.AutoCheckChoices.Max());
        ApplyAlwaysOnTop();
        RestoreTab();
        StartSnow();
        AppTitleBar.Subtitle = Format.Join(Net.CurrentVersion.ToString(), Elevation.IsElevated ? "Admin" : null);
        ShowSupportNotice();
        Gate.PrimaryClicked += async (_, _) => await UpdateFromGateAsync();
        Gate.CloseClicked += (_, _) => Close();
        Settings.BackdropChanged += (_, _) => ApplyBackdrop();
        Settings.SetupRequested += async (_, _) => { if (!_busy) await RunSetupAsync(); };
        if (DataReset.Happened) Notice.Message = Strings.DataWasReset;
        if (DataReset.Happened) Notice.IsOpen = true;

        // wiring: views raise events, this file decides what they mean
        Status.CancelClicked += (_, _) => _opCts?.Cancel();
        Status.Settled += OnStatusSettled;
        Banner.UpdateRequested += async (_, _) => await StartSelfUpdateAsync();
        Banner.NotesRequested += async (_, _) => await ShowSelfUpdateNotesAsync();
        Banner.LaterRequested += (_, _) => DismissSelfUpdate();
        Actions.PrimaryClicked += async (_, _) =>
        {
            _retryTimer?.Stop();
            if (_pending is { } build) await RunGuardedAsync(() => InstallBuildAsync(build));
            else await RunGuardedAsync(CheckFlowAsync);
        };
        Settings.RecheckRequested += async (_, _) =>
        {
            _retryTimer?.Stop();
            await RunGuardedAsync(CheckFlowAsync);
        };
        Settings.AccentChanged += (_, _) => ApplyAccent();
        Settings.WhatsNewRequested += async (_, _) => await ShowCurrentNotesAsync();
        Settings.BackgroundChanged += async (_, on) => await ApplyBackgroundSwitchAsync(on);
        Settings.BackgroundIntervalChanged += async (_, _) => await ResyncBackgroundTaskAsync();
        Settings.BackgroundCheckNowRequested += async (_, _) =>
        {
            if (_state.BackgroundCheck) await RunGuardedAsync(RunBackgroundCheckNowAsync);
        };
        Settings.CacheKeepChanged += (_, _) =>
        {
            foreach (var arch in ArchInfo.Supported) PruneCache(arch);
            Builds.Refresh();
            RefreshUndo();
        };
        Settings.AlwaysOnTopChanged += (_, _) => ApplyAlwaysOnTop();
        Settings.CheckIntervalChanged += (_, _) => ApplyCheckInterval();
        Settings.ResetRequested += async (_, _) => await ResetSettingsAsync();
        Settings.HighlightChanged += (_, _) => RefreshHighlight();
        Settings.RebuildCacheRequested += async (_, _) => await RunGuardedAsync(RebuildPluginCacheAsync);
        Builds.UnskipRequested += async (_, _) => await ClearSkipAsync();
        Builds.ActivityClearRequested += OnActivityClearRequested;
        Actions.SkipClicked += (_, _) => SkipPendingBuild();
        Actions.UndoClicked += async (_, _) =>
        {
            _retryTimer?.Stop();
            await RunGuardedAsync(UndoLastUpdateAsync);
        };
        Builds.InstallRequested += async (_, folder) =>
        {
            _retryTimer?.Stop();
            await RunGuardedAsync(() => InstallFolderAsync(folder));
        };

        WireYtDlp();

        ThemeService.ListenToSystemAccent(() =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (_state.AccentColor == "system") ApplyAccent();
            });
        });

        // Periodic check while the app stays open
        _autoCheckTimer.Interval = TimeSpan.FromHours(_state.AutoCheckHours);
        _autoCheckTimer.Tick += async (_, _) =>
        {
            if (!_busy && (_state.AutoUpdate || RequiredVersion is not null))
                await RunGuardedAsync(CheckFlowAsync);
        };
        _autoCheckTimer.Start();

        // The optional background check: re-create the task when the switch, the interval or this build changed.
        _ = SyncBackgroundOnStartAsync();

        Closed += (_, _) =>
        {
            SaveWindow();
            _closed = true;
            _autoCheckTimer.Stop();
            _retryTimer?.Stop();
            _cts.Cancel();
        };

        Root.Loaded += async (_, _) =>
        {
            if (_started) return;
            _started = true;
            if (!RefreshGate()) // a forced update skips every other dialog
            {
                await ShowJustUpdatedAsync(); // after an update: what changed (once)
                if (!_state.SetupDone) await RunSetupAsync();
                StartYtDlp(); // alongside the VLC check
            }
            await RunGuardedAsync(CheckFlowAsync);

            // Opened by the notification's "Update now" button: go straight on to the install (it still asks about
            // closing VLC, and never changes CPU type without asking).
            if (LaunchIntent.Current.Kind == IntentKind.Update && _pending is { } waiting && !_pendingIsSwitch)
                await RunGuardedAsync(() => InstallBuildAsync(waiting));
            LaunchIntent.Current = LaunchIntent.None;
        };
    }

    /// <summary>"Skip this build": remember it, so neither auto-update nor "Update now" offers it again.</summary>
    private void SkipPendingBuild()
    {
        if (_busy || _pendingIsSwitch || _pending is not { } build) return;
        _state.SkippedBuild = build.Folder;
        StateStore.Save(_state);
        _pending = null;
        Builds.SetSkipped(build.Folder);
        Status.Set(Strings.SkippedTitle, Strings.SkippedDetail(build.Folder), Phase.Good);
        Actions.SetPrimary(updateWaiting: false);
    }

    private void ApplyAccent()
    {
        ThemeService.ApplyAccent(_state.AccentColor);
        Status.RefreshTheme();
    }

    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (Home is null || Builds is null || Settings is null) return; // fires once while the XAML loads
        var i = NavIndex();
        Home.Visibility = i == 0 ? Visibility.Visible : Visibility.Collapsed;
        Builds.Visibility = i == 1 ? Visibility.Visible : Visibility.Collapsed;
        Settings.Visibility = i == 2 ? Visibility.Visible : Visibility.Collapsed;
    }

    private object[] NavItems => [.. Nav.MenuItems, .. Nav.FooterMenuItems];
    private int NavIndex() => Array.IndexOf(NavItems, Nav.SelectedItem);
    private void AppTitleBar_PaneToggleRequested(TitleBar sender, object args) => Nav.IsPaneOpen = !Nav.IsPaneOpen;

    private void ShowSupportNotice()
    {
        if (AppConfig.Is24H2Dropped || Environment.OSVersion.Version.Build >= AppConfig.Build26H2) return;
        Notice.Severity = InfoBarSeverity.Warning;
        Notice.Title = Strings.SupportEndingTitle;
        Notice.Message = Strings.SupportEndingDetail;
        Notice.IsOpen = true;
    }

    private void SetBusy(bool busy)
    {
        Actions.SetBusy(busy);
        Builds.SetBusy(busy);
        Settings.SetBusy(busy);
        Banner.SetBusy(busy);
    }

    private void ScheduleRetry()
    {
        if (_closed || !_state.AutoUpdate) return;
        _retryTimer?.Stop();
        _retryTimer = new DispatcherTimer { Interval = AppConfig.NetworkRetryDelay };
        _retryTimer.Tick += async (_, _) =>
        {
            _retryTimer?.Stop();
            if (!_busy && !_closed && _state.AutoUpdate)
                await RunGuardedAsync(CheckFlowAsync);
        };
        _retryTimer.Start();
    }

    /// <summary>Common wrapper: busy state, buttons, cancellation and error handling for every action.</summary>
    private async Task RunGuardedAsync(Func<Task> work)
    {
        if (_busy) return;
        _retryTimer?.Stop();
        _busy = true;
        SetBusy(true);
        Status.SetBar(true);
        Status.SetCancel(visible: false);

        _opCts?.Dispose();
        _opCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);

        var started = DateTime.Now;
        KeepAwake(true);
        try
        {
            await work();
        }
        catch (OperationCanceledException) when (_closed)
        {
            // window closed
        }
        catch (OperationCanceledException) when (_opCts.IsCancellationRequested)
        {
            Status.Set(Strings.CancelledTitle, Strings.CancelledDetail, Phase.Warn);
        }
        catch (OperationCanceledException)
        {
            Status.Set(Strings.Timeout, Strings.TimeoutDetail, Phase.Bad);
            ScheduleRetry();
        }
        catch (HttpRequestException ex)
        {
            Status.Set(Strings.WentWrong, ex.Message, Phase.Bad);
            ScheduleRetry();
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            Status.Set(Strings.UpdateCancelled, Strings.UacDeclined, Phase.Warn);
        }
        catch (Exception ex)
        {
            Status.Set(Strings.WentWrong, ex.Message, Phase.Bad);
        }
        finally
        {
            _busy = false;
            KeepAwake(false);
            if (!_closed) FlashIfAway(started);
            if (!_closed)
            {
                Status.SetCancel(visible: false);
                Status.SetBar(false);
                SetBusy(false);
                Actions.SetPrimary(updateWaiting: _pending is not null, canSkip: _pending is not null && !_pendingIsSwitch);
                RefreshUndo();
                RefreshHighlight();
                Builds.SetSkipped(_state.SkippedBuild);
                _ = RefreshChangesAsync();
            }
        }
    }
}
