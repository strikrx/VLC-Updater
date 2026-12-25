using System.Text.Json;

namespace VLCUpdater.Services;

/// <summary>
/// At most <see cref="AppConfig.GitHubPerHour"/> GitHub API requests in any hour, counted across the window and the
/// background check (github.json). An update check or a yt-dlp run counts as one.
/// </summary>
public static class GitHubBudget
{
    private static readonly object Gate = new();
    private static string FilePath => Path.Combine(StateStore.Dir, "github.json");

    /// <summary>Takes one request. False = none left; <paramref name="retryAt"/> is when the next one frees up.</summary>
    public static bool TryTake(out DateTimeOffset retryAt)
    {
        lock (Gate)
        {
            var now = DateTimeOffset.Now;
            var used = Load().Where(t => t > now.AddHours(-1) && t <= now).Order().ToList();
            if (used.Count >= AppConfig.GitHubPerHour)
            {
                retryAt = used[used.Count - AppConfig.GitHubPerHour].AddHours(1);
                return false;
            }
            used.Add(now);
            try
            {
                Directory.CreateDirectory(StateStore.Dir);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(used));
            }
            catch { /* can't save: GitHub still enforces its own limit */ }
            retryAt = now;
            return true;
        }
    }

    private static List<DateTimeOffset> Load()
    {
        try { return JsonSerializer.Deserialize<List<DateTimeOffset>>(File.ReadAllText(FilePath)) ?? []; }
        catch { return []; }
    }
}
