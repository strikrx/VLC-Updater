using Microsoft.UI.Xaml.Controls;
using VLCUpdater.Services;
using VLCUpdater.Views;

namespace VLCUpdater;

/// <summary>Getting a verified installer, running it, and recording the result. Progress text comes from Strings.cs.</summary>
public sealed partial class MainWindow
{
    /// <summary>Install one specific nightly chosen in the Builds tab (works offline if it is cached).</summary>
    private async Task InstallFolderAsync(string folder, bool protect = true, bool forceSilent = false)
    {
        Status.Set(Strings.Preparing, folder, Phase.Working);

        BuildInfo? build = null;
        try { build = await _updates.ResolveAsync(folder, Ct); }
        catch (HttpRequestException) { /* offline: the cache may still have it */ }
        build ??= InstallerCache.TryGetBuild(folder, _target);

        await InstallBuildAsync(build ?? throw new InvalidOperationException(Strings.NoExeForBuild), protect, forceSilent);
    }

    private async Task InstallBuildAsync(BuildInfo build, bool protect = true, bool forceSilent = false)
    {
        _pending = null;
        try
        {
            await InstallCoreAsync(build, protect, forceSilent);
        }
        catch
        {
            _pending = build; // let "Update now" retry without another network check
            throw;
        }
    }

