using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VLCUpdater.Services;

namespace VLCUpdater.Views;

/// <summary>The "you must update" screen. It has no way past it; MainWindow decides what the button does.</summary>
public sealed partial class UpdateGate : UserControl
{
    public event EventHandler? PrimaryClicked;
    public event EventHandler? CloseClicked;

    public UpdateGate() => InitializeComponent();

    public void Show(Version version, bool manual, bool reset, string pageUrl)
    {
        TitleText.Text = Strings.RequiredTitle(version);
        DetailText.Text = (manual ? Strings.RequiredManual : Strings.RequiredDetail)
                          + (reset ? " " + Strings.RequiredResets : "");
        PrimaryButton.Content = manual ? Strings.OpenDownloadPage : Strings.UpdateNow;
        PrimaryButton.IsEnabled = true;
        PageLink.NavigateUri = new Uri(pageUrl);
        PageLink.Visibility = manual ? Visibility.Collapsed : Visibility.Visible;
        Bar.Visibility = Visibility.Collapsed;
        Error.IsOpen = false;
        Visibility = Visibility.Visible;
        DispatcherQueue.TryEnqueue(() => PrimaryButton.Focus(FocusState.Programmatic));
    }

    public void SetProgress(DownloadProgress p)
    {
        PrimaryButton.IsEnabled = false;
        Error.IsOpen = false;
        Bar.Visibility = Visibility.Visible;
        Bar.IsIndeterminate = p.Total <= 0;
        if (p.Total > 0) Bar.Value = p.Percent;
    }

    /// <summary>The setup is downloaded: nothing left to press.</summary>
    public void ShowRestarting()
    {
        PrimaryButton.IsEnabled = false;
        Error.IsOpen = false;
        Bar.Visibility = Visibility.Visible;
        Bar.IsIndeterminate = true;
        DetailText.Text = Strings.RequiredRestarting;
    }

    public void ShowError(string message)
    {
        Bar.Visibility = Visibility.Collapsed;
        PrimaryButton.IsEnabled = true;
        Error.Message = message;
        Error.IsOpen = true;
    }

    private void Primary_Click(object sender, RoutedEventArgs e) => PrimaryClicked?.Invoke(this, EventArgs.Empty);
    private void Close_Click(object sender, RoutedEventArgs e) => CloseClicked?.Invoke(this, EventArgs.Empty);
}
