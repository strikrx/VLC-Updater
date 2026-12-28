using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.Storage.Pickers;
using VLCUpdater.Services;

namespace VLCUpdater.Views;

/// <summary>
/// Reads/writes AppState for every setting. To add a setting: AppState property + a ToggleRow (or a picker) in the
/// .xaml + two lines here (load it, save it). Views stay dumb: this class never touches the scheduler, the network
/// or another view — it raises an event and MainWindow does the work.
/// </summary>
public sealed partial class SettingsPanel : UserControl
{
    private AppState _state = new();
    private bool _loading;
    private readonly DispatcherTimer _backdropSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly List<Button> _accentButtons = new();
    private readonly Dictionary<string, (Border Ring, FontIcon Check)> _accentMarks = new(StringComparer.OrdinalIgnoreCase);

    public event EventHandler? RecheckRequested;
    public event EventHandler<string>? AccentChanged;
    public event EventHandler? WhatsNewRequested;
    /// <summary>The "keep on top" switch was flipped by the user.</summary>
    public event EventHandler<bool>? AlwaysOnTopChanged;
    /// <summary>The check interval changed (hours).</summary>
    public event EventHandler<int>? CheckIntervalChanged;
    /// <summary>"Reset settings" was pressed (MainWindow asks first and does the work).</summary>
    public event EventHandler? ResetRequested;

    /// <summary>The background switch was flipped: MainWindow creates or removes the scheduled task.</summary>
    public event EventHandler<bool>? BackgroundChanged;
    /// <summary>A new background interval was picked: MainWindow rebuilds the task with it.</summary>
    public event EventHandler<int>? BackgroundIntervalChanged;
    /// <summary>"Run a check now" was pressed.</summary>
    public event EventHandler? BackgroundCheckNowRequested;

    public event EventHandler? HighlightChanged;
    public event EventHandler? DisplayChanged;
    public event EventHandler<bool>? NoiseChanged;
    public event EventHandler<bool>? SnowChanged;
    public void ShowSnow(bool on) => SnowRow.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    public event EventHandler? BackdropChanged;
    public event EventHandler? ExpertChanged;
    public event EventHandler? SetupRequested;
    public event EventHandler? RebuildCacheRequested;

    /// <summary>The yt-dlp group; MainWindow.YtDlp.cs listens to it and fills it in.</summary>
    public YtDlpCard YtDlpSettings => YtDlpGroup;

