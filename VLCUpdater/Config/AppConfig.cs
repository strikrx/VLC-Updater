using System.Collections.Frozen;
using System.Collections.Immutable;
using VLCUpdater.Services;

namespace VLCUpdater;

/// <summary>
/// A yt-dlp update channel backed by a GitHub repository.
/// </summary>
public sealed record YtDlpChannel(string Name, string Repo)
{
    public string ReleasesUrl => $"https://github.com/{Repo}/releases/latest";
}

/// <summary>
/// Central source of truth for URLs, identifiers, and tunable constants.
/// Static UI labels live in XAML; runtime messages in <c>Strings.cs</c>;
/// colors in <c>Theme/Tokens.xaml</c>; glyphs in <c>Icons.cs</c>.
/// </summary>
public static class AppConfig
{
    private const long BytesPerMiB = 1024L * 1024;
    private const string GitHubBaseUrl = "https://github.com/";
    private const string GitLabBaseUrl = "https://code.videolan.org";
    private const string GitLabProject = "videolan/vlc";
    private const string GitLabProjectEscaped = "videolan%2Fvlc";

    // ---- identity & platform ----
    public const string AppName = "VLC Updater";
    public const string Repo = "strikrx/VLC-Updater";
    public const string RepoUrl = $"{GitHubBaseUrl}{Repo}";
    public const string ChangelogUrl = $"https://raw.githubusercontent.com/{Repo}/refs/heads/main/CHANGELOG.md";
    public const string SiteUrl = "https://vlc.devs.surf"; // site/ folder, hosted on Vercel

    /// <summary>Windows 10 1809. Keep in sync with installer.iss and the .csproj.</summary>
    public const int MinWindowsBuild = 17763;

    // ---- window (DIPs; shrunk automatically on small screens) ----
    public const int WindowWidth = 920;
    public const int WindowHeight = 760;
    public const int WindowMinWidth = 560;
    public const int WindowMinHeight = 600;
    public const double TileCompactWidth = 640;
    public static readonly TimeSpan EntranceDuration = TimeSpan.FromMilliseconds(240);
    public static readonly TimeSpan StartupStagger = TimeSpan.FromMilliseconds(55);
    public const double EntranceOffset = 12;
    public const double DefaultBackdropOpacity = 100;
    public const double AltBackdropOpacity = 100;
    public const double AltTintOpacity = 20;
    public const double AltLuminosityOpacity = 80;

    // ---- VLC nightly channels (update here if VideoLAN renames one) ----
    // First folder that lists builds wins; subsequent entries are fallbacks.
    public const string NightlyRoot = "https://artifacts.videolan.org/vlc/";
    public static readonly FrozenDictionary<VlcArch, ImmutableArray<string>> Channels =
        FrozenDictionary.Create<VlcArch, ImmutableArray<string>>(
        [
            new(VlcArch.X64, ["nightly-win64", "nightly-win64-llvm"]),
            new(VlcArch.Arm64, ["nightly-win64-arm-llvm"]),
        ]);

    public const int BuildsListed = 15; // recent builds offered in the Builds tab
    public const int LatestProbe = 5;   // newest folders tried when the latest has no .exe yet

    // ---- VideoLAN publish schedule (UTC; fallback until a listing is available) ----
    public static readonly TimeOnly NightlyPublishUtc = new(4, 27);
    public const int NightlySampleDays = 7;
    public const int NightlyOutlierMinutes = 90;
    public static readonly ImmutableArray<TimeSpan> NightlyCheckDelays =
        [TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(45), TimeSpan.FromMinutes(150)];
    // Background retries start close to publication and spread farther apart.
    public static readonly ImmutableArray<TimeSpan> BackgroundRetryDelays =
        [TimeSpan.Zero, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(25), TimeSpan.FromMinutes(50),
         TimeSpan.FromMinutes(90), TimeSpan.FromMinutes(150), TimeSpan.FromMinutes(240)];
    public static readonly TimeSpan BackgroundTriggerWindow = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan ChangelogTimeout = TimeSpan.FromSeconds(5);

    // ---- "commits since" (public GitLab API, no auth) ----
    public const string GitLabWeb = $"{GitLabBaseUrl}/{GitLabProject}";
    public const string GitLabApi = $"{GitLabBaseUrl}/api/v4/projects/{GitLabProjectEscaped}/repository";
    public const int ChangelogMaxShown = 150;

    // ---- self-update (GitHub Releases) ----
    public const string UpdaterAssetPrefix = "VLCUpdater-Setup-";
    public const string PortableAssetPrefix = "VLCUpdater-Portable-";
    public const string ChecksumFile = "SHA256SUMS.txt";
    public const int ReleasesToScan = 30;
    public const int GitHubPerHour = 60; // GitHub anonymous rate limit per IP
    public static readonly TimeSpan ForcedRetryAfter = TimeSpan.FromMinutes(10);
    public const int HistoryKeep = 20;

