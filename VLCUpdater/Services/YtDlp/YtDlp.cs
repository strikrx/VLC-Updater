using System.Globalization;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Text;

namespace VLCUpdater.Services;

/// <summary>Everything the yt-dlp tab asks for. Empty text or 0 means "leave yt-dlp's default".</summary>
public sealed record DownloadRequest
{
    public bool AudioOnly { get; init; }
    public bool Subtitles { get; init; }
    public bool AutoSubtitles { get; init; }
    public bool EmbedSubtitles { get; init; }
    public bool SkipDownload { get; init; }
    public bool EmbedMetadata { get; init; }
    public bool EmbedThumbnail { get; init; }
    public bool EmbedChapters { get; init; }
    public bool WriteThumbnail { get; init; }
    public bool WriteInfoJson { get; init; }
    public bool WriteDescription { get; init; }
    public bool WriteComments { get; init; }
    public bool WriteLink { get; init; }
    public bool ExactCuts { get; init; }
    public bool SplitChapters { get; init; }
    public bool LiveFromStart { get; init; }
    public bool Playlist { get; init; }
    public bool UseArchive { get; init; }
    public bool BreakOnExisting { get; init; }
    public bool Reverse { get; init; }
    public bool Random { get; init; }
    public bool AbortOnError { get; init; }
    public bool Gentle { get; init; }
    public bool Ipv4 { get; init; }
    public bool SimpleNames { get; init; }
    public bool Overwrite { get; init; }
    public bool Mtime { get; init; }
    public bool NoPart { get; init; }
    public bool KeepSource { get; init; }
    public int MaxHeight { get; init; }
    public int WaitSeconds { get; init; }
    public int MaxDownloads { get; init; }
    public int AgeLimit { get; init; }
    public int Fragments { get; init; }
    public int Retries { get; init; }
    public int SleepSeconds { get; init; }
    public int Timeout { get; init; }
    public int TrimNames { get; init; }
    public string Url { get; init; } = "";
    public string Folder { get; init; } = "";
    public string Container { get; init; } = "";
    public string Codec { get; init; } = "";
    public string Fps { get; init; } = "";
    public string AudioFormat { get; init; } = "";
    public string AudioQuality { get; init; } = "";
    public string SubtitleLanguages { get; init; } = "";
    public string SubtitleFormat { get; init; } = "";
    public string Sponsors { get; init; } = "";
    public string From { get; init; } = "";
    public string To { get; init; } = "";
    public string RemoveChapters { get; init; } = "";
    public string Items { get; init; } = "";
    public string DateAfter { get; init; } = "";
    public string DateBefore { get; init; } = "";
    public string MinSize { get; init; } = "";
    public string MaxSize { get; init; } = "";
    public string Match { get; init; } = "";
    public string RateLimit { get; init; } = "";
    public string ThrottledRate { get; init; } = "";
    public string Proxy { get; init; } = "";
    public string CookiesBrowser { get; init; } = "";
    public string CookiesFile { get; init; } = "";
    public string Impersonate { get; init; } = "";
    public string NameTemplate { get; init; } = "";
    public string Recode { get; init; } = "";
    public string FormatCode { get; init; } = "";
    public string Extra { get; init; } = "";
}

public sealed record YtDlpProgress(double? Percent, string Detail);

/// <summary>How one download ended. A cancelled one throws instead.</summary>
public closed record DownloadResult;

/// <param name="File">The last file written.</param>
/// <param name="Count">How many files were written.</param>
public sealed record DownloadSaved(string File, int Count) : DownloadResult;

/// <summary>yt-dlp finished, but wrote no new video or audio file.</summary>
public sealed record DownloadNothingNew : DownloadResult;

/// <param name="Error">yt-dlp's last ERROR line, or null if it printed none.</param>
public sealed record DownloadError(string? Error, string Log = "") : DownloadResult;

/// <summary>What one yt-dlp update or channel switch did.</summary>
public closed record YtDlpResult;

/// <param name="Changed">False = it was already up to date.</param>
/// <param name="Channel">Null when yt-dlp didn't say.</param>
public sealed record YtDlpSucceeded(bool Changed, string Version, string? Channel) : YtDlpResult;

public sealed record YtDlpFailed(string Error) : YtDlpResult;

/// <summary>Finds and runs yt-dlp, and reads each channel's newest release from GitHub. No UI.</summary>
public static partial class YtDlp
{
    [GeneratedRegex(@"Updated yt-dlp to (\S+)")]
    private static partial Regex UpdatedRegex();

