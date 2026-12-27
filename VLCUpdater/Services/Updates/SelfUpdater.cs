using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32;

namespace VLCUpdater.Services;

/// <param name="Notes">The changelog text of the release (already cut at the end marker).</param>
/// <param name="PageUrl">The release page on GitHub (the download link for portable copies).</param>
/// <param name="Tag">The release tag as published, e.g. "v6.1.0".</param>
/// <param name="PublishedAt">When the release was published (shown in the update banner).</param>
/// <param name="SizeBytes">Size of the setup for THIS CPU type, or 0 if GitHub didn't say.</param>
public sealed record SelfUpdateInfo(Version Version, string InstallerName, string InstallerUrl, string Sha256, bool PreRelease,
    string Notes = "", string PageUrl = "", string Tag = "", DateTimeOffset? PublishedAt = null, long SizeBytes = 0,
    ReleaseFlags Flags = ReleaseFlags.None);

/// <summary>What the releases above this build ask for. Closed, so callers have to handle every case.</summary>
public closed record UpdateOffer
{
    /// <summary>The release that can be downloaded or opened, if there is one.</summary>
    public SelfUpdateInfo? Release => this switch
    {
        NoUpdate => null,
        OptionalUpdate optional => optional.Info,
        ForcedUpdate forced => forced.Info,
    };

    /// <summary>Saves (or lifts) the forced-release requirement. The state.json fields are unchanged.</summary>
    public void SaveRequirement(AppState state) =>
        (state.RequiredVersion, state.RequiredManual, state.RequiredReset) = this switch
        {
            ForcedUpdate forced => (forced.Version.ToString(), forced.Manual, forced.Reset),
            NoUpdate or OptionalUpdate => ((string?)null, false, false),
        };
}

/// <summary>Nothing newer for this PC.</summary>
public sealed record NoUpdate : UpdateOffer;

/// <summary>A newer release the user may take or leave.</summary>
public sealed record OptionalUpdate(SelfUpdateInfo Info) : UpdateOffer;

/// <param name="Version">Highest newer release marked forced.</param>
/// <param name="Info">The release to install, or null if none has a usable download.</param>
/// <param name="Manual">True when the app can't install it itself.</param>
/// <param name="Reset">A newer release is marked #clear#.</param>
public sealed record ForcedUpdate(Version Version, SelfUpdateInfo? Info, bool Manual, bool Reset) : UpdateOffer;

/// <param name="Offer">What is newer than this build.</param>
/// <param name="ResetDue">A release between the last data reset and this build was marked #clear#.</param>
/// <param name="RecacheDue">Same, for #recache#.</param>
public sealed record UpdateCheck(UpdateOffer Offer, bool ResetDue = false, bool RecacheDue = false);

/// <summary>
/// Updates this app from its own GitHub Releases. Each release carries one setup per CPU type plus a
/// SHA256SUMS.txt; we pick the one that matches the running build, verify it, then hand over to the installer.
///
/// Normal mode asks GitHub for "latest" (stable releases only).
/// Pre-release mode (AppState.AllowPreRelease) lists recent releases and takes the HIGHEST VERSION, whether or
/// not GitHub flags it as a pre-release. Drafts are always ignored.
///
/// The setup is kept between runs in %TEMP%\VLCUpdater\self, so a background pre-download (or a second try
/// after "Later") reuses it instead of downloading again — <see cref="DownloadAsync"/> checks the hash first.
/// </summary>
public static class SelfUpdater
{
    private const string Api = "https://api.github.com/repos/" + AppConfig.Repo + "/releases";

    private static string TempDir => Path.Combine(Path.GetTempPath(), "VLCUpdater", "self");

