using VlcUpdater.Services;
using VlcUpdater.Views;

namespace VlcUpdater;

/// <summary>
/// Updating THIS app from its GitHub Releases (stable, or pre-releases when the setting is on).
/// A new version first shows the full "What's new" dialog (once per version); "Update and restart" installs it,
/// "Later" leaves the banner up without asking again for that version. A portable copy can't replace itself: the
/// banner's main button opens the download page instead. The background check may have fetched the setup already,
/// which <see cref="SelfUpdater.DownloadAsync"/> then reuses.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>True = stop here: the app is restarting, or a forced release blocks it.</summary>
    private async Task<bool> SelfUpdateCheckAsync()
    {
        Banner.Hide();
        _selfUpdate = null;

        // A copy run from a build folder or debugger must never overwrite the installed app.
        // A portable copy may look for updates (and show their notes) but never installs one.
        var installed = SelfUpdater.IsInstalledCopy();
        if (!installed && !Portable.IsPortable) return false;

        UpdateCheck check;
        try { check = await SelfUpdater.CheckAsync(_state.AllowPreRelease, DataReset.DataVersion(_state), Ct); }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested || _opCts?.IsCancellationRequested == true) { throw; }
        catch (Exception ex)
        {
            if (RefreshGate()) { Gate.ShowError(ex.Message); return true; }
            // Not worth blocking the VLC check. A rate limit says when GitHub will answer again.
            if (ex is RateLimitedException limit)
                Banner.ShowNotice(Strings.RateLimitedTitle, limit.Message, Strings.Ok);
            return false;
        }

        if (check.ResetDue) DataReset.ScheduleAndRestart(_state); // returns only if Windows refused
        else
        {
            _state.DataVersion = Net.CurrentVersion.ToString();
            _state.ResetAtVersion = null; // forgets an install that never happened
        }

        _selfUpdate = check.Update;
        _state.RequiredVersion = check.Required?.ToString();
        _state.RequiredManual = check.Required is not null && (check.RequiredManual || check.Update is null);
        StateStore.Save(_state);

        if (RefreshGate())
        {
            // A required update ignores "Keep this updater up to date" and "Later".
            if (installed && !_state.RequiredManual && check.Update is { } must)
            {
                if (ForcedInstall.JustTried(_state, must.Version, DateTime.Now)) Gate.ShowError(Strings.RequiredDidNotFinish);
                else await InstallRequiredAsync(must);
            }
            return true;
        }

        if (check.Update is not { } info) return false;

        var canInstall = installed && !info.Flags.HasFlag(ReleaseFlags.Manual);
        var later = _state.SelfUpdateLaterVersion == info.Version.ToString();

        // The full "What's new" dialog, once per version, unless the user already said "Later" to this one.
        if (_state.ShowWhatsNew && !later && _promptedThisRun != info.Version.ToString())
        {
            _promptedThisRun = info.Version.ToString();
            if (await ShowUpdateDialogAsync(info, canInstall))
                return await InstallOrOpenAsync(info, canInstall);
        }
        // Dialog switched off: silent when automatic updating is on, a banner otherwise.
        else if (canInstall && _state.AutoUpdateSelf && !_state.ShowWhatsNew && !later)
        {
            return await InstallOrOpenAsync(info, canInstall);
        }

        ShowSelfBanner(info, canInstall, later);
        return false;
    }

    /// <summary>The "a newer updater is ready" card: version, size, date, notes and the main action.</summary>
    private void ShowSelfBanner(SelfUpdateInfo info, bool installed, bool later)
    {
        var detail = Format.Join(
            installed ? Strings.SelfBannerRange(info.Version) : Strings.SelfAvailablePortable(info),
            Strings.SelfBannerMeta(info),
            later ? Strings.SelfLaterNote(info.Version) : null);

        Banner.ShowUpdate(
            installed ? Strings.SelfBannerTitle(info.Version) : Strings.SelfBannerPortable(info.Version),
            detail,
            installed ? Strings.UpdateAndRestart : Strings.OpenDownloadPage,
            showNotes: info.Notes.Length > 0);
    }

    /// <summary>The banner's main button: install it (installed copy) or open the release page (portable).</summary>
    private async Task StartSelfUpdateAsync()
    {
        if (_selfUpdate is not { } info) return;
        if (!SelfUpdater.IsInstalledCopy() || info.Flags.HasFlag(ReleaseFlags.Manual)) { OpenUrl(info.PageUrl); return; }
        await RunGuardedAsync(() => ApplySelfUpdateAsync(info));
    }

    /// <summary>"What's new" on the banner: the release notes, without installing anything.</summary>
    private async Task ShowSelfUpdateNotesAsync()
    {
        if (_selfUpdate is not { } info) return;
        try
        {
            await ShowDialogAsync(new WhatsNewDialog(Root.XamlRoot, Strings.UpdateDialogTitle(info.Version),
                Strings.SelfUpdateRange(info.Version),
                info.Notes.Length > 0 ? info.Notes : Strings.NoNotes,
                primary: null, Strings.Close));
        }
        catch { /* a dialog must never break the check flow */ }
    }

    /// <summary>"Later": stop asking about this version until a newer one appears. The next check still looks.</summary>
    private void DismissSelfUpdate()
    {
        if (_selfUpdate is { } info) _state.SelfUpdateLaterVersion = info.Version.ToString();
        StateStore.Save(_state);
        Banner.Hide();
    }

    /// <summary>Installs the update (installed copy) or opens the release page (portable). True = we are restarting.</summary>
    private async Task<bool> InstallOrOpenAsync(SelfUpdateInfo info, bool installed)
    {
        if (!installed)
        {
            OpenUrl(info.PageUrl);
            ShowSelfBanner(info, installed: false, later: false);
            return false;
        }

        try
        {
            await ApplySelfUpdateAsync(info);
            return true;
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            Banner.ShowNotice(Strings.WentWrong, Strings.SelfFailed(ex.Message), Strings.Ok);
            return false; // a broken self-update must not stop VLC from updating
        }
    }

    private static void OpenUrl(string url)
    {
        try { Elevation.OpenAsUser(url); }
        catch { /* no default browser: nothing sensible to do */ }
    }

    private async Task ApplySelfUpdateAsync(SelfUpdateInfo info, IProgress<DownloadProgress>? progress = null)
    {
        Banner.Hide();
        Status.Set(Strings.SelfUpdating, Strings.SelfUpdateRange(info.Version), Phase.Download);
        Status.SetBar(true, indeterminate: false);

        var path = await SelfUpdater.DownloadAsync(info, progress ?? MakeProgress(Strings.SelfUpdating), Ct);

        Status.Set(Strings.Restarting, Strings.RestartingDetail(info.Version), Phase.Working);
        Status.SetBar(true);
        if (info.Flags.HasFlag(ReleaseFlags.Clear)) { _state.ResetAtVersion = info.Version.ToString(); StateStore.Save(_state); }
        Gate.ShowRestarting(); // only visible during a required update
        await _ytDlpTask; // never restart in the middle of a yt-dlp update
        SelfUpdater.LaunchInstaller(path);
        ForcedInstall.Record(_state, info.Version, DateTime.Now);

        // It worked: forget any "Later", so the next version is offered properly again.
        _state.SelfUpdateLaterVersion = null;
        StateStore.Save(_state);

        await Task.Delay(400); // let the installer window appear, then get out of its way
        Close();
    }
}
