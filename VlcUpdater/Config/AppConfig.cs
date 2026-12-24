using VlcUpdater.Services;

namespace VlcUpdater;

/// <summary>
/// EVERY URL, name and tunable number lives here. To change behaviour, change a value here, not inline.
/// (Static UI labels live in the .xaml next to the control; runtime messages live in Strings.cs;
/// colors live in Theme/Tokens.xaml; glyphs live in Icons.cs.)
/// </summary>
public static class AppConfig
{
    // ---- identity ----
    public const string AppName = "VLC Updater";
    public const string Repo = "strikrx/VLC-Updater";
    public const string RepoUrl = "https://github.com/" + Repo;

    // ---- window (in DIPs; shrunk automatically on small screens) ----
    public const int WindowWidth = 920;
    public const int WindowHeight = 760;
    public const int WindowMinWidth = 560;
    public const int WindowMinHeight = 600;
    // ---- supported Windows. KEEP IN SYNC with installer.iss [Code] ----
    public const int Build24H2 = 26100;
    public const int Build26H2 = 26300;
    public static readonly DateOnly Drop24H2 = new(2027, 10, 12); // from this day: 26H2 or newer only
    public static bool Is24H2Dropped => DateOnly.FromDateTime(DateTime.Now) >= Drop24H2;
    public static int MinWindowsBuild => Is24H2Dropped ? Build26H2 : Build24H2;

    // ---- VLC nightly channels (edit here if VideoLAN renames one) ----
    // VLC 4.0 nightly builds, one folder per CPU type. The first folder that lists builds wins; later ones are
    // fallbacks for when VideoLAN renames or removes the first.
    public const string NightlyRoot = "https://artifacts.videolan.org/vlc/";
    public static readonly IReadOnlyDictionary<VlcArch, string[]> Channels = new Dictionary<VlcArch, string[]>
    {
        [VlcArch.X64] = ["nightly-win64", "nightly-win64-llvm"],
        [VlcArch.Arm64] = ["nightly-win64-arm-llvm"],
    };
    public const int BuildsListed = 15;  // how many recent builds the "Builds" tab offers
    public const int LatestProbe = 5;    // newest folders tried when the very newest has no .exe yet

    // ---- "commits since" (public GitLab API, no login) ----
    public const string GitLabApi = "https://code.videolan.org/api/v4/projects/videolan%2Fvlc/repository";
    public const string GitLabWeb = "https://code.videolan.org/videolan/vlc";
    public const int ChangelogMaxShown = 150;

    // ---- updating this updater (GitHub Releases) ----
    public const string UpdaterAssetPrefix = "VlcUpdater-Setup-";
    public const string ChecksumFile = "SHA256SUMS.txt";
    public const int ReleasesToScan = 30; // recent releases searched for updates and tags
    public const int GitHubPerHour = 60; // GitHub's own limit for anonymous requests, per IP address
    public static readonly TimeSpan ForcedRetryAfter = TimeSpan.FromMinutes(10); // don't rerun a required setup sooner by itself
    public const int HistoryKeep = 20;    // installs remembered for the Builds tab

    // ---- downloads and cache ----
    public static readonly TimeSpan HttpTimeout = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);
    public const int MaxDownloadAttempts = 6;
    public const int CacheKeep = 3;                       // installers kept per CPU type for offline rollback (default; user can change it)
    public static readonly int[] CacheKeepChoices = [2, 3, 5, 10]; // choices in Settings. Never below 2: current + previous build, so Undo works offline
    public const long MinFreeBytes = 400L * 1024 * 1024;  // refuse to download with less free disk than this

    // ---- closing VLC and installing ----
    public const int VlcKillPolls = 10;      // after force-closing VLC, look this often...
    public const int VlcKillPollMs = 300;    // ...this far apart, then install either way
    public const int InstallMaxMinutes = 10; // stop waiting for an installer that never finishes

    // ---- yt-dlp ----
    public const string YtDlpExe = "yt-dlp.exe";
    public const int YtDlpMissingMonths = 2; // not found: how long until the next look
    public const int YtDlpQuerySeconds = 30;
    public const int YtDlpUpdateSeconds = 180;
    public static readonly (string Name, string Repo)[] YtDlpChannels =
        [("stable", "yt-dlp/yt-dlp"), ("nightly", "yt-dlp/yt-dlp-nightly-builds"), ("master", "yt-dlp/yt-dlp-master-builds")];

    // ---- auto-update polling & retry ----
    public const int AutoCheckHours = 4;                              // default; user can change it in Settings
    public static readonly int[] AutoCheckChoices = [1, 2, 4, 8, 24]; // hours, choices in Settings
    public static readonly TimeSpan NetworkRetryDelay = TimeSpan.FromSeconds(15);
    public static readonly int[] PauseChoiceDays = [1, 7, 30];       // "Pause automatic installs" choices in Settings, in days

    // ---- activity log (Builds tab) ----
    public const int ActivityKeep = 100;  // lines kept in activity.json
    public const int ActivityShown = 15;  // newest lines the Builds tab shows

    // ---- optional background check. KEEP IN SYNC with installer.iss [Code] (it removes the same names) ----
    public const string TaskName = "VlcUpdater Background Check";
    public const string Aumid = "StrikerXR.VlcUpdater";
    public const string Protocol = "vlcupdater";
    public const int BackgroundEveryHours = 6;                            // default; the user picks in Settings
    public static readonly int[] BackgroundIntervalChoices = [1, 3, 6, 12, 24];
    public const int BackgroundMaxMinutes = 3;                            // a headless run gives up after this
    public const int BackgroundTaskMinutes = 5;                           // Windows kills the task after this
    public const int BackgroundQuietFrom = 23;                            // no notifications 23:00-07:00
    public const int BackgroundQuietTo = 7;
    public static readonly TimeSpan BackgroundSnooze = TimeSpan.FromHours(24); // "Remind me later"
    public const int BackgroundJitterMinutes = 15;                        // spread runs out so we don't hit the server in lockstep

    // ---- administrator tools ----
    public const string VlcShortcutName = "VLC media player.lnk";
    public const int PluginCacheMinutes = 3;

    // ---- must equal AppId in installer.iss (Inno Setup appends "_is1") ----
    public const string UninstallKey =
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{B3F1C2A4-7D5E-4A9B-9C21-5E8F0A6D1B77}_is1";
}