    // ---- downloads and cache ----
    public static readonly TimeSpan HttpTimeout = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30); // idle read stall threshold
    public const int MaxDownloadAttempts = 6;
    public const int MinCacheKeep = 2; // current + previous build, so Undo always works offline
    public const int CacheKeep = MinCacheKeep;
    public static readonly ImmutableArray<int> CacheKeepChoices = [2, 3, 5, 10];
    public const long MinFreeBytes = 400 * BytesPerMiB;

    // ---- closing VLC and installing ----
    public const int VlcKillPolls = 10;
    public static readonly TimeSpan VlcKillPollInterval = TimeSpan.FromMilliseconds(300);
    public static readonly TimeSpan InstallMaxDuration = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan InstallSettledDelay = TimeSpan.FromSeconds(8);
    public static readonly TimeSpan InstallStalledDelay = TimeSpan.FromSeconds(45);
    public static readonly TimeSpan VlcStartTestTimeout = TimeSpan.FromSeconds(45);

    // ---- yt-dlp and companion tools ----
    public const string YtDlpExe = "yt-dlp.exe";
    public const string WingetExe = "winget.exe";
    public const string FfmpegExe = "ffmpeg.exe";
    public const string DenoExe = "deno.exe";

    public const int YtDlpMissingMonths = 2; // calendar months; intentionally not a TimeSpan
    public static readonly TimeSpan YtDlpQueryTimeout = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan YtDlpUpdateTimeout = TimeSpan.FromSeconds(180);

    // yt-dlp's winget package bundles FFmpeg and Deno; the others cover standalone installs.
    public const string YtDlpWingetId = "yt-dlp.yt-dlp";
    public const string FfmpegWingetId = "Gyan.FFmpeg";
    public const string DenoWingetId = "DenoLand.Deno";

    public const string FfmpegDownloadUrl = "https://www.gyan.dev/ffmpeg/builds/";
    public const string DenoDownloadUrl = "https://deno.com/";
    public const string YtDlpDownloadUrl = $"{GitHubBaseUrl}yt-dlp/yt-dlp/releases/latest";

    public static readonly ImmutableArray<YtDlpChannel> YtDlpChannels =
    [
        new("stable", "yt-dlp/yt-dlp"),
        new("nightly", "yt-dlp/yt-dlp-nightly-builds"),
        new("master", "yt-dlp/yt-dlp-master-builds"),
    ];

    // ---- auto-update polling & retry ----
    public const int AutoCheckHours = 4;
    public static readonly ImmutableArray<int> AutoCheckChoices = [1, 2, 4, 8, 24];
    public static readonly TimeSpan NetworkRetryDelay = TimeSpan.FromSeconds(15);
    public static readonly ImmutableArray<int> PauseChoiceDays = [1, 7, 30];

    // ---- activity log (Builds tab) ----
    public const int ActivityKeep = 100;
    public const int ActivityShown = 15;

    // ---- optional background check. KEEP IN SYNC with installer.iss [Code] ----
    public const string TaskName = "VLCUpdater Background Check";
    public const string Aumid = "StrikerXR.VlcUpdater";
    public const string Protocol = "vlcupdater";
    public const int BackgroundEveryHours = 6;
    public static readonly TimeSpan BackgroundSelfCheckInterval = TimeSpan.FromHours(6);
    public static readonly ImmutableArray<int> BackgroundIntervalChoices = [1, 3, 6, 12, 24];
    public static readonly TimeSpan BackgroundMaxDuration = TimeSpan.FromMinutes(3);
    public static readonly TimeSpan BackgroundTaskTimeout = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan BackgroundSnooze = TimeSpan.FromHours(24);
    public static readonly TimeSpan BackgroundJitter = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan ScheduledTaskCommandTimeout = TimeSpan.FromSeconds(20); // one schtasks.exe call

    // ---- administrator tools ----
    public const string VlcShortcutName = "VLC media player.lnk";
    public static readonly TimeSpan PluginCacheTimeout = TimeSpan.FromMinutes(3);

    // ---- Inno Setup uninstall key. InstallerAppId MUST equal AppId in installer.iss ----
    public const string InstallerAppId = "{B3F1C2A4-7D5E-4A9B-9C21-5E8F0A6D1B77}";
    public const string UninstallKey =
        $@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{InstallerAppId}_is1";

    /// <summary>
    /// Validates all configuration invariants and throws if any are violated.
    /// Call on startup in DEBUG builds or from unit tests.
    /// </summary>
    public static void Validate()
    {
        var errors = GetValidationErrors();
        if (errors.Count > 0)
        {
            throw new InvalidOperationException(
                "Invalid AppConfig:\n - " + string.Join("\n - ", errors));
        }
    }

    /// <summary>
    /// Returns every violated configuration invariant without throwing.
    /// </summary>
    public static IReadOnlyList<string> GetValidationErrors()
    {
        List<string> errors = [];

        void Require(bool condition, string message)
        {
            if (!condition)
                errors.Add(message);
        }

        void RequireHttpsUrl(string url, string name)
        {
            bool valid = Uri.TryCreate(url, UriKind.Absolute, out var uri)
                && uri.Scheme == Uri.UriSchemeHttps
                && !string.IsNullOrWhiteSpace(uri.Host);
            Require(valid, $"{name} must be a valid absolute HTTPS URL (got '{url}').");
        }

        void RequirePositive(TimeSpan value, string name) =>
            Require(value > TimeSpan.Zero, $"{name} must be > 0 (got {value}).");

        void RequireChoices(ImmutableArray<int> choices, string name, int min, int? defaultValue = null)
        {
            Require(!choices.IsDefaultOrEmpty, $"{name} must not be empty.");
            for (int i = 0; i < choices.Length; i++)
            {
                Require(choices[i] >= min, $"{name}[{i}] ({choices[i]}) must be >= {min}.");
                if (i > 0)
                    Require(choices[i] > choices[i - 1], $"{name} must be strictly ascending.");
            }

            if (defaultValue is int d)
                Require(choices.Contains(d), $"{name} must contain its default value ({d}).");
        }

        // URLs & identifiers
        RequireHttpsUrl(RepoUrl, nameof(RepoUrl));
        RequireHttpsUrl(SiteUrl, nameof(SiteUrl));
        RequireHttpsUrl(NightlyRoot, nameof(NightlyRoot));
        RequireHttpsUrl(GitLabWeb, nameof(GitLabWeb));
        RequireHttpsUrl(GitLabApi, nameof(GitLabApi));
        RequireHttpsUrl(FfmpegDownloadUrl, nameof(FfmpegDownloadUrl));
        RequireHttpsUrl(DenoDownloadUrl, nameof(DenoDownloadUrl));
        RequireHttpsUrl(YtDlpDownloadUrl, nameof(YtDlpDownloadUrl));
        Require(GitLabProjectEscaped == Uri.EscapeDataString(GitLabProject),
            $"{nameof(GitLabProjectEscaped)} does not match escaped {nameof(GitLabProject)}.");
        Require(Guid.TryParseExact(InstallerAppId, "B", out _),
            $"{nameof(InstallerAppId)} must be a braced GUID.");

        // Window bounds
        Require(WindowMinWidth > 0 && WindowMinHeight > 0, "Minimum window dimensions must be > 0.");
        Require(WindowMinWidth <= WindowWidth, $"{nameof(WindowMinWidth)} must be <= {nameof(WindowWidth)}.");
        Require(WindowMinHeight <= WindowHeight, $"{nameof(WindowMinHeight)} must be <= {nameof(WindowHeight)}.");

        // VLC channels
        foreach (var arch in Enum.GetValues<VlcArch>())
        {
            if (!Channels.TryGetValue(arch, out var folders) || folders.IsDefaultOrEmpty)
            {
                errors.Add($"{nameof(Channels)} must define at least one folder for {arch}.");
                continue;
            }

            HashSet<string> seen = [with(StringComparer.OrdinalIgnoreCase)];
            foreach (var folder in folders)
            {
                Require(!string.IsNullOrWhiteSpace(folder) && !folder.Contains('/'),
                    $"{nameof(Channels)}[{arch}] contains an invalid folder name: '{folder}'.");
                Require(seen.Add(folder),
                    $"{nameof(Channels)}[{arch}] contains a duplicate folder name: '{folder}'.");
            }
        }

        // Nightly schedule
        Require(NightlySampleDays > 0 && NightlyOutlierMinutes > 0, "Nightly sample settings must be positive.");
        foreach (var delays in new[] { NightlyCheckDelays, BackgroundRetryDelays })
        {
            Require(!delays.IsDefaultOrEmpty, "Nightly check delays must not be empty.");
            for (int i = 0; i < delays.Length; i++)
            {
                Require(delays[i] >= TimeSpan.Zero, "Nightly check delays must be nonnegative.");
                if (i > 0)
                    Require(delays[i] > delays[i - 1], "Nightly check delays must be strictly ascending.");
            }
        }
        RequirePositive(ChangelogTimeout, nameof(ChangelogTimeout));

        // yt-dlp channels
        Require(!YtDlpChannels.IsDefaultOrEmpty, $"{nameof(YtDlpChannels)} must not be empty.");
        HashSet<string> channelNames = [with(StringComparer.OrdinalIgnoreCase)];
        foreach (var ch in YtDlpChannels)
        {
            Require(!string.IsNullOrWhiteSpace(ch.Name) && channelNames.Add(ch.Name),
                $"{nameof(YtDlpChannels)} has a blank or duplicate name: '{ch.Name}'.");
            var parts = ch.Repo.Split('/');
            Require(parts.Length == 2 && !string.IsNullOrWhiteSpace(parts[0]) && !string.IsNullOrWhiteSpace(parts[1]),
                $"{nameof(YtDlpChannels)} entry '{ch.Name}' has invalid repo '{ch.Repo}' (expected 'owner/repo').");
        }

        // Positive counts & limits
        Require(BuildsListed > 0, $"{nameof(BuildsListed)} must be > 0.");
        Require(LatestProbe > 0, $"{nameof(LatestProbe)} must be > 0.");
        Require(ChangelogMaxShown > 0, $"{nameof(ChangelogMaxShown)} must be > 0.");
        Require(ReleasesToScan > 0, $"{nameof(ReleasesToScan)} must be > 0.");
        Require(GitHubPerHour > 0, $"{nameof(GitHubPerHour)} must be > 0.");
        Require(HistoryKeep > 0, $"{nameof(HistoryKeep)} must be > 0.");
        Require(MaxDownloadAttempts > 0, $"{nameof(MaxDownloadAttempts)} must be > 0.");
        Require(MinFreeBytes > 0, $"{nameof(MinFreeBytes)} must be > 0.");
        Require(VlcKillPolls > 0, $"{nameof(VlcKillPolls)} must be > 0.");
        Require(YtDlpMissingMonths > 0, $"{nameof(YtDlpMissingMonths)} must be > 0.");
        Require(ActivityShown > 0 && ActivityKeep >= ActivityShown,
            $"{nameof(ActivityKeep)} must be >= {nameof(ActivityShown)} > 0.");

        // Choice lists & defaults
        Require(CacheKeep >= MinCacheKeep, $"{nameof(CacheKeep)} must be >= {MinCacheKeep}.");
        RequireChoices(CacheKeepChoices, nameof(CacheKeepChoices), MinCacheKeep, CacheKeep);
        RequireChoices(AutoCheckChoices, nameof(AutoCheckChoices), 1, AutoCheckHours);
        RequireChoices(PauseChoiceDays, nameof(PauseChoiceDays), 1);
        RequireChoices(BackgroundIntervalChoices, nameof(BackgroundIntervalChoices), 1, BackgroundEveryHours);

        // Timeouts & ordering invariants
        RequirePositive(ForcedRetryAfter, nameof(ForcedRetryAfter));
        RequirePositive(HttpTimeout, nameof(HttpTimeout));
        RequirePositive(StallTimeout, nameof(StallTimeout));
        RequirePositive(VlcKillPollInterval, nameof(VlcKillPollInterval));
        RequirePositive(InstallSettledDelay, nameof(InstallSettledDelay));
        RequirePositive(InstallStalledDelay, nameof(InstallStalledDelay));
        RequirePositive(InstallMaxDuration, nameof(InstallMaxDuration));
        RequirePositive(VlcStartTestTimeout, nameof(VlcStartTestTimeout));
        RequirePositive(YtDlpQueryTimeout, nameof(YtDlpQueryTimeout));
        RequirePositive(YtDlpUpdateTimeout, nameof(YtDlpUpdateTimeout));
        RequirePositive(NetworkRetryDelay, nameof(NetworkRetryDelay));
        RequirePositive(BackgroundMaxDuration, nameof(BackgroundMaxDuration));
        RequirePositive(BackgroundTaskTimeout, nameof(BackgroundTaskTimeout));
        RequirePositive(BackgroundSnooze, nameof(BackgroundSnooze));
        RequirePositive(BackgroundJitter, nameof(BackgroundJitter));
        RequirePositive(BackgroundTriggerWindow, nameof(BackgroundTriggerWindow));
        RequirePositive(PluginCacheTimeout, nameof(PluginCacheTimeout));
        RequirePositive(ScheduledTaskCommandTimeout, nameof(ScheduledTaskCommandTimeout));

        Require(InstallSettledDelay < InstallStalledDelay && InstallStalledDelay < InstallMaxDuration,
            $"Install durations must satisfy {nameof(InstallSettledDelay)} < {nameof(InstallStalledDelay)} < {nameof(InstallMaxDuration)}.");
        Require(BackgroundMaxDuration < BackgroundTaskTimeout,
            $"{nameof(BackgroundMaxDuration)} must be < {nameof(BackgroundTaskTimeout)}.");

        return errors;
    }
}