    [GeneratedRegex(@"yt-dlp is up to date \(([^\s)]+)")]
    private static partial Regex UpToDateRegex();

    [GeneratedRegex(@"yt-dlp version ((?:stable|nightly|master)@\S+)")]
    private static partial Regex HeaderRegex();

    [GeneratedRegex(@"obtain version info.*HTTP Error (403|429)|rate.?limit", RegexOptions.IgnoreCase)]
    private static partial Regex RefusedRegex();

    [GeneratedRegex(@"^(stable|nightly|master)@")]
    private static partial Regex ChannelRegex();

    private static readonly ImmutableArray<EnvironmentVariableTarget> PathScopes =
        [EnvironmentVariableTarget.Process, EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine];

    /// <summary>Every folder on this process's, the user's and the machine's PATH, in that order.</summary>
    private static IEnumerable<string> PathFolders() => PathScopes
        .SelectMany(scope => (Environment.GetEnvironmentVariable("PATH", scope) ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        .Select(dir => dir.Trim('"'));

    /// <summary>
    /// Full path of yt-dlp on PATH, or null. The user and machine PATH are read again, so an app started by an installer
    /// with an old environment doesn't report "not installed" (which would stop the checks for two months).
    /// </summary>
    public static string? Find() => FindTool(AppConfig.YtDlpExe);

    /// <summary>Full path of a program on PATH (yt-dlp, ffmpeg, winget), or null.</summary>
    public static string? FindTool(string name)
    {
        foreach (var folder in PathFolders())
        {
            if (!Path.IsPathFullyQualified(folder)) continue; // never the current folder
            var exe = Path.Combine(folder, name);
            if (File.Exists(exe)) return exe;
        }
        return null;
    }

    // ---------- downloads (the yt-dlp tab) ----------

    /// <summary>
    /// The command line for one download. Each item is passed as its own argument (never one joined string), and the
    /// link comes after "--", so a pasted link can't turn into an option. <see cref="DownloadRequest.Extra"/> is the
    /// user's own typing and is the one place where free options are accepted.
    /// </summary>
    public static List<string> BuildArgs(DownloadRequest r, bool forApp = true)
    {
        List<string> a = ["--ignore-config"];
        void Add(bool when, params string[] items) { if (when) a.AddRange(items); }
        void Text(string option, string value) => Add(value.Length > 0, option, value);
        void Number(string option, int value) => Add(value > 0, option, value.ToString());

        Add(forApp,
            "--encoding", "utf-8", "--color", "never", "--newline", "--progress",
            "--progress-template", "download:VNUP|%(info.id)s:%(info.format_id)s|%(progress._percent_str)s|%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(progress._speed_str)s",
            "--progress-template", "postprocess:VNUW|%(progress.postprocessor)s",
            "--print", "after_move:VNUF|%(filepath)s");
        a.AddRange((string[])["-P", r.Folder, r.Playlist ? "--yes-playlist" : "--no-playlist"]);

        var custom = r.FormatCode.Length > 0;
        Text("-f", r.FormatCode);
        if (r.AudioOnly)
        {
            Add(!custom, "-f", "ba/b");
            a.AddRange((string[])["-x", "--audio-format", r.AudioFormat, "--audio-quality", r.AudioQuality]);
        }
        else
        {
            var sort = string.Join(',', new[]
            {
                r.MaxHeight > 0 ? $"res:{r.MaxHeight}" : "", r.Fps, r.Codec.Length > 0 ? $"vcodec:{r.Codec}" : "",
                r.Container == "mp4" ? "ext" : ""
            }.Where(s => s.Length > 0));
            Add(!custom && sort.Length > 0, "-S", sort);
            Add(r.Container.Length > 0, "--merge-output-format", r.Container, "--remux-video", r.Container);
            Text("--recode-video", r.Recode);
        }

        var subs = r.Subtitles || r.AutoSubtitles || r.EmbedSubtitles;
        Add(r.Subtitles || (r.EmbedSubtitles && !r.AutoSubtitles), "--write-subs");
        Add(r.AutoSubtitles, "--write-auto-subs");
        Add(subs && r.SubtitleLanguages.Length > 0, "--sub-langs", r.SubtitleLanguages);
        Add(subs && r.SubtitleFormat.Length > 0, "--convert-subs", r.SubtitleFormat);
        Add(r.EmbedSubtitles && !r.AudioOnly, "--embed-subs");
        Add(r.SkipDownload, "--skip-download");
        Add(r.EmbedMetadata, "--embed-metadata");
        Add(r.EmbedThumbnail, "--embed-thumbnail");
        Add(r.EmbedChapters, "--embed-chapters");
        Add(r.WriteThumbnail, "--write-thumbnail");
        Add(r.WriteInfoJson, "--write-info-json");
        Add(r.WriteDescription, "--write-description");
        Add(r.WriteComments, "--write-comments");
        Add(r.WriteLink, "--write-link");
        if (r.Sponsors == "mark") a.AddRange((string[])["--sponsorblock-mark", "all"]);
        else Text("--sponsorblock-remove", r.Sponsors);

        if (r.From.Length > 0 || r.To.Length > 0)
        {
            a.AddRange((string[])["--download-sections", $"*{(r.From.Length > 0 ? r.From : "0")}-{(r.To.Length > 0 ? r.To : "inf")}"]);
            Add(r.ExactCuts, "--force-keyframes-at-cuts");
        }
        Add(r.SplitChapters, "--split-chapters");
        Add(r.LiveFromStart, "--live-from-start");
        Text("--remove-chapters", r.RemoveChapters);
        Number("--wait-for-video", r.WaitSeconds);

        Add(r.UseArchive, "--download-archive", Path.Combine(r.Folder, "yt-dlp-archive.txt"));
        Add(r.BreakOnExisting, "--break-on-existing");
        // -I takes a slice; "::-1" means everything, last first.
        if (r.Items.Length > 0) a.AddRange((string[])["-I", r.Items]);
        else Add(r.Reverse, "-I", "::-1");
        Add(r.Random, "--playlist-random");
        Add(r.AbortOnError, "--abort-on-error");
        Number("--max-downloads", r.MaxDownloads);
        Text("--dateafter", r.DateAfter);
        Text("--datebefore", r.DateBefore);
        Text("--min-filesize", r.MinSize);
        Text("--max-filesize", r.MaxSize);
        Text("--match-filters", r.Match);
        Number("--age-limit", r.AgeLimit);

        Text("--limit-rate", r.RateLimit);
        Text("--throttled-rate", r.ThrottledRate);
        Add(r.Fragments > 1, "--concurrent-fragments", r.Fragments.ToString());
        Add(r.Retries is > 0 and not 10, "--retries", r.Retries.ToString(), "--fragment-retries", r.Retries.ToString());
        Number("--sleep-interval", r.SleepSeconds);
        Number("--socket-timeout", r.Timeout);
        Add(r.Gentle, "-t", "sleep");
        Add(r.Ipv4, "--force-ipv4");
        Text("--proxy", r.Proxy);
        Text("--cookies-from-browser", r.CookiesBrowser);
        Text("--cookies", r.CookiesFile);
        Text("--impersonate", r.Impersonate);

        Text("-o", r.NameTemplate);
        Add(r.SimpleNames, "--restrict-filenames");
        Add(r.Overwrite, "--force-overwrites");
        Add(r.Mtime, "--mtime");
        Add(r.NoPart, "--no-part");
        Add(r.KeepSource, "--keep-video");
        Number("--trim-filenames", r.TrimNames);

        a.AddRange(SplitArgs(r.Extra));
        a.AddRange((string[])["--", r.Url]);
        return a;
    }

    /// <summary>The same command as text, for people who want to learn or copy it.</summary>
    public static string Preview(DownloadRequest r) =>
        "yt-dlp " + string.Join(' ', BuildArgs(r, forApp: false).Select(x =>
            x.Length == 0 || x.Any(c => char.IsWhiteSpace(c) || "&|<>^()%".Contains(c)) ? $"\"{x}\"" : x));

    /// <summary>Splits typed options at spaces; double quotes keep a value together.</summary>
    private static List<string> SplitArgs(string text)
    {
        List<string> parts = [];
        var current = new StringBuilder();
        var quoted = false;
        foreach (var c in text)
        {
            if (c == '"') quoted = !quoted;
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (current.Length > 0) parts.Add(current.ToString());
                current.Clear();
            }
            else current.Append(c);
        }
        if (current.Length > 0) parts.Add(current.ToString());
        return parts;
    }

    /// <summary>"-F" and "--list-subs" for one link. Nothing is downloaded.</summary>
    public static async Task<string> InspectAsync(string exe, DownloadRequest r, CancellationToken ct)
    {
        var info = StartInfo(exe);
        List<string> args = ["--ignore-config", "--encoding", "utf-8", "--color", "never", "--no-playlist", "--list-formats", "--list-subs"];
        if (r.CookiesBrowser.Length > 0) args.AddRange((string[])["--cookies-from-browser", r.CookiesBrowser]);
        if (r.CookiesFile.Length > 0) args.AddRange((string[])["--cookies", r.CookiesFile]);
        if (r.Proxy.Length > 0) args.AddRange((string[])["--proxy", r.Proxy]);
        args.AddRange((string[])["--", r.Url]);
        foreach (var arg in args) info.ArgumentList.Add(arg);

        info.KillOnParentExit = true; // nothing worth finishing if the app dies

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(AppConfig.YtDlpUpdateTimeout);
        using var p = Process.Start(info)!;
        try
        {
            var (output, error) = await p.ReadAllTextAsync(limit.Token).ConfigureAwait(false);
            await p.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            return (output + "\n" + error).Trim();
        }
        catch (OperationCanceledException)
        {
            KillTree(p);
            throw;
        }
    }

    /// <summary>Runs one download and reports progress until it finishes or is cancelled.</summary>
    public static async Task<DownloadResult> DownloadAsync(string exe, DownloadRequest request, IProgress<YtDlpProgress> progress, CancellationToken ct)
    {
        var info = StartInfo(exe);
        var log = new Queue<string>();
        foreach (var arg in BuildArgs(request)) info.ArgumentList.Add(arg);

        info.KillOnParentExit = true; // no orphaned yt-dlp or FFmpeg if the app crashes

        using var p = Process.Start(info)!;
        string? file = null, error = null;
        var count = 0;
        var estimate = new DownloadEstimate();
        try
        {
            // Both pipes, one consumer: no deadlock, and no two readers updating the same variables.
            await foreach (var output in p.ReadAllLinesAsync(ct).ConfigureAwait(false))
            {
                var line = output.Content;
                if (!line.StartsWith("VNU", StringComparison.Ordinal)) { log.Enqueue(line); if (log.Count > 200) log.Dequeue(); }
                var part = line.Split('|');
                if (part[0] == "VNUP" && part.Length == 7)
                {
                    progress.Report(estimate.Report(part[1], part[2], part[3], part[4], part[5], part[6]));
                }
                else if (part[0] == "VNUW")
                {
                    estimate = new();
                    progress.Report(new(null, Strings.DownloadProcessing));
                }
                else if (line.StartsWith("VNUF|", StringComparison.Ordinal)) { file = line[5..]; count++; }
                else if (line.StartsWith("ERROR:", StringComparison.Ordinal)) error = line;
            }
            await p.WaitForExitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            KillTree(p); // yt-dlp starts FFmpeg: take the whole tree down
            throw;
        }
        ct.ThrowIfCancellationRequested();

        // 101: stopped on purpose by --max-downloads or --break-on-existing.
        if (p.ExitCode is not (0 or 101)) return new DownloadError(error, string.Join(Environment.NewLine, log));
        return file is null ? new DownloadNothingNew() : new DownloadSaved(file, count);
    }

    private static void KillTree(Process p)
    {
        try { p.Kill(entireProcessTree: true); } catch { /* already gone */ }
    }

    /// <summary>
    /// PATH is rebuilt from the registry too, so yt-dlp sees an FFmpeg or Deno installed while this app was open.
    /// </summary>
    private static ProcessStartInfo StartInfo(string exe)
    {
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        var paths = PathFolders()
            .Where(dir => dir.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        info.Environment["PATH"] = string.Join(Path.PathSeparator, paths);
        return info;
    }

    /// <summary>"yt-dlp -U": stays on whatever channel is installed.</summary>
    public static Task<YtDlpResult> UpdateAsync(string exe) => ApplyAsync(exe, ["-U"]);

    /// <summary>Moves to the newest build of another channel.</summary>
    public static Task<YtDlpResult> SwitchAsync(string exe, string channel) => ApplyAsync(exe, ["--update-to", $"{channel}@latest"]);

    /// <summary>The installed version as "channel@version" (or just the version), from the verbose header.</summary>
    public static async Task<(string? Version, string? Channel)> CurrentAsync(string exe)
    {
        var verbose = await RunAsync(exe, ["--ignore-config", "-v"], AppConfig.YtDlpQueryTimeout);
        var m = HeaderRegex().Match(verbose?.Out ?? "");
        if (m.Success) return (m.Groups[1].Value, ChannelOf(m.Groups[1].Value));

        var plain = await RunAsync(exe, ["--ignore-config", "--version"], AppConfig.YtDlpQueryTimeout);
        return (plain is { Code: 0 } r ? r.Out.Trim() : null, null);
    }

    /// <summary>Newest release of each channel. Follows github.com's "latest" redirect, so there is no API rate limit.</summary>
    public static async Task<IReadOnlyList<(string Channel, string? Latest)>> LatestAsync(CancellationToken ct) =>
        await Task.WhenAll(AppConfig.YtDlpChannels.Select(async c =>
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Head, $"https://github.com/{c.Repo}/releases/latest");
                using var response = await Net.Http.SendAsync(request, ct).ConfigureAwait(false);
                var url = response.RequestMessage?.RequestUri?.AbsolutePath ?? "";
                return (c.Name, url.Contains("/releases/tag/") ? url[(url.LastIndexOf('/') + 1)..] : (string?)null);
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { return (c.Name, (string?)null); }
        })).ConfigureAwait(false);

