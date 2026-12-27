using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Windows.ApplicationModel.DataTransfer;

namespace VLCUpdater.Services;

/// <summary>The few Win32 calls WinUI has no API for.</summary>
public static class Native
{
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool FlashWindow(IntPtr hwnd, bool invert);
    [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint flags);
}

/// <summary>The one way to copy text. False when another program is holding the clipboard.</summary>
public static class ClipboardText
{
    public static bool TrySet(string text)
    {
        try
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
        }
        catch { return false; }
        try { Clipboard.Flush(); } // keeps the text after the app closes
        catch { /* still copied while the app is open */ }
        return true;
    }
}

/// <summary>Is the updater running as administrator, and how to start things WITHOUT those rights. No UI.</summary>

public static class Elevation
{
    public static bool IsElevated { get; } = Read();

    private static bool Read()
    {
        try
        {
            using var id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    /// <summary>Windows programs are started by full path, so a same-named file beside the app is never picked up.</summary>
    public static string Explorer => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
    public static string System32(string exe) => Path.Combine(Environment.SystemDirectory, exe);

    /// <summary>
    /// Opens a program, folder or web page as the normal user. An elevated updater hands it to Explorer, so VLC and the
    /// browser don't run as administrator (which also breaks drag and drop).
    /// </summary>
    public static void OpenAsUser(string target) =>
        Process.Start(IsElevated
            ? new ProcessStartInfo(Explorer, $"\"{target}\"")
            : new ProcessStartInfo(target) { UseShellExecute = true });
}

/// <summary>
/// Portable mode. A copy is portable when a file named "portable.flag" sits next to the exe (the portable .zip ships
/// with one). Portable = everything it saves lives in a "Data" folder beside the exe, so you can run it from a USB
/// stick or a synced folder and delete the folder to remove every trace. A portable copy never installs itself over
/// anything and never creates the scheduled task; it tells you when a new version exists and links to the download.
/// </summary>
public static class Portable
{
    public const string MarkerFile = "portable.flag";

    public static bool IsPortable { get; } = File.Exists(Path.Combine(AppContext.BaseDirectory, MarkerFile));

    /// <summary>Where a portable copy keeps state.json and the installer cache.</summary>
    public static string DataDir => Path.Combine(AppContext.BaseDirectory, "Data");
}
