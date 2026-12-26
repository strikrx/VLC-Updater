using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VLCUpdater.Services;

namespace VLCUpdater.Views;

public sealed partial class ActionBar : UserControl
{
    /// <summary>The main button was pressed (it means "Check again" or "Update now"; ask MainWindow which).</summary>
    public event EventHandler? PrimaryClicked;

    /// <summary>"Skip this build" was pressed (only visible while a normal update is waiting).</summary>
    public event EventHandler? SkipClicked;

    /// <summary>"Undo last update" was pressed (only visible when there is a build to go back to).</summary>
    public event EventHandler? UndoClicked;

    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(30) };
    private DateTime? _lastChecked;

    public ActionBar()
    {
        InitializeComponent();
        _clock.Tick += (_, _) => ShowLastChecked();
        _clock.Start();
    }

    /// <summary>Shows the undo button when <paramref name="backTo"/> is a build we can return to; hides it when null.</summary>
    public void SetUndo(string? backTo, bool busy)
    {
        UndoButton.Visibility = backTo is not null ? Visibility.Visible : Visibility.Collapsed;
        UndoButton.IsEnabled = !busy;
    }

    /// <summary>true = the main button reads "Update now", false = "Check again".</summary>
    public void SetPrimary(bool updateWaiting, bool canSkip = false)
    {
        SkipButton.Visibility = canSkip ? Visibility.Visible : Visibility.Collapsed;
        PrimaryText.Text = updateWaiting ? Strings.UpdateNow : Strings.CheckAgain;
        PrimaryIcon.Glyph = updateWaiting ? Icons.Download : Icons.Refresh;
    }

    public void SetBusy(bool busy)
    {
        PrimaryButton.IsEnabled = !busy;
        SkipButton.IsEnabled = !busy;
        UndoButton.IsEnabled = !busy;
        LaunchButton.IsEnabled = !busy && VlcLocator.FindVlcExe() is not null;
    }

    public void SetLastChecked(DateTime? t)
    {
        _lastChecked = t;
        ShowLastChecked();
    }

    private void ShowLastChecked()
    {
        LastCheckedText.Text = _lastChecked is { } v ? Strings.LastChecked(v) : "";
        // Hovering still gives the exact time.
        ToolTipService.SetToolTip(LastCheckedText, _lastChecked is { } at ? at.ToString("f") : null);
    }

    private void PrimaryButton_Click(object sender, RoutedEventArgs e) => PrimaryClicked?.Invoke(this, EventArgs.Empty);
    private void UndoButton_Click(object sender, RoutedEventArgs e) => UndoClicked?.Invoke(this, EventArgs.Empty);
    private void SkipButton_Click(object sender, RoutedEventArgs e) => SkipClicked?.Invoke(this, EventArgs.Empty);
    private void LaunchButton_Click(object sender, RoutedEventArgs e) => VlcProcess.Launch();
    private void ConfigButton_Click(object sender, RoutedEventArgs e) => VlcProcess.OpenConfigFolder();
}
