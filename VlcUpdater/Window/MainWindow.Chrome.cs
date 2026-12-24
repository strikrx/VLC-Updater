using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Microsoft.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using VlcUpdater.Services;
using VlcUpdater.Views;
using Windows.Graphics;
using Path = System.IO.Path;

namespace VlcUpdater;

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
                AppWindow.TitleBar.PreferredTheme = TitleBarTheme.Dark; // the app is always dark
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
        // Mica needs Windows 11. Where the chosen material isn't available, stay solid black (never see-through).
        SystemBackdrop = _state.Backdrop switch
        {
            "mica" when MicaController.IsSupported() => new MicaBackdrop(),
            "micaalt" when MicaController.IsSupported() => new MicaBackdrop { Kind = MicaKind.BaseAlt },
            "acrylic" when DesktopAcrylicController.IsSupported() => new DesktopAcrylicBackdrop(),
            _ => null
        };
        Root.Background = SystemBackdrop is null
            ? (Brush)Microsoft.UI.Xaml.Application.Current.Resources["VnuWindowBackgroundBrush"]
            : new SolidColorBrush(Colors.Transparent);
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

/// <summary>The seasonal touch.</summary>
public sealed partial class MainWindow
{
    private static bool IsSnowSeason => DateTime.Now is { Month: 12, Day: >= 15 } or { Month: 1, Day: 1 };

    /// <summary>Light snow, December 15 to January 1. Never takes clicks; off when Windows animations are off.</summary>
    private void StartSnow()
    {
        if (!IsSnowSeason || !new Windows.UI.ViewManagement.UISettings().AnimationsEnabled) return;
        var sky = new Canvas { IsHitTestVisible = false };
        Grid.SetRowSpan(sky, 2);
        Root.Children.Add(sky);
        for (var i = 0; i < 36; i++)
        {
            var size = 2 + Random.Shared.NextDouble() * 3;
            var x = Random.Shared.NextDouble();
            var move = new TranslateTransform();
            var flake = new Ellipse
            {
                Width = size, Height = size, Opacity = 0.2 + Random.Shared.NextDouble() * 0.35,
                Fill = new SolidColorBrush(Colors.White), RenderTransform = move
            };
            Canvas.SetTop(flake, -10);
            sky.Children.Add(flake);
            sky.SizeChanged += (_, e) => Canvas.SetLeft(flake, x * e.NewSize.Width);
            var fall = new DoubleAnimation
            {
                From = 0, To = 1400, RepeatBehavior = RepeatBehavior.Forever,
                Duration = TimeSpan.FromSeconds(16 + Random.Shared.NextDouble() * 14),
                BeginTime = TimeSpan.FromSeconds(Random.Shared.NextDouble() * 18)
            };
            Storyboard.SetTarget(fall, move);
            Storyboard.SetTargetProperty(fall, "Y");
            var story = new Storyboard();
            story.Children.Add(fall);
            story.Begin();
        }
    }
}
