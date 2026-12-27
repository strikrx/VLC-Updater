using System.Globalization;

namespace VLCUpdater;

/// <summary>Tiny display helpers: dates, sizes, times. No UI and no state.</summary>
public static class Format
{
    public const string Dot = "  \u00B7  ";

    /// <summary>Folder names are UTC; shown in local time. "20261021-0426" -> "Oct 20, 2026 · 21:26" at UTC-7 (empty if it isn't a build folder name).</summary>
    public static string Pretty(string? folder) =>
        folder is not null &&
        DateTime.TryParseExact(folder, "yyyyMMdd-HHmm", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var d)
            ? d.ToLocalTime().ToString("MMM d, yyyy \u00B7 HH:mm", CultureInfo.InvariantCulture)
            : "";

    /// <summary>"Today 14:02", "Yesterday 09:10", or "Nov 28, 14:02" for anything older.</summary>
    public static string When(DateTime t)
    {
        var days = (DateTime.Today - t.Date).Days;
        return days switch
        {
            0 => $"Today {t:HH:mm}",
            1 => $"Yesterday {t:HH:mm}",
            < 7 => $"{t:dddd} {t:HH:mm}",
            _ => Stamp(t)
        };
    }

    /// <summary>"Nov 28, 14:02", with the year when it isn't this year (so 2026 and 2027 don't look alike).</summary>
    public static string Stamp(DateTime t) =>
        t.ToString(t.Year == DateTime.Today.Year ? "MMM d, HH:mm" : "MMM d yyyy, HH:mm", CultureInfo.InvariantCulture);

    /// <summary>"Nov 30, 2026" for a release date.</summary>
    public static string Day(DateTimeOffset t) => t.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.InvariantCulture);

    public static string Bytes(double b) =>
        b >= 1024 * 1024 * 1024 ? $"{b / 1024 / 1024 / 1024:0.0} GB"
        : b >= 1024 * 1024 ? $"{b / 1024 / 1024:0.0} MB"
        : b >= 1024 ? $"{b / 1024:0} KB"
        : $"{b:0} B";

    public static string Eta(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes:00}m"
        : t.TotalMinutes >= 1 ? $"{(int)t.TotalMinutes}m {t.Seconds:00}s"
        : $"{Math.Max(1, (int)t.TotalSeconds)}s";

    /// <summary>Joins the non-empty parts with a middle dot.</summary>
    public static string Join(params string?[] parts) =>
        string.Join(Dot, parts.Where(p => !string.IsNullOrEmpty(p)));
}

/// <summary>Timing around VideoLAN's daily publish.</summary>
public static class Nightly
{
    private static DateTime Next(TimeOnly at, DateTime utcNow)
    {
        var today = utcNow.Date + at.ToTimeSpan();
        return today > utcNow ? today : today.AddDays(1);
    }

    public static DateTime ExpectedLocal() => Next(AppConfig.NightlyPublishUtc, DateTime.UtcNow).ToLocalTime();

    /// <summary>Time until the next check: just after a publish, or the user's interval if that is sooner.</summary>
    public static TimeSpan UntilCheck(TimeSpan interval)
    {
        var now = DateTime.UtcNow;
        var publish = AppConfig.NightlyChecksUtc.Min(t => Next(t, now)) - now;
        return publish < interval ? publish : interval;
    }
}

public static class Season
{
    /// <summary>A greeting from December 31 to January 7, naming the year that is starting. Null otherwise.</summary>
    public static string? NewYear => DateTime.Now switch
    {
        { Month: 12, Day: 31 } d => $"Happy New Year {d.Year + 1}",
        { Month: 1, Day: <= 7 } d => $"Happy New Year {d.Year}",
        _ => null
    };

    public static bool IsSnow => DateTime.Now is { Month: 12, Day: >= 15 } or { Month: 1, Day: 1 };
}

/// <summary>Segoe Fluent Icons glyphs used in code. (XAML uses the same codes inline, e.g. Glyph="&#xE72C;".)</summary>
public static class Icons
{
    public const string Working = "\uE895";   // sync
    public const string Download = "\uE896";  // download
    public const string Good = "\uE930";      // check circle
    public const string Warn = "\uE7BA";      // warning
    public const string Bad = "\uE783";       // error
    public const string Refresh = "\uE72C";
    public const string Check = "\uE73E";     // plain check mark
    public const string Tag = "\uE8EC";       // version / release
}

/// <summary>Which characters of a build name differ from another (both "yyyyMMdd-HHmm"). Pure, no UI.</summary>

public static class BuildDiff
{
    /// <summary>Runs (start, length) of <paramref name="text"/> that differ from <paramref name="other"/> at the same position.</summary>
    public static List<(int Start, int Length)> Changed(string text, string other)
    {
        var runs = new List<(int Start, int Length)>();
        for (var i = 0; i < text.Length; i++)
        {
            if (i < other.Length && text[i] == other[i]) continue;
            if (runs.Count > 0 && runs[^1].Start + runs[^1].Length == i)
                runs[^1] = (runs[^1].Start, runs[^1].Length + 1);
            else
                runs.Add((i, 1));
        }
        return runs;
    }
}
