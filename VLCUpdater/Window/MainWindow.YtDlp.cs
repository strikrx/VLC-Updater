using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VLCUpdater.Services;

namespace VLCUpdater;

/// <summary>
/// yt-dlp: update when the app opens, show the result in a banner, switch channels. Runs beside the VLC check, so
/// neither waits for the other. Also runs the downloads of the yt-dlp tab.
/// </summary>
public sealed partial class MainWindow
{
    private Task _ytDlpTask = Task.CompletedTask; // the self-update waits for it before restarting
    private bool _ytDlpBusy;

    private void WireYtDlp()
    {
        var card = Settings.YtDlpSettings;
        card.EnabledChanged += async (_, on) =>
        {
            _state.YtDlpEnabled = on;
            _state.YtDlpAsked = true;
            StateStore.Save(_state);
            await ApplyYtDlpEnabledAsync();
        };
        card.AutoChanged += (_, on) =>
        {
            _state.YtDlpAutoUpdate = on;
            StateStore.Save(_state);
            if (on) StartYtDlp(asked: true);
        };
        card.CheckRequested += (_, _) => StartYtDlp(asked: true);
        card.ChannelRequested += (_, channel) =>
        {
            if (!_ytDlpBusy) _ytDlpTask = RunYtDlpAsync(asked: true, channel);
        };
    }

    /// <param name="asked">true = the user pressed something: ignore the switch and the two-month pause.</param>
    private void StartYtDlp(bool asked = false)
    {
        if (_state.YtDlpEnabled && !_ytDlpBusy) _ytDlpTask = RunYtDlpAsync(asked, switchTo: null);
    }

    /// <summary>The tab exists only when yt-dlp is switched on AND installed.</summary>
    private async Task ApplyYtDlpEnabledAsync()
    {
        var found = _state.YtDlpEnabled && await Task.Run(YtDlp.Find) is not null;
        if (_closed) return;
        YtDlpNav.Visibility = found ? Visibility.Visible : Visibility.Collapsed;
        if (!found && NavIndex() == 3) Nav.SelectedItem = NavItems[0];
        if (found && _state.LastTab == 3 && !_ytDlpTabRestored) Nav.SelectedItem = NavItems[3];
        _ytDlpTabRestored = true;
        if (!_state.YtDlpEnabled)
        {
            _downloadCts?.Cancel();
            YtDlpBar.IsOpen = false;
            Status.SetYtDlp(null);
        }
        else StartYtDlp();
    }

    private bool _ytDlpTabRestored;

