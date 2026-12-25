using System.Diagnostics;

namespace VlcUpdater.Services;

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
