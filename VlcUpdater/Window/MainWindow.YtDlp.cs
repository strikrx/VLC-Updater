using Microsoft.UI.Xaml.Controls;
using VlcUpdater.Services;

namespace VlcUpdater;

/// <summary>
/// yt-dlp: update when the app opens, show the result in a banner, switch channels. Runs beside the VLC check, so
/// neither waits for the other. Schedule rules are in Services/YtDlp/YtDlpSchedule.cs.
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
}