    /// <summary>
    /// True only when this copy is the one the installer put on disk. A copy run from a build folder or
    /// debugger must never overwrite the installed app.
    /// </summary>
    public static bool IsInstalledCopy()
    {
        try
        {
            static string Norm(string p) => Path.GetFullPath(p).TrimEnd('\\', '/');

            // "Just me" installs register under HKCU, "all users" installs under HKLM.
            foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                using var key = root.OpenSubKey(AppConfig.UninstallKey);
                if (key?.GetValue("Inno Setup: App Path") is string appPath &&
                    string.Equals(Norm(appPath), Norm(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
        catch { return false; }
    }

    /// <summary>
    /// Looks at recent releases. Tags count across EVERY release between this build and the newest, so skipping a
    /// version never skips its #force#, #manual# or #clear#.
    /// </summary>
    public static async Task<UpdateCheck> CheckAsync(bool allowPreRelease, Version dataVersion, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"{Api}?per_page={AppConfig.ReleasesToScan}");
        req.Headers.Accept.ParseAdd("application/vnd.github+json");

        if (!GitHubBudget.TryTake(out var retryAt)) throw new RateLimitedException(retryAt);
        using var resp = await Net.Http.SendAsync(req, ct).ConfigureAwait(false);
        if (resp.StatusCode == HttpStatusCode.NotFound) return new UpdateCheck(new NoUpdate()); // no releases yet
        if (IsRateLimited(resp)) throw new RateLimitedException(ResetAt(resp));
        resp.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        var published = doc.RootElement.EnumerateArray()
            .Where(r => !Flag(r, "draft"))
            .Select(r => (Release: r, Version: ParseTag(r), Flags: ReleaseTags.Parse(Text(r, "body"))))
            .Where(x => x.Version is not null)
            .OrderByDescending(x => x.Version)
            .ToList();

        // Tags on releases installed since the data was last checked. This also covers a setup the user ran by hand.
        bool Installed(ReleaseFlags flag) => published.Any(x => x.Version > dataVersion && x.Version <= Net.CurrentVersion
                                                                && x.Flags.HasFlag(flag));
        var resetDue = Installed(ReleaseFlags.Clear);
        var recacheDue = Installed(ReleaseFlags.Recache);

        var newer = published
            .Where(x => x.Version > Net.CurrentVersion && (allowPreRelease || !Flag(x.Release, "prerelease")))
            .ToList();
        // Nothing above the newest release built for this CPU counts: it can't be required or offered here.
        // A required release without that build still applies once a later release has one.
        var newest = newer.FirstOrDefault(x => HasBuild(x.Release)).Version;
        newer.RemoveAll(x => newest is null || x.Version > newest);
        var flags = newer.Aggregate(ReleaseFlags.None, (all, x) => all | x.Flags);
        var required = newer.FirstOrDefault(x => x.Flags.HasFlag(ReleaseFlags.Force)).Version;
        var manual = flags.HasFlag(ReleaseFlags.Manual);

        SelfUpdateInfo? update = null;
        foreach (var x in newer)
        {
            update = await ReadReleaseAsync(x.Release, x.Version!, flags, ct).ConfigureAwait(false);
            if (update is not null) break; // else try the next newest (e.g. ARM64 setup missing)
        }
        UpdateOffer offer = (required, update) switch
        {
            ({ } version, _) => new ForcedUpdate(version, update, manual || update is null, flags.HasFlag(ReleaseFlags.Clear)),
            (null, { } info) => new OptionalUpdate(info),
            (null, null) => new NoUpdate(),
        };
        return new UpdateCheck(offer, resetDue, recacheDue);
    }

    /// <summary>True when the release has a download for this CPU: the setup, or the zip for a portable copy.</summary>
    private static bool HasBuild(JsonElement release)
    {
        var prefix = Portable.IsPortable ? AppConfig.PortableAssetPrefix : AppConfig.UpdaterAssetPrefix;
        var end = $"-{ArchInfo.ProcessArch.Key()}{(Portable.IsPortable ? ".zip" : ".exe")}";
        return release.GetProperty("assets").EnumerateArray().Select(a => Text(a, "name")).Any(name =>
            name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && name.EndsWith(end, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>GitHub answers 403/429 with "x-ratelimit-remaining: 0" when the hourly budget is gone.</summary>
    private static bool IsRateLimited(HttpResponseMessage r)
    {
        if (r.StatusCode is not (HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)) return false;
        return r.Headers.TryGetValues("x-ratelimit-remaining", out var v) && v.FirstOrDefault()?.Trim() == "0";
    }

    private static DateTimeOffset ResetAt(HttpResponseMessage r)
    {
        if (r.Headers.TryGetValues("x-ratelimit-reset", out var v) && long.TryParse(v.FirstOrDefault(), out var unix))
        {
            try { return DateTimeOffset.FromUnixTimeSeconds(unix).ToLocalTime(); }
            catch { /* absurd value: fall through */ }
        }
        return DateTimeOffset.Now.AddHours(1);
    }

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static bool Flag(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static long Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;

    /// <summary>"v27.1" or "v27.1.0-beta.2" -> 27.1, and the build tag "v27.1-r2" -> 27.1.0.2</summary>
    private static Version? ParseTag(JsonElement release)
    {
        var tag = release.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
        tag = tag.TrimStart('v', 'V');
        var build = System.Text.RegularExpressions.Regex.Match(tag, @"^(\d+\.\d+)(\.\d+)?-r(\d+)$");
        if (build.Success)
            tag = build.Groups[1].Value + (build.Groups[2].Success ? build.Groups[2].Value : ".0") + "." + build.Groups[3].Value;
        var cut = tag.IndexOfAny(new[] { '-', '+' });
        if (cut >= 0) tag = tag[..cut];
        return Version.TryParse(tag, out var v) ? Net.Normalize(v) : null;
    }

    /// <summary>An ISO-8601 timestamp from GitHub ("2026-11-30T18:02:11Z"), or null.</summary>
    private static DateTimeOffset? Stamp(JsonElement release) =>
        DateTimeOffset.TryParse(Text(release, "published_at"), out var d) ? d : null;

    private static async Task<SelfUpdateInfo?> ReadReleaseAsync(JsonElement release, Version version,
        ReleaseFlags flags, CancellationToken ct)
    {
        var arch = ArchInfo.ProcessArch.Key();
        string? exeName = null, exeUrl = null, sumsUrl = null;
        long size = 0;
        foreach (var a in release.GetProperty("assets").EnumerateArray())
        {
            var name = a.GetProperty("name").GetString() ?? "";
            var url = Text(a, "browser_download_url");
            // Only HTTPS downloads from GitHub itself, under a plain file name.
            if (!Net.IsGitHubDownload(url) || name != Path.GetFileName(name)) continue;
            if (name.StartsWith(AppConfig.UpdaterAssetPrefix, StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith($"-{arch}.exe", StringComparison.OrdinalIgnoreCase))
                (exeName, exeUrl, size) = (name, url, Number(a, "size"));
            else if (name.Equals(AppConfig.ChecksumFile, StringComparison.OrdinalIgnoreCase))
                sumsUrl = url;
        }
        var page = Text(release, "html_url") is { Length: > 0 } link ? link : AppConfig.RepoUrl + "/releases";
        var notes = ReleaseNotes.FromReleaseBody(Text(release, "body"));

        // #manual#: nothing is downloaded, so no setup or checksum is needed.
        if (flags.HasFlag(ReleaseFlags.Manual))
            return new SelfUpdateInfo(version, "", "", "", Flag(release, "prerelease"), notes, page,
                Text(release, "tag_name"), Stamp(release), 0, flags);

        if (exeName is null || exeUrl is null || sumsUrl is null) return null;

        // No checksum, no automatic install.
        var sha = Net.FindChecksum(await Net.GetTextAsync(sumsUrl, ct).ConfigureAwait(false), exeName);
        return string.IsNullOrEmpty(sha)
            ? null
            : new SelfUpdateInfo(version, exeName, exeUrl, sha, Flag(release, "prerelease"), notes, page,
                Text(release, "tag_name"), Stamp(release), size, flags);
    }

    /// <summary>The setup for this release if an earlier run (or the background check) already fetched it and it still matches.</summary>
    public static async Task<string?> ReadyPathAsync(SelfUpdateInfo info, CancellationToken ct)
    {
        var path = Path.Combine(TempDir, info.InstallerName);
        try
        {
            if (!File.Exists(path)) return null;
            await using var fs = File.OpenRead(path);
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false));
            if (actual.Equals(info.Sha256, StringComparison.OrdinalIgnoreCase)) return path;
        }
        catch (OperationCanceledException) { throw; }
        catch { /* unreadable: fall through and drop it */ }

        try { File.Delete(path); } catch { }
        return null;
    }

    /// <summary>Downloads (resuming any partial file) and verifies the setup. Reuses an already verified one.</summary>
    public static async Task<string> DownloadAsync(SelfUpdateInfo info, IProgress<DownloadProgress> progress, CancellationToken ct)
    {
        if (await ReadyPathAsync(info, ct).ConfigureAwait(false) is { } ready)
        {
            var size = new FileInfo(ready).Length;
            progress.Report(new DownloadProgress(size, size, 0)); // already here: the bar fills at once
            return ready;
        }

        var path = Path.Combine(TempDir, info.InstallerName);
        var actual = await Downloader
            .DownloadAsync(info.InstallerUrl, path, HashAlgorithmName.SHA256, progress, ct).ConfigureAwait(false);

        if (!actual.Equals(info.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            try { File.Delete(path); } catch { }
            throw new InvalidDataException("The Updater download failed its SHA256 check, so it was not installed.");
        }
        return path;
    }

    /// <summary>
    /// The background check's job: have the verified setup on disk before the user ever says yes, so
    /// "Update and restart" only has to run it. Returns false if it couldn't be fetched.
    /// </summary>
    public static async Task<bool> PrefetchAsync(SelfUpdateInfo info, CancellationToken ct)
    {
        try { await DownloadAsync(info, new Progress<DownloadProgress>(), ct).ConfigureAwait(false); return true; }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return false; }
    }

    /// <summary>
    /// Starts the new setup silently (it shows only a small progress window) and asks it to reopen the app when
    /// done. The caller must exit right after, so the installer can replace the program files.
    /// </summary>
    public static void LaunchInstaller(string path) =>
        Process.Start(new ProcessStartInfo(path, "/SILENT /SP- /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /relaunch=1")
        {
            UseShellExecute = true
        });

    /// <summary>
    /// Tidies %TEMP%\VLCUpdater\self, but keeps a verified setup for a few days: the background check may
    /// have just fetched it, and re-downloading it next launch would be a waste.
    /// </summary>
    public static void CleanupStale()
    {
        try
        {
            if (!Directory.Exists(TempDir)) return;
            foreach (var f in new DirectoryInfo(TempDir).GetFiles())
            {
                var age = DateTime.UtcNow - f.LastWriteTimeUtc;
                // A finished setup is reusable for a week; an abandoned .part is useless after an hour.
                if (age <= (f.Extension == ".part" ? TimeSpan.FromHours(1) : TimeSpan.FromDays(7))) continue;
                try { f.Delete(); } catch { }
            }
        }
        catch { /* temp folder: best-effort */ }
    }
}
