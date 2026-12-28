namespace VLCUpdater.Services;

/// <summary>How one headless run ended. <paramref name="Summary"/> is the short line shown in Settings and the activity log.</summary>
public closed record BackgroundResult(string Summary);

/// <summary>The option is off, so nothing was checked.</summary>
public sealed record BackgroundSkipped(string Summary) : BackgroundResult(Summary);

/// <summary>Checked, nothing new to report.</summary>
public sealed record BackgroundQuiet(string Summary) : BackgroundResult(Summary);

/// <summary>A newer nightly or updater exists.</summary>
public sealed record BackgroundNews(string Summary) : BackgroundResult(Summary);

/// <summary>The check itself failed.</summary>
public sealed record BackgroundFailure(string Summary) : BackgroundResult(Summary);

/// <summary>
/// The headless run behind the optional background check: what the scheduled task starts with --background-check,
/// and what Settings' "Run a check now" calls with notify: false. It lives apart from Services/BackgroundCheck.cs
/// (the switch) and Services/Toast.cs (the notification) so each file stays one topic.
///
/// Order: the updater first, then the VLC nightly. Never installs anything — at most it pre-downloads a verified
/// installer so pressing "Update now" is instant — then shows at most one toast, records one activity line, exits.
/// Add something to the run here; change what the toast says in Strings.cs.
/// </summary>
public static class BackgroundRun
{
    private const string Protocol = AppConfig.Protocol;

