using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using VLCUpdater.Services;
using Windows.ApplicationModel.DataTransfer;

namespace VLCUpdater.Views;

/// <summary>Collects a <see cref="DownloadRequest"/> and shows its progress. It runs nothing itself.</summary>
public sealed partial class YtDlpPanel : UserControl
{
    [GeneratedRegex(@"^(\d+:){0,2}\d+(\.\d+)?$")]
    private static partial Regex TimeRegex();

    private bool _ready, _running;

    public event EventHandler<DownloadRequest>? DownloadClicked;
    public event EventHandler? CancelClicked;
    public event EventHandler? InstallClicked;
    public event EventHandler? ImportClicked;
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
        InspectButton.Click += (_, _) => { if (ValidUrl()) InspectClicked?.Invoke(this, Read() with { Url = Links()[0] }); };
        ImportButton.Click += (_, _) => ImportClicked?.Invoke(this, EventArgs.Empty);
        UrlBox.TextChanged += (_, _) => DownloadButton.Content = Links().Length is > 1 and var n ? $"Download {n} links" : "Download";
        AllowDrop = true;
        DragOver += (_, e) =>
        {
            if (e.DataView.Contains(StandardDataFormats.WebLink) || e.DataView.Contains(StandardDataFormats.Text))
                e.AcceptedOperation = DataPackageOperation.Copy;
        };
        Drop += async (_, e) =>
        {
            try
            {
                var link = e.DataView.Contains(StandardDataFormats.WebLink)
                    ? (await e.DataView.GetWebLinkAsync()).ToString() : await e.DataView.GetTextAsync();
                AddLink(link);
            }
            catch { /* nothing usable was dropped */ }
        };
        var go = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = Windows.System.VirtualKey.Enter, Modifiers = Windows.System.VirtualKeyModifiers.Control };
        go.Invoked += (_, e) => { e.Handled = true; if (DownloadButton.IsEnabled) Submit(); };
        DownloadButton.KeyboardAccelerators.Add(go);
        PreviewButton.Click += (_, _) =>
        {
            CommandBox.Text = YtDlp.Preview(Applicable(Read() with { Url = Links().FirstOrDefault() ?? "" }));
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
                if (clip.Contains(StandardDataFormats.Text)) AddLink(await clip.GetTextAsync());
            }
            catch { /* clipboard busy: nothing to paste */ }
        };
        ModePicker.SelectionChanged += (_, _) =>
        {
            var audio = ModePicker.SelectedIndex == 1;
            AudioRow.Visibility = audio ? Visibility.Visible : Visibility.Collapsed;
            VideoRow.Visibility = audio ? Visibility.Collapsed : Visibility.Visible;
            VideoExtraRow.Visibility = VideoRow.Visibility;
            ShowApplicable();
        };
        foreach (var box in new[] { SubsBox, AutoSubsBox, EmbedSubsBox, PlaylistBox })
        {
            box.Checked += (_, _) => ShowApplicable();
            box.Unchecked += (_, _) => ShowApplicable();
        }
        AudioFormatPicker.SelectionChanged += (_, _) => ShowApplicable();
        FromBox.TextChanged += (_, _) => ShowApplicable();
        ToBox.TextChanged += (_, _) => ShowApplicable();
    }

    /// <summary>Hides the options that would do nothing with the current choices.</summary>
    private void ShowApplicable()
    {
        static Visibility Show(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
        var audio = ModePicker.SelectedIndex == 1;
        var playlist = PlaylistBox.IsChecked == true;

        EmbedSubsBox.Visibility = RecodePicker.Visibility = Show(!audio);
        SubDetail.Visibility = Show(SubsBox.IsChecked == true || AutoSubsBox.IsChecked == true ||
                                    (!audio && EmbedSubsBox.IsChecked == true));
        AudioQualityPicker.Visibility = Show(Pick(AudioFormatPicker) is not ("flac" or "wav" or "best"));
        ExactBox.Visibility = Show(FromBox.Text.Trim().Length > 0 || ToBox.Text.Trim().Length > 0);
        BreakBox.Visibility = ReverseBox.Visibility = RandomBox.Visibility = AbortBox.Visibility =
            ItemsBox.Visibility = MaxBox.Visibility = Show(playlist);
    }

    /// <summary>Hidden choices are kept for next time but not sent to yt-dlp.</summary>
    private static DownloadRequest Applicable(DownloadRequest r)
    {
        var list = r.Playlist;
        return r with
        {
            EmbedSubtitles = !r.AudioOnly && r.EmbedSubtitles,
            Recode = r.AudioOnly ? "" : r.Recode,
            ExactCuts = (r.From.Length > 0 || r.To.Length > 0) && r.ExactCuts,
            BreakOnExisting = list && r.BreakOnExisting, Reverse = list && r.Reverse, Random = list && r.Random,
            AbortOnError = list && r.AbortOnError, Items = list ? r.Items : "", MaxDownloads = list ? r.MaxDownloads : 0
        };
    }

    /// <summary>What is remembered between runs: everything except what belongs to one particular link.</summary>
    public DownloadRequest Options => Read() with { Url = "", Folder = "", From = "", To = "", Items = "" };

    private void Restore(DownloadRequest o)
    {
        Select(QualityPicker, o.MaxHeight.ToString()); Select(ContainerPicker, o.Container);
        Select(CodecPicker, o.Codec); Select(FpsPicker, o.Fps); Select(AudioFormatPicker, o.AudioFormat);
        Select(AudioQualityPicker, o.AudioQuality); Select(SubFormatPicker, o.SubtitleFormat);
        Select(SponsorPicker, o.Sponsors); Select(CookiesPicker, o.CookiesBrowser);
        Select(ImpersonatePicker, o.Impersonate); Select(RecodePicker, o.Recode);

        SubsBox.IsChecked = o.Subtitles; AutoSubsBox.IsChecked = o.AutoSubtitles; EmbedSubsBox.IsChecked = o.EmbedSubtitles;
        SkipBox.IsChecked = o.SkipDownload; MetaBox.IsChecked = o.EmbedMetadata; ThumbBox.IsChecked = o.EmbedThumbnail;
        ChaptersBox.IsChecked = o.EmbedChapters; ThumbFileBox.IsChecked = o.WriteThumbnail;
        InfoJsonBox.IsChecked = o.WriteInfoJson; DescBox.IsChecked = o.WriteDescription;
        CommentsBox.IsChecked = o.WriteComments; LinkBox.IsChecked = o.WriteLink; ExactBox.IsChecked = o.ExactCuts;
        SplitBox.IsChecked = o.SplitChapters; LiveStartBox.IsChecked = o.LiveFromStart; PlaylistBox.IsChecked = o.Playlist;
        ArchiveBox.IsChecked = o.UseArchive; BreakBox.IsChecked = o.BreakOnExisting; ReverseBox.IsChecked = o.Reverse;
        RandomBox.IsChecked = o.Random; AbortBox.IsChecked = o.AbortOnError; GentleBox.IsChecked = o.Gentle;
        Ipv4Box.IsChecked = o.Ipv4; SimpleNamesBox.IsChecked = o.SimpleNames; OverwriteBox.IsChecked = o.Overwrite;
        MtimeBox.IsChecked = o.Mtime; NoPartBox.IsChecked = o.NoPart; KeepBox.IsChecked = o.KeepSource;

        SubLangBox.Text = o.SubtitleLanguages; RemoveChaptersBox.Text = o.RemoveChapters;
        AfterBox.Text = o.DateAfter; BeforeBox.Text = o.DateBefore; MinSizeBox.Text = o.MinSize; MaxSizeBox.Text = o.MaxSize;
        MatchBox.Text = o.Match; RateBox.Text = o.RateLimit; ThrottleBox.Text = o.ThrottledRate; ProxyBox.Text = o.Proxy;
        CookieFileBox.Text = o.CookiesFile; NameBox.Text = o.NameTemplate; FormatBox.Text = o.FormatCode; ExtraBox.Text = o.Extra;

        WaitBox.Value = o.WaitSeconds; MaxBox.Value = o.MaxDownloads; AgeBox.Value = o.AgeLimit;
        FragmentsBox.Value = o.Fragments; RetriesBox.Value = o.Retries; SleepBox.Value = o.SleepSeconds;
        TimeoutBox.Value = o.Timeout; TrimNameBox.Value = o.TrimNames;
    }

    private static void Select(ComboBox box, string value)
    {
        if (box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == value) is { } item) box.SelectedItem = item;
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
        if (s.DownloadOptions is { } options) Restore(options);
        ShowApplicable();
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
        ShowApplicable();
        // RadioButtons can report its change a moment later: keep the highlight until that has passed.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _applying = false);
        SetProgress(0, Strings.PresetApplied);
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
        PercentText.Text = _running && percent is { } done ? $"{Math.Floor(done):0}%" : "";
    }

    private string[] Links() => UrlBox.Text.Split(['\r', '\n', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray();

    private void AddLink(string link) => UrlBox.Text = string.Join("\r", Links().Append(link.Trim()));

    public void SetLinks(IEnumerable<string> links) => UrlBox.Text = string.Join("\r", links);

    /// <summary>Adds the web links from a text file; other lines (notes, # comments) are skipped.</summary>
    public void ImportLinks(IEnumerable<string> lines)
    {
        var found = lines.Select(l => l.Trim())
            .Where(l => l.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || l.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        SetLinks(Links().Concat(found).Distinct());
        SetProgress(0, found.Length > 0 ? $"Imported {found.Length} link(s)." : "No web links found in that file.");
    }

    private readonly List<string> _recent = [];

    public void AddRecent(string file)
    {
        _recent.Insert(0, Path.GetFileName(file));
        RecentText.Text = string.Join("\n", _recent.Take(10));
        RecentCard.Visibility = Visibility.Visible;
    }

    private bool ValidUrl()
    {
        var links = Links();
        if (links.Length > 0 && links.All(l => Uri.TryCreate(l, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))) return true;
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
        DownloadClicked?.Invoke(this, Applicable(request) with { Url = string.Join('\n', Links()) });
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
