using VLCUpdater.Services;

namespace VLCUpdater;

/// <summary>
/// Every message the app writes at RUNTIME (status lines, dialogs, notes). Reword anything here without touching logic.
/// Static labels (button text, tab names, setting titles) are written directly in the .xaml files.
/// </summary>
public static class Strings
{
    // ---- generic ----
    public const string Cancel = "Cancel";
    public const string Ok = "OK";
    public const string Close = "Close";

    // ---- check flow ----
    public static string RequiredTitle(Version v) => $"Version {Net.Label(Net.CurrentVersion)} \u2192 {Net.Label(v)}";
    public const string RequiredDetail = "This version of VLC Updater can't be used until it is updated.";
    public const string RequiredRestarting = "Installing. VLC Updater reopens by itself.";
    public const string RequiredResets = "Updating resets this app's saved settings.";
    public const string RequiredDidNotFinish = "The last install didn't finish. Press Update now to try again.";
    public const string RequiredManual = "This update can't install itself. Download it from GitHub and run the setup.";
    public const string DataWasReset = "VLC Updater was reset. Settings, history and saved installers were cleared.";
    public const string Checking = "Checking for updates\u2026";
    public const string CheckingDetail = "Contacting GitHub and artifacts.videolan.org";
    public const string CheckingVlc = "Checking for VLC updates\u2026";
    public static bool Expert;
    public static string ChannelDetail(VlcArch a) => Expert ? $"{a.Label()} nightly channel on artifacts.videolan.org" : "Looking for a newer build";
    public const string FirstRun = "You're all set";
    public const string FirstRunDetail = "Your VLC is recorded as the latest nightly.";
    public const string FirstRunQuestion = "Is this the latest nightly?";
    public static string FirstRunQuestionBody(string folder, VlcArch a) =>
        $"This is the first time the Updater has seen your VLC, so it doesn't know which nightly you have. " +
        $"The newest {a.Label()} nightly is {folder} ({Format.Pretty(folder)}). " +
        "If you're not sure, choose I don't know and the Updater helps you check. Your VLC settings are kept.";
    public const string AnswerYes = "Yes, it's the latest";
    public const string AnswerNo = "No";
    public const string AnswerUnsure = "I don't know";
    public const string DateNotRead = "Type it like Dec 9 2026 04:15.";
    public const string DateNoMatch = "No nightly matches this date. The newest one will be installed.";
    public static string DateMatch(string folder) => $"Matches nightly {folder}.";
    public const string WasPrefix = "was ";
    public const string RebuildingCache = "Rebuilding the VLC plugin cache\u2026";
    public const string CacheRebuilt = "VLC plugin cache rebuilt";
    public const string NoCacheGen = "vlc-cache-gen.exe wasn't found in Program Files\\VideoLAN\\VLC.";
    public static string CacheGenFailed(int code) => $"vlc-cache-gen exited with code {code}.";
    public const string CloseOtherFirst = "VLC Updater is already open. Close it first, then run it as administrator again.";
    public const string UpToDate = "VLC is up to date";
    public static string UpToDateDetail(VlcArch a) => Expert ? $"You're on the newest {a.Label()} nightly." : "You're on the newest nightly.";
    public const string UpdateAvailable = "Update available";
    public static string UpdateDetail(string? from, string to) => $"{from ?? "Not installed"}  \u2192  {to}";
    public const string SwitchBuild = "Switch VLC build?";
    public static string SwitchDetail(VlcArch from, VlcArch to, string folder) => $"{from.Label()}  \u2192  {to.Label()}  ({folder})";

    // ---- progress ----
    public const string Reconnecting = "Reconnecting\u2026";
    public const string Preparing = "Preparing\u2026";
    public const string CheckingCache = "Checking the cached installer\u2026";
    public const string Downloading = "Downloading";
    public const string Verifying = "Verifying download\u2026";
    public const string VerifyingDetail = "Checking SHA512";
    public const string ClosingVlc = "Closing VLC\u2026";
    public const string Installing = "Installing\u2026";
    public const string Retrying = "Retrying the install\u2026";
    public static string RetryDetail(int code) =>
        $"The installer stopped with error {code}. Trying one more time.";
    public static string InstallFailed(int code) =>
        $"VLC wasn't updated: its installer stopped with error {code}. Close VLC and try Update now again.";

