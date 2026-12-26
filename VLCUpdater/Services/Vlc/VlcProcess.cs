using System.Diagnostics;

namespace VLCUpdater.Services;

/// <summary>Everything about the running VLC program and its folders. No UI.</summary>
public static class VlcProcess
{
    public static bool IsRunning()
    {
        var procs = Process.GetProcessesByName("vlc");
        var running = procs.Length > 0;
        foreach (var p in procs) p.Dispose();
        return running;
    }

    public static void Launch()
    {
        var exe = VlcLocator.FindVlcExe();
        if (exe is not null) Elevation.OpenAsUser(exe); // never start VLC as administrator
    }

    /// <summary>
    /// Starts VLC with no window and tells it to quit at once. False if it crashes, fails or hangs.
    /// The user's VLC settings are neither read nor written. Never call this as administrator.
    /// </summary>
    public static async Task<bool> StartsCleanlyAsync(string exe, CancellationToken ct)
    {
        var info = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (var arg in new[] { "-I", "dummy", "--ignore-config", "--no-one-instance", "vlc://quit" })
            info.ArgumentList.Add(arg);
        try
        {
            using var p = Process.Start(info)!;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(AppConfig.VlcStartTestSeconds));
            try { await p.WaitForExitAsync(limit.Token); }
            catch (OperationCanceledException)
            {
                p.Kill(entireProcessTree: true);
                ct.ThrowIfCancellationRequested();
                return false;
            }
            return p.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>Opens %APPDATA%\vlc (or %APPDATA% if VLC has no folder yet).</summary>
    public static void OpenConfigFolder()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "vlc");
        if (!Directory.Exists(dir)) dir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        Process.Start(new ProcessStartInfo(Elevation.Explorer, $"\"{dir}\"") { UseShellExecute = true });
    }

    /// <summary>Opens any folder in Explorer. Does nothing if it doesn't exist.</summary>
    public static void OpenFolder(string dir)
    {
        if (!Directory.Exists(dir)) return;
        Process.Start(new ProcessStartInfo(Elevation.Explorer, $"\"{dir}\"") { UseShellExecute = true });
    }

    /// <summary>true if a VLC process has a window on screen (not just a leftover in the background).</summary>
    public static bool HasWindow()
    {
        var found = false;
        ForEach(p => found |= p.MainWindowHandle != IntPtr.Zero);
        return found;
    }

    public static void Kill() => ForEach(p => p.Kill(entireProcessTree: true));

    /// <summary>Waits until VLC has exited or the polls run out. Returns true if it is gone.</summary>
    public static async Task<bool> WaitForExitAsync(int polls, int delayMs, CancellationToken ct)
    {
        for (var i = 0; i < polls && IsRunning(); i++) await Task.Delay(delayMs, ct);
        return !IsRunning();
    }

    private static void ForEach(Action<Process> act)
    {
        foreach (var p in Process.GetProcessesByName("vlc"))
        {
            try { act(p); } catch { }
            p.Dispose();
        }
    }
}

/// <summary>
/// Runs VLC's NSIS setup and decides when it is finished. Setup can stay alive long after VLC is in place, so the
/// process exiting is only one answer: VLC's own folder changing and then going quiet is the other.
/// Other processes are not consulted, because a leftover vlc-cache-gen.exe must not keep an update "installing".
/// </summary>
public static class VlcSetup
{
    private readonly record struct Folder(int Files, long Bytes, DateTime Newest, bool Complete, DateTime? PluginCache);

    /// <summary>
    /// Returns the setup's exit code, or 0 once VLC is in place. <paramref name="silent"/> false shows the wizard
    /// and waits as long as the user needs. Never uninstalls, so %APPDATA%\\vlc is untouched.
    /// <paramref name="owner"/> ties the UAC prompt to our window; <paramref name="started"/> runs once it is approved.
    /// </summary>
    public static async Task<int> RunAsync(
        string installer, string vlcDir, bool silent, IntPtr owner, Action started, CancellationToken ct)
    {
        var info = new ProcessStartInfo(installer, silent ? "/S" : "")
        {
            UseShellExecute = true,
            Verb = "runas", // one UAC prompt; the app itself stays unelevated
            ErrorDialog = true, // required for the owner window to be used
            ErrorDialogParentHandle = owner
        };
        var before = await Task.Run(() => Read(vlcDir), ct);
        var since = DateTime.UtcNow;
        // Off the UI thread: Start doesn't return until the prompt is answered.
        using var setup = await Task.Run(() => Process.Start(info))
                          ?? throw new InvalidOperationException("Couldn't start the installer.");
        started();

        var running = Stopwatch.StartNew();
        var quiet = Stopwatch.StartNew();
        var last = before;
        while (!setup.HasExited)
        {
            await Task.Delay(1000, ct);
            var now = await Task.Run(() => Read(vlcDir), ct);
            if (now != last) (last, quiet) = (now, Stopwatch.StartNew());

            if (now.Complete && now != before)
            {
                // The plugin cache is written last. Without it (cache tool hung) a silent install needs a longer wait.
                if (now.PluginCache >= since && quiet.Elapsed.TotalSeconds >= AppConfig.InstallSettledSeconds) return 0;
                if (silent && quiet.Elapsed.TotalSeconds >= AppConfig.InstallStalledSeconds) return 0;
            }
            if (silent && running.Elapsed.TotalMinutes >= AppConfig.InstallMaxMinutes)
                throw new TimeoutException(Strings.InstallerStuck(AppConfig.InstallMaxMinutes));
        }
        return setup.ExitCode;
    }

    /// <summary>What VLC's folder looks like right now. Complete = the core files exist and nothing is writing them.</summary>
    private static Folder Read(string dir)
    {
        try
        {
            var root = new DirectoryInfo(dir);
            if (!root.Exists) return default;

            int files = 0;
            long bytes = 0;
            var newest = DateTime.MinValue;
            var all = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
            foreach (var f in root.EnumerateFiles("*", all))
            {
                files++;
                bytes += f.Length;
                if (f.LastWriteTimeUtc > newest) newest = f.LastWriteTimeUtc;
            }

            foreach (var core in new[] { "vlc.exe", "libvlc.dll", "libvlccore.dll" })
            {
                // Sharing only "read" fails while the file is still open for writing.
                using var open = new FileStream(Path.Combine(dir, core), FileMode.Open, FileAccess.Read, FileShare.Read);
            }

            var cache = new FileInfo(Path.Combine(dir, "plugins", "plugins.dat"));
            return new Folder(files, bytes, newest, true, cache.Exists ? cache.LastWriteTimeUtc : null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return default; // mid-install: look again in a second
        }
    }
}
