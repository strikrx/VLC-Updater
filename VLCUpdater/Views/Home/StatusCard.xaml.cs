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

    public event EventHandler? CancelClicked;
    public event EventHandler? LaunchInstallerClicked;
    public event EventHandler? ShowInstallerClicked;

    /// <summary>A status line that is not progress (up to date, installed, a problem). The activity log listens to it.</summary>
    public event EventHandler<StatusSettled>? Settled;

    public StatusCard() => InitializeComponent();

    /// <summary>Sets headline, detail line and the icon/color for the phase.</summary>
    public void Set(string title, string? detail, Phase phase, bool vlcCurrent = false)
    {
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
        IconBadge.BorderBrush = tintBrush;
        Bar.Foreground = (Brush)Application.Current.Resources["VnuBrandBrush"];

        // Soft diagonal wash in the phase color: strongest top-left, gone by three quarters of the way across.
        if (phaseBrush is SolidColorBrush phase)
        {
            var c = phase.Color;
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
        DetailText.Text = detail ?? "";
        DetailText.Visibility = string.IsNullOrEmpty(detail) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Shows/hides the bar (layout stays stable). Indeterminate = "working, no percentage".</summary>
    public void SetBar(bool active, bool indeterminate = true)
    {
        Bar.IsIndeterminate = active && indeterminate;
        if (!active) Bar.Value = 0;
        Bar.Opacity = active ? 1 : 0;
        if (!active || indeterminate) PercentText.Visibility = Visibility.Collapsed;
    }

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
    }

    /// <summary>Shows the two buttons for a downloaded installer that is waiting for the user.</summary>
    public void SetInstallerReady(bool ready) =>
        LaunchInstallerButton.Visibility = FolderButton.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;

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
    public static void Enter(UIElement target)
    {
        if (!new Windows.UI.ViewManagement.UISettings().AnimationsEnabled) return;
        var move = new TranslateTransform();
        target.RenderTransform = move;
        var story = new Storyboard();
        void Add(DependencyObject on, string property, double from, double to)
        {
            var a = new DoubleAnimation
            {
                From = from, To = to, Duration = TimeSpan.FromMilliseconds(240),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(a, on);
            Storyboard.SetTargetProperty(a, property);
            story.Children.Add(a);
        }
        Add(target, "Opacity", 0, 1);
        Add(move, "Y", 14, 0);
        story.Begin();
    }
}
