using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using VLCUpdater.Services;
using Windows.ApplicationModel.DataTransfer;

namespace VLCUpdater.Views;

/// <summary>
/// Shows a commit list. Call exactly one of ShowNone / ShowLoading / Show / ShowError. The filter bar (text box + "hide
/// merges and translations") only appears with a list and re-draws it from the commits already loaded: no network.
/// </summary>
public sealed partial class ChangesPanel : UserControl
{
    private ChangeRange? _range;
    private Changelog? _log;

    private bool _hideNoise;
    public bool HideNoise { set { _hideNoise = value; Render(); } }

    public ChangesPanel()
    {
        InitializeComponent();
        ShowNone();
    }

    public void ShowNone() => Message("", Strings.ChangesNone);

    public void ShowLoading(ChangeRange range) => Message(range.Label, Strings.ChangesLoading);

    public void ShowError(string why) => Message(Strings.WhatsNew, Strings.ChangesFailed(why));

    public void Show(ChangeRange range, Changelog log)
    {
        _range = range;
        _log = log;
        GitLabLink.NavigateUri = Net.IsWebLink(log.CompareUrl) ? new Uri(log.CompareUrl) : null;
        GitLabLink.Visibility = GitLabLink.NavigateUri is null ? Visibility.Collapsed : Visibility.Visible;
        FilterBar.Visibility = log.Commits.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Render();
    }

    private static void CopyText(string text)
    {
        try
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
        }
        catch { /* clipboard busy: nothing to do */ }
    }

    private async void CopyListLink_Click(object sender, RoutedEventArgs e)
    {
        if (_log is not { } log) return;
        var hide = _hideNoise;
        var lines = log.Commits.Where(c => CommitFilter.Matches(c, FilterBox.Text, hide)).Select(c => $"{c.ShortId} {c.Title}");
        CopyText(string.Join("\n", lines));

        CopyIcon.Glyph = Icons.Check;
        await Task.Delay(1500);
        CopyIcon.Glyph = "\uE8C8";
    }

    private void FilterBox_TextChanged(object sender, TextChangedEventArgs e) => Render();

    /// <summary>Draws the header and the commits that pass the filter.</summary>
    private void Render()
    {
        if (_range is not { } range || _log is not { } log) return;

        var hide = _hideNoise;
        var filtering = CommitFilter.IsActive(FilterBox.Text, hide);
        var shown = log.Commits.Where(c => CommitFilter.Matches(c, FilterBox.Text, hide)).ToList();

        HeaderText.Text = range.Label;
        SubText.Text = Format.Join($"{range.FromFolder}  \u2192  {range.ToFolder}",
            filtering ? Strings.CommitsMatching(shown.Count, log.Commits.Count) : Strings.CommitCount(log.Total));

        CommitList.Children.Clear();
        if (log.Approximate) AddNote(Strings.ChangesApprox);
        if (log.Commits.Count == 0) AddNote(Strings.ChangesEmpty);
        else if (shown.Count == 0) AddNote(Strings.ChangesNoMatch);

        foreach (var (area, commits) in CommitGroups.Group(shown))
        {
            CommitList.Children.Add(AreaHeader(area, commits.Count));
            foreach (var c in commits) CommitList.Children.Add(CommitRow(c));
        }

        if (log.Total > log.Commits.Count)
            AddNote(filtering ? Strings.ChangesFilterCapped(log.Commits.Count, log.Total) : Strings.ChangesCapped(log.Commits.Count, log.Total));
    }

    // ---------- helpers ----------

    private void Message(string header, string body)
    {
        _range = null;
        _log = null;
        FilterBar.Visibility = Visibility.Collapsed;
        HeaderText.Text = header;
        SubText.Text = "";
        GitLabLink.Visibility = Visibility.Collapsed;
        CommitList.Children.Clear();
        AddNote(body);
    }

    private void AddNote(string text) =>
        CommitList.Children.Add(new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            Style = (Style)Application.Current.Resources["VnuLabel"]
        });

    private static Brush Theme(string key) => (Brush)Application.Current.Resources[key];

    /// <summary>A small rounded tag: the count beside an area name, and each commit's ID.</summary>
    private static Border Pill(TextBlock text) => new()
    {
        Child = text,
        Padding = new Thickness(7, 1, 7, 2),
        CornerRadius = (CornerRadius)Application.Current.Resources["VnuChipRadius"],
        Background = Theme("CardBackgroundFillColorSecondaryBrush"),
        VerticalAlignment = VerticalAlignment.Center
    };

    private static UIElement AreaHeader(string area, int count)
    {
        // Strings.AreaHeader gives "Name · 7": show the name, with the count in a tag.
        var name = Strings.AreaHeader(area, count).Split(Format.Dot)[0];
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(10, 10, 0, 4) };
        row.Children.Add(new TextBlock { Text = name, Style = (Style)Application.Current.Resources["VnuSectionTitle"], VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(Pill(new TextBlock { Text = count.ToString(), FontSize = 11, Opacity = 0.8 }));
        return row;
    }

    private static UIElement CommitRow(CommitInfo c)
    {
        var menu = new MenuFlyout();
        var copyId = new MenuFlyoutItem { Text = Strings.CopyId };
        copyId.Click += (_, _) => CopyText(c.ShortId);
        var copyTitle = new MenuFlyoutItem { Text = Strings.CopyTitle };
        copyTitle.Click += (_, _) => CopyText(c.Title);
        menu.Items.Add(copyId);
        menu.Items.Add(copyTitle);
        if (Net.IsWebLink(c.Url) && Uri.TryCreate(c.Url, UriKind.Absolute, out var link))
        {
            var copyLink = new MenuFlyoutItem { Text = Strings.CopyLink };
            copyLink.Click += (_, _) => CopyText(link.ToString());
            menu.Items.Add(copyLink);
        }

        var title = new TextBlock { Text = c.Title, TextWrapping = TextWrapping.Wrap };
        UIElement head = Net.IsWebLink(c.Url) && Uri.TryCreate(c.Url, UriKind.Absolute, out var uri)
            ? new HyperlinkButton { Padding = new Thickness(0), NavigateUri = uri, Content = title, HorizontalAlignment = HorizontalAlignment.Left }
            : title;

        var meta = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        meta.Children.Add(Pill(new TextBlock { Text = c.ShortId, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 11, Opacity = 0.75 }));
        meta.Children.Add(new TextBlock
        {
            Text = Format.Join(c.Author, c.Date?.ToString("MMM d, h:mm tt", System.Globalization.CultureInfo.InvariantCulture)),
            Style = (Style)Application.Current.Resources["VnuLabel"],
            VerticalAlignment = VerticalAlignment.Center
        });

        var content = new StackPanel { Spacing = 3 };
        content.Children.Add(head);
        content.Children.Add(meta);

        // A transparent background makes the whole row respond to the pointer, not only the text.
        var clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var row = new Border { Child = content, Padding = new Thickness(10, 7, 10, 8), CornerRadius = new CornerRadius(8), Background = clear };
        row.PointerEntered += (_, _) => row.Background = Theme("SubtleFillColorSecondaryBrush");
        row.PointerExited += (_, _) => row.Background = clear;
        row.ContextFlyout = menu; // right-click a commit to copy its ID, title or link
        return row;
    }
}
