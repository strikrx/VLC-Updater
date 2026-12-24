namespace VlcUpdater.Services;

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