    private async Task InstallCoreAsync(BuildInfo build, bool protect, bool forceSilent)
    {
        var current = VlcLocator.Find();
        if (current?.Arch is { } have && have != build.Arch && !await ConfirmArchSwitchAsync(have, build.Arch))
        {
            Status.Set(Strings.CancelledTitle, Strings.LeftAsIs, Phase.Warn);
            _pending = build;
            return;
        }

        // Show what is about to change while it downloads.
        _justUpdated = null;
        if (_state.HighlightChanges && _state.InstalledBuild is { } old && build.Folder == _latest?.Folder)
            Tiles.ShowPending(old, build.Folder);
        _ = RefreshChangesAsync(); // the new commits are on screen before and during the install

        // Get the installer first while VLC keeps running: only close it right before installing.
        var (installer, sha512) = await EnsureInstallerAsync(build);
        using var pin = await InstallerCache.PinAsync(installer, sha512, System.Security.Cryptography.SHA512.Create(), Ct);

        string? copy = null;
        string? copyError = null;
        try { copy = await InstallerCache.SaveCopyAsync(build, installer, _state.KeepInstallerIn, Ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            CrashLog.Write(ex); // a full or missing folder must not block the update
            copyError = Strings.CopyFailed(ex.Message);
        }

        var silent = forceSilent || !_state.RunInstallerMyself;
        if (!silent) await WaitForLaunchAsync(build, copy ?? installer, copy, copyError);

        var wasRunning = await CloseVlcAsync();

        // Broken-build protection only judges a new build if the one being replaced passes the same test,
        // so something odd about this PC can't cause a false rollback.
        var canTest = false;
        if (protect && _state.BrokenBuildProtection && !Elevation.IsElevated && build.Arch == _target
            && _state.InstalledBuild is { } replaced && replaced != build.Folder
            && VlcLocator.Find(build.Arch) is { } previous && previous.Arch == build.Arch)
            canTest = await VlcProcess.StartsCleanlyAsync(previous.Exe, Ct);

        var installed = false;
        var stuck = false;
        try
        {
            var code = await RunInstallerAsync(installer, build.Arch, silent);
            if (!silent && code is 1 or 2) // NSIS: the user cancelled, or setup was aborted
            {
                _pending = build;
                Status.Set(Strings.WizardClosedTitle, Strings.WizardClosed, Phase.Warn);
                return;
            }
            if (code != 0 && silent)
            {
                Status.Set(Strings.Retrying, Strings.RetryDetail(code), Phase.Working);
                await Task.Delay(2000, Ct);
                await CloseVlcAsync(); // it may have been opened again
                code = await RunInstallerAsync(installer, build.Arch, silent);
            }
            if (code != 0) throw new InvalidOperationException(Strings.InstallFailed(code));

            installed = true;
        }
        catch (TimeoutException)
        {
            stuck = true; // the installer may still be working: don't start VLC on top of it
            throw;
        }
        finally
        {
            // If we closed VLC and then the install failed or UAC was declined, put the user's VLC back.
            if (!installed && !stuck && wasRunning)
            {
                try { VlcProcess.Launch(); } catch (Exception ex) { CrashLog.Write(ex); } // keep the real error
            }
        }

        // Make sure it really landed, and as the architecture we meant to install.
        var after = VlcLocator.Find(build.Arch)
                    ?? throw new InvalidOperationException(Strings.NoVlcAfter);
        var actualArch = after.Arch ?? build.Arch;

        var from = _state.InstalledBuild;
        if (_state.InstalledBuild != build.Folder)
        {
            _state.PreviousBuild = _state.InstalledBuild;
            _state.PreviousHash = _state.InstalledHash;
            _state.PreviousArch = _state.InstalledArch; // "Undo last update" needs to know which CPU type to go back to
        }
        _state.InstalledBuild = build.Folder;
        _state.InstalledHash = build.Hash;
        _state.InstalledArch = actualArch.Key();
        _state.SkippedBuild = null; // installed something: any earlier "skip" is moot
        _state.History.Insert(0, new HistoryEntry { When = DateTime.Now, From = from, To = build.Folder, Arch = actualArch.Label() });
        if (_state.History.Count > AppConfig.HistoryKeep)
            _state.History.RemoveRange(AppConfig.HistoryKeep, _state.History.Count - AppConfig.HistoryKeep);
        StateStore.Save(_state);
        Builds.SetHistory(_state.History);

        pin.Dispose(); // setup has run: the file may be removed now
        PruneCache(build.Arch, installer);
        Builds.Refresh();
        Tiles.SetInstalled(build.Folder, actualArch);
        if (from is not null && from != build.Folder) _justUpdated = (from, build.Folder);
        if (_state.RemoveVlcShortcut && Elevation.IsElevated) AdminTools.RemoveDesktopShortcut();

        if (canTest && from is not null)
        {
            Status.Set(Strings.TestingBuild, build.Folder, Phase.Working);
            Status.SetBar(true);
            if (!await VlcProcess.StartsCleanlyAsync(after.Exe, Ct))
            {
                await RollBackAsync(build.Folder, from, wasRunning);
                return;
            }
        }

        var note = actualArch != build.Arch ? Strings.ArchNote(actualArch, build.Arch) : "";
        Status.Set(Strings.Updated, Format.Join(Strings.UpdatedDetail(build.Folder, actualArch, note), copyError), Phase.Good, vlcCurrent: true);

        if (_state.LaunchAfterUpdate || wasRunning)
        {
            try { VlcProcess.Launch(); } catch (Exception ex) { CrashLog.Write(ex); } // the update itself worked
        }
    }

    /// <summary>The new build won't start: reinstall the one it replaced and skip the broken one.</summary>
    private async Task RollBackAsync(string bad, string back, bool wasRunning)
    {
        Status.Set(Strings.RollingBack, Strings.RollingBackDetail(bad, back), Phase.Warn);
        try
        {
            await InstallFolderAsync(back, protect: false, forceSilent: true); // a safety step: no wizard
        }
        catch (Exception ex) when (!_cts.IsCancellationRequested)
        {
            CrashLog.Write(ex);
            _state.SkippedBuild = bad;
            StateStore.Save(_state);
            Status.Set(Strings.RollbackFailedTitle, Strings.RollbackFailed(bad, back, ex.Message), Phase.Bad);
            return; // "Update now" is left pointing at the previous build
        }
        if (_state.InstalledBuild != back) return;

        _state.SkippedBuild = bad;
        _state.PreviousBuild = _state.PreviousHash = _state.PreviousArch = null;
        _justUpdated = null;
        StateStore.Save(_state);
        Builds.SetSkipped(bad);
        Status.Set(Strings.RolledBackTitle, Strings.RolledBack(bad, back), Phase.Warn);
        if (wasRunning && !_state.LaunchAfterUpdate)
        {
            try { VlcProcess.Launch(); } catch (Exception ex) { CrashLog.Write(ex); }
        }
    }

    /// <summary>"Run the installer myself": hold here until the user presses Launch installer (or Cancel).</summary>
    private async Task WaitForLaunchAsync(BuildInfo build, string file, string? copy, string? copyError)
    {
        var launch = new TaskCompletionSource();
        void Launch(object? s, EventArgs e) => launch.TrySetResult();
        void Show(object? s, EventArgs e) => VlcProcess.OpenFolder(Path.GetDirectoryName(file)!);

        Status.Set(Strings.ReadyTitle, Format.Join(Strings.ReadyDetail(build.Folder, copy), copyError), Phase.Warn);
        Status.SetBar(false);
        Status.SetInstallerReady(true);
        Status.SetCancel(visible: true);
        Status.LaunchInstallerClicked += Launch;
        Status.ShowInstallerClicked += Show;
        KeepAwake(false); // waiting for a person: the PC may sleep
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        if (Native.GetForegroundWindow() != hwnd) Native.FlashWindow(hwnd, true);
        try
        {
            using var cancel = Ct.Register(() => launch.TrySetCanceled());
            await launch.Task;
        }
        finally
        {
            KeepAwake(true);
            Status.LaunchInstallerClicked -= Launch;
            Status.ShowInstallerClicked -= Show;
            if (!_closed)
            {
                Status.SetInstallerReady(false);
                Status.SetCancel(visible: false);
            }
        }
    }

    /// <summary>Says "waiting for permission" only until Windows has actually started the installer.</summary>
    private async Task<int> RunInstallerAsync(string installer, VlcArch arch, bool silent)
    {
        var dir = Path.GetDirectoryName(VlcLocator.Find(arch)?.Exe)
                  ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "VideoLAN", "VLC");
        var running = silent ? Strings.InstallerRunning : Strings.WizardRunning;
        var clock = new Microsoft.UI.Xaml.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        DateTime? began = null;
        clock.Tick += (_, _) =>
        {
            if (!_closed && began is { } at) Status.SetDetail(Format.Join(running, $"{DateTime.Now - at:m\\:ss}"));
        };
        Status.Set(Strings.Installing, Elevation.IsElevated ? running : Strings.WaitingForPermission, Phase.Working);
        Status.SetBar(true);
        Activate(); // the prompt opens in front only if its owner is in front; otherwise it flashes on the taskbar
        try
        {
            return await VlcSetup.RunAsync(installer, dir, silent, WinRT.Interop.WindowNative.GetWindowHandle(this),
                () => { if (_closed) return; began = DateTime.Now; Status.SetDetail(running); clock.Start(); }, Ct);
        }
        finally { clock.Stop(); }
    }

