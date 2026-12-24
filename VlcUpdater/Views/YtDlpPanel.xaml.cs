using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using VlcUpdater.Services;
using Windows.ApplicationModel.DataTransfer;

namespace VlcUpdater.Views;

/// <summary>Collects a <see cref="DownloadRequest"/> and shows its progress. It runs nothing itself.</summary>
public sealed partial class YtDlpPanel : UserControl
{
    [GeneratedRegex(@"^(\d+:){0,2}\d+(\.\d+)?$")]
    private static partial Regex TimeRegex();

    private bool _ready, _running;

    public event EventHandler<DownloadRequest>? DownloadClicked;
    public event EventHandler? CancelClicked;
    public event EventHandler? InstallClicked;
    public event EventHandler? BrowseClicked;
    public event EventHandler<string>? OpenFolderClicked;
    public event EventHandler<DownloadRequest>? InspectClicked;

    public YtDlpPanel()
    {
        InitializeComponent();
        Tabs.SelectedItem = Tabs.Items[0];
        Tabs.SelectionChanged += (_, _) =>
        {
            var i = Tabs.Items.IndexOf(Tabs.SelectedItem);
            for (var n = 0; n < Sections.Children.Count; n++)
            {
                var page = (FrameworkElement)Sections.Children[n];
                if (n == i) Motion.Enter(page);
                page.Visibility = n == i ? Visibility.Visible : Visibility.Collapsed;
            }
        };
        InspectButton.Click += (_, _) => { if (ValidUrl()) InspectClicked?.Invoke(this, Read()); };
        PreviewButton.Click += (_, _) =>
        {
            CommandBox.Text = YtDlp.Preview(Read());
            CommandBox.Visibility = Visibility.Visible;
        };
        InstallButton.Click += (_, _) => InstallClicked?.Invoke(this, EventArgs.Empty);
        BrowseButton.Click += (_, _) => BrowseClicked?.Invoke(this, EventArgs.Empty);
        OpenButton.Click += (_, _) => OpenFolderClicked?.Invoke(this, Folder);
        CancelButton.Click += (_, _) => CancelClicked?.Invoke(this, EventArgs.Empty);
        DownloadButton.Click += (_, _) => Submit();
        foreach (var picker in new[] { QualityPicker, ContainerPicker, CodecPicker, AudioFormatPicker, AudioQualityPicker })
            picker.SelectionChanged += (_, _) => ClearPreset();
        ModePicker.SelectionChanged += (_, _) => ClearPreset();
        foreach (var box in new[] { MetaBox, ThumbBox, SubsBox, SkipBox })
        {
            box.Checked += (_, _) => ClearPreset();
            box.Unchecked += (_, _) => ClearPreset();
        }
        PasteButton.Click += async (_, _) =>
        {
            try
            {
                var clip = Clipboard.GetContent();
                if (clip.Contains(StandardDataFormats.Text)) UrlBox.Text = (await clip.GetTextAsync()).Trim();
            }
            catch { /* clipboard busy: nothing to paste */ }
        };
        ModePicker.SelectionChanged += (_, _) =>
        {
            var audio = ModePicker.SelectedIndex == 1;
            AudioRow.Visibility = audio ? Visibility.Visible : Visibility.Collapsed;
            VideoRow.Visibility = audio ? Visibility.Collapsed : Visibility.Visible;
            VideoExtraRow.Visibility = VideoRow.Visibility;
            EmbedSubsBox.IsEnabled = !audio;
        };
    }

    private bool _applying;

    /// <summary>Highlights one preset (null = none).</summary>
    private void MarkPreset(string? key)
    {
        foreach (var button in PresetRow.Children.OfType<ToggleButton>())
            button.IsChecked = (string)button.Tag == key;
    }

    private void ClearPreset()
    {
        if (!_applying) MarkPreset(null);
    }

    public string Folder
    {
        get => FolderBox.Text;
        set => FolderBox.Text = value;
    }

