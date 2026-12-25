using System.Text.RegularExpressions;

namespace VLCUpdater.Services;

/// <summary>Switches a release can carry. "f" after a tag (#manualf#, #clearf#) adds Force.</summary>
[Flags]
public enum ReleaseFlags { None = 0, Force = 1, Clear = 2, Manual = 4, Security = 8, Quiet = 16, Notes = 32, Recache = 64 }

/// <summary>
/// Reads #force#, #clear#, #manual#, #security#, #quiet#, #notes# and #recache# from release notes. A tag only counts on a line made of tags alone,
/// so a changelog that merely mentions "#force#" in a sentence does nothing. Keep in sync with build.yml.
/// </summary>
public static partial class ReleaseTags
{
    [GeneratedRegex(@"^[ \t]*(?:#(?:force|clear|manual|security|quiet|notes|recache)f?#[ \t]*)+\r?$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex TagLine();

    [GeneratedRegex(@"#(force|clear|manual|security|quiet|notes|recache)(f?)#", RegexOptions.IgnoreCase)]
    private static partial Regex Tag();

    public static ReleaseFlags Parse(string? body)
    {
        var flags = ReleaseFlags.None;
        foreach (Match line in TagLine().Matches(body ?? ""))
            foreach (Match tag in Tag().Matches(line.Value))
            {
                flags |= Enum.Parse<ReleaseFlags>(tag.Groups[1].Value, ignoreCase: true);
                if (tag.Groups[2].Length > 0) flags |= ReleaseFlags.Force;
            }
        return flags;
    }

    public static string Strip(string text) => TagLine().Replace(text, "").Trim();
}

/// <summary>
/// Stops a required update from looping: if its setup ran a moment ago and we are still the old version, the gate
/// waits for the button instead of running it again.
/// </summary>
public static class ForcedInstall
{
    public static bool JustTried(AppState s, Version version, DateTime now) =>
        s.SelfInstallVersion == version.ToString() && s.SelfInstallAt is { } at && now - at < AppConfig.ForcedRetryAfter;

    public static void Record(AppState s, Version version, DateTime now) =>
        (s.SelfInstallVersion, s.SelfInstallAt) = (version.ToString(), now);
}