    /// <summary>Saving off: remove installed setups. Saving on: trim to the chosen count, never the current or previous build.</summary>
    private void PruneCache(VlcArch arch, string? protect = null)
    {
        if (!_state.CacheInstallers) { InstallerCache.Trim(_state.InstalledBuild); return; }

        string? Cached(string? folder, string? archKey) =>
            folder is not null && ArchInfo.ParseKey(archKey) == arch ? InstallerCache.FindFor(folder, arch) : null;

        InstallerCache.Prune(arch, _state.CacheKeep,
            new string?[] { protect, Cached(_state.InstalledBuild, _state.InstalledArch), Cached(_state.PreviousBuild, _state.PreviousArch) });
    }

    /// <summary>At start: clear installers that are no longer wanted (this frees space after the 27.5 update).</summary>
    private void PruneStartupCache()
    {
        foreach (var arch in ArchInfo.Supported) PruneCache(arch);
        Builds.Refresh();
    }

    private async Task<(string Path, string Sha512)> EnsureInstallerAsync(BuildInfo build)
    {
        var stage = new Progress<InstallStage>(s =>
        {
            if (_closed) return;
            switch (s)
            {
                case InstallStage.UsingCache:
                    Status.SetCancel(visible: false);
                    Status.Set(Strings.CheckingCache, build.ExeName, Phase.Working);
                    Status.SetBar(true);
                    break;
                case InstallStage.Downloading:
                    Status.Set(Strings.Downloading + "\u2026", build.ExeName, Phase.Download);
                    Status.SetBar(true, indeterminate: false);
                    Status.SetCancel(visible: true);
                    break;
                case InstallStage.Verifying:
                    Status.SetCancel(visible: false);
                    Status.Set(Strings.Verifying, Strings.VerifyingDetail, Phase.Working);
                    Status.SetBar(true);
                    break;
            }
        });

        try
        {
            return await _updates.EnsureInstallerAsync(build, MakeProgress(Strings.Downloading), stage, Ct);
        }
        finally
        {
            Status.SetCancel(visible: false);
        }
    }

    /// <summary>Turns download progress into the status line, bar and "12 MB/s · 1m 04s left" detail.</summary>
    private IProgress<DownloadProgress> MakeProgress(string title) => new Progress<DownloadProgress>(p =>
    {
        if (_closed) return;

        if (p.Note is not null)
        {
            Status.SetTitle(Strings.Reconnecting);
            Status.SetDetail(p.Note);
            Status.SetIndeterminate();
            return;
        }

        if (p.Total > 0) Status.SetPercent(p.Percent); else Status.SetIndeterminate();
        Status.SetTitle($"{title}\u2026");

        Status.SetDetail(Format.Join(
            p.Total > 0 ? $"{Format.Bytes(p.Received)} of {Format.Bytes(p.Total)}" : Format.Bytes(p.Received),
            p.BytesPerSecond > 0 ? $"{Format.Bytes(p.BytesPerSecond)}/s" : null,
            p.Eta is { } eta ? $"{Format.Eta(eta)} left" : null));
    });
}