    public void Load(AppState s)
    {
        Fill(QualityPicker, s.DownloadMaxHeight.ToString(), ("Best available", "0"), ("2160p (4K)", "2160"),
            ("1440p", "1440"), ("1080p", "1080"), ("720p", "720"), ("480p", "480"));
        Fill(ContainerPicker, s.DownloadContainer, ("MP4 (plays almost anywhere)", "mp4"), ("MKV", "mkv"), ("Keep original", ""));
        Fill(AudioFormatPicker, s.DownloadAudioFormat, ("MP3", "mp3"), ("M4A", "m4a"), ("Opus", "opus"),
            ("FLAC", "flac"), ("WAV", "wav"), ("Keep original", "best"));
        Fill(CodecPicker, "", ("Automatic", ""), ("H.264 (most compatible)", "h264"), ("VP9", "vp9"), ("AV1 (smallest)", "av01"));
        Fill(FpsPicker, "", ("Automatic", ""), ("Prefer 60 fps or more", "fps"), ("Up to 30 fps", "fps:30"));
        Fill(SubFormatPicker, "", ("Leave as is", ""), ("SRT", "srt"), ("VTT", "vtt"), ("ASS", "ass"));
        Fill(SponsorPicker, "", ("Leave them", ""), ("Mark as chapters", "mark"), ("Cut sponsors", "sponsor"),
            ("Cut sponsors, self-promotion and reminders", "sponsor,selfpromo,interaction"));
        Fill(ImpersonatePicker, "", ("Off", ""), ("Chrome", "chrome"), ("Edge", "edge"), ("Safari", "safari"), ("Firefox", "firefox"));
        Fill(RecodePicker, "", ("Don't re-encode", ""), ("MP4", "mp4"), ("MKV", "mkv"), ("WebM", "webm"));
        Fill(AudioQualityPicker, "0", ("Best", "0"), ("Balanced", "5"), ("Smallest file", "9"));
        Fill(CookiesPicker, "", ("Don't use cookies", ""), ("Firefox", "firefox"), ("Edge", "edge"),
            ("Chrome", "chrome"), ("Brave", "brave"));
        ModePicker.SelectedIndex = s.DownloadAudioOnly ? 1 : 0;
        SubLangBox.Text = "en.*";
        Folder = s.DownloadFolder is { } saved && Directory.Exists(saved)
            ? saved
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    /// <summary>What was found on this PC decides what is shown and whether Download works.</summary>
    public void SetTools(bool ytDlp, bool ffmpeg, bool deno, bool elevated)
    {
        _ready = ytDlp && !elevated;
        Chip(YtDlpIcon, YtDlpText, "yt-dlp", ytDlp);
        Chip(FfmpegIcon, FfmpegText, "FFmpeg", ffmpeg);
        Chip(DenoIcon, DenoText, "Deno", deno);
        var missing = !ytDlp || !ffmpeg || !deno;
        InstallButton.Visibility = missing && !elevated ? Visibility.Visible : Visibility.Collapsed;
        ToolNote.Message = elevated ? Strings.DownloadElevated : Strings.DownloadToolsMissing;
        ToolNote.IsOpen = elevated || missing;
        DownloadButton.IsEnabled = InspectButton.IsEnabled = _ready && !_running;

        static void Chip(FontIcon icon, TextBlock text, string name, bool found)
        {
            icon.Glyph = found ? "\uE73E" : "\uE711";
            text.Text = found ? name : name + " missing"; // never color or icon alone
        }
    }

    public void ShowInspect(string text)
    {
        InspectText.Text = text;
        InspectCard.Visibility = Visibility.Visible;
        InspectCard.IsExpanded = true;
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        var key = (string)((ToggleButton)sender).Tag;
        _applying = true;
        ModePicker.SelectedIndex = key == "mp3" ? 1 : 0;
        Select(QualityPicker, key switch { "mp4" => "1080", "small" => "480", _ => "0" });
        Select(ContainerPicker, key is "mp4" or "small" ? "mp4" : "");
        Select(CodecPicker, key == "mp4" ? "h264" : "");
        Select(AudioFormatPicker, "mp3");
        Select(AudioQualityPicker, "0");
        MetaBox.IsChecked = ThumbBox.IsChecked = key == "mp3";
        SubsBox.IsChecked = SkipBox.IsChecked = key == "subs";
        MarkPreset(key);
        // RadioButtons can report its change a moment later: keep the highlight until that has passed.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _applying = false);
        SetProgress(0, Strings.PresetApplied);

        static void Select(ComboBox box, string value) =>
            box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == value);
    }

    public void SetRunning(bool running)
    {
        _running = running;
        DownloadButton.IsEnabled = InspectButton.IsEnabled = _ready && !running;
        CancelButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        if (!running) Bar.Visibility = Visibility.Collapsed;
    }