    // ---- undo last update ----
    public static string UndoTitle(string back) => $"Go back to {back}?";
    public static string UndoBody(string from, string back, bool offline) =>
        $"This reinstalls {back} over {from}. " +
        (offline ? "The installer is saved on this PC, so it works offline. " : "The installer isn't saved on this PC, so it is downloaded again. ") +
        $"Your VLC settings are kept. {from} is skipped so it isn't installed again right away; a newer nightly, if there is one, is still installed as usual.";
    public const string UndoConfirm = "Go back";
    public const string UndoDone = "Previous build restored";
    public static string UndoDoneDetail(string back, string undone) =>
        $"VLC is back on {back}. {undone} will be skipped until a newer nightly is out.";

    // ---- broken-build protection ----
    public const string TestingBuild = "Making sure VLC starts\u2026";
    public const string RollingBack = "The new build won't start";
    public static string RollingBackDetail(string bad, string back) => $"{bad} failed to start. Going back to {back}.";
    public const string RolledBackTitle = "Went back to the last working build";
    public static string RolledBack(string bad, string back) =>
        $"{bad} didn't start, so VLC is on {back} again. {bad} is skipped.";
    public const string RollbackFailedTitle = "Couldn't restore the previous build";
    public static string RollbackFailed(string bad, string back, string why) =>
        $"{bad} didn't start and {back} couldn't be reinstalled: {why} Press Update now to try again.";

    // ---- results ----
    public const string Updated = "VLC updated";
    public static string UpdatedDetail(string folder, VlcArch a, string note) =>
        $"You now have nightly {folder} ({a.Label()}), and your settings were kept.{note}";
    public static string ArchNote(VlcArch actual, VlcArch wanted) =>
        $" (Heads up: the installed vlc.exe is {actual.Label()}, not {wanted.Label()}.)";
    public const string NoVlcAfter = "The installer finished, but VLC couldn't be found. Run the update again to repair it.";
    public const string NoExeForBuild = "That build has no Windows installer and there's no saved copy. Pick another build.";
    public const string CancelledTitle = "Update stopped";
    public const string CancelledDetail = "Nothing was installed. A partial download is kept and picks up where it left off.";
    public const string LeftAsIs = "VLC was left as it is.";
    public const string UpdateCancelled = "VLC wasn't updated";
    public const string UacDeclined = "Windows permission wasn't given. Press Update now and choose Yes to install.";
    public const string Timeout = "The server didn't respond in time";
    public const string TimeoutDetail = "Check your internet connection, then press Check again.";
    public const string WentWrong = "Couldn't finish that";

    // ---- closing VLC and installing ----
    public const string ClosingVlcDetail = "Force closing it so the update can install.";
    public const string WaitingForPermission = "Waiting for Windows permission. If you don't see the prompt, check the taskbar.";
    public const string InstallerRunning = "VLC's installer is running.";
    public const string WizardRunning = "Finish the steps in VLC's installer window.";
    public const string ReadyTitle = "Installer ready";
    public static string ReadyDetail(string folder, string? copy) =>
        $"{folder} is downloaded and verified. Launch it when you're ready." + (copy is null ? "" : $" Saved to {copy}");
    public static string CopyFailed(string why) =>
        $"The extra installer copy wasn't saved: {why}";
    public const string WizardClosedTitle = "Installer closed";
    public const string WizardClosed = "VLC wasn't updated. Press Update now when you want to run the installer again.";
    public static string InstallerStuck(int minutes) =>
        $"VLC's installer hasn't finished after {minutes} minutes. Restart the PC, then press Update now.";

    // ---- yt-dlp ----
    public const string YtDlpNotFound = "yt-dlp wasn't found on this PC.";
    public const string YtDlpElevated = "Not run while this app is open as administrator.";
    public const string YtDlpRefused =
        "GitHub turned the request down, usually because of its hourly limit. Your current yt-dlp still works. Try again in an hour.";
    public const string YtDlpOff = "Automatic updates are off.";
    public const string YtDlpTimedOut = "The update timed out.";
    public const string YtDlpNoOutput = "yt-dlp didn't say what happened.";
    public static string YtDlpSwitching(string channel) => $"Switching to {channel}\u2026";
    public static string YtDlpInstalled(string? version, string? channel) =>
        version is null ? "Installed, but the version couldn't be read."
        : channel is null ? $"Installed: {version}. Channel unknown."
        : $"Installed: {version}";
    public static string YtDlpMissing(DateTime next) => $"Not found. The next automatic look is {next:d}.";
    public static string YtDlpChannelRow(string channel, string? latest) =>
        $"{channel}{Format.Dot}latest {latest ?? "unavailable"}";

    public static string SwitchDialogTitle(VlcArch to) => $"Switch VLC to the {to.Label()} build?";
    public static string SwitchDialogBody(VlcArch from, VlcArch to) =>
        $"VLC on this PC is {from.Label()}. This installs the {to.Label()} nightly instead. " +
        "Your VLC settings are kept, but VLC's own installer decides what happens to the old install.";
    public static string InstallArch(VlcArch to) => $"Install {to.Label()}";

