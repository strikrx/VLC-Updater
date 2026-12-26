using VLCUpdater.Services;

namespace VLCUpdater;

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
    public const string SiteUrl = "https://vlc.devs.surf"; // the site/ folder, hosted on Vercel

    // ---- window (in DIPs; shrunk automatically on small screens) ----
    public const int WindowWidth = 920;
    public const int WindowHeight = 760;
    public const int WindowMinWidth = 560;
    public const int WindowMinHeight = 600;
    // Windows 10 1809 (build 17763), set in installer.iss and the .csproj. Newer features are checked where they are used.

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

    // ---- when VideoLAN publishes (UTC). Nightlies usually appear at 04:26, almost always 04:00-04:59 ----
    public static readonly TimeSpan NightlyPublishUtc = new(4, 26, 0);
    public static readonly TimeSpan[] NightlyChecksUtc = [new(4, 35, 0), new(5, 10, 0), new(7, 0, 0)];

    // ---- "commits since" (public GitLab API, no login) ----
    public const string GitLabApi = "https://code.videolan.org/api/v4/projects/videolan%2Fvlc/repository";
    public const string GitLabWeb = "https://code.videolan.org/videolan/vlc";
    public const int ChangelogMaxShown = 150;

    // ---- updating this updater (GitHub Releases) ----
    public const string UpdaterAssetPrefix = "VLCUpdater-Setup-";
    public const string PortableAssetPrefix = "VLCUpdater-Portable-";
    public const string ChecksumFile = "SHA256SUMS.txt";
    public const int ReleasesToScan = 30; // recent releases searched for updates and tags
    public const int GitHubPerHour = 60; // GitHub's own limit for anonymous requests, per IP address
    public static readonly TimeSpan ForcedRetryAfter = TimeSpan.FromMinutes(10); // don't rerun a required setup sooner by itself
    public const int HistoryKeep = 20;    // installs remembered for the Builds tab

    // ---- downloads and cache ----
    public static readonly TimeSpan HttpTimeout = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);
    public const int MaxDownloadAttempts = 6;
    public const int CacheKeep = 2;                       // installers kept per CPU type for offline rollback (when saving is switched on; off by default)
    public static readonly int[] CacheKeepChoices = [2, 3, 5, 10]; // choices in Settings. Never below 2: current + previous build, so Undo works offline
    public const long MinFreeBytes = 400L * 1024 * 1024;  // refuse to download with less free disk than this

    // ---- closing VLC and installing ----
    public const int VlcKillPolls = 10;      // after force-closing VLC, look this often...
    public const int VlcKillPollMs = 300;    // ...this far apart, then install either way
    public const int InstallMaxMinutes = 10; // stop waiting for an installer that never finishes
    public const int InstallSettledSeconds = 8; // VLC is in place and quiet this long = done, even if setup lingers
    public const int InstallStalledSeconds = 45; // the same, when the plugin cache never got written
    public const int VlcStartTestSeconds = 45;  // broken-build protection: VLC must start and quit within this

    // ---- yt-dlp ----
    public const string YtDlpExe = "yt-dlp.exe";
    public const int YtDlpMissingMonths = 2; // not found: how long until the next look
    public const int YtDlpQuerySeconds = 30;
    public const int YtDlpUpdateSeconds = 180;
    public const string WingetExe = "winget.exe";
    public const string FfmpegExe = "ffmpeg.exe";
    public const string DenoExe = "deno.exe";
    // winget ids. yt-dlp's package brings FFmpeg and Deno with it; the others cover a yt-dlp installed another way.
    public const string YtDlpWingetId = "yt-dlp.yt-dlp";
    public const string FfmpegWingetId = "Gyan.FFmpeg";
    public const string DenoWingetId = "DenoLand.Deno";
    public const string FfmpegDownloadUrl = "https://www.gyan.dev/ffmpeg/builds/";
    public const string DenoDownloadUrl = "https://deno.com/";
    public const string YtDlpDownloadUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest";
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
    public const string TaskName = "VLCUpdater Background Check";
    public const string Aumid = "StrikerXR.VlcUpdater";
    public const string Protocol = "vlcupdater";
    public const int BackgroundEveryHours = 6;                            // default; the user picks in Settings
    public static readonly int[] BackgroundIntervalChoices = [1, 3, 6, 12, 24];
    public const int BackgroundMaxMinutes = 3;                            // a headless run gives up after this
    public const int BackgroundTaskMinutes = 5;                           // Windows kills the task after this
    public static readonly TimeSpan BackgroundSnooze = TimeSpan.FromHours(24); // "Remind me later"
    public const int BackgroundJitterMinutes = 15;                        // spread runs out so we don't hit the server in lockstep

    // ---- administrator tools ----
    public const string VlcShortcutName = "VLC media player.lnk";
    public const int PluginCacheMinutes = 3;

    // ---- must equal AppId in installer.iss (Inno Setup appends "_is1") ----
    public const string UninstallKey =
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{B3F1C2A4-7D5E-4A9B-9C21-5E8F0A6D1B77}_is1";
}