    /// <summary>Asked once at startup, only if yt-dlp is installed.</summary>
    private async Task AskYtDlpOnceAsync()
    {
        if (_state.YtDlpAsked || await Task.Run(YtDlp.Find) is null) return;
        var answer = await ShowDialogAsync(new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = "Use the yt-dlp features?",
            Content = "Updates yt-dlp, shows its status and adds a download tab. You can change this in Settings.",
            PrimaryButtonText = "Keep on",
            CloseButtonText = "Turn off",
            DefaultButton = ContentDialogButton.Primary
        });
        _state.YtDlpEnabled = answer == ContentDialogResult.Primary;
        _state.YtDlpAsked = true;
        StateStore.Save(_state);
        Settings.Load(_state);
    }

    private async Task RunYtDlpAsync(bool asked, string? switchTo)
    {
        var card = Settings.YtDlpSettings;

        // Never run a program found on the user's PATH with administrator rights.
        if (Elevation.IsElevated) { card.SetStatus(Strings.YtDlpElevated); card.SetBusy(true); return; }

        var version = Net.CurrentVersion.ToString();
        if (!asked && !_state.YtDlpAutoUpdate) { card.SetStatus(Strings.YtDlpOff); return; }
        if (!asked && !YtDlpSchedule.IsDue(_state, version, DateTime.Now))
        {
            card.SetStatus(Strings.YtDlpMissing(_state.YtDlpSkipUntil!.Value));
            return;
        }

        _ytDlpBusy = true;
        card.SetBusy(true);
        try
        {
            var exe = await Task.Run(YtDlp.Find);
            YtDlpSchedule.Record(_state, version, exe is not null, DateTime.Now);
            StateStore.Save(_state);
            if (exe is null)
            {
                card.HideChannels();
                card.SetStatus(Strings.YtDlpMissing(_state.YtDlpSkipUntil!.Value));
                if (asked) ShowYtDlp(Strings.YtDlpNotFound, InfoBarSeverity.Informational);
                return;
            }

            YtDlpResult result;
            if (!GitHubBudget.TryTake(out var retryAt))
                result = new YtDlpFailed(Strings.RateLimited(retryAt));
            else
            {
                if (switchTo is not null) ShowYtDlp(Strings.YtDlpSwitching(switchTo), InfoBarSeverity.Informational);
                result = switchTo is null ? await YtDlp.UpdateAsync(exe) : await YtDlp.SwitchAsync(exe, switchTo);
            }
            if (_closed) return;

            var (failure, done) = result switch
            {
                YtDlpFailed failed => (failed.Error, (string?)null),
                YtDlpSucceeded ok => ((string?)null, ok.Changed ? $"yt-dlp updated to {ok.Version}" : $"yt-dlp {ok.Version}"),
            };
            if (failure is not null) ShowYtDlp(failure, InfoBarSeverity.Warning);
            else if (_state.YtDlpEnabled) // success goes in the main status card, not a second banner
            {
                YtDlpBar.IsOpen = false;
                Status.SetYtDlp(done);
            }

            // What is installed now: the update's own output says it; ask again only if it didn't.
            (string? Version, string? Channel) installed = result switch
            {
                YtDlpSucceeded { Channel: { } named } ok => (ok.Version, named),
                YtDlpSucceeded or YtDlpFailed => await YtDlp.CurrentAsync(exe),
            };
            var (now, channel) = installed;
            var latest = await YtDlp.LatestAsync(_cts.Token);
            if (_closed) return;

            card.SetStatus(Strings.YtDlpInstalled(now, channel));
            card.SetChannels(latest, channel);
        }
        catch (OperationCanceledException) { /* window closed */ }
        catch (Exception ex)
        {
            CrashLog.Write(ex);
            if (!_closed) ShowYtDlp(ex.Message, InfoBarSeverity.Warning);
        }
        finally
        {
            _ytDlpBusy = false;
            if (!_closed) card.SetBusy(false);
        }
    }

    private void ShowYtDlp(string message, InfoBarSeverity severity)
    {
        YtDlpBar.Message = message;
        YtDlpBar.Severity = severity;
        YtDlpBar.IsOpen = true;
    }

    // ---------- the yt-dlp tab ----------

    private CancellationTokenSource? _downloadCts;

    private void DownloadShelf_Click(object sender, RoutedEventArgs e) => Nav.SelectedItem = YtDlpNav;

    private void UpdateDownloadShelfVisibility()
    {
        if (DownloadShelf is not null)
            DownloadShelf.Visibility = _downloadCts is not null && NavIndex() != 3
                ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowDownloadProgress(double? percent, string detail)
    {
        YtDlpPage.SetProgress(percent, detail);
        DownloadShelfTitle.Text = Strings.DownloadNow;
        DownloadShelfDetail.Text = detail;
        DownloadShelfPercent.Text = percent is { } p ? $"{Math.Floor(p):0}%" : "";
        DownloadShelfProgress.IsIndeterminate = percent is null;
        DownloadShelfProgress.Value = percent ?? 0;
        UpdateDownloadShelfVisibility();
    }
    private bool _toolsFound, _installStarted;
    private (bool YtDlp, bool Ffmpeg, bool Deno) _tools;

    private void WireDownloads()
    {
        YtDlpPage.Load(_state);
        YtDlpPage.DownloadClicked += async (_, request) => await DownloadAsync(request);
        YtDlpPage.CancelClicked += (_, _) => _downloadCts?.Cancel();
        YtDlpPage.InspectClicked += async (_, request) => await InspectAsync(request);
        YtDlpPage.InstallClicked += (_, _) => InstallTools();
        YtDlpPage.OpenFolderClicked += (_, folder) =>
        {
            if (Directory.Exists(folder)) Elevation.OpenAsUser(folder);
        };
        YtDlpPage.ImportClicked += async (_, _) =>
        {
            try
            {
                var picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(AppWindow.Id);
                picker.FileTypeFilter.Add(".txt");
                if (await picker.PickSingleFileAsync() is { } file)
                    YtDlpPage.ImportLinks(await File.ReadAllLinesAsync(file.Path));
            }
            catch (Exception ex) { CrashLog.Write(ex); }
        };
        YtDlpPage.BrowseClicked += async (_, _) =>
        {
            try
            {
                var picked = await new Microsoft.Windows.Storage.Pickers.FolderPicker(AppWindow.Id).PickSingleFolderAsync();
                if (picked is null) return;
                YtDlpPage.Folder = _state.DownloadFolder = picked.Path;
                StateStore.Save(_state);
            }
            catch (Exception ex) { CrashLog.Write(ex); }
        };
        // Coming back from the install window: look again.
        Activated += async (_, e) =>
        {
            if (e.WindowActivationState != WindowActivationState.Deactivated && !_toolsFound && NavIndex() == 3)
                await RefreshYtDlpPageAsync();
        };
    }

    private async Task RefreshYtDlpPageAsync()
    {
        _tools = await Task.Run(() => (YtDlp.Find() is not null, YtDlp.FindTool(AppConfig.FfmpegExe) is not null,
            YtDlp.FindTool(AppConfig.DenoExe) is not null));
        if (_closed) return;
        _toolsFound = _tools is { YtDlp: true, Ffmpeg: true, Deno: true };
        YtDlpPage.SetTools(_tools.YtDlp, _tools.Ffmpeg, _tools.Deno, Elevation.IsElevated);

        // FFmpeg or Deno missing: install them, once per run, in a window the user can watch.
        // (A missing yt-dlp waits for the button.)
        if (_tools.YtDlp && !_toolsFound && !_installStarted && !Elevation.IsElevated &&
            YtDlp.FindTool(AppConfig.WingetExe) is not null)
            InstallTools();

        // Installed since the last "not found": end the two-month pause and fill in the Settings card.
        if (_tools.YtDlp && _state.YtDlpSkipUntil is not null)
        {
            _state.YtDlpSkipUntil = null;
            StateStore.Save(_state);
            StartYtDlp();
        }
    }

    private void InstallTools()
    {
        if (Elevation.IsElevated) return;
        try
        {
            if (YtDlp.FindTool(AppConfig.WingetExe) is not { } winget)
            {
                // Older Windows 10 without winget: open the download page of the first missing tool.
                Elevation.OpenAsUser(!_tools.YtDlp ? AppConfig.YtDlpDownloadUrl
                    : !_tools.Ffmpeg ? AppConfig.FfmpegDownloadUrl : AppConfig.DenoDownloadUrl);
                return;
            }

            List<string> ids = [];
            if (!_tools.YtDlp) ids.Add(AppConfig.YtDlpWingetId);
            else
            {
                if (!_tools.Ffmpeg) ids.Add(AppConfig.FfmpegWingetId);
                if (!_tools.Deno) ids.Add(AppConfig.DenoWingetId);
            }
            if (ids.Count == 0) return;
            _installStarted = true;
            // Fixed ids only; "&" carries on to the next one if an install fails.
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Elevation.System32("cmd.exe"),
                "/s /k \"" + string.Join(" & ", ids.Select(id => $"\"{winget}\" install --id {id} -e")) + "\"")
            { UseShellExecute = true, WorkingDirectory = Environment.SystemDirectory });
        }
        catch (Exception ex) { CrashLog.Write(ex); }
    }

    private async Task InspectAsync(DownloadRequest request)
    {
        try
        {
            var exe = await Task.Run(YtDlp.Find);
            if (exe is null || Elevation.IsElevated) return;
            YtDlpPage.ShowInspect(Strings.Inspecting);
            var text = await YtDlp.InspectAsync(exe, request, _cts.Token);
            if (!_closed) YtDlpPage.ShowInspect(text);
        }
        catch (OperationCanceledException) { if (!_closed) YtDlpPage.ShowInspect(Strings.Timeout); }
        catch (Exception ex)
        {
            CrashLog.Write(ex);
            if (!_closed) YtDlpPage.ShowInspect(ex.Message);
        }
    }

    private async Task DownloadAsync(DownloadRequest request)
    {
        if (_downloadCts is not null || Elevation.IsElevated) return;
        using var cts = _downloadCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);

        _state.DownloadAudioOnly = request.AudioOnly;
        _state.DownloadMaxHeight = request.MaxHeight;
        _state.DownloadContainer = request.Container;
        _state.DownloadAudioFormat = request.AudioFormat;
        _state.DownloadOptions = YtDlpPage.Options;
        StateStore.Save(_state);

        var started = DateTime.Now;
        var finished = new TaskCompletionSource();
        var holdsYtDlp = false;
        YtDlpPage.SetRunning(true);
        try
        {
            if (_ytDlpBusy)
            {
                ShowDownloadProgress(null, Strings.DownloadWaiting);
                await _ytDlpTask.WaitAsync(cts.Token);
            }
            // While downloading: no yt-dlp update, and a self-update waits before restarting.
            _ytDlpBusy = holdsYtDlp = true;
            _ytDlpTask = finished.Task;
            Settings.YtDlpSettings.SetBusy(true);
            KeepAwake(true);
            ShowDownloadProgress(null, Strings.DownloadStarting);

            var exe = await Task.Run(YtDlp.Find);
            if (exe is null) { await RefreshYtDlpPageAsync(); YtDlpPage.SetProgress(0, Strings.YtDlpNotFound); return; }

            var links = request.Url.Split('\n');
            var failed = new List<string>();
            var log = new List<string>();
            double percent = 100;
            var text = "";
            for (var i = 0; i < links.Length; i++)
            {
                var tag = links.Length > 1 ? $"{i + 1}/{links.Length}: " : "";
                var current = i;
                var progress = new Progress<YtDlpProgress>(p =>
                {
                    if (i == current && ReferenceEquals(_downloadCts, cts) && !cts.IsCancellationRequested)
                        ShowDownloadProgress(p.Percent, tag + p.Detail);
                });
                var result = await YtDlp.DownloadAsync(exe, request with { Url = links[i] }, progress, cts.Token);
                if (_closed) return;
                switch (result)
                {
                    case DownloadSaved saved:
                        text = Strings.DownloadDone(saved.File, saved.Count);
                        YtDlpPage.AddRecent(saved.File);
                        break;
                    case DownloadNothingNew:
                        text = Strings.DownloadNothingNew;
                        break;
                    case DownloadError error:
                        failed.Add(links[i]);
                        text = error.Error ?? Strings.DownloadFailed;
                        log.Add(links[i] + Environment.NewLine + error.Log);
                        break;
                }
            }
            _downloadCts = null; // late progress reports must not overwrite the result
            if (failed.Count > 0)
            {
                percent = 0;
                if (links.Length > 1)
                {
                    text = $"{failed.Count} of {links.Length} links failed and are still in the box. {text}";
                    YtDlpPage.SetLinks(failed);
                }
                if (_state.ExpertMode) YtDlpPage.ShowInspect(string.Join(Environment.NewLine + Environment.NewLine, log));
            }

            YtDlpPage.SetRunning(false);
            YtDlpPage.SetProgress(percent, text);
            Builds.SetActivity(ActivityLog.Add("yt-dlp", text));
            FlashIfAway(started);
        }
        catch (OperationCanceledException)
        {
            if (!_closed) { YtDlpPage.SetRunning(false); YtDlpPage.SetProgress(0, Strings.DownloadCancelled); }
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex);
            if (!_closed) { YtDlpPage.SetRunning(false); YtDlpPage.SetProgress(0, ex.Message); }
        }
        finally
        {
            _downloadCts = null;
            if (!_closed) DownloadShelf.Visibility = Visibility.Collapsed;
            finished.TrySetResult();
            if (holdsYtDlp)
            {
                _ytDlpBusy = false;
                KeepAwake(false);
                if (!_closed) Settings.YtDlpSettings.SetBusy(false);
            }
            if (!_closed) YtDlpPage.SetRunning(false);
        }
    }
}
