using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using VLCUpdater.Services;

namespace VLCUpdater.Views;

/// <summary>
/// One reusable release-notes dialog. Pass null as <paramref name="primary"/> for a notes-only dialog (just a close
/// button). Show it with ShowAsync(); the result is Primary when the user chose the main action.
/// </summary>
public sealed partial class WhatsNewDialog : ContentDialog
{
    public WhatsNewDialog(XamlRoot root, string heading, string range, string notes, string? primary, string close,
        ReleaseFlags flags = ReleaseFlags.None, string? page = null)
    {
        InitializeComponent();
        XamlRoot = root;

        HeadingText.Text = heading;
        RangeText.Text = range;
        NotesHost.Content = ChangelogRenderer.Build(notes);

        foreach (var (flag, label) in new[]
        {
            (ReleaseFlags.Security, "Security update"), (ReleaseFlags.Force, "Required"),
            (ReleaseFlags.Clear, "Resets saved data"), (ReleaseFlags.Recache, "Re-downloads installers"),
            (ReleaseFlags.Manual, "Manual download")
        })
            if (flags.HasFlag(flag))
                TagRow.Children.Add(new Border
                {
                    Padding = new Thickness(10, 3, 10, 3), CornerRadius = new CornerRadius(12),
                    BorderThickness = new Thickness(1),
                    BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["VnuBrandBrush"],
                    Child = new TextBlock { Text = label, FontSize = 12 }
                });

        if (Uri.TryCreate(page, UriKind.Absolute, out var url))
        {
            SecondaryButtonText = "View on GitHub";
            SecondaryButtonClick += (_, e) =>
            {
                e.Cancel = true;
                try { Elevation.OpenAsUser(url.ToString()); } catch { }
            };
        }

        PrimaryButtonText = primary ?? "";
        CloseButtonText = close;
        DefaultButton = primary is null ? ContentDialogButton.Close : ContentDialogButton.Primary;

        try
        {
            var logo = Path.Combine(AppContext.BaseDirectory, "Assets", "app-logo.png");
            if (File.Exists(logo)) Logo.Source = new BitmapImage(new Uri(logo));
        }
        catch { /* the logo is decoration only */ }
    }
}