    private static async Task<YtDlpResult> ApplyAsync(string exe, string[] args) =>
        await RunAsync(exe, args, AppConfig.YtDlpUpdateTimeout) is { } run
            ? Parse(run.Out)
            : new YtDlpFailed(Strings.YtDlpTimedOut);

    /// <summary>Reads what yt-dlp printed. The text decides, not the exit code, which differs between versions.</summary>
    public static YtDlpResult Parse(string output)
    {
        static string? Group(Match m) => m.Success ? m.Groups[1].Value : null;

        if (Group(UpdatedRegex().Match(output)) is { } to)
            return new YtDlpSucceeded(true, to, ChannelOf(to));
        if (Group(UpToDateRegex().Match(output)) is { } same)
            return new YtDlpSucceeded(false, same, ChannelOf(same));

        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var error = lines.LastOrDefault(l => l.StartsWith("ERROR:", StringComparison.Ordinal))
                    ?? lines.LastOrDefault() ?? Strings.YtDlpNoOutput;
        return new YtDlpFailed(RefusedRegex().IsMatch(error) ? Strings.YtDlpRefused : error);
    }

    private static string? ChannelOf(string version)
    {
        var m = ChannelRegex().Match(version);
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>
    /// Null when it took too long. Closing the window doesn't kill it (so no KillOnParentExit and no caller token):
    /// stopping an update halfway helps nobody.
    /// </summary>
    private static async Task<(int Code, string Out)?> RunAsync(string exe, string[] args, TimeSpan timeout)
    {
        var info = new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        using var p = Process.Start(info)!;
        using var limit = new CancellationTokenSource(timeout);
        try
        {
            var (output, error) = await p.ReadAllTextAsync(limit.Token).ConfigureAwait(false);
            await p.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            return (p.ExitCode, output + "\n" + error);
        }
        catch (OperationCanceledException)
        {
            KillTree(p);
            return null;
        }
    }
}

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

/// <summary>Estimates the current stream from bytes transferred over a rolling window.</summary>
internal sealed class DownloadEstimate
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Queue<(double Time, double Bytes)> _samples = new();
    private string? _stream;
    private double? _lastBytes;
    private const double WindowSeconds = 45;

