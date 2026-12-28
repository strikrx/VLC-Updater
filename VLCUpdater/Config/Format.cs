using System.Globalization;

namespace VLCUpdater;

/// <summary>Tiny display helpers: dates, sizes, times. No UI and no state.</summary>
public static class Format
{
    public const string Dot = "  \u00B7  ";

    public static bool Use24HourTime { get; set; }
    public static bool ReadableBuildDates { get; set; }
    public static bool LocalBuildDates { get; set; }

    public static string Time(DateTime t) =>
        t.ToString(Use24HourTime ? "HH:mm" : "h:mm tt", CultureInfo.InvariantCulture);

    public static void ApplyPreferences(Services.AppState state)
    {
        Use24HourTime = state.Use24HourTime;
        ReadableBuildDates = state.ReadableBuildDates;
        LocalBuildDates = state.LocalBuildDates;
    }

    /// <summary>Folder names are UTC; shown in local time. "20261021-0426" -> "Oct 20, 2026 · 21:26" at UTC-7 (empty if it isn't a build folder name).</summary>
    public static string Pretty(string? folder) =>
        folder is not null &&
        DateTime.TryParseExact(folder, "yyyyMMdd-HHmm", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var d)
            ? BuildStamp(d)
            : "";

    private static string BuildStamp(DateTime utc)
    {
        var d = ReadableBuildDates && !LocalBuildDates ? utc : utc.ToLocalTime();
        var day = d.ToString(ReadableBuildDates ? "MMMM d, yyyy" : "MMM d, yyyy", CultureInfo.InvariantCulture);
        return $"{day} · {Time(d)}";
    }

    /// <summary>"Today 14:02", "Yesterday 09:10", or "Nov 28, 14:02" for anything older.</summary>
    public static string When(DateTime t)
    {
        var days = (DateTime.Today - t.Date).Days;
        return days switch
        {
            0 => $"Today {Time(t)}",
            1 => $"Yesterday {Time(t)}",
            < 7 => $"{t:dddd} {Time(t)}",
            _ => Stamp(t)
        };
    }

    /// <summary>"Nov 28, 14:02", with the year when it isn't this year (so 2026 and 2027 don't look alike).</summary>
    public static string Stamp(DateTime t) =>
        $"{t.ToString(t.Year == DateTime.Today.Year ? "MMM d" : "MMM d yyyy", CultureInfo.InvariantCulture)}, {Time(t)}";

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
    private sealed record Schedule(TimeOnly Time, DateTime LastDay);
    private static volatile Schedule? _schedule;

    /// <summary>The estimated UTC minute of day, rounded to five minutes for stable task schedules.</summary>
    public static int? ObservedMinutesUtc => _schedule is { } s
        ? (int)s.Time.ToTimeSpan().TotalMinutes : null;

    public static void Restore(int? minutes)
    {
        if (minutes is >= 0 and < 1440)
            _schedule = new(TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(minutes.Value)), DateTime.MinValue);
    }

    /// <summary>Use one publication per UTC day, excluding unusually early or late builds.</summary>
    public static void Observe(IEnumerable<string> folders)
    {
        var dates = folders.Select(f => DateTime.TryParseExact(f, "yyyyMMdd-HHmm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? (DateTime?)d : null)
            .Where(d => d.HasValue && d.Value.Date <= DateTime.UtcNow.Date)
            .Select(d => d!.Value)
            .GroupBy(d => d.Date).OrderByDescending(g => g.Key)
            .Take(AppConfig.NightlySampleDays).Select(g => g.Max()).ToArray();
        if (dates.Length == 0) return;
        // Unwrap around the newest sample so builds near midnight stay close together.
        var anchor = dates[0].TimeOfDay.TotalMinutes;
        var minutes = dates.Select(d =>
        {
            var delta = d.TimeOfDay.TotalMinutes - anchor;
            if (delta > 720) delta -= 1440;
            if (delta < -720) delta += 1440;
            return anchor + delta;
        }).Order().ToArray();
        var median = (minutes[(minutes.Length - 1) / 2] + minutes[minutes.Length / 2]) / 2;
        var typical = minutes.Where(m => Math.Abs(m - median) <= AppConfig.NightlyOutlierMinutes).ToArray();
        var average = typical.Length == 0 ? median : typical.Average();
        var rounded = ((int)Math.Round(average / 5) * 5 % 1440 + 1440) % 1440;
        var time = TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(rounded));
        _schedule = new(time, dates[0].Date);
    }

    public static DateTime ExpectedLocal()
    {
        var now = DateTime.UtcNow;
        var schedule = _schedule;
        var time = schedule?.Time ?? AppConfig.NightlyPublishUtc;
        var day = now.TimeOfDay >= time.ToTimeSpan() || schedule?.LastDay >= now.Date
            ? now.Date.AddDays(1) : now.Date;
        return (day + time.ToTimeSpan()).ToLocalTime();
    }

    public static IEnumerable<TimeOnly> CheckTimesUtc(int? minutes = null)
    {
        var time = minutes is >= 0 and < 1440
            ? TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(minutes.Value))
            : AppConfig.NightlyPublishUtc;
        return AppConfig.BackgroundRetryDelays.Select(delay => time.Add(delay));
    }

    /// <summary>Find the most recent publication retry slot in UTC, including slots across midnight.</summary>
    public static (DateTime Slot, DateTime PublishDay)? RecentSlot(DateTime utcNow, int? minutes)
    {
        var time = minutes is >= 0 and < 1440
            ? TimeSpan.FromMinutes(minutes.Value) : AppConfig.NightlyPublishUtc.ToTimeSpan();
        foreach (var day in new[] { utcNow.Date.AddDays(-1), utcNow.Date })
        foreach (var delay in AppConfig.BackgroundRetryDelays)
        {
            var slot = day + time + delay;
            if (utcNow >= slot && utcNow - slot < AppConfig.BackgroundTriggerWindow)
                return (slot, day);
        }
        return null;
    }

    /// <summary>Expected publication time in the computer's local time zone.</summary>
    public static DateTime PublishLocal(int? minutes)
    {
        var time = minutes is >= 0 and < 1440
            ? TimeSpan.FromMinutes(minutes.Value) : AppConfig.NightlyPublishUtc.ToTimeSpan();
        var now = DateTime.UtcNow;
        var next = now.Date + time;
        if (next < now) next = next.AddDays(1);
        return DateTime.SpecifyKind(next, DateTimeKind.Utc).ToLocalTime();
    }

    /// <summary>Time until the next check: just after a publish, or the user's interval if that is sooner.</summary>
    public static TimeSpan UntilCheck(TimeSpan interval)
    {
        var now = DateTime.UtcNow;
        var time = _schedule?.Time ?? AppConfig.NightlyPublishUtc;
        var publish = new[] { -1, 0, 1 }
            .SelectMany(day => AppConfig.NightlyCheckDelays.Select(delay =>
                now.Date.AddDays(day) + time.ToTimeSpan() + delay))
            .Where(next => next > now).Min() - now;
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
