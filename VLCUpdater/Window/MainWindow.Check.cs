using VLCUpdater.Services;
using VLCUpdater.Views;

namespace VLCUpdater;

/// <summary>The "check for updates" flow: this updater first, then VLC. Decides what the status card says.</summary>
public sealed partial class MainWindow
{
    private (VlcInstall? Install, VlcArch Target) ResolveTarget()
    {
        var inst = VlcLocator.Find();
        var target = ArchInfo.ParseKey(_state.ArchOverride) ?? inst?.Arch ?? ArchInfo.Native;
        if (!ArchInfo.Supported.Contains(target)) target = ArchInfo.Native;
        return (inst, target);
    }

    /// <summary>A pause that ran out while the window was open: forget it, so the Settings picker says "Not paused" again.</summary>
    private void ClearExpiredPause()
    {
        if (_state.AutoUpdatePausedUntil is null || _state.IsAutoUpdatePaused()) return;
        _state.AutoUpdatePausedUntil = null;
        StateStore.Save(_state);
        Settings.RefreshPause();
    }

    /// <summary>The commit hash of an older build, if the server can say. Only used for the change list.</summary>
    private async Task<string?> TryHashAsync(string folder)
    {
        try { return (await _updates.ResolveAsync(folder, Ct))?.Hash; }
        catch (HttpRequestException) { return null; }
    }

    private async Task CheckFlowAsync()
    {
        ClearExpiredPause();
        _justUpdated = null; // the "what changed" highlight is shown once
        _pending = null;
        _pendingIsSwitch = false;

        Status.Set(Strings.Checking, Strings.CheckingDetail, Phase.Working);

        var (vlc, target) = ResolveTarget();
        _target = target;
        _updates.Arch = target;

        // Both servers are asked at once. This updater is still acted on first.
        var listing = _updates.ListFoldersAsync(Ct);
        _ = listing.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted); // awaited below

        // 1) This updater. If it replaced itself, this process is exiting.
        if (await SelfUpdateCheckAsync()) return;

        // 2) Then VLC.
        Status.Set(Strings.CheckingVlc, Strings.ChannelDetail(target), Phase.Working);
        var folders = await listing;
        var previousEstimate = _state.NightlyPublishMinutesUtc;
        _state.NightlyPublishMinutesUtc = Nightly.ObservedMinutesUtc;
        if (previousEstimate != _state.NightlyPublishMinutesUtc && _state.BackgroundCheck)
        {
            StateStore.Save(_state);
            await SyncBackgroundOnStartAsync();
        }
        ApplyCheckInterval(); // use the observed publication time for the next check
        var latest = await _updates.GetLatestAsync(folders, Ct);
        _latest = latest;

        _state.LastChecked = DateTime.Now;
        Builds.SetBuilds(folders, target);
        Tiles.SetInstalled(_state.InstalledBuild, vlc?.Arch ?? ArchInfo.ParseKey(_state.InstalledArch));
        Tiles.SetLatest(latest);

        // First run with VLC already installed: we don't know which nightly it is, so ask (see MainWindow.Setup.cs).
        if (_state.InstalledBuild is null && vlc is not null && (vlc.Arch is null || vlc.Arch == target))
        {
            StateStore.Save(_state);
            Actions.SetLastChecked(_state.LastChecked);

            if (await IdentifyInstalledAsync(latest, target, folders) is not { } have)
            {
                await InstallBuildAsync(latest); // unknown or old: install the newest to be safe
                return;
            }

            _state.InstalledBuild = have;
            _state.InstalledHash = have == latest.Folder ? latest.Hash : await TryHashAsync(have);
            _state.InstalledArch = target.Key();
            StateStore.Save(_state);
            Tiles.SetInstalled(have, target);

            if (have == latest.Folder)
            {
                Status.Set(Strings.FirstRun, Strings.FirstRunDetail, Phase.Good, vlcCurrent: true);
                return;
            }
            // An older build: carry on below, so auto-update, pause and skip behave as usual.
        }

        StateStore.Save(_state);
        Actions.SetLastChecked(_state.LastChecked);

        var archSwitch = vlc?.Arch is { } installedArch && installedArch != target;

