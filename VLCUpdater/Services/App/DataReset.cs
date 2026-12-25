using Microsoft.Windows.AppLifecycle;

namespace VLCUpdater.Services;

/// <summary>
/// #clear# and "Reset everything": wipes everything the updater saved (state, activity, cached installers, background task) once the
/// app has restarted. VLC and %APPDATA%\vlc are never touched.
/// </summary>
public static class DataReset
{
    public static bool Happened { get; private set; }

    /// <summary>The version the saved data was last known to be good for.</summary>
    public static Version DataVersion(AppState s) =>
        Version.TryParse(s.DataVersion ?? s.LastSeenVersion, out var v) ? Net.Normalize(v) : Net.CurrentVersion;

    public static bool IsDue(AppState s) =>
        Version.TryParse(s.ResetAtVersion, out var at) && Net.CurrentVersion >= Net.Normalize(at);

    /// <summary>Call at start-up, before anything holds the state. Runs a reset that is due.</summary>
    public static void RunIfDue()
    {
        var state = StateStore.Load();
        if (IsDue(state))
        {
            Wipe(state.LastSeenVersion);
            return;
        }
        if (state.DataVersion is null)
        {
            state.DataVersion = DataVersion(state).ToString();
            StateStore.Save(state);
        }
    }

    /// <summary>Records that a reset is due and restarts. Returns only if Windows refused to restart.</summary>
    public static void ScheduleAndRestart(AppState state)
    {
        state.ResetAtVersion = Net.CurrentVersion.ToString();
        StateStore.Save(state);
        AppInstance.Restart("");
    }

    private static void Wipe(string? lastSeen)
    {
        if (!Portable.IsPortable)
            try { BackgroundCheck.Disable(); Toast.Unregister(); } catch { }

        foreach (var dir in new[] { StateStore.Dir, Path.Combine(Path.GetTempPath(), "VLCUpdater") })
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var entry in new DirectoryInfo(dir).GetFileSystemInfos())
                try { if (entry is DirectoryInfo d) d.Delete(true); else entry.Delete(); } catch { }
        }

        var version = Net.CurrentVersion.ToString();
        StateStore.Save(new AppState { DataVersion = version, LastSeenVersion = lastSeen, SetupDone = true });
        Happened = true;
    }
}
