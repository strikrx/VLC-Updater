using Microsoft.UI.Xaml;
using Microsoft.UI;
using VLCUpdater.Services;
using VLCUpdater.Views;

namespace VLCUpdater;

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
            if (check.RecacheDue) InstallerCache.Clear(); // before DataVersion moves on
            _state.DataVersion = Net.CurrentVersion.ToString();
            _state.ResetAtVersion = null; // forgets an install that never happened
        }

        _selfUpdate = check.Offer.Release;
        check.Offer.SaveRequirement(_state);
        StateStore.Save(_state);

        if (RefreshGate())
        {
            // A required update ignores "Keep this updater up to date" and "Later".
            if (installed && !_state.RequiredManual && check.Offer.Release is { } must)
            {
                if (ForcedInstall.JustTried(_state, must.Version, DateTime.Now)) Gate.ShowError(Strings.RequiredDidNotFinish);
                else await InstallRequiredAsync(must);
            }
            return true;
        }

        if (check.Offer.Release is not { } info) return false;

        var canInstall = installed && !info.Flags.HasFlag(ReleaseFlags.Manual);
        var later = _state.SelfUpdateLaterVersion == info.Version.ToString()
                    && !info.Flags.HasFlag(ReleaseFlags.Security); // security releases keep asking
        var wantsDialog = info.Flags.HasFlag(ReleaseFlags.Notes)
                          || (_state.ShowWhatsNew && !info.Flags.HasFlag(ReleaseFlags.Quiet));

        // The full "What's new" dialog, once per version, unless the user already said "Later" to this one.
        if (wantsDialog && !later && _promptedThisRun != info.Version.ToString())
        {
            _promptedThisRun = info.Version.ToString();
            if (await ShowUpdateDialogAsync(info, canInstall))
                return await InstallOrOpenAsync(info, canInstall);
        }
        // Dialog switched off: silent when automatic updating is on, a banner otherwise.
        else if (canInstall && _state.AutoUpdateSelf && !wantsDialog && !later)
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
        await RunGuardedAsync(async () => { await InstallOrOpenAsync(info, installed: true); });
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
                primary: null, Strings.Close, info.Flags, info.PageUrl));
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
            Status.Set(Strings.SelfUpdateFailedTitle, ex.Message, Phase.Bad);
            Banner.ShowFailure(Strings.SelfUpdateFailedTitle, Strings.SelfFailed(ex.Message));
            return false; // a broken self-update must not stop VLC from updating
        }
    }

    private static void OpenUrl(string url)
    {
        try { if (Net.IsWebLink(url)) Elevation.OpenAsUser(url); }
        catch { /* no default browser: nothing sensible to do */ }
    }

    private async Task ApplySelfUpdateAsync(SelfUpdateInfo info, IProgress<DownloadProgress>? progress = null)
    {
        var downloading = true;
        if (progress is null)
            Banner.ShowProgress(Strings.SelfUpdating, Strings.SelfUpdateRange(info.Version), null);
        Status.Set(Strings.SelfUpdating, Strings.SelfUpdateRange(info.Version), Phase.Download);
        Status.SetBar(true, indeterminate: false);

        var statusProgress = MakeProgress(Strings.SelfUpdating);
        var display = progress ?? new Progress<DownloadProgress>(p =>
        {
            if (_closed || !downloading) return;
            statusProgress.Report(p);
            Banner.ShowProgress(Strings.SelfUpdating, Strings.SelfDownloadDetail(p),
                p.Note is null && p.Total > 0 ? Math.Clamp(p.Percent, 0, 100) : null);
        });
        string path;
        try { path = await SelfUpdater.DownloadAsync(info, display, Ct); }
        finally { downloading = false; } // ignore queued progress after completion or failure

        Status.Set(Strings.Restarting, Strings.RestartingDetail(info.Version), Phase.Working);
        Status.SetBar(true);
        if (progress is null)
            Banner.ShowProgress(Strings.Restarting,
                _ytDlpTask.IsCompleted ? Strings.RestartingDetail(info.Version) : Strings.SelfUpdateWaiting, null);
        if (info.Flags.HasFlag(ReleaseFlags.Clear)) { _state.ResetAtVersion = info.Version.ToString(); StateStore.Save(_state); }
        if (info.Flags.HasFlag(ReleaseFlags.Recache)) { _state.ClearCacheAtVersion = info.Version.ToString(); StateStore.Save(_state); }
        Gate.ShowRestarting(); // only visible during a required update
        await _ytDlpTask; // never restart in the middle of a yt-dlp update
        using (await InstallerCache.PinAsync(path, info.Sha256, System.Security.Cryptography.SHA256.Create(), Ct))
            SelfUpdater.LaunchInstaller(path);
        ForcedInstall.Record(_state, info.Version, DateTime.Now);

        // It worked: forget any "Later", so the next version is offered properly again.
        _state.SelfUpdateLaterVersion = null;
        StateStore.Save(_state);

        await Task.Delay(400); // let the installer window appear, then get out of its way
        Close();
    }
}