    // ---- updating this updater ----
    public const string SelfUpdating = "Updating the Updater\u2026";
    public const string RetryUpdate = "Retry update";
    public const string SelfUpdateFailedTitle = "Updater update failed";
    public const string SelfUpdateWaiting = "Waiting for yt-dlp to finish before restarting…";
    public static string SelfDownloadDetail(DownloadProgress p) => p.Note ?? Format.Join(
        p.Total > 0 ? $"{Math.Clamp(p.Percent, 0, 100):0}%" : null,
        p.Total > 0 ? $"{Format.Bytes(p.Received)} of {Format.Bytes(p.Total)}" : Format.Bytes(p.Received),
        p.BytesPerSecond > 0 ? $"{Format.Bytes(p.BytesPerSecond)}/s" : null,
        p.Eta is { } eta ? $"{Format.Eta(eta)} left" : null);
    public static string SelfUpdateRange(Version to) => $"v{Net.Label(Net.CurrentVersion)}  \u2192  v{Net.Label(to)}";
    public const string Restarting = "Restarting\u2026";
    public static string RestartingDetail(Version v) => $"Installing v{Net.Label(v)}. This window reopens by itself.";
    public static string SelfFailed(string why) => $"Automatic update failed: {why}";
    public static string SelfAvailablePortable(SelfUpdateInfo i) =>
        $"Version {Net.Label(i.Version)} is available (you have {Net.Label(Net.CurrentVersion)}). This portable copy doesn't update itself: download the new zip.";
    public const string UpdateNow = "Update now";

    // ---- updater update banner ----
    public static string SelfBannerTitle(Version v) => $"Updater {Net.Label(v)} is ready";
    public static string SelfBannerPortable(Version v) => $"Updater {Net.Label(v)} is available";
    public static string SelfBannerRange(Version v) => $"You have {Net.Label(Net.CurrentVersion)}";
    public static string SelfBannerMeta(SelfUpdateInfo i) =>
        Format.Join(i.SizeBytes > 0 ? Format.Bytes(i.SizeBytes) : null,
            i.PublishedAt is { } d ? $"released {Format.Day(d)}" : null,
            "checksum checked");
    public const string SelfBannerNotes = "What's new";
    public const string LaterDismiss = "Later";
    public static string SelfLaterNote(Version v) => $"The Updater will remind you about {Net.Label(v)} on the next check.";
    public const string RateLimitedTitle = "GitHub limit reached";
    public static string RateLimited(DateTimeOffset resetAt) =>
        $"The hourly limit of {AppConfig.GitHubPerHour} GitHub requests is used up. Try again after {resetAt.ToLocalTime():t}.";

    // ---- "What's new" dialogs ----
    public static string UpdateDialogTitle(Version v) => $"VLC Updater {Net.Label(v)} is out";
    public const string UpdateAndRestart = "Update and restart";
    public const string OpenDownloadPage = "Open download page";
    public const string Later = "Later";
    public const string GotIt = "Got it";
    public const string NoNotes = "No release notes were published for this version.";
    public static string JustUpdatedTitle(Version v) => $"Updated to {Net.Label(v)}";
    public static string JustUpdatedRange(string from, string to) => $"v{Net.Label(from)}  \u2192  v{Net.Label(to)}";
    public static string WhatsNewTitle(Version v) => $"What's new in {Net.Label(v)}";

    // ---- changes panel / tiles ----
    public const string ChangesNone = "Nothing to compare yet. When a newer nightly is out, the commits since your build show up here.";
    public const string ChangesLoading = "Loading commits\u2026";
    public const string ChangesApprox = "Matched by build time, so it may include a few extra commits or miss one at the edges.";
    public const string ChangesEmpty = "No commits found for this range.";
    public static string ChangesFailed(string why) =>
        $"Couldn't load the commit list. {why}";
    public static string CommitCount(int n) => $"{n} commit{(n == 1 ? "" : "s")}";
    public static string CommitsMatching(int shown, int loaded) => $"{shown} of {loaded} commits";
    public const string ChangesNoMatch = "No commits match your filter.";
    public static string ChangesFilterCapped(int loaded, int total) =>
        $"The filter only covers the newest {loaded} of {total} commits. Open GitLab for the rest.";
    public static string ChangesCapped(int shown, int total) => $"Showing the newest {shown} of {total}. Open GitLab for the full list.";
    public const string WhatsNew = "Commits since your build";
    public const string LastUpdate = "What changed in your last update";
    public const string BehindCaption = "commits behind";
    public const string BehindNone = "you're current";
    public const string BothUpToDate = "VLC and yt-dlp are up to date";
    public static string NextNightly(DateTime at) =>
        "next nightly " + Until(at.ToUniversalTime() - DateTime.UtcNow);

