/// The project website (docs, FAQ) in an in-app web view. Only that site loads here; other links open in the browser.
using Microsoft.UI.Xaml;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using VLCUpdater.Services;

namespace VLCUpdater.Views;

public sealed class SiteWindow : Window
{
    private static SiteWindow? _open;
    private readonly WebView2 _web = new() { DefaultBackgroundColor = Microsoft.UI.Colors.Black };

    // Thin dark scrollbar, injected so it applies whatever version of the site is deployed.
    private const string ScrollbarScript =
        "addEventListener('DOMContentLoaded',()=>{const s=document.createElement('style');" +
        "s.textContent=':root{scrollbar-color:#3a3a3a #000;scrollbar-width:thin}';document.head.append(s)})";

    public static void Open(string path)
    {
        var url = new Uri(AppConfig.SiteUrl + path);
        if (_open is null) _open = new SiteWindow();
        _open.Activate();
        _ = _open.GoAsync(url);
    }

    public static void CloseOpen() => _open?.Close();

    private SiteWindow()
    {
        Title = AppConfig.AppName + " · Help";
        try { AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico")); } catch { }
        var scale = Native.GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new((int)(AppConfig.WindowWidth * scale), (int)(AppConfig.WindowHeight * scale)));

        var external = new HyperlinkButton { Content = "Open in browser", VerticalAlignment = VerticalAlignment.Center };
        external.Click += (_, _) => Elevation.OpenAsUser(_web.Source?.AbsoluteUri ?? AppConfig.SiteUrl);
        // Our own title bar, so the window is one black surface with the page.
        var bar = new TitleBar { Title = AppConfig.AppName, Subtitle = "Help", RightHeader = external };
        try
        {
            var logo = Path.Combine(AppContext.BaseDirectory, "Assets", "app-logo.png");
            if (File.Exists(logo)) bar.IconSource = new ImageIconSource { ImageSource = new BitmapImage(new Uri(logo)) };
        }
        catch { }
        var root = new Grid { RequestedTheme = ElementTheme.Dark, Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Black) };
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        root.RowDefinitions.Add(new());
        Grid.SetRow(_web, 1);
        root.Children.Add(bar);
        root.Children.Add(_web);
        Content = root;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(bar);
        if (AppWindowTitleBar.IsCustomizationSupported())
        {
            try
            {
                AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
                AppWindow.TitleBar.PreferredTheme = TitleBarTheme.Dark;
            }
            catch { /* older Windows 10: keep the standard caption buttons */ }
        }
        Closed += (_, _) => { _open = null; _web.Close(); };
    }

    private async Task GoAsync(Uri url)
    {
        try
        {
            if (_web.CoreWebView2 is null)
            {
                // Keep browser data with the app's own data, so reset and uninstall remove it.
                Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", Path.Combine(StateStore.Dir, "webview"));
                await _web.EnsureCoreWebView2Async();
                var core = _web.CoreWebView2!;
                core.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Dark;
                await core.AddScriptToExecuteOnDocumentCreatedAsync(ScrollbarScript);
                core.NavigationStarting += (_, e) => e.Cancel = !StayOrHandOff(e.Uri);
                core.NewWindowRequested += (_, e) =>
                {
                    e.Handled = true;
                    if (StayOrHandOff(e.Uri)) _web.Source = new Uri(e.Uri);
                };
            }
            _web.Source = url;
        }
        catch
        {
            // No WebView2 runtime (or the window was closed while starting): use the normal browser.
            if (_open != this) return;
            Close();
            try { Elevation.OpenAsUser(url.AbsoluteUri); } catch { }
        }
    }

    /// <summary>True for our own site. Other https links go to the browser; anything else is dropped.</summary>
    private static bool StayOrHandOff(string target)
    {
        if (!Uri.TryCreate(target, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return false;
        if (u.Host == new Uri(AppConfig.SiteUrl).Host) return true;
        try { Elevation.OpenAsUser(u.AbsoluteUri); } catch { }
        return false;
    }
}
