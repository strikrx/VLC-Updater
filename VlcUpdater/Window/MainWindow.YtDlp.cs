using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VlcUpdater.Services;

namespace VlcUpdater;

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
        if (!_ytDlpBusy) _ytDlpTask = RunYtDlpAsync(asked, switchTo: null);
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
                result = new(false, false, null, null, null, Strings.RateLimited(retryAt));
            else
            {
                if (switchTo is not null) ShowYtDlp(Strings.YtDlpSwitching(switchTo), InfoBarSeverity.Informational);
                result = switchTo is null ? await YtDlp.UpdateAsync(exe) : await YtDlp.SwitchAsync(exe, switchTo);
            }
            if (_closed) return;

            if (!result.Ok) ShowYtDlp(result.Error!, InfoBarSeverity.Warning);
            else ShowYtDlp(result.Changed ? Strings.YtDlpUpdated(result.From, result.Version!) : Strings.YtDlpUpToDate(result.Version!),
                InfoBarSeverity.Success);

            // What is installed now: the update's own output says it; ask again only if it didn't.
            var (now, channel) = result.Ok && result.Channel is not null
                ? (result.Version, result.Channel)
                : await YtDlp.CurrentAsync(exe);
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
            if (YtDlp.FindTool(AppConfig.WingetExe) is null)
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
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",
                "/k " + string.Join(" & ", ids.Select(id => $"winget install --id {id} -e"))) { UseShellExecute = true });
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
        StateStore.Save(_state);

        var started = DateTime.Now;
        var finished = new TaskCompletionSource();
        var holdsYtDlp = false;
        YtDlpPage.SetRunning(true);
        try
        {
            if (_ytDlpBusy)
            {
                YtDlpPage.SetProgress(null, Strings.DownloadWaiting);
                await _ytDlpTask.WaitAsync(cts.Token);
            }
            // While downloading: no yt-dlp update, and a self-update waits before restarting.
            _ytDlpBusy = holdsYtDlp = true;
            _ytDlpTask = finished.Task;
            Settings.YtDlpSettings.SetBusy(true);
            KeepAwake(true);
            YtDlpPage.SetProgress(null, Strings.DownloadStarting);

            var exe = await Task.Run(YtDlp.Find);
            if (exe is null) { await RefreshYtDlpPageAsync(); YtDlpPage.SetProgress(0, Strings.YtDlpNotFound); return; }

            var progress = new Progress<DownloadProgress>(p =>
            {
                if (ReferenceEquals(_downloadCts, cts) && !cts.IsCancellationRequested) YtDlpPage.SetProgress(p.Percent, p.Detail);
            });
            var result = await YtDlp.DownloadAsync(exe, request, progress, cts.Token);
            if (_closed) return;
            _downloadCts = null; // late progress reports must not overwrite the result

            var text = !result.Ok ? result.Error ?? Strings.DownloadFailed
                : result.File is { } file ? Strings.DownloadDone(file, result.Count) : Strings.DownloadNothingNew;
            YtDlpPage.SetRunning(false);
            YtDlpPage.SetProgress(result.Ok ? 100 : 0, text);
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
