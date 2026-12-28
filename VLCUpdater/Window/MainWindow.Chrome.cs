using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Microsoft.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using VLCUpdater.Services;
using VLCUpdater.Views;
using Windows.Graphics;
using Path = System.IO.Path;

namespace VLCUpdater;

/// <summary>Window look and size: WinUI title bar, backdrop, icon, start size. Sizes live in AppConfig.</summary>
public sealed partial class MainWindow
{
    private void SetupWindow()
    {
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        if (AppWindowTitleBar.IsCustomizationSupported())
        {
            try
            {
                AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
                AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
            }
            catch { /* older Windows 10: keep the standard caption buttons */ }
        }

        var assets = Path.Combine(AppContext.BaseDirectory, "Assets");
        try { AppWindow.SetIcon(Path.Combine(assets, "app.ico")); } catch { }
        try
        {
            var logo = Path.Combine(assets, "app-logo.png");
            if (File.Exists(logo))
                AppTitleBar.IconSource = new ImageIconSource { ImageSource = new BitmapImage(new Uri(logo)) };
        }
        catch { }

        // Size in DIPs -> pixels (never bigger than the screen), then center on the current display.
        var scale = Native.GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;

        // Maximizable, so Windows 11 snap layouts work.
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.PreferredMinimumWidth = Math.Min((int)(AppConfig.WindowMinWidth * scale), area.Width);
            p.PreferredMinimumHeight = Math.Min((int)(AppConfig.WindowMinHeight * scale), area.Height);
        }

        int w = Math.Min(_state.WindowW ?? (int)(AppConfig.WindowWidth * scale), area.Width);
        int h = Math.Min(_state.WindowH ?? (int)(AppConfig.WindowHeight * scale), area.Height);
        AppWindow.Resize(new SizeInt32(w, h));
        int px = Math.Clamp(_state.WindowX ?? area.X + (area.Width - w) / 2, area.X, area.X + area.Width - w);
        int py = Math.Clamp(_state.WindowY ?? area.Y + (area.Height - h) / 2, area.Y, area.Y + area.Height - h);
        AppWindow.Move(new PointInt32(px, py));
    }

    private void ApplyBackdrop()
    {
        var acrylic = DesktopAcrylicController.IsSupported() &&
                      (_state.Backdrop == "alt" || _state.Backdrop == "default" && _state.DefaultBackdropOpacity < 100);
        if (acrylic)
        {
            var material = SystemBackdrop as ThinAcrylic ?? new ThinAcrylic();
            material.Configure(_state.Backdrop == "alt" ? _state.AltTintOpacity : 0,
                _state.Backdrop == "alt" ? _state.AltLuminosityOpacity : 0);
            if (SystemBackdrop != material) SystemBackdrop = material;
        }
        else
        {
            SystemBackdrop = _state.Backdrop switch
            {
                "mica" when MicaController.IsSupported() => new MicaBackdrop(),
                "micaalt" when MicaController.IsSupported() => new MicaBackdrop { Kind = MicaKind.BaseAlt },
                _ => null
            };
        }

        var solid = IsDark ? Colors.Black : Colors.White;
        if (SystemBackdrop is ThinAcrylic)
        {
            var opacity = _state.Backdrop == "alt" ? 100 - _state.AltBackdropOpacity : _state.DefaultBackdropOpacity;
            var alpha = (byte)Math.Clamp(Math.Round(opacity * 2.55), 0, 255);
            Root.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(alpha, solid.R, solid.G, solid.B));
        }
        else Root.Background = new SolidColorBrush(SystemBackdrop is null ? solid : Colors.Transparent);
    }

    private bool IsDark => Root.ActualTheme == ElementTheme.Default
        ? Microsoft.UI.Xaml.Application.Current.RequestedTheme == ApplicationTheme.Dark
        : Root.ActualTheme == ElementTheme.Dark;

    /// <summary>Acrylic in its thinner, more see-through form. Follows light and dark by itself.</summary>
    private sealed partial class ThinAcrylic : SystemBackdrop
    {
        private DesktopAcrylicController? _c;
        private float _tint, _luminosity;

        public void Configure(double tint, double luminosity)
        {
            _tint = (float)Math.Clamp(tint / 100, 0, 1);
            _luminosity = (float)Math.Clamp(luminosity / 100, 0, 1);
            if (_c is null) return;
            _c.TintOpacity = _tint;
            _c.LuminosityOpacity = _luminosity;
        }

        protected override void OnTargetConnected(Microsoft.UI.Composition.ICompositionSupportsSystemBackdrop target, XamlRoot root)
        {
            base.OnTargetConnected(target, root);
            _c = new() { Kind = DesktopAcrylicKind.Thin };
            _c.TintOpacity = _tint;
            _c.LuminosityOpacity = _luminosity;
            _c.SetSystemBackdropConfiguration(GetDefaultSystemBackdropConfiguration(target, root));
            _c.AddSystemBackdropTarget(target);
        }

        protected override void OnTargetDisconnected(Microsoft.UI.Composition.ICompositionSupportsSystemBackdrop target)
        {
            base.OnTargetDisconnected(target);
            _c?.RemoveSystemBackdropTarget(target);
            _c?.Dispose();
            _c = null;
        }
    }
}