        if (vlc is not null && !archSwitch && string.CompareOrdinal(_state.InstalledBuild, latest.Folder) >= 0)
        {
            Status.Set(Strings.UpToDate, Format.Join(Strings.UpToDateDetail(target), Strings.NextNightly(Nightly.ExpectedLocal())),
                Phase.Good, vlcCurrent: true);
            return;
        }

        // Never switch CPU type behind the user's back, even with auto-update on.
        if (archSwitch)
        {
            _pending = latest;
            _pendingIsSwitch = true;
            Status.Set(Strings.SwitchBuild, Strings.SwitchDetail(vlc!.Arch!.Value, target, latest.Folder), Phase.Warn);
            return;
        }

        // The user chose to skip exactly this nightly: stay put until a newer one appears.
        if (_state.SkippedBuild == latest.Folder)
        {
            Status.Set(Strings.SkippedTitle, Strings.SkippedDetail(latest.Folder), Phase.Good);
            return;
        }

        if (!_state.AutoUpdate)
        {
            _pending = latest;
            Status.Set(Strings.UpdateAvailable, Strings.UpdateDetail(_state.InstalledBuild, latest.Folder), Phase.Warn);
            return;
        }

        // Paused: hold the install until "Update now" (or until the pause runs out), and say until when.
        if (_state.AutoUpdatePausedUntil is { } until && _state.IsAutoUpdatePaused())
        {
            _pending = latest;
            Status.Set(Strings.PausedTitle, Strings.PausedDetail(latest.Folder, until), Phase.Warn);
            return;
        }

        await InstallBuildAsync(latest);
    }
}

/// <summary>
/// The "Changes" tab and the BEHIND tile: which two nightlies to compare, and loading the commits between them.
/// Runs by itself after every action (see RunGuardedAsync); skips the network if the range hasn't changed.
/// </summary>
public sealed partial class MainWindow
{
    private string? _changesKey; // "from>to" of what is currently shown

    /// <summary>The two builds worth comparing right now, or null if there's nothing to show.</summary>
    private ChangeRange? CurrentRange()
    {
        var installed = _state.InstalledBuild;

        // Update waiting: installed -> latest.
        if (installed is not null && _latest is { } lat && lat.Arch == _target &&
            string.CompareOrdinal(installed, lat.Folder) < 0)
            return new ChangeRange(installed, _state.InstalledHash, lat.Folder, lat.Hash, Strings.WhatsNew, Pending: true);

        // Up to date: show what the last update brought.
        if (installed is not null && _state.PreviousBuild is { } prev &&
            string.CompareOrdinal(prev, installed) < 0)
            return new ChangeRange(prev, _state.PreviousHash, installed, _state.InstalledHash, Strings.LastUpdate);

        return null;
    }

    private void SetBadge(int count)
    {
        BehindBadge.Value = count;
        BehindBadge.Visibility = count > 0 ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    }

    private async Task RefreshChangesAsync()
    {
        var range = CurrentRange();
        if (range is null)
        {
            _changesKey = null;
            Changes.ShowNone();
            SetBadge(0);
            if (_state.InstalledBuild is not null && _latest is not null) Tiles.SetBehind("0", Strings.BehindNone);
            else Tiles.SetBehind("\u2014", "");
            return;
        }

        var key = $"{range.FromFolder}>{range.ToFolder}:{range.Pending}";
        if (key == _changesKey) return; // already showing this one
        _changesKey = key;

        Changes.ShowLoading(range);
        Tiles.SetBehind("\u2026", range.Pending ? Strings.BehindCaption : "");

        try
        {
            var log = await ChangelogService.GetAsync(range, _cts.Token);
            if (_closed || key != _changesKey) return; // window closed, or a newer range replaced this one

            Changes.Show(range, log);
            SetBadge(range.Pending ? log.Total : 0);
            Tiles.SetBehind(range.Pending ? log.Total.ToString() : "0", range.Pending ? Strings.BehindCaption : Strings.BehindNone);
        }
        catch (OperationCanceledException) when (_closed) { }
        catch (Exception ex)
        {
            if (_closed) return;
            _changesKey = null; // let the next refresh try again
            Changes.ShowError(ex.Message);
            Tiles.SetBehind("\u2014", "");
        }
    }
}