    /// <summary>
    /// Runs one check. <paramref name="notify"/> is false for the on-demand run in Settings (no toast, still logged).
    /// </summary>
    public static async Task<BackgroundResult> RunAsync(bool notify, CancellationToken ct)
    {
        var state = StateStore.Load();
        if (!state.BackgroundCheck)
        {
            BackgroundCheck.Disable();
            return new BackgroundSkipped(Strings.BackgroundOff);
        }

        BackgroundResult result;
        try
        {
            result = await CheckAsync(state, notify, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // gave up: no activity line, Windows tries again later
        }
        catch (Exception ex)
        {
            result = new BackgroundFailure(Strings.BackgroundFailed(ex.Message));
        }

        Record(result, notify, state);
        return result;
    }

    /// <summary>A background run can't install the updater (UAC with no window), but it can have it ready.</summary>
    private static async Task<SelfUpdateInfo?> CheckSelfAsync(AppState state, CancellationToken ct)
    {
        try
        {
            var check = await SelfUpdater.CheckAsync(state.AllowPreRelease, DataReset.DataVersion(state), ct).ConfigureAwait(false);
            // "Once checked for": a forced release is remembered even if only the background run saw it.
            var saved = StateStore.Load();
            check.Offer.SaveRequirement(saved);
            StateStore.Save(saved);

            var self = check.Offer.Release;
            var prefetch = check.Offer switch
            {
                ForcedUpdate => true,
                OptionalUpdate optional => (state.AutoUpdateSelf && !state.IsAutoUpdatePaused())
                                           || optional.Info.Flags.HasFlag(ReleaseFlags.Security),
                NoUpdate => false,
            };
            if (prefetch && self is { InstallerUrl.Length: > 0 })
                await SelfUpdater.PrefetchAsync(self, ct).ConfigureAwait(false);
            state.LastBackgroundSelfCheck = DateTime.UtcNow;
            return self;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return null; } // GitHub unreachable or rate-limited: the VLC check still counts
    }

    private static async Task<BackgroundResult> UpdaterOnlyAsync(Task<SelfUpdateInfo?> selfTask, bool notify)
    {
        var self = await selfTask.ConfigureAwait(false);
        if (notify && self is not null) AnnounceSelf(self);
        return self is null
            ? new BackgroundQuiet(Strings.BackgroundNoVlc)
            : new BackgroundNews(Strings.BackgroundUpdaterOnly(self.Version));
    }

    private static async Task<BackgroundResult> CheckAsync(AppState state, bool notify, CancellationToken ct)
    {
        // 1) This updater, running alongside the VLC check so a short background run finishes sooner.
        var checkSelf = !notify || !state.DynamicBackground ||
                        state.LastBackgroundSelfCheck is not { } last ||
                        DateTime.UtcNow - last >= AppConfig.BackgroundSelfCheckInterval;
        var selfTask = checkSelf ? CheckSelfAsync(state, ct) : Task.FromResult<SelfUpdateInfo?>(null);

        // 2) The VLC nightly for the CPU type we manage.
        var vlc = VlcLocator.Find();
        if (vlc is null || state.InstalledBuild is null) return await UpdaterOnlyAsync(selfTask, notify).ConfigureAwait(false);

        var target = ArchInfo.ParseKey(state.ArchOverride) ?? vlc.Arch ?? ArchInfo.Native;
        if (!ArchInfo.Supported.Contains(target)) target = ArchInfo.Native;
        if (vlc.Arch is { } have && have != target) return await UpdaterOnlyAsync(selfTask, notify).ConfigureAwait(false);

        var svc = new UpdateService { Arch = target };
        var folders = await svc.ListFoldersAsync(ct).ConfigureAwait(false);
        var latest = await svc.GetLatestAsync(folders, ct).ConfigureAwait(false);
        state.NightlyPublishMinutesUtc = Nightly.ObservedMinutesUtc;
        state.LastBackgroundVlcBuild = latest.Folder;
        var self = await selfTask.ConfigureAwait(false);

        if (string.CompareOrdinal(state.InstalledBuild, latest.Folder) >= 0)
        {
            if (notify && self is not null) AnnounceSelf(self);
            var current = Strings.BackgroundUpToDate(latest.Folder);
            return self is null ? new BackgroundQuiet(current) : new BackgroundNews(current);
        }

        // A newer nightly exists. With automatic installs on (and not paused) fetch it now, so "Update now" is
        // instant. Never a skipped build, and never anything else.
        var preCached = false;
        if (state.CacheInstallers && !state.IsAutoUpdatePaused() && state.SkippedBuild != latest.Folder)
        {
            try
            {
                await svc.EnsureInstallerAsync(latest, new Progress<DownloadProgress>(),
                    new Progress<InstallStage>(), ct).ConfigureAwait(false);
                preCached = true;
            }
            catch { /* best-effort pre-download */ }
        }

        if (notify) Announce(latest, target, self, preCached);

        var summary = state.IsAutoUpdatePaused() && state.AutoUpdatePausedUntil is { } pausedUntil
            ? Strings.BackgroundPaused(pausedUntil)
            : self is not null
                ? Strings.BackgroundBothReady(latest.Folder, self.Version)
                : Strings.BackgroundNewNightly(latest.Folder, preCached);
        return new BackgroundNews(summary);
    }

    private static void AnnounceSelf(SelfUpdateInfo self)
    {
        var state = StateStore.Load();
        if (!state.BackgroundCheck || BackgroundCheck.IsSnoozed(state) ||
            state.LastNotifiedSelfVersion == self.Version.ToString() ||
            ((self.Flags & (ReleaseFlags.Force | ReleaseFlags.Security)) == 0 &&
             state.SelfUpdateLaterVersion == self.Version.ToString())) return;

        if (!Toast.Show("vnu-self", "vnu", Strings.SelfUpdateNotificationTitle,
                Strings.SelfUpdateNotificationBody(self.Version) + (self.PreRelease ? " (pre-release)" : ""),
                (Strings.UpdateNow, $"{Protocol}:update"))) return;

        state.LastNotifiedSelfVersion = self.Version.ToString();
        StateStore.Save(state);
    }

    /// <summary>
    /// Shows at most one toast for the newest news, and only records it when Windows really showed it. Honours
    /// a pending reminder, "Pause automatic installs", skipped builds and "already told you".
    /// </summary>
    private static void Announce(BuildInfo latest, VlcArch arch, SelfUpdateInfo? self, bool preCached)
    {
        var state = StateStore.Load();
        if (!state.BackgroundCheck || BackgroundCheck.IsSnoozed(state)) return;

        var wantBuild = !state.IsAutoUpdatePaused()
                        && state.SkippedBuild != latest.Folder
                        && state.LastNotifiedBuild != latest.Folder;

        var wantSelf = self is { } s
                       && state.LastNotifiedSelfVersion != s.Version.ToString()
                       && ((s.Flags & (ReleaseFlags.Force | ReleaseFlags.Security)) != 0 || state.SelfUpdateLaterVersion != s.Version.ToString());

        if (!wantBuild && !wantSelf) return;

        var update = (Strings.UpdateNow, $"{Protocol}:update");
        var remind = (Strings.ToastRemind, $"{Protocol}:snooze?build={latest.Folder}");

        var shown = (wantBuild, wantSelf) switch
        {
            (true, true) => Toast.Show("vlc-update", "vlc", Strings.BackgroundBothTitle,
                Strings.BackgroundBoth(latest.Folder, arch, self!.Version),
                update, (Strings.ToastSkip, $"{Protocol}:skip?build={latest.Folder}"), remind),

            (true, false) => Toast.Show("vlc-update", "vlc", Strings.NightlyTitle,
                preCached ? Strings.BackgroundDownloaded(latest.Folder, arch) : Strings.NightlyBody(latest.Folder, arch),
                update, (Strings.ToastSkip, $"{Protocol}:skip?build={latest.Folder}"), remind),

            _ => Toast.Show("vnu-self", "vnu", Strings.SelfUpdateNotificationTitle,
                Strings.SelfUpdateNotificationBody(self!.Version) + (self.PreRelease ? " (pre-release)" : ""),
                update, remind)
        };

        if (!shown) return; // Windows ignored the toast: tell the user again next time

        state = StateStore.Load();
        if (wantBuild) state.LastNotifiedBuild = latest.Folder;
        if (wantSelf) state.LastNotifiedSelfVersion = self!.Version.ToString();
        state.LastBackgroundRun = DateTime.Now;
        StateStore.Save(state);
    }

    /// <summary>Remembers what the run found, so Settings can show it, and adds one activity line.</summary>
    private static void Record(BackgroundResult result, bool notify, AppState observed)
    {
        var state = StateStore.Load();
        if (!state.BackgroundCheck) return;
        state.LastBackgroundRun = DateTime.Now;
        state.LastBackgroundResult = result.Summary;
        if (observed.LastBackgroundSelfCheck is { } selfChecked)
            state.LastBackgroundSelfCheck = selfChecked;
        if (observed.LastBackgroundVlcBuild is { } build &&
            observed.NightlyPublishMinutesUtc is { } minutes)
        {
            state.LastBackgroundVlcBuild = build;
            state.NightlyPublishMinutesUtc = minutes;
        }
        StateStore.Save(state);

        // Keep the daily triggers aligned even when the window stays closed for a long time.
        if (notify && !SingleInstance.IsRunning() &&
            state.BackgroundTaskSignature != BackgroundCheck.Signature(state))
        {
            try
            {
                state.BackgroundTaskSignature = BackgroundCheck.Sync(state);
                StateStore.Save(state);
            }
            catch (Exception ex) { CrashLog.Write(ex); }
        }

        if (notify) ActivityLog.Add(Strings.BackgroundActivity, result.Summary);
    }
}
