using System.Runtime.InteropServices;

namespace VlcUpdater.Services;

/// <summary>The few Win32 calls WinUI has no API for.</summary>
public static class Native
{
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool FlashWindow(IntPtr hwnd, bool invert);
    [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint flags);
}