/// <summary>
/// Forced releases. The requirement is saved as soon as it is seen, so closing the app or going offline does not
/// get past it. A successful check that no longer finds the tag (you removed it on GitHub) lifts it.
/// </summary>
public sealed partial class MainWindow
{
    private Version? RequiredVersion =>
        (Portable.IsPortable || SelfUpdater.IsInstalledCopy())
        && Version.TryParse(_state.RequiredVersion, out var v) && Net.Normalize(v) > Net.CurrentVersion
            ? Net.Normalize(v) : null;

    /// <summary>Shows or hides the gate to match the saved requirement. True = the app is blocked.</summary>
    private bool RefreshGate()
    {
        var required = RequiredVersion;
        Gate.Visibility = required is null ? Visibility.Collapsed : Visibility.Visible;
        Nav.Visibility = required is null ? Visibility.Visible : Visibility.Collapsed;
        AppTitleBar.IsPaneToggleButtonVisible = required is null;
        PaintCaptionButtons(onGate: required is not null);
        if (required is not null)
            Gate.Show(required, _state.RequiredManual || Portable.IsPortable, _state.RequiredReset,
                _selfUpdate?.PageUrl ?? AppConfig.RepoUrl + "/releases/latest");
        return required is not null;
    }

    /// <summary>White window buttons disappear on the orange gate, so they turn black while it is up.</summary>
    private void PaintCaptionButtons(bool onGate)
    {
        var bar = AppWindow.TitleBar;
        Windows.UI.Color? ink = onGate ? Colors.Black : null;
        bar.ButtonForegroundColor = bar.ButtonInactiveForegroundColor = ink;
        bar.ButtonHoverForegroundColor = bar.ButtonPressedForegroundColor = ink;
        Windows.UI.Color? shade = onGate ? Windows.UI.Color.FromArgb(0x33, 0, 0, 0) : null;
        bar.ButtonHoverBackgroundColor = bar.ButtonPressedBackgroundColor = shade;
    }

    /// <summary>The gate's button.</summary>
    private async Task UpdateFromGateAsync()
    {
        if (_state.RequiredManual || Portable.IsPortable)
        {
            OpenUrl(_selfUpdate?.PageUrl ?? AppConfig.RepoUrl + "/releases/latest");
            return;
        }
        await RunGuardedAsync(async () =>
        {
            if (_selfUpdate is { InstallerUrl.Length: > 0 } info) await InstallRequiredAsync(info);
            else await CheckFlowAsync(); // offline earlier: look again
        });
    }

    private async Task InstallRequiredAsync(SelfUpdateInfo info)
    {
        try { await ApplySelfUpdateAsync(info, new Progress<DownloadProgress>(Gate.SetProgress)); }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested) { throw; }
        catch (Exception ex) { Gate.ShowError(Strings.SelfFailed(ex.Message)); }
    }
}