    public SettingsPanel()
    {
        InitializeComponent();
        _backdropSaveTimer.Tick += (_, _) =>
        {
            _backdropSaveTimer.Stop();
            StateStore.Save(_state);
        };
        ReleaseLink.NavigateUri = new Uri($"{AppConfig.RepoUrl}/releases/tag/v{Services.Net.Label(Services.Net.CurrentVersion)}");

        UseColorButton.Click += (_, _) =>
        {
            var c = CustomPicker.Color;
            ChooseAccent($"#{c.R:X2}{c.G:X2}{c.B:X2}");
            CustomAccentButton.Flyout.Hide();
        };
        AutoRow.Toggled += (_, _) => Save(s => s.AutoUpdate = AutoRow.IsOn);
        BrokenRow.Toggled += (_, _) => Save(s => s.BrokenBuildProtection = BrokenRow.IsOn);
        LaunchRow.Toggled += (_, _) => Save(s => s.LaunchAfterUpdate = LaunchRow.IsOn);
        InstallerRow.Changed += (_, _) => Save(s =>
        {
            s.RunInstallerMyself = InstallerRow.RunMyself;
            s.KeepInstallerIn = InstallerRow.KeepIn;
        });
        SelfRow.Toggled += (_, _) => Save(s => s.AutoUpdateSelf = SelfRow.IsOn);
        WhatsNewRow.Toggled += (_, _) => Save(s => s.ShowWhatsNew = WhatsNewRow.IsOn);
        ClockRow.Toggled += (_, _) => ChangeDisplay(s => s.Use24HourTime = ClockRow.IsOn);
        ReadableRow.Toggled += (_, _) =>
        {
            LocalRow.Visibility = ReadableRow.IsOn ? Visibility.Visible : Visibility.Collapsed;
            ChangeDisplay(s => s.ReadableBuildDates = ReadableRow.IsOn);
        };
        LocalRow.Toggled += (_, _) => ChangeDisplay(s => s.LocalBuildDates = LocalRow.IsOn);
        DynamicRow.Toggled += (_, _) =>
        {
            if (_loading) return;
            Save(s => s.DynamicBackground = DynamicRow.IsOn);
            BackgroundIntervalChanged?.Invoke(this, _state.BackgroundEveryHours);
        };
        PreRow.Toggled += (_, _) =>
        {
            Save(s => s.AllowPreRelease = PreRow.IsOn);
            RecheckRequested?.Invoke(this, EventArgs.Empty); // changes which updater version counts as "newest"
        };
        ExpertRow.Toggled += (_, _) =>
        {
            Save(s => s.ExpertMode = ExpertRow.IsOn);
            Strings.Expert = ExpertRow.IsOn;
            ExpertChanged?.Invoke(this, EventArgs.Empty);
        };
        HighlightRow.Toggled += (_, _) =>
        {
            Save(s => s.HighlightChanges = HighlightRow.IsOn);
            HighlightChanged?.Invoke(this, EventArgs.Empty);
        };
        NoiseRow.Toggled += (_, _) => { Save(s => s.HideNoise = NoiseRow.IsOn); NoiseChanged?.Invoke(this, NoiseRow.IsOn); };
        SnowRow.Toggled += (_, _) => { if (_loading) return; Save(s => s.Snow = SnowRow.IsOn); SnowChanged?.Invoke(this, SnowRow.IsOn); };
        Admin.RemoveShortcutChanged += (_, on) => Save(s => s.RemoveVlcShortcut = on);
        Admin.RebuildCacheRequested += (_, _) => RebuildCacheRequested?.Invoke(this, EventArgs.Empty);
        TopRow.Toggled += (_, _) =>
        {
            Save(s => s.AlwaysOnTop = TopRow.IsOn);
            AlwaysOnTopChanged?.Invoke(this, TopRow.IsOn);
        };
        BgRow.Toggled += (_, _) =>
        {
            if (_loading) return;
            Save(s => s.BackgroundCheck = BgRow.IsOn);
            BgOptions.Visibility = BgRow.IsOn ? Visibility.Visible : Visibility.Collapsed;
            BackgroundChanged?.Invoke(this, BgRow.IsOn);
        };
    }

    public void Load(AppState state)
    {
        _state = state;
        _loading = true;
        AutoRow.IsOn = state.AutoUpdate;
        BrokenRow.IsOn = state.BrokenBuildProtection;
        LaunchRow.IsOn = state.LaunchAfterUpdate;
        SelfRow.IsOn = state.AutoUpdateSelf;
        InstallerRow.Load(state.RunInstallerMyself, state.KeepInstallerIn);
        YtDlpGroup.IsAutoOn = state.YtDlpAutoUpdate;
        YtDlpGroup.IsFeatureOn = state.YtDlpEnabled;
        NoiseRow.IsOn = state.HideNoise;
        SnowRow.IsOn = state.Snow;
        PreRow.IsOn = state.AllowPreRelease;
        WhatsNewRow.IsOn = state.ShowWhatsNew;
        ExpertRow.IsOn = state.ExpertMode;
        TopRow.IsOn = state.AlwaysOnTop;
        HighlightRow.IsOn = state.HighlightChanges;
        ClockRow.IsOn = state.Use24HourTime;
        ReadableRow.IsOn = state.ReadableBuildDates;
        LocalRow.IsOn = state.LocalBuildDates;
        LocalRow.Visibility = state.ReadableBuildDates ? Visibility.Visible : Visibility.Collapsed;
        DynamicRow.IsOn = state.DynamicBackground;
        Admin.Load(Elevation.IsElevated, state.RemoveVlcShortcut);
        BuildIntervalPicker();
        BuildArchPicker();
        BuildAccentRow();
        BuildBackdropPicker();
        LoadBackdropOptions();
        BuildPausePicker();
        BuildBackgroundPicker();
        ReloadBackground();
        _loading = false;

        ModeText.Text = Portable.IsPortable ? Strings.PortableNote : Strings.InstalledNote;
        VersionText.Text = $"Version {Net.Label(Net.CurrentVersion)}";
        RepoLink.NavigateUri = new Uri(AppConfig.RepoUrl);
        ReleasesLink.NavigateUri = new Uri(AppConfig.RepoUrl + "/releases");
    }

