using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using VLCUpdater.Services;
using Windows.System;

namespace VLCUpdater;

/// <summary>Keyboard shortcuts, and a catch-up check when you come back to a window that has gone stale.</summary>
public sealed partial class MainWindow
{
    private void WireShortcuts()
    {
        Root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        Shortcut(VirtualKey.F5, VirtualKeyModifiers.None, CheckNow);
        Shortcut(VirtualKey.L, VirtualKeyModifiers.Control, () =>
        {
            if (!_busy && VlcLocator.FindVlcExe() is not null) VlcProcess.Launch();
        });
        Shortcut(VirtualKey.O, VirtualKeyModifiers.Control, () => VlcProcess.OpenConfigFolder());
    }

    private void Shortcut(VirtualKey key, VirtualKeyModifiers modifiers, Action run)
    {
        var accelerator = new KeyboardAccelerator { Key = key, Modifiers = modifiers };
        accelerator.Invoked += (_, e) => { e.Handled = true; run(); };
        Root.KeyboardAccelerators.Add(accelerator);
    }

    /// <summary>Timers lag after sleep, so check on return if the last check is older than the chosen interval.</summary>
    private void WireCatchUp() => Activated += (_, e) =>
    {
        if (e.WindowActivationState == WindowActivationState.Deactivated) return;
        if (_state.LastChecked is { } last && DateTime.Now - last > TimeSpan.FromHours(_state.AutoCheckHours)) CheckNow();
    };

    private async void CheckNow()
    {
        if (!_started || _busy || Gate.Visibility == Visibility.Visible) return;
        _retryTimer?.Stop();
        await RunGuardedAsync(CheckFlowAsync);
    }
}
