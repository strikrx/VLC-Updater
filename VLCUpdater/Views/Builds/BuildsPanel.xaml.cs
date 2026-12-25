using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VLCUpdater.Services;
using Windows.ApplicationModel.DataTransfer;

namespace VLCUpdater.Views;

public sealed partial class BuildsPanel : UserControl
{
    private const int ShortList = 6;

    private AppState _state = new();
    private IReadOnlyList<string> _folders = [];
    private VlcArch _target = ArchInfo.Native;
    private string? _skipped;
    private bool _busy, _loading = true, _showAll, _hasActivity;

    /// <summary>The user picked a build folder (e.g. 20261021-0426) and pressed Install.</summary>
    public event EventHandler<string>? InstallRequested;
    public event EventHandler? UnskipRequested;
    public event EventHandler? ActivityClearRequested;
    /// <summary>Saving was switched on or off, or the number to keep changed: trim the folder now.</summary>
    public event EventHandler? CacheSettingsChanged;

    public BuildsPanel()
    {
        InitializeComponent();
        LogTabs.SelectedItem = LogTabs.Items[0];
    }

    public void Load(AppState state)
    {
        _state = state;
        _loading = true;
        SaveSwitch.IsOn = state.CacheInstallers;
        KeepPicker.Items.Clear();
        foreach (var n in AppConfig.CacheKeepChoices)
            KeepPicker.Items.Add(new ComboBoxItem { Content = Strings.CacheKeepChoice(n), Tag = n });
        var items = KeepPicker.Items.OfType<ComboBoxItem>().ToList();
        KeepPicker.SelectedItem = items.FirstOrDefault(i => (int)i.Tag >= state.CacheKeep) ?? items[^1];
        _loading = false;
        Refresh();
    }

    public void SetBuilds(IEnumerable<string> folders, VlcArch target)
    {
        _folders = folders.Take(AppConfig.BuildsListed).ToList();
        _target = target;
        RenderBuilds();
    }

    public void SetHistory(IEnumerable<HistoryEntry> entries) =>
        FillLines(HistoryList, entries.Select(Strings.HistoryLine).ToList(), Strings.HistoryNone);

    public void SetActivity(IEnumerable<ActivityEntry> entries)
    {
        var lines = entries.Take(AppConfig.ActivityShown).Select(Strings.ActivityLine).ToList();
        FillLines(ActivityList, lines, Strings.ActivityNone);
        _hasActivity = lines.Count > 0;
        ClearActivityButton.IsEnabled = _hasActivity && !_busy;
    }

    public void SetSkipped(string? folder)
    {
        _skipped = folder;
        SkippedBar.Message = folder is null ? "" : Strings.SkippedRow(folder);
        SkippedBar.IsOpen = folder is not null;
        RenderBuilds();
    }

    public void SetBusy(bool busy)
    {
        _busy = busy;
        UnskipButton.IsEnabled = !busy;
        SaveSwitch.IsEnabled = !busy;
        KeepPicker.IsEnabled = !busy;
        ClearActivityButton.IsEnabled = !busy && _hasActivity;
        Refresh();
    }

    /// <summary>Call after an install or cache change: redraws the builds and the saved installers.</summary>
    public void Refresh()
    {
        RenderSaved();
        RenderBuilds();
    }

    // ---------- the list of nightlies ----------

    private void RenderBuilds()
    {
        BuildList.Children.Clear();
        BuildsEmptyText.Visibility = _folders.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        MoreButton.Visibility = _folders.Count > ShortList ? Visibility.Visible : Visibility.Collapsed;
        MoreButton.Content = _showAll ? "Show fewer" : $"Show all {_folders.Count}";

        foreach (var folder in _showAll ? _folders : _folders.Take(ShortList))
        {
            var installed = folder == _state.InstalledBuild;
            var marks = Format.Join(
                folder,
                folder == _folders[0] ? "Newest" : null,
                installed ? "Installed" : null,
                folder == _skipped ? "Skipped" : null,
                InstallerCache.Has(folder, _target) ? "Saved" : null);

            var install = new Button { Content = installed ? "Reinstall" : "Install", IsEnabled = !_busy, MinWidth = 88 };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(install, $"{install.Content} {folder}");
            install.Click += (_, _) => InstallRequested?.Invoke(this, folder);

            var online = new MenuFlyoutItem { Text = "Open build folder online" };
            online.Click += (_, _) => OpenOnline(folder);
            var copy = new MenuFlyoutItem { Text = "Copy build name" };
            copy.Click += (_, _) => Copy(folder);
            var menu = new MenuFlyout();
            menu.Items.Add(online);
            menu.Items.Add(copy);
            var more = new Button { Content = new FontIcon { Glyph = "\uE712", FontSize = 14 }, Flyout = menu };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(more, "More options for " + folder);
            ToolTipService.SetToolTip(more, "More options");

            var title = Format.Pretty(folder) is { Length: > 0 } pretty ? pretty : folder;
            BuildList.Children.Add(Row(title, marks, installed, install, more));
        }
    }