    /// <summary>Disables the controls while an action runs.</summary>
    public void SetBusy(bool busy)
    {
        ArchPicker.IsEnabled = !busy;
        PausePicker.IsEnabled = !busy;
        IntervalPicker.IsEnabled = !busy;
        ResetLink.IsEnabled = !busy;
        CheckUpdaterButton.IsEnabled = !busy;
        SetupLink.IsEnabled = !busy;
        Admin.SetBusy(busy);
        foreach (var b in _accentButtons) b.IsEnabled = !busy;
        CustomAccentButton.IsEnabled = !busy;
        SetBackgroundBusy(busy);
    }

    private void CheckUpdaterButton_Click(object sender, RoutedEventArgs e) => RecheckRequested?.Invoke(this, EventArgs.Empty);

    private void ResetLink_Click(object sender, RoutedEventArgs e) => ResetRequested?.Invoke(this, EventArgs.Empty);

    private void SetupLink_Click(object sender, RoutedEventArgs e) => SetupRequested?.Invoke(this, EventArgs.Empty);

    private void DiagnosticsButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ClipboardText.TrySet(Diagnostics.Build(_state))) DiagnosticsButton.Content = Strings.Copied;
        }
        catch (Exception ex) { CrashLog.Write(ex); }
    }

    // ---------- window background ----------

    private void BuildBackdropPicker()
    {
        BackdropPicker.Items.Clear();
        var mica = MicaController.IsSupported();
        foreach (var (key, name, ok) in new[]
                 {
                     ("default", "Default (solid black)", true), ("alt", "Alt (Acrylic)", DesktopAcrylicController.IsSupported()),
                     ("mica", "Mica", mica), ("micaalt", "Mica Alt", mica)
                 })
            BackdropPicker.Items.Add(new ComboBoxItem { Content = ok ? name : name + " (not available on this PC)", Tag = key, IsEnabled = ok });
        var items = BackdropPicker.Items.OfType<ComboBoxItem>().ToList();
        BackdropPicker.SelectedItem = items.FirstOrDefault(i => (string)i.Tag == _state.Backdrop && i.IsEnabled) ?? items[0];
    }

    private void BackdropPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || BackdropPicker.SelectedItem is not ComboBoxItem { Tag: string key }) return;
        Save(s => s.Backdrop = key);
        LoadBackdropOptions();
        BackdropChanged?.Invoke(this, EventArgs.Empty);
    }

    private void LoadBackdropOptions()
    {
        var loading = _loading;
        _loading = true;
        var alt = _state.Backdrop == "alt";
        BackdropOptions.Visibility = _state.Backdrop is "default" or "alt" ? Visibility.Visible : Visibility.Collapsed;
        AcrylicOptions.Visibility = alt ? Visibility.Visible : Visibility.Collapsed;
        BackdropOpacitySlider.Header = alt ? "Material strength" : "Black opacity";
        BackdropOpacitySlider.IsEnabled = DesktopAcrylicController.IsSupported();
        BackdropOpacitySlider.Value = Math.Clamp(alt ? _state.AltBackdropOpacity : _state.DefaultBackdropOpacity, 0, 100);
        TintSlider.Value = Math.Clamp(_state.AltTintOpacity, 0, 100);
        LuminositySlider.Value = Math.Clamp(_state.AltLuminosityOpacity, 0, 100);
        _loading = loading;
    }

    private void BackdropSlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_loading || BackdropOpacitySlider is null || TintSlider is null || LuminositySlider is null) return;
        if (_state.Backdrop == "default") _state.DefaultBackdropOpacity = BackdropOpacitySlider.Value;
        else if (_state.Backdrop == "alt")
        {
            _state.AltBackdropOpacity = BackdropOpacitySlider.Value;
            _state.AltTintOpacity = TintSlider.Value;
            _state.AltLuminosityOpacity = LuminositySlider.Value;
        }
        else return;
        _backdropSaveTimer.Stop();
        _backdropSaveTimer.Start();
        BackdropChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ResetBackdropSliders_Click(object sender, RoutedEventArgs e)
    {
        _state.DefaultBackdropOpacity = AppConfig.DefaultBackdropOpacity;
        _state.AltBackdropOpacity = AppConfig.AltBackdropOpacity;
        _state.AltTintOpacity = AppConfig.AltTintOpacity;
        _state.AltLuminosityOpacity = AppConfig.AltLuminosityOpacity;
        _backdropSaveTimer.Stop();
        StateStore.Save(_state);
        LoadBackdropOptions();
        BackdropChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---------- check interval ----------

    private void BuildIntervalPicker()
    {
        IntervalPicker.Items.Clear();
        foreach (var h in AppConfig.AutoCheckChoices)
            IntervalPicker.Items.Add(new ComboBoxItem { Content = Strings.AutoCheckChoice(h), Tag = h });

        var items = IntervalPicker.Items.OfType<ComboBoxItem>().ToList();
        IntervalPicker.SelectedItem = items.FirstOrDefault(i => (int)i.Tag >= _state.AutoCheckHours) ?? items.Last();
    }

    private void IntervalPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || IntervalPicker.SelectedItem is not ComboBoxItem { Tag: int h }) return;
        if (_state.AutoCheckHours == h) return;
        Save(s => s.AutoCheckHours = h);
        CheckIntervalChanged?.Invoke(this, h);
    }

    private void WhatsNewLink_Click(object sender, RoutedEventArgs e) => WhatsNewRequested?.Invoke(this, EventArgs.Empty);
    private void Save(Action<AppState> change)
    {
        if (_loading) return;
        change(_state);
        StateStore.Save(_state);
    }

    private void ChangeDisplay(Action<AppState> change)
    {
        if (_loading) return;
        Save(change);
        DisplayChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---------- pause automatic installs ----------

    private static string PauseHint(AppState s) =>
        s.IsAutoUpdatePaused() && s.AutoUpdatePausedUntil is { } until ? Strings.PausedUntil(until) : Strings.PauseOffHint;

    private void BuildPausePicker()
    {
        PausePicker.Items.Clear();
        PausePicker.Items.Add(new ComboBoxItem { Content = Strings.PauseOff, Tag = 0 });
        foreach (var d in AppConfig.PauseChoiceDays)
            PausePicker.Items.Add(new ComboBoxItem { Content = Strings.PauseChoice(d), Tag = d });

        // Still paused: select the shortest choice that covers the time left (rounded up).
        var items = PausePicker.Items.OfType<ComboBoxItem>().ToList();
        var daysLeft = _state.IsAutoUpdatePaused() && _state.AutoUpdatePausedUntil is { } until
            ? (int)Math.Ceiling((until - DateTime.Now).TotalDays)
            : 0;
        PausePicker.SelectedItem = daysLeft <= 0 ? items[0] : items.FirstOrDefault(i => (int)i.Tag >= daysLeft) ?? items[^1];
        PauseHintText.Text = PauseHint(_state);
    }

    private void PausePicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || PausePicker.SelectedItem is not ComboBoxItem { Tag: int days }) return;
        Save(s => s.AutoUpdatePausedUntil = days > 0 ? DateTime.Now.AddDays(days) : null);
        PauseHintText.Text = PauseHint(_state);
    }

    /// <summary>Called when a pause ran out while the window was open, so the picker goes back to "Not paused".</summary>
    public void RefreshPause()
    {
        _loading = true;
        BuildPausePicker();
        _loading = false;
    }

    // ---------- accent color (a wrapping grid of swatches, built from ThemeService.Options) ----------

    private void BuildAccentRow()
    {
        AccentRow.Children.Clear();
        _accentButtons.Clear();
        _accentMarks.Clear();

        foreach (var opt in ThemeService.Options)
        {
            var check = new FontIcon { Glyph = "\uE73E", FontSize = 14, Foreground = new SolidColorBrush(ThemeService.TextOn(opt.PreviewColor)) };
            var dot = new Border
            {
                Width = 28, Height = 28, CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(opt.PreviewColor), Child = check
            };
            var ring = new Border
            {
                Padding = new Thickness(2), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2),
                BorderBrush = new SolidColorBrush(Colors.Transparent), Child = dot
            };
            var button = new Button
            {
                Content = ring, Padding = new Thickness(0), MinWidth = 0, CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0)
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, opt.Name);
            ToolTipService.SetToolTip(button, opt.Name);

            var key = opt.Key;
            button.Click += (_, _) => ChooseAccent(key);

            _accentMarks[key] = (ring, check);
            _accentButtons.Add(button);
            AccentRow.Children.Add(button);
        }

        CustomPicker.Color = ThemeService.ResolveColor(_state.AccentColor);
        MarkAccent(_state.AccentColor);
    }

    private void ChooseAccent(string key)
    {
        if (!_loading && !string.Equals(_state.AccentColor, key, StringComparison.OrdinalIgnoreCase))
        {
            Save(s => s.AccentColor = key);
            AccentChanged?.Invoke(this, key); // MainWindow applies it
        }
        MarkAccent(key);
    }

    /// <summary>Ring and tick on the chosen swatch; a custom color shows its code instead.</summary>
    private void MarkAccent(string key)
    {
        var brand = new SolidColorBrush(Colors.White);
        var clear = new SolidColorBrush(Colors.Transparent);
        foreach (var (k, mark) in _accentMarks)
        {
            var on = string.Equals(k, key, StringComparison.OrdinalIgnoreCase);
            mark.Ring.BorderBrush = on ? brand : clear;
            mark.Check.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }
        var option = ThemeService.Options.FirstOrDefault(o => string.Equals(o.Key, key, StringComparison.OrdinalIgnoreCase));
        AccentName.Text = option.Name ?? $"Custom {key}";
    }

    // ---------- VLC build (ARM64 PCs only) ----------

    private void BuildArchPicker()
    {
        ArchCard.Visibility = ArchInfo.Supported.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        ArchPicker.Items.Clear();
        ArchPicker.Items.Add(new ComboBoxItem { Content = Strings.ArchAuto, Tag = "auto" });
        foreach (var a in ArchInfo.Supported)
            ArchPicker.Items.Add(new ComboBoxItem { Content = a.Label(), Tag = a.Key() });

        var want = ArchInfo.ParseKey(_state.ArchOverride)?.Key() ?? "auto";
        ArchPicker.SelectedItem = ArchPicker.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == want)
                                  ?? ArchPicker.Items[0];
    }

    private void ArchPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ArchPicker.SelectedItem is not ComboBoxItem { Tag: string key }) return;
        if (_state.ArchOverride == key) return;
        Save(s => s.ArchOverride = key);
        RecheckRequested?.Invoke(this, EventArgs.Empty); // different channel: look again
    }

    // ---------- optional background check ----------

    private void BuildBackgroundPicker()
    {
        BgIntervalPicker.Items.Clear();
        foreach (var hours in AppConfig.BackgroundIntervalChoices)
            BgIntervalPicker.Items.Add(new ComboBoxItem { Content = Strings.BackgroundEvery(hours), Tag = hours });

        var items = BgIntervalPicker.Items.OfType<ComboBoxItem>().ToList();
        BgIntervalPicker.SelectedItem = items.FirstOrDefault(i => (int)i.Tag == _state.BackgroundEveryHours) ?? items[1];
    }

    private void BgIntervalPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || BgIntervalPicker.SelectedItem is not ComboBoxItem { Tag: int hours }) return;
        if (_state.BackgroundEveryHours == hours) return;
        Save(s => s.BackgroundEveryHours = hours);
        BackgroundIntervalChanged?.Invoke(this, hours);
    }

    private void BgNowLink_Click(object sender, RoutedEventArgs e) => BackgroundCheckNowRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Re-reads the switch and the interval from the state (used after MainWindow changed them).</summary>
    public void ReloadBackground()
    {
        var outer = _loading; // Load() calls this while it is still filling the controls
        _loading = true;
        BgRow.IsOn = _state.BackgroundCheck;
        BgOptions.Visibility = _state.BackgroundCheck ? Visibility.Visible : Visibility.Collapsed;
        var items = BgIntervalPicker.Items.OfType<ComboBoxItem>().ToList();
        BgIntervalPicker.SelectedItem = items.FirstOrDefault(i => (int)i.Tag == _state.BackgroundEveryHours) ?? items[1];
        if (Portable.IsPortable) BgRow.Visibility = BgOptions.Visibility = Visibility.Collapsed;
        BgRow.Hint = SelfUpdater.IsInstalledCopy() ? "" : Strings.BackgroundInstalledOnly;
        _loading = outer;

        SetBackgroundBusy(false);
        SetBackgroundStatus(BackgroundCheck.Describe(_state));
    }

    /// <summary>The line under the background switch: when it last ran and what it found.</summary>
    public void SetBackgroundStatus(string text) => BgStatusText.Text = text;

    /// <summary>Greys out the background controls while MainWindow creates/removes the task or runs a check.</summary>
    public void SetBackgroundBusy(bool busy)
    {
        var usable = SelfUpdater.IsInstalledCopy();
        BgRow.IsEnabled = usable && !busy;
        BgIntervalPicker.IsEnabled = usable && !busy;
        BgNowLink.IsEnabled = usable && !busy && _state.BackgroundCheck;
    }

    private void SiteLink_Click(object sender, RoutedEventArgs e) => SiteWindow.Open((string)((FrameworkElement)sender).Tag);
}

