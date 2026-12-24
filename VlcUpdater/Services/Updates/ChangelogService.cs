using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VlcUpdater.Services;

public sealed record CommitInfo(string ShortId, string Title, string Author, DateTime? Date, string Url);

/// <summary>Which two nightlies to compare. Hashes are optional; without them we fall back to commit dates.</summary>
/// <param name="Pending">true = an update is waiting (installed -> latest); false = looking back at the last update.</param>
public sealed record ChangeRange(string FromFolder, string? FromHash, string ToFolder, string? ToHash, string Label, bool Pending = false);

public sealed record Changelog(
    IReadOnlyList<CommitInfo> Commits, int Total, string CompareUrl, bool Approximate);

/// <summary>Reads VLC's commit history from code.videolan.org (public GitLab API, no login needed).</summary>
public static class ChangelogService
{
    private const string Api = AppConfig.GitLabApi;
    private const string Web = AppConfig.GitLabWeb;
    private const int MaxShown = AppConfig.ChangelogMaxShown;

    public static async Task<Changelog> GetAsync(ChangeRange r, CancellationToken ct)
    {
        // Exact: every commit in the new build that isn't in the old one.
        if (!string.IsNullOrEmpty(r.FromHash) && !string.IsNullOrEmpty(r.ToHash))
        {
            try
            {
                var json = await Net.Http.GetStringAsync(
                    $"{Api}/compare?from={r.FromHash}&to={r.ToHash}", ct).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(json);
                var all = ParseCommits(doc.RootElement.GetProperty("commits"));
                return Build(all, $"{Web}/-/compare/{r.FromHash}...{r.ToHash}", approximate: false);
            }
            catch (HttpRequestException) { /* hash unknown to GitLab, etc: fall through to dates */ }
            catch (JsonException) { }
            catch (KeyNotFoundException) { }
        }

        // Approximate: commits on master between the two build timestamps.
        var from = ParseFolder(r.FromFolder);
        var to = ParseFolder(r.ToFolder);
        if (from is null || to is null || to <= from)
            return new Changelog([], 0, $"{Web}/-/commits/master", Approximate: true);

        var url = $"{Api}/commits?ref_name=master&per_page=100" +
                  $"&since={Uri.EscapeDataString(from.Value.ToString("o"))}" +
                  $"&until={Uri.EscapeDataString(to.Value.ToString("o"))}";
        var body = await Net.Http.GetStringAsync(url, ct).ConfigureAwait(false);
        using var d2 = JsonDocument.Parse(body);
        return Build(ParseCommits(d2.RootElement), $"{Web}/-/commits/master", approximate: true);
    }

    private static Changelog Build(List<CommitInfo> all, string compareUrl, bool approximate)
    {
        var ordered = all.OrderByDescending(c => c.Date ?? DateTime.MinValue).ToList();
        return new Changelog(ordered.Take(MaxShown).ToList(), ordered.Count, compareUrl, approximate);
    }

    private static List<CommitInfo> ParseCommits(JsonElement array)
    {
        var list = new List<CommitInfo>();
        foreach (var c in array.EnumerateArray())
        {
            string Str(string name) =>
                c.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

            DateTime? date = DateTimeOffset.TryParse(Str("committed_date"), CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var dto) ? dto.LocalDateTime : null;

            list.Add(new CommitInfo(Str("short_id"), Str("title"), Str("author_name"), date, Str("web_url")));
        }
        return list;
    }

    /// <summary>Nightly folder names are build times in UTC: 20261021-0426.</summary>
    private static DateTime? ParseFolder(string folder) =>
        DateTime.TryParseExact(folder, "yyyyMMdd-HHmm", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var d) ? d : null;
}

/// <summary>
/// The Changes tab's filter: free-text search plus "hide merges and translations". Pure logic, no UI.
/// "Noise" is a best-effort guess from the commit title and author, so it can miss one or hide an odd one;
/// it is off by default and never changes the "commits behind" count. Adjust the patterns here.
/// </summary>
public static class CommitFilter
{
    private static readonly Regex TranslationTitle = new(
        @"^(update|add|fix)\b.*\btranslations?\b|^(po|l10n|i18n)\b\s*[:/\-]",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly string[] TranslationAuthors = ["weblate", "transifex", "translation"];

    public static bool IsMerge(CommitInfo c) => c.Title.StartsWith("Merge ", StringComparison.OrdinalIgnoreCase);

    public static bool IsTranslation(CommitInfo c) =>
        TranslationTitle.IsMatch(c.Title) ||
        TranslationAuthors.Any(a => c.Author.Contains(a, StringComparison.OrdinalIgnoreCase));

    public static bool IsNoise(CommitInfo c) => IsMerge(c) || IsTranslation(c);

    /// <summary>Every word typed must appear somewhere in the title, author or short id (any case).</summary>
    public static bool Matches(CommitInfo c, string? text, bool hideNoise)
    {
        if (hideNoise && IsNoise(c)) return false;
        if (string.IsNullOrWhiteSpace(text)) return true;

        var haystack = $"{c.Title} {c.Author} {c.ShortId}";
        return text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                   .All(word => haystack.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsActive(string? text, bool hideNoise) => hideNoise || !string.IsNullOrWhiteSpace(text);
}

/// <summary>
/// Groups the Changes tab's commits by area. VLC commit titles start with the area they touch ("qt: fix crash" gives
/// "qt"); a title without such a prefix goes under "Other". Pure logic, no UI. Adjust the pattern here.
/// </summary>
public static class CommitGroups
{
    private static readonly Regex AreaPrefix = new(@"^([A-Za-z0-9_./+\-]{1,24}):", RegexOptions.Compiled);

    /// <summary>The lower-case area of a commit, or "" when its title has none.</summary>
    public static string AreaOf(CommitInfo c) =>
        AreaPrefix.Match(c.Title) is { Success: true } m ? m.Groups[1].Value.ToLowerInvariant() : "";

    /// <summary>Biggest area first, "Other" last. Commits keep their order (newest first) inside each area.</summary>
    public static List<(string Area, List<CommitInfo> Commits)> Group(IEnumerable<CommitInfo> commits) =>
        commits.GroupBy(AreaOf)
            .Select(g => (Area: g.Key, Commits: g.ToList()))
            .OrderBy(g => g.Area.Length == 0)
            .ThenByDescending(g => g.Commits.Count)
            .ThenBy(g => g.Area, StringComparer.Ordinal)
            .ToList();
}
