using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using VlcUpdater.Services;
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
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.Dark; // the app is always dark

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
        SystemBackdrop = _state.Backdrop switch
        {
            "mica" => new MicaBackdrop(),
            "acrylic" => new DesktopAcrylicBackdrop(),
            _ => null
        };
        Root.Background = SystemBackdrop is null
            ? (Brush)Microsoft.UI.Xaml.Application.Current.Resources["VnuWindowBackgroundBrush"]
            : new SolidColorBrush(Colors.Transparent);
    }
}