    private static string Until(TimeSpan left)
    {
        var minutes = (int)Math.Ceiling(left.TotalMinutes);
        if (minutes <= 1) return "due now";
        if (minutes < 60) return $"in {minutes} minutes";
        var hours = minutes / 60;
        var remainder = minutes % 60;
        return remainder == 0 ? $"in {hours}h" : $"in {hours}h {remainder}m";
    }
    public const string OtherArea = "Other";
    /// <summary>Heading of an area group on the Changes tab, e.g. "Qt · 12".</summary>
    public static string AreaHeader(string area, int n) =>
        (area.Length == 0 ? OtherArea : char.ToUpperInvariant(area[0]) + area[1..]) + Format.Dot + n;

    // ---- background & self-update notifications ----
    public const string SelfUpdateNotificationTitle = "New VLC Updater available";
    public static string SelfUpdateNotificationBody(Version v) =>
        $"Version {Net.Label(v)} is available. Open VLC Updater to install it.";
    public static string BackgroundDownloaded(string folder, VlcArch a) =>
        $"{folder} ({a.Label()}) is downloaded and ready. Open to install.";
    public static string NightlyBody(string folder, VlcArch a) =>
        $"{folder} ({a.Label()}). Open VLC Updater to install it.";
    public const string NightlyTitle = "New VLC nightly available";
    public const string ToastSkip = "Skip this build";
    public const string ToastRemind = "Remind me later";
    public const string BackgroundBothTitle = "VLC and the Updater have updates";
    public static string BackgroundBoth(string folder, VlcArch a, Version self) =>
        $"{folder} ({a.Label()}) and Updater {Net.Label(self)}. Open to install both.";
    public const string SkippedFromToastTitle = "Build skipped";
    public static string SkippedFromToast(string build) => $"{build} was skipped. You'll be told about the next nightly.";
    public const string SnoozedTitle = "Reminder set";
    public static string SnoozedDetail(DateTime until) => $"The next reminder comes after {until:MMM d}, {Format.Time(until)}.";

    // ---- background check (Settings card + the headless run) ----
    public const string BackgroundActivity = "Background check";
    public const string BackgroundInstalledOnly = "Only available in the installed copy of the Updater.";
    public const string BackgroundOff = "Off: nothing runs in the background.";
    public const string BackgroundNeverRan = "Hasn't run yet.";
    public const string BackgroundChecking = "Running a background check\u2026";
    public const string BackgroundCheckDone = "Background check done";
    public static string BackgroundEvery(int hours) => hours == 24 ? "Once a day" : hours == 1 ? "Every hour" : $"Every {hours} hours";
    public static string BackgroundPublishTime(DateTime local) =>
        $"Extra checks near {Format.Time(local)} local time until a new nightly is found.";
    public static string BackgroundLastRun(DateTime when, string? result) =>
        $"Last check {Format.When(when)}{(string.IsNullOrWhiteSpace(result) ? "" : Format.Dot + result)}";
    public static string BackgroundUpToDate(string folder) => $"up to date ({folder})";
    public static string BackgroundNewNightly(string folder, bool downloaded) =>
        downloaded ? $"{folder} downloaded and ready" : $"new nightly {folder}";
    public static string BackgroundUpdaterOnly(Version v) => $"Updater {Net.Label(v)} available";
    public static string BackgroundBothReady(string folder, Version v) => $"{folder} and Updater {Net.Label(v)} available";
    public const string BackgroundNoVlc = "VLC not found, so there is nothing to compare";
    public static string BackgroundPaused(DateTime until) => $"paused until {until:MMM d}, {Format.Time(until)}";
    public static string BackgroundFailed(string why) => $"couldn't check: {why}";
    public static string BackgroundTaskFailed(string why) => $"Couldn't set up background checks: {why}";

    // ---- tabs: settings / builds ----
    public const string BackgroundOnFailed = "Couldn't turn on background checks";
    public const string BackgroundOffFailed = "Couldn't turn off background checks";
    public static string CacheSummary(bool saving, int n, long bytes)
    {
        var used = n == 0 ? "Nothing saved" : $"{n} saved{Format.Dot}{Format.Bytes(bytes)}";
        return saving
            ? $"{used}. Lets you go back without downloading again."
            : n == 0 ? "Off. Installers are removed after installing (about 60 MB each)."
            : $"Off. {used}, waiting to be installed.";
    }
    public static string LastChecked(DateTime t) => "Last checked " + Ago(DateTime.Now - t);