    public YtDlpProgress Report(string stream, string percent, string downloaded, string total, string estimated, string speed)
    {
        static double? Number(string value) =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) && n >= 0 ? n : null;

        var bytes = Number(downloaded);
        var size = Number(total) ?? Number(estimated);
        var now = _clock.Elapsed.TotalSeconds;
        if (_stream != stream || (bytes is { } b && _lastBytes is { } last && b < last))
        {
            _samples.Clear();
            _stream = stream;
            _lastBytes = null;
        }

        double? rate = null;
        if (bytes is { } current)
        {
            _lastBytes = current;
            _samples.Enqueue((now, current));
            // Keep one sample at or before the window boundary.
            while (_samples.Count > 1 && now - _samples.ElementAt(1).Time >= WindowSeconds)
                _samples.Dequeue();
            var first = _samples.Peek();
            if (now - first.Time >= 5 && current > first.Bytes)
                rate = (current - first.Bytes) / (now - first.Time);
        }

        double? value = Number(percent.Trim().TrimEnd('%'));
        if (bytes is { } done && size is > 0) value = 100 * done / size.Value;
        if (value is { } p) value = Math.Clamp(p, 0, 100);
        var rateText = rate is > 0 ? $"{Format.Bytes(rate.Value)}/s" : speed.Trim();
        if (rateText is "NA" or "N/A" or "Unknown") rateText = "";
        string? eta = null;
        if (bytes is { } received && size is { } length && length > received && rate is > 0)
        {
            var seconds = (length - received) / rate.Value;
            if (seconds <= TimeSpan.FromDays(7).TotalSeconds)
                eta = $"~{Format.Eta(TimeSpan.FromSeconds(seconds))} left";
        }
        return new(value, Format.Join(rateText, eta) is { Length: > 0 } detail ? detail : Strings.DownloadEstimating);
    }
}
