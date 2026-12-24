namespace VlcUpdater.Services;

/// <summary>
/// When to look for yt-dlp. Installed: every time the app opens. Not found: not again for
/// <see cref="AppConfig.YtDlpMissingMonths"/> months, unless this updater was installed or updated since.
/// </summary>
public static class YtDlpSchedule
{
    public static bool IsDue(AppState s, string appVersion, DateTime now) =>
        s.YtDlpCheckedBy != appVersion || s.YtDlpSkipUntil is not { } until || now >= until;

    public static void Record(AppState s, string appVersion, bool found, DateTime now)
    {
        s.YtDlpCheckedBy = appVersion;
        s.YtDlpSkipUntil = found ? null : now.AddMonths(AppConfig.YtDlpMissingMonths);
    }
}