/// <summary>Questions for the user, and closing VLC before an install. Wording lives in Strings.cs.</summary>
public sealed partial class MainWindow
{
    /// <summary>Two-button dialog. Returns true if the main button was pressed.</summary>
    private async Task<bool> ConfirmAsync(string title, string body, string yes, bool yesIsDefault = false) =>
        await ShowDialogAsync(new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = title,
            Content = body,
            PrimaryButtonText = yes,
            CloseButtonText = Strings.Cancel,
            DefaultButton = yesIsDefault ? ContentDialogButton.Primary : ContentDialogButton.Close
        }) == ContentDialogResult.Primary;

    private Task<bool> ConfirmArchSwitchAsync(VlcArch from, VlcArch to) =>
        ConfirmAsync(Strings.SwitchDialogTitle(to), Strings.SwitchDialogBody(from, to), Strings.InstallArch(to));

    /// <summary>
    /// Force closes any VLC, without asking. A process that survives (another user's, say) doesn't block the install.
    /// Returns true if VLC had a window open, so only then is it reopened afterwards.
    /// </summary>
    private async Task<bool> CloseVlcAsync()
    {
        if (!VlcProcess.IsRunning()) return false;

        var hadWindow = VlcProcess.HasWindow();
        Status.Set(Strings.ClosingVlc, Strings.ClosingVlcDetail, Phase.Working);
        Status.SetBar(true);
        VlcProcess.Kill();
        await VlcProcess.WaitForExitAsync(AppConfig.VlcKillPolls, AppConfig.VlcKillPollInterval, Ct);
        return hadWindow;
    }
}

/// <summary>
/// "Undo last update": go back to the build we just replaced. Uses the cached installer when there is one (works
/// offline), otherwise downloads that build again. Only offered for the same CPU type, so it can never switch
/// architecture by accident. After an undo, the build we backed out of is "skipped" so auto-update doesn't put it
/// straight back. Wording lives in Strings.cs; the button lives in Views/Home/ActionBar.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>What Undo would do right now, or null when it isn't possible.</summary>
    private (string Back, VlcArch Arch)? GetUndo()
    {
        var back = _state.PreviousBuild;
        var now = _state.InstalledBuild;
        if (back is null || now is null || back == now) return null;

        var current = ArchInfo.ParseKey(_state.InstalledArch);
        if (current is null) return null;

        var before = ArchInfo.ParseKey(_state.PreviousArch);
        if (before is null)
        {
            // State written by 5.0.0 doesn't know the CPU type of the previous build. Only trust a cached installer.
            if (!InstallerCache.Has(back, current.Value)) return null;
            before = current;
        }
        return before == current ? (back, current.Value) : null;
    }

    private void RefreshUndo() => Actions.SetUndo(GetUndo() is { } u ? u.Back : null, busy: _busy);

    private async Task UndoLastUpdateAsync()
    {
        if (GetUndo() is not { } undo) return;
        var undone = _state.InstalledBuild!;
        var offline = InstallerCache.Has(undo.Back, undo.Arch);

        if (!await ConfirmAsync(Strings.UndoTitle(undo.Back), Strings.UndoBody(undone, undo.Back, offline), Strings.UndoConfirm, yesIsDefault: true))
            return;

        _target = undo.Arch;
        _updates.Arch = undo.Arch;
        await InstallFolderAsync(undo.Back);

        // Only if it really went back: remember what we backed out of, and stop offering to undo.
        if (_state.InstalledBuild != undo.Back) return;
        _state.SkippedBuild = undone;
        _state.PreviousBuild = _state.PreviousHash = _state.PreviousArch = null;
        StateStore.Save(_state);
        Status.Set(Strings.UndoDone, Strings.UndoDoneDetail(undo.Back, undone), Phase.Good);
    }
}

/// <summary>The "Administrator tools" card in Settings. The work itself is in Services/AdminTools.cs.</summary>

public sealed partial class MainWindow
{
    private async Task RebuildPluginCacheAsync()
    {
        if (!Elevation.IsElevated) return;
        await CloseVlcAsync();
        Status.Set(Strings.RebuildingCache, null, Phase.Working);
        await AdminTools.RebuildPluginCacheAsync(Ct);
        Status.Set(Strings.CacheRebuilt, null, Phase.Good);
    }
}