/// <summary>Who runs VLC's installer, and where a copy of it goes. Shared by Settings and first-run setup.</summary>
public sealed class InstallerOptions : StackPanel
{
    private readonly ToggleSwitch _myself = new() { Header = "Run VLC's installer myself (not silent)" };
    private readonly ComboBox _keep = new() { Header = "Installer file", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly HyperlinkButton _change = new() { Content = "Change folder…", Padding = new Thickness(0, 2, 0, 2) };
    private bool _loading;

    public bool RunMyself => _myself.IsOn;
    /// <summary>null, "downloads" or a folder path (see AppState.KeepInstallerIn).</summary>
    public string? KeepIn { get; private set; }
    public event EventHandler? Changed;

    public InstallerOptions()
    {
        Spacing = 8;
        Children.Add(_myself);
        Children.Add(_keep);
        Children.Add(_change);
        _myself.Toggled += (_, _) => Raise();
        _keep.SelectionChanged += async (_, _) =>
        {
            if (_loading) return;
            if (_keep.SelectedIndex == 2 && !IsFolder) await PickAsync();
            else if (_keep.SelectedIndex < 2) { KeepIn = _keep.SelectedIndex == 1 ? "downloads" : null; Show(); Raise(); }
        };
        _change.Click += async (_, _) => await PickAsync();
    }

    public void Load(bool runMyself, string? keepIn)
    {
        _loading = true;
        _myself.IsOn = runMyself;
        KeepIn = keepIn;
        _loading = false;
        Show();
    }

    private bool IsFolder => KeepIn is not (null or "downloads");

    private void Show()
    {
        _loading = true;
        _keep.Items.Clear();
        _keep.Items.Add("Delete it after installing");
        _keep.Items.Add("Keep a copy in Downloads");
        _keep.Items.Add(IsFolder ? $"Keep a copy in {KeepIn}" : "Keep a copy in another folder…");
        _keep.SelectedIndex = IsFolder ? 2 : KeepIn is null ? 0 : 1;
        _change.Visibility = IsFolder ? Visibility.Visible : Visibility.Collapsed;
        _loading = false;
    }

    private async Task PickAsync()
    {
        try
        {
            var picked = await new FolderPicker(XamlRoot.ContentIslandEnvironment.AppWindowId).PickSingleFolderAsync();
            if (picked is not null) { KeepIn = picked.Path; Raise(); }
        }
        catch (Exception ex) { Services.CrashLog.Write(ex); }
        Show(); // also puts the old choice back if the picker was cancelled
    }

    private void Raise()
    {
        if (!_loading) Changed?.Invoke(this, EventArgs.Empty);
    }
}
