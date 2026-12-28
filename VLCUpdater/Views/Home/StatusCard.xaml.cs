using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml;
using Windows.Foundation;
using Windows.UI;

namespace VLCUpdater.Views;

/// <summary>Headline + detail + progress. MainWindow only ever calls these methods; it never touches the controls.</summary>
public sealed partial class StatusCard : UserControl
{
    private Phase _phase = Phase.Working;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(30) };
    private TextBlock? _nextNightly;

    public event EventHandler? CancelClicked;
    public event EventHandler? LaunchInstallerClicked;
    public event EventHandler? ShowInstallerClicked;

    /// <summary>A status line that is not progress (up to date, installed, a problem). The activity log listens to it.</summary>
    public event EventHandler<StatusSettled>? Settled;

    public StatusCard() => InitializeComponent();

    /// <summary>Sets headline, detail line and the icon/color for the phase.</summary>
    public void Set(string title, string? detail, Phase phase, bool vlcCurrent = false)
    {
        var announce = title != _title;
        (_title, _detail, _vlcCurrent) = (title, detail, vlcCurrent);
        _phase = phase;
        TitleText.Text = title;
        SetDetail(detail);
        StatusIcon.Glyph = phase switch
        {
            Phase.Working => Icons.Working,
            Phase.Download => Icons.Download,
            Phase.Good => Icons.Good,
            Phase.Warn => Icons.Warn,
            _ => Icons.Bad
        };
        ApplyPhaseBrushes();
        Combine();
        // Screen readers hear a new headline without moving focus.
        if (announce) FrameworkElementAutomationPeer.FromElement(TitleText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        if (phase is not (Phase.Working or Phase.Download)) Settled?.Invoke(this, new StatusSettled(title, detail, phase));
    }

    private string _title = "";
    private string? _detail, _ytDlp;
    private bool _vlcCurrent;

    /// <summary>"yt-dlp x.y" once it is known to be current, else null. Merged into an up-to-date VLC headline.</summary>
    public void SetYtDlp(string? note)
    {
        _ytDlp = note;
        if (!_vlcCurrent) return;
        TitleText.Text = _title;
        SetDetail(_detail);
        Combine();
    }

    private void Combine()
    {
        if (!_vlcCurrent || _ytDlp is null) return;
        TitleText.Text = Strings.BothUpToDate;
        SetDetail(Format.Join(_detail, _ytDlp));
    }

    public void RefreshTheme() => ApplyPhaseBrushes();

    private void ApplyPhaseBrushes()
    {
        var phaseBrush = (Brush)Application.Current.Resources[$"VnuPhase{_phase}Brush"];
        var tintBrush = (Brush)Application.Current.Resources[$"VnuPhase{_phase}TintBrush"];

        StatusIcon.Foreground = phaseBrush;
        IconBadge.Background = tintBrush;
        IconHalo.Background = tintBrush;
        Bar.Foreground = (Brush)Application.Current.Resources["VnuBrandBrush"];

        // Soft diagonal wash in the phase color: strongest top-left, gone by three quarters of the way across.
        if (phaseBrush is SolidColorBrush phase)
        {
            var c = phase.Color;
            Edge.BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, c.R, c.G, c.B));
            Wash.Background = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(0x3C, c.R, c.G, c.B), Offset = 0 },
                    new GradientStop { Color = Color.FromArgb(0x00, c.R, c.G, c.B), Offset = 0.78 }
                }
            };
        }
    }

    public void SetTitle(string title) => TitleText.Text = title;

    public void SetDetail(string? detail)
    {
        var text = detail ?? "";
        Chips.Children.Clear();
        _nextNightly = null;
        if (!_clock.IsEnabled)
        {
            _clock.Tick += (_, _) =>
            {
                if (_nextNightly is not null) _nextNightly.Text = Capital(Strings.NextNightly(Nightly.ExpectedLocal()));
            };
            _clock.Start();
        }

        // On a finished card the first part is the sentence and the short facts after it become chips.
        // Progress lines ("12 MB of 40 MB · 6 MB/s") and long parts such as file paths stay as plain text.
        var parts = text.Split('\u00B7', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (_phase == Phase.Good && parts.Length > 1 && parts.Skip(1).All(p => p.Length <= MaxChipLength))
        {
            text = parts[0];
            foreach (var part in parts.Skip(1)) Chips.Children.Add(Chip(part));
        }

        DetailText.Text = text;
        DetailText.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Chips.Visibility = Chips.Children.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private const int MaxChipLength = 40;

    private static string Capital(string text) => char.ToUpper(text[0]) + text[1..];

    private Border Chip(string text)
    {
        var glyph = "\uE946"; // info
        if (text.StartsWith("next ", StringComparison.OrdinalIgnoreCase))
        {
            glyph = "\uE823"; // clock
            text = Capital(text);
        }
        else if (text.StartsWith("yt-dlp", StringComparison.OrdinalIgnoreCase)) glyph = "\uE896"; // download

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        row.Children.Add(new FontIcon { Glyph = glyph, FontSize = 12, Opacity = 0.7 });
        var label = new TextBlock { Text = text, FontSize = 12, Opacity = 0.85 };
        if (glyph == "\uE823") _nextNightly = label;
        row.Children.Add(label);
        return new Border
        {
            Child = row,
            Padding = new Thickness(9, 4, 10, 4),
            CornerRadius = (CornerRadius)Application.Current.Resources["VnuChipRadius"],
            Background = (Brush)Application.Current.Resources["CardBackgroundFillColorSecondaryBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1)
        };
    }

    /// <summary>Shows/hides the bar. Indeterminate = "working, no percentage".</summary>
    public void SetBar(bool active, bool indeterminate = true)
    {
        Bar.IsIndeterminate = active && indeterminate;
        if (!active) Bar.Value = 0;
        Bar.Opacity = active ? 1 : 0;
        _barActive = active;
        if (!active || indeterminate) PercentText.Visibility = Visibility.Collapsed;
        FitProgressRow();
    }

    private bool _barActive = true;

    /// <summary>With no bar and no buttons the row is removed, so a finished card has no empty strip.</summary>
    private void FitProgressRow() =>
        ProgressRow.Visibility = _barActive || CancelButton.Visibility == Visibility.Visible
            || LaunchInstallerButton.Visibility == Visibility.Visible
            ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>How far the download is, shown on the right of the bar ("42%").</summary>
    public void SetPercent(double percent)
    {
        Bar.IsIndeterminate = false;
        Bar.Value = percent;
        PercentText.Text = $"{percent:0}%";
        PercentText.Visibility = Visibility.Visible;
    }

    public void SetIndeterminate()
    {
        Bar.IsIndeterminate = true;
        PercentText.Visibility = Visibility.Collapsed;
    }

    public void SetCancel(bool visible, bool enabled = true)
    {
        CancelButton.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        CancelButton.IsEnabled = enabled;
        FitProgressRow();
    }

    /// <summary>Shows the two buttons for a downloaded installer that is waiting for the user.</summary>
    public void SetInstallerReady(bool ready)
    {
        LaunchInstallerButton.Visibility = FolderButton.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        FitProgressRow();
    }

    private void LaunchInstallerButton_Click(object sender, RoutedEventArgs e) => LaunchInstallerClicked?.Invoke(this, EventArgs.Empty);
    private void FolderButton_Click(object sender, RoutedEventArgs e) => ShowInstallerClicked?.Invoke(this, EventArgs.Empty);

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        CancelButton.IsEnabled = false;
        CancelClicked?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>What <see cref="StatusCard.Settled"/> reports: the headline, the detail line and the phase it was set with.</summary>
public sealed record StatusSettled(string Title, string? Detail, Phase Phase);

/// <summary>Mood of the status card. Colors come from Theme/Tokens.xaml (Vnu + Phase + Brush); glyphs from Icons.cs.</summary>
public enum Phase { Working, Download, Good, Warn, Bad }

/// <summary>The one shared transition: a short fade and rise. Skipped when Windows animations are off.</summary>
public static class Motion
{
    public static void Startup(UIElement status, UIElement? tiles, UIElement? changes, UIElement actions)
    {
        Enter(status);
        if (tiles is not null) Enter(tiles, AppConfig.StartupStagger);
        if (changes is not null) Enter(changes, AppConfig.StartupStagger * 2);
        Enter(actions, AppConfig.StartupStagger * 3);
    }

    public static void Enter(UIElement target, TimeSpan delay = default)
    {
        if (!new Windows.UI.ViewManagement.UISettings().AnimationsEnabled) return;
        var previous = target.RenderTransform;
        var move = new TranslateTransform();
        target.RenderTransform = move;
        target.Opacity = 0;
        var story = new Storyboard();
        void Add(DependencyObject on, string property, double from, double to)
        {
            var a = new DoubleAnimation
            {
                From = from, To = to, Duration = AppConfig.EntranceDuration, BeginTime = delay,
                FillBehavior = FillBehavior.Stop,
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(a, on);
            Storyboard.SetTargetProperty(a, property);
            story.Children.Add(a);
        }
        Add(target, "Opacity", 0, 1);
        Add(move, "Y", AppConfig.EntranceOffset, 0);
        story.Completed += (_, _) =>
        {
            if (target.RenderTransform != move) return;
            target.Opacity = 1;
            target.RenderTransform = previous;
        };
        story.Begin();
    }
}