    private static string Ago(TimeSpan past)
    {
        if (past.TotalMinutes < 1) return "just now";
        var (n, unit) = past.TotalHours < 1 ? ((int)past.TotalMinutes, "minute")
            : past.TotalDays < 1 ? ((int)past.TotalHours, "hour")
            : ((int)past.TotalDays, "day");
        return $"{n} {unit}{(n == 1 ? "" : "s")} ago";
    }
    public static string CacheKeepChoice(int n) => $"The last {n}";

    // ---- 5.2.1 comforts ----
    public const string Copied = "Copied";
    public static string AutoCheckChoice(int hours) => hours == 1 ? "Every hour" : hours == 24 ? "Once a day" : $"Every {hours} hours";
    public const string ResetTitle = "Reset everything?";
    public const string ResetBody = "This clears all settings, history, activity and saved installers, turns off background notifications and restarts VLC Updater. VLC and its settings are not touched. You can't undo this.";
    public const string ResetConfirm = "Reset everything";
    public const string ResetPending = "Reset is waiting";
    public const string ResetPendingDetail = "Close VLC Updater and open it again to finish.";
    public const string CopyId = "Copy commit ID";
    public const string CopyTitle = "Copy title";
    public const string CopyLink = "Copy link";
    public const string NoSkipped = "No build is skipped.";
    public static string SkippedRow(string folder) => $"Skipped: {folder}";
    public const string SkipCleared = "Skip cleared";
    public static string SkipClearedDetail(string folder) => $"{folder} can be offered again.";

    // ---- activity log / pause ----
    public const string ActivityNone = "Nothing yet. Checks, installs and problems are listed here.";
    public static string ActivityLine(ActivityEntry e) => Format.Join(Format.Stamp(e.When), e.Title, e.Detail);
    public const string PausedTitle = "Updates paused";
    public static string PausedDetail(string folder, DateTime until) =>
        $"{folder} is ready. Automatic installs are paused until {until:MMM d}, {Format.Time(until)}. Press Update now to install it.";
    public static string PausedUntil(DateTime until) => $"Paused until {until:MMM d}, {Format.Time(until)}. Update now still installs.";
    public const string PauseOff = "Not paused";
    public static string PauseChoice(int days) => days == 1 ? "1 day" : $"{days} days";
    public const string PauseOffHint = "Holds automatic installs for the time you pick. Update now still installs.";
    public const string CheckAgain = "Check again";
    public const string ArchAuto = "Auto (match the installed VLC)";

    // ---- installed vs portable ----
    public const string PortableNote = "Portable copy: settings and cached installers live in the Data folder next to the app. It never installs itself over anything.";
    public const string InstalledNote = "Installed copy.";

    // ---- skip a build / history ----
    public const string SkippedTitle = "Build skipped";
    public static string SkippedDetail(string folder) =>
        $"{folder} was skipped. You'll get the next nightly. You can still install it from the Builds tab.";
    public const string HistoryNone = "No installs yet. Updates you make here are listed with their dates.";
    public static string HistoryLine(HistoryEntry e) =>
        Format.Join(Format.Stamp(e.When), $"{e.From ?? "\u2014"}  \u2192  {e.To}", e.Arch);

    // ---- yt-dlp tab ----
    public const string DownloadBadUrl = "Paste a full link that starts with http:// or https://.";
    public const string DownloadBadTime = "Trim times look like 90, 1:30 or 1:02:30.";
    public const string DownloadStarting = "Starting…";
    public const string DownloadWaiting = "Waiting for the yt-dlp update to finish…";
    public const string DownloadProcessing = "Finishing the file…";
    public const string DownloadEstimating = "Estimating time left…";
    public const string DownloadNow = "yt-dlp · Downloading";
    public const string DownloadCancelled = "Download cancelled.";
    public const string DownloadNothingNew = "Finished. No new video or audio file was created; check the folder for other files.";
    public const string DownloadFailed = "yt-dlp couldn't download this link.";
    public const string DownloadElevated = "Downloads are off while running as administrator. Reopen VLC Updater normally.";
    public const string DownloadToolsMissing = "yt-dlp does the downloading, FFmpeg joins and converts files, and Deno is needed for YouTube.";
    public const string PresetApplied = "Preset applied. Press Download when you're ready.";
    public const string Inspecting = "Looking up formats…";
    public static string DownloadDone(string file, int count) =>
        count > 1 ? $"Saved {count} files." : $"Saved {Path.GetFileName(file)}";
}
