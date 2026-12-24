using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VlcUpdater.Services;
using VlcUpdater.Views;

namespace VlcUpdater;

/// <summary>Small comforts: keep the window on top, the check interval, "Reset everything" and "Stop skipping". Wiring is in MainWindow.xaml.cs.</summary>
public sealed partial class MainWindow
{
    /// <summary>No sleep in the middle of a download or install.</summary>
    private static void KeepAwake(bool on) => Native.SetThreadExecutionState(on ? 0x80000001u : 0x80000000u);

    /// <summary>A long job finished while you were elsewhere: flash the taskbar button.</summary>
    private void FlashIfAway(DateTime started)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        if (DateTime.Now - started > TimeSpan.FromSeconds(5) && Native.GetForegroundWindow() != hwnd) Native.FlashWindow(hwnd, true);
    }

    private void RestoreTab()
    {
        if (_state.LastTab > 0 && _state.LastTab < NavItems.Length) Nav.SelectedItem = NavItems[_state.LastTab];
    }

    private void SaveWindow()
    {
        _state.LastTab = NavIndex();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
        {
            (_state.WindowX, _state.WindowY) = (AppWindow.Position.X, AppWindow.Position.Y);
            (_state.WindowW, _state.WindowH) = (AppWindow.Size.Width, AppWindow.Size.Height);
        }
        StateStore.Save(_state);
    }

    private void ApplyAlwaysOnTop()
    {
        if (AppWindow.Presenter is OverlappedPresenter p) p.IsAlwaysOnTop = _state.AlwaysOnTop;
    }

    private void ApplyCheckInterval()
    {
        _autoCheckTimer.Stop();
        _autoCheckTimer.Interval = TimeSpan.FromHours(_state.AutoCheckHours);
        _autoCheckTimer.Start();
    }

    /// <summary>
    /// Wipes everything after asking, exactly like a #clear# release: schedules the reset and restarts, so nothing
    /// is holding the files (see Services/App/DataReset.cs).
    /// </summary>
    private async Task ResetSettingsAsync()
    {
        if (_busy) return;
        var ask = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = Strings.ResetTitle,
            Content = Strings.ResetBody,
            PrimaryButtonText = Strings.ResetConfirm,
            CloseButtonText = Strings.Cancel,
            DefaultButton = ContentDialogButton.Close
        };
        if (await ShowDialogAsync(ask) != ContentDialogResult.Primary) return;

        await _ytDlpTask; // don't restart in the middle of a yt-dlp update
        DataReset.ScheduleAndRestart(_state); // returns only if Windows refused
        Status.Set(Strings.ResetPending, Strings.ResetPendingDetail, Phase.Warn);
    }

    /// <summary>"Stop skipping": the skipped build can be offered again, so look again right away.</summary>
    private async Task ClearSkipAsync()
    {
        if (_busy || _state.SkippedBuild is not { } folder) return;
        _state.SkippedBuild = null;
        StateStore.Save(_state);
        Builds.SetSkipped(null);
        await RunGuardedAsync(CheckFlowAsync);
        if (_pending is null) Status.Set(Strings.SkipCleared, Strings.SkipClearedDetail(folder), Phase.Good);
    }
}