/// <summary>Small comforts: keep the window on top, the check interval, "Reset everything" and "Stop skipping". Wiring is in MainWindow.xaml.cs.</summary>
public sealed partial class MainWindow
{
    /// <summary>No sleep in the middle of a download or install.</summary>
    private void KeepAwake(bool on)
    {
        _awake += on ? 1 : -1; // counted: a download and a VLC install can overlap
        Native.SetThreadExecutionState(_awake > 0 ? 0x80000001u : 0x80000000u);
    }

    private int _awake;

    /// <summary>A long job finished while you were elsewhere: flash the taskbar button.</summary>
    private void FlashIfAway(DateTime started)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        if (DateTime.Now - started > TimeSpan.FromSeconds(5) && Native.GetForegroundWindow() != hwnd) Native.FlashWindow(hwnd, true);
    }

    private void RestoreTab()
    {
        if (_state.LastTab > 0 && _state.LastTab < 3) Nav.SelectedItem = NavItems[_state.LastTab]; // the yt-dlp tab is restored once it is shown
    }

    private void SaveWindow()
    {
        _state.LastTab = NavIndex();
        _state.DownloadOptions = YtDlpPage.Options;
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
        _autoCheckTimer.Interval = Nightly.UntilCheck(TimeSpan.FromHours(_state.AutoCheckHours));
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

/// <summary>Activity log, one-at-a-time dialogs and build number highlighting.</summary>
public sealed partial class MainWindow
{
    private void OnStatusSettled(object? sender, StatusSettled s) =>
        Builds.SetActivity(ActivityLog.Add(s.Title, s.Detail));

    private void OnActivityClearRequested(object? sender, EventArgs e) =>
        Builds.SetActivity(ActivityLog.Clear());

    private readonly SemaphoreSlim _dialogGate = new(1, 1);

    private async Task<ContentDialogResult> ShowDialogAsync(ContentDialog dialog)
    {
        await _dialogGate.WaitAsync(_cts.Token);
        try { return await dialog.ShowAsync(); }
        finally { _dialogGate.Release(); }
    }

    private (string From, string To)? _justUpdated;

    private void RefreshHighlight()
    {
        Tiles.ClearHighlight();
        if (!_state.HighlightChanges) return;

        if (_justUpdated is { } done && _state.InstalledBuild == done.To)
            Tiles.ShowUpdated(done.From, done.To);
        else if (_state.InstalledBuild is { } have && _latest is { } latest &&
                 string.CompareOrdinal(have, latest.Folder) < 0)
            Tiles.ShowPending(have, latest.Folder);
    }
}