    private static Grid Row(string title, string detail, bool strong, params FrameworkElement[] actions)
    {
        var row = new Grid { ColumnSpacing = 8, Padding = new Thickness(0, 9, 0, 9) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        var head = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap };
        if (strong) head.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        text.Children.Add(head);
        text.Children.Add(Muted(detail));
        row.Children.Add(text);
        foreach (var action in actions)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            action.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(action, row.ColumnDefinitions.Count - 1);
            row.Children.Add(action);
        }
        return row;
    }

    private static TextBlock Muted(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Style = (Style)Application.Current.Resources["VnuLabel"]
    };

    private void MoreButton_Click(object sender, RoutedEventArgs e)
    {
        _showAll = !_showAll;
        RenderBuilds();
    }

    private void OpenOnline(string folder)
    {
        if (!AppConfig.Channels.TryGetValue(_target, out var channels) || channels.Length == 0) return;
        _ = Windows.System.Launcher.LaunchUriAsync(new Uri($"{AppConfig.NightlyRoot}{channels[0]}/{folder}/"));
    }

    private static void Copy(string text)
    {
        try
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
        }
        catch { /* clipboard busy */ }
    }

    // ---------- saved installers ----------

    private void RenderSaved()
    {
        var saved = ArchInfo.Supported.SelectMany(InstallerCache.All).ToList();
        var on = _state.CacheInstallers;
        CacheText.Text = Strings.CacheSummary(on, saved.Count, saved.Sum(c => c.Bytes));
        KeepPicker.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        ClearButton.Visibility = OpenCacheButton.Visibility = saved.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearButton.IsEnabled = !_busy;

        SavedList.Children.Clear();
        foreach (var item in saved)
        {
            var delete = new Button { Content = new FontIcon { Glyph = "\uE74D", FontSize = 14 }, IsEnabled = !_busy };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(delete, "Delete saved installer " + item.Folder);
            ToolTipService.SetToolTip(delete, "Delete");
            delete.Click += (_, _) => { InstallerCache.Delete(item.Path); Refresh(); };

            var title = Format.Pretty(item.Folder) is { Length: > 0 } pretty ? pretty : item.Folder;
            SavedList.Children.Add(Row(title, Format.Join(item.Folder, item.Arch.Label(), Format.Bytes(item.Bytes)), false, delete));
        }
    }

    private void SaveSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _state.CacheInstallers = SaveSwitch.IsOn;
        StateStore.Save(_state);
        CacheSettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void KeepPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || KeepPicker.SelectedItem is not ComboBoxItem { Tag: int n } || _state.CacheKeep == n) return;
        _state.CacheKeep = n;
        StateStore.Save(_state);
        CacheSettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OpenCacheButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(InstallerCache.Root);
            VlcProcess.OpenFolder(InstallerCache.Root);
        }
        catch { /* folder can't be opened: nothing useful to say */ }
    }

    private void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        InstallerCache.Clear();
        Refresh();
    }

    // ---------- installs and activity ----------

    private static void FillLines(StackPanel host, IReadOnlyList<string> lines, string empty)
    {
        host.Children.Clear();
        if (lines.Count == 0) host.Children.Add(Muted(empty));
        foreach (var line in lines)
            host.Children.Add(new TextBlock { Text = line, FontSize = 12.5, Opacity = 0.85, TextWrapping = TextWrapping.Wrap });
    }

    private void LogTabs_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (HistoryList is null || ActivityList is null || ClearActivityButton is null) return;
        var activity = sender.Items.IndexOf(sender.SelectedItem) == 1;
        HistoryList.Visibility = activity ? Visibility.Collapsed : Visibility.Visible;
        ActivityList.Visibility = ClearActivityButton.Visibility = activity ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ClearActivityButton_Click(object sender, RoutedEventArgs e) => ActivityClearRequested?.Invoke(this, EventArgs.Empty);

    private void UnskipButton_Click(object sender, RoutedEventArgs e) => UnskipRequested?.Invoke(this, EventArgs.Empty);
}