    /// <summary>A line under the bar. A null percent while running means "working".</summary>
    public void SetProgress(double? percent, string text)
    {
        if (ProgressCard.Visibility == Visibility.Collapsed)
        {
            ProgressCard.Visibility = Visibility.Visible;
            Motion.Enter(ProgressCard);
        }
        StatusText.Text = text;
        Bar.Visibility = _running ? Visibility.Visible : Visibility.Collapsed;
        Bar.IsIndeterminate = percent is null;
        Bar.Value = percent ?? 0;
        PercentText.Text = _running && percent is { } done ? $"{done:0}%" : "";
    }

    private bool ValidUrl()
    {
        if (Uri.TryCreate(UrlBox.Text.Trim(), UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)) return true;
        SetProgress(0, Strings.DownloadBadUrl);
        return false;
    }

    private void Submit()
    {
        if (!ValidUrl()) return;
        var request = Read();
        if (new[] { request.From, request.To }.Any(t => t.Length > 0 && !TimeRegex().IsMatch(t)))
        {
            SetProgress(0, Strings.DownloadBadTime);
            return;
        }
        DownloadClicked?.Invoke(this, request);
    }

    private DownloadRequest Read()
    {
        static bool On(CheckBox b) => b.IsChecked == true;
        static string Text(TextBox b) => b.Text.Trim();
        static int Number(NumberBox b) => double.IsNaN(b.Value) ? 0 : (int)b.Value;
        return new()
        {
            Url = Text(UrlBox), Folder = Folder, AudioOnly = ModePicker.SelectedIndex == 1,
            MaxHeight = int.TryParse(Pick(QualityPicker), out var h) ? h : 0, Container = Pick(ContainerPicker),
            Codec = Pick(CodecPicker), Fps = Pick(FpsPicker),
            AudioFormat = Pick(AudioFormatPicker), AudioQuality = Pick(AudioQualityPicker),
            Subtitles = On(SubsBox), AutoSubtitles = On(AutoSubsBox), EmbedSubtitles = On(EmbedSubsBox), SkipDownload = On(SkipBox),
            SubtitleLanguages = Text(SubLangBox), SubtitleFormat = Pick(SubFormatPicker),
            EmbedMetadata = On(MetaBox), EmbedThumbnail = On(ThumbBox), EmbedChapters = On(ChaptersBox),
            WriteThumbnail = On(ThumbFileBox), WriteInfoJson = On(InfoJsonBox), WriteDescription = On(DescBox),
            WriteComments = On(CommentsBox), WriteLink = On(LinkBox), Sponsors = Pick(SponsorPicker),
            From = Text(FromBox), To = Text(ToBox), ExactCuts = On(ExactBox), SplitChapters = On(SplitBox),
            LiveFromStart = On(LiveStartBox), RemoveChapters = Text(RemoveChaptersBox), WaitSeconds = Number(WaitBox),
            Playlist = On(PlaylistBox), UseArchive = On(ArchiveBox), BreakOnExisting = On(BreakBox), Reverse = On(ReverseBox),
            Random = On(RandomBox), AbortOnError = On(AbortBox), Items = Text(ItemsBox), MaxDownloads = Number(MaxBox),
            DateAfter = Text(AfterBox), DateBefore = Text(BeforeBox), MinSize = Text(MinSizeBox), MaxSize = Text(MaxSizeBox),
            Match = Text(MatchBox), AgeLimit = Number(AgeBox),
            RateLimit = Text(RateBox), ThrottledRate = Text(ThrottleBox), Fragments = Number(FragmentsBox),
            Retries = Number(RetriesBox), SleepSeconds = Number(SleepBox), Timeout = Number(TimeoutBox),
            Gentle = On(GentleBox), Ipv4 = On(Ipv4Box), Proxy = Text(ProxyBox), CookiesBrowser = Pick(CookiesPicker),
            CookiesFile = Text(CookieFileBox).Trim('"'), Impersonate = Pick(ImpersonatePicker),
            NameTemplate = Text(NameBox), SimpleNames = On(SimpleNamesBox), Overwrite = On(OverwriteBox), Mtime = On(MtimeBox),
            NoPart = On(NoPartBox), KeepSource = On(KeepBox), TrimNames = Number(TrimNameBox), Recode = Pick(RecodePicker),
            FormatCode = Text(FormatBox), Extra = Text(ExtraBox)
        };
    }

    private static void Fill(ComboBox box, string selected, params (string Name, string Value)[] choices)
    {
        box.Items.Clear();
        foreach (var (name, value) in choices)
        {
            var item = new ComboBoxItem { Content = name, Tag = value };
            box.Items.Add(item);
            if (value == selected) box.SelectedItem = item;
        }
        if (box.SelectedItem is null) box.SelectedIndex = 0;
    }

    private static string Pick(ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
}
