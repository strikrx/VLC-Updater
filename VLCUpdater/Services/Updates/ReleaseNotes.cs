namespace VLCUpdater.Services;

/// <summary>
/// Release notes come from CHANGELOG.md (repo root), which every release OVERWRITES with only that version's notes.
/// CI publishes it as the top of the GitHub release body, followed by <see cref="EndMarker"/> and the install table.
/// The app reads matching notes from main first and falls back to the release body or bundled copy.
/// </summary>
public static class ReleaseNotes
{
    /// <summary>CI writes this line between the changelog and the install instructions. Keep in sync with build.yml.</summary>
    public const string EndMarker = "<!-- end-changelog -->";

    /// <summary>Read edits to this version's notes from main, using the supplied copy if unavailable.</summary>
    public static async Task<string> LoadForVersionAsync(Version version, string fallback, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(AppConfig.ChangelogTimeout);
        try
        {
            var text = await Net.GetTextAsync(AppConfig.ChangelogUrl, timeout.Token).ConfigureAwait(false);
            var first = text.TrimStart('\uFEFF', ' ', '\r', '\n').Split('\n', 2)[0].TrimEnd();
            if (first == $"# What's new in {Net.Label(version)}")
                return ReleaseTags.Strip(text.TrimStart('\uFEFF'));
        }
        catch (HttpRequestException) { }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        ct.ThrowIfCancellationRequested();
        return fallback;
    }

    public static Task<string> LoadCurrentAsync(CancellationToken ct) =>
        LoadForVersionAsync(Net.CurrentVersion, LoadBundled(), ct);

    /// <summary>The changelog part of a GitHub release body (everything before the marker; the whole body if there is none).</summary>
    public static string FromReleaseBody(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "";
        var cut = body.IndexOf(EndMarker, StringComparison.Ordinal);
        return ReleaseTags.Strip(cut >= 0 ? body[..cut] : body);
    }

    /// <summary>The CHANGELOG.md that shipped with this copy, or "" if it is missing.</summary>
    public static string LoadBundled()
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "CHANGELOG.md");
            return File.Exists(path) ? ReleaseTags.Strip(File.ReadAllText(path)) : "";
        }
        catch { return ""; }
    }
}
