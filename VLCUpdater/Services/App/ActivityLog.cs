using System.Text.Json;

namespace VLCUpdater.Services;

/// <summary>One line of the activity log: when a status line settled, and what it said.</summary>
public sealed class ActivityEntry
{
    public DateTime When { get; set; }
    public string Title { get; set; } = "";
    public string? Detail { get; set; }
}

/// <summary>
/// The activity log: the last few settled status lines (up to date, installed, a problem), newest first, in
/// activity.json next to state.json. It keeps problems visible after the window was closed. Shown in the Builds tab
/// (Views/Builds/BuildsPanel.xaml.cs). Lines come from MainWindow.Chrome.cs; the list size is AppConfig.ActivityKeep.
/// </summary>
public static class ActivityLog
{
    private static readonly string FilePath = Path.Combine(StateStore.Dir, "activity.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static List<ActivityEntry> Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<List<ActivityEntry>>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { /* corrupt file -> start again */ }
        return new();
    }

    /// <summary>Adds an entry on top and returns the whole log. Repeating the newest line only moves its time on.</summary>
    public static List<ActivityEntry> Add(string title, string? detail)
    {
        var list = Load();
        if (list.Count > 0 && list[0].Title == title && list[0].Detail == detail)
            list[0].When = DateTime.Now;
        else
            list.Insert(0, new ActivityEntry { When = DateTime.Now, Title = title, Detail = detail });

        if (list.Count > AppConfig.ActivityKeep)
            list.RemoveRange(AppConfig.ActivityKeep, list.Count - AppConfig.ActivityKeep);

        Save(list);
        return list;
    }

    /// <summary>Empties the log (the "Clear activity" link) and returns the empty list.</summary>
    public static List<ActivityEntry> Clear()
    {
        var empty = new List<ActivityEntry>();
        Save(empty);
        return empty;
    }

    private static void Save(List<ActivityEntry> list)
    {
        try
        {
            Directory.CreateDirectory(StateStore.Dir);
            // Write-then-swap, like state.json, so a crash mid-write can't leave a half-written file.
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(list, Json));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch { /* non-fatal */ }
    }
}

/// <summary>crash.log next to state.json: errors with where they happened. One older file is kept.</summary>
public static class CrashLog
{
    private static string FilePath => Path.Combine(StateStore.Dir, "crash.log");

    public static void Write(Exception? ex)
    {
        if (ex is null) return;
        try
        {
            Directory.CreateDirectory(StateStore.Dir);
            if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 64 * 1024)
                File.Move(FilePath, FilePath + ".old", overwrite: true);

            var text = new System.Text.StringBuilder();
            text.AppendLine($"{DateTime.Now:yyyy-MM-dd HH:mm} v{Net.Label(Net.CurrentVersion)} {ex.GetType().Name}: {ex.Message.ReplaceLineEndings(" ")}");
            if (ex.InnerException is { } inner)
                text.AppendLine($"    caused by {inner.GetType().Name}: {inner.Message.ReplaceLineEndings(" ")}");
            foreach (var line in (ex.StackTrace ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(6))
                text.AppendLine("    " + line.Trim());
            File.AppendAllText(FilePath, text.ToString());
        }
        catch { /* logging must never throw */ }
    }

    public static IEnumerable<string> Tail(int lines)
    {
        try { return File.Exists(FilePath) ? File.ReadLines(FilePath).TakeLast(lines).ToList() : []; }
        catch { return []; }
    }
}

/// <summary>
/// The "Copy diagnostics" report. No download links or yt-dlp activity; the user folder and web addresses are masked.
/// </summary>
public static partial class Diagnostics
{
    [System.Text.RegularExpressions.GeneratedRegex(@"(?<=://)[^\s/]*@|(?<=://[^\s/?#]+)[/?#][^\s]*")]
    private static partial System.Text.RegularExpressions.Regex UrlDetail();

    public static string Build(AppState s)
    {
        List<string> lines =
        [
            $"VLC Updater {Net.Label(Net.CurrentVersion)} ({(Portable.IsPortable ? "portable" : SelfUpdater.IsInstalledCopy() ? "installed" : "unpacked")})",
            $"Windows {Environment.OSVersion.Version}, {ArchInfo.ProcessArch.Label()}",
            $"Administrator: {Elevation.IsElevated}",
            $"VLC build: {s.InstalledBuild ?? "unknown"} {s.InstalledArch}; previous: {s.PreviousBuild ?? "none"}; skipped: {s.SkippedBuild ?? "none"}",
            $"Auto update: {s.AutoUpdate}; broken-build protection: {s.BrokenBuildProtection}; background: {s.BackgroundCheck}; keep installers: {s.CacheInstallers}",
            "",
            "Recent activity:",
            .. ActivityLog.Load().Where(e => e.Title != "yt-dlp").Take(20).Select(Strings.ActivityLine),
            "",
            "Recent errors:",
            .. CrashLog.Tail(60)
        ];
        var report = string.Join(Environment.NewLine, lines);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length > 0) report = report.Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        return UrlDetail().Replace(report, "");
    }
}
