using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace VLCUpdater.Views;

/// <summary>The yt-dlp group in Settings: on/off, installed version, channel picker. MainWindow does the work.</summary>
public sealed partial class YtDlpCard : UserControl
{
    private bool _quiet;
    private string? _selected;

    public event EventHandler<bool>? AutoChanged;
    public event EventHandler<bool>? EnabledChanged;
    public event EventHandler? CheckRequested;
    public event EventHandler<string>? ChannelRequested;

    public YtDlpCard()
    {
        InitializeComponent();
        EnableRow.Toggled += (_, _) =>
        {
            Body.Visibility = EnableRow.IsOn ? Visibility.Visible : Visibility.Collapsed;
            if (!_quiet) EnabledChanged?.Invoke(this, EnableRow.IsOn);
        };
        AutoRow.Toggled += (_, _) => AutoChanged?.Invoke(this, AutoRow.IsOn);
    }

    public bool IsFeatureOn
    {
        set
        {
            _quiet = true;
            EnableRow.IsOn = value;
            Body.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            _quiet = false;
        }
    }

    public bool IsAutoOn { set => AutoRow.IsOn = value; }

    public void SetBusy(bool busy)
    {
        ChannelPicker.IsEnabled = !busy;
        CheckLink.IsEnabled = !busy;
    }

    public void SetStatus(string text)
    {
        StatusText.Text = text;
        StatusText.Visibility = Visibility.Visible;
    }

    public void HideChannels() => ChannelPicker.Visibility = Visibility.Collapsed;

    /// <summary>One entry per channel with its newest version on GitHub; the installed channel is selected.</summary>
    public void SetChannels(IReadOnlyList<(string Channel, string? Latest)> channels, string? current)
    {
        _quiet = true;
        _selected = current;
        ChannelPicker.Items.Clear();
        foreach (var (channel, latest) in channels)
        {
            var item = new ComboBoxItem { Content = Strings.YtDlpChannelRow(channel, latest), Tag = channel };
            ChannelPicker.Items.Add(item);
            if (channel == current) ChannelPicker.SelectedItem = item;
        }
        ChannelPicker.Visibility = Visibility.Visible;
        _quiet = false;
    }

    private void ChannelPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_quiet || ChannelPicker.SelectedItem is not ComboBoxItem { Tag: string channel } || channel == _selected) return;
        _selected = channel;
        ChannelRequested?.Invoke(this, channel);
    }

    private void CheckLink_Click(object sender, RoutedEventArgs e) => CheckRequested?.Invoke(this, EventArgs.Empty);
}
