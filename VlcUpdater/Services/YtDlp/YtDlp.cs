using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace VlcUpdater.Services;

/// <summary>What one yt-dlp update or channel switch did. Channel/Version are null when yt-dlp didn't say.</summary>
public sealed record YtDlpResult(bool Ok, bool Changed, string? From, string? Version, string? Channel, string? Error);

/// <summary>Finds and runs yt-dlp, and reads each channel's newest release from GitHub. No UI.</summary>
public static partial class YtDlp
{
    [GeneratedRegex(@"Current version: (\S+)")]
    private static partial Regex CurrentRegex();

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

    /// <summary>
    /// Full path of yt-dlp on PATH, or null. The user and machine PATH are read again, so an app started by an installer
    /// with an old environment doesn't report "not installed" (which would stop the checks for two months).
    /// </summary>
    public static string? Find()
    {
        foreach (var scope in new[] { EnvironmentVariableTarget.Process, EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine })
        {
            var path = Environment.GetEnvironmentVariable("PATH", scope) ?? "";
            foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var folder = dir.Trim('"');
                if (!Path.IsPathFullyQualified(folder)) continue; // never the current folder
                var exe = Path.Combine(folder, AppConfig.YtDlpExe);
                if (File.Exists(exe)) return exe;
            }
        }
        return null;
    }

    /// <summary>"yt-dlp -U": stays on whatever channel is installed.</summary>
    public static Task<YtDlpResult> UpdateAsync(string exe) => ApplyAsync(exe, "-U");

    /// <summary>Moves to the newest build of another channel.</summary>
    public static Task<YtDlpResult> SwitchAsync(string exe, string channel) => ApplyAsync(exe, $"--update-to {channel}@latest");

    /// <summary>The installed version as "channel@version" (or just the version), from the verbose header.</summary>
    public static async Task<(string? Version, string? Channel)> CurrentAsync(string exe)
    {
        var verbose = await RunAsync(exe, "--ignore-config -v", AppConfig.YtDlpQuerySeconds);
        var m = HeaderRegex().Match(verbose?.Out ?? "");
        if (m.Success) return (m.Groups[1].Value, ChannelOf(m.Groups[1].Value));

        var plain = await RunAsync(exe, "--ignore-config --version", AppConfig.YtDlpQuerySeconds);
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

    private static async Task<YtDlpResult> ApplyAsync(string exe, string args)
    {
        var run = await RunAsync(exe, args, AppConfig.YtDlpUpdateSeconds);
        if (run is not { } r) return new(false, false, null, null, null, Strings.YtDlpTimedOut);
        return Parse(r.Out);
    }

    /// <summary>Reads what yt-dlp printed. The text decides, not the exit code, which differs between versions.</summary>
    public static YtDlpResult Parse(string output)
    {
        static string? Group(Match m) => m.Success ? m.Groups[1].Value : null;

        var from = Group(CurrentRegex().Match(output));
        if (Group(UpdatedRegex().Match(output)) is { } to)
            return new(true, true, from, to, ChannelOf(to), null);
        if (Group(UpToDateRegex().Match(output)) is { } same)
            return new(true, false, from, same, ChannelOf(same), null);

        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var error = lines.LastOrDefault(l => l.StartsWith("ERROR:")) ?? lines.LastOrDefault() ?? Strings.YtDlpNoOutput;
        if (RefusedRegex().IsMatch(error)) error = Strings.YtDlpRefused;
        return new(false, false, from, from, from is null ? null : ChannelOf(from), error);
    }

    private static string? ChannelOf(string version)
    {
        var m = ChannelRegex().Match(version);
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>Null when it took too long. Closing the window doesn't kill it: stopping an update halfway helps nobody.</summary>
    private static async Task<(int Code, string Out)?> RunAsync(string exe, string args, int seconds)
    {
        var info = new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        using var p = Process.Start(info)!;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        var output = p.StandardOutput.ReadToEndAsync();
        var error = p.StandardError.ReadToEndAsync();
        try { await p.WaitForExitAsync(limit.Token).ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); } catch { }
            return null;
        }
        return (p.ExitCode, await output.ConfigureAwait(false) + "\n" + await error.ConfigureAwait(false));
    }
}
