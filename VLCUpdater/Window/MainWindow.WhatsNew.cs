using Microsoft.UI.Xaml.Controls;
using VLCUpdater.Services;
using VLCUpdater.Views;

namespace VLCUpdater;

/// <summary>
/// What's new dialogs prefer matching notes from main, with release or bundled notes available offline.
/// </summary>
public sealed partial class MainWindow
{
    private string? _promptedThisRun; // updater version already offered during this run (no nagging every 4 hours)

    /// <summary>Shows the notes of a newer updater. True = the user pressed the main button (update / open download page).</summary>
    private async Task<bool> ShowUpdateDialogAsync(SelfUpdateInfo info, bool canInstall)
    {
        var notes = await ReleaseNotes.LoadForVersionAsync(info.Version, info.Notes, Ct);
        var dialog = new WhatsNewDialog(
            Root.XamlRoot,
            Strings.UpdateDialogTitle(info.Version),
            Strings.SelfUpdateRange(info.Version),
            notes.Length > 0 ? notes : Strings.NoNotes,
            canInstall ? Strings.UpdateAndRestart : Strings.OpenDownloadPage,
            Strings.Later, info.Flags, info.PageUrl);
        return await ShowDialogAsync(dialog) == ContentDialogResult.Primary;
    }

    /// <summary>First launch after the updater was updated: show what changed, once. Fresh installs stay quiet.</summary>
    private async Task ShowJustUpdatedAsync()
    {
        var now = Net.CurrentVersion.ToString();
        var before = _state.LastSeenVersion;
        if (before == now) return;

        _state.LastSeenVersion = now;
        StateStore.Save(_state);

        // before == null: a fresh install, or a state file from a version that predates this feature.
        if (before is null || !_state.ShowWhatsNew) return;

        var notes = await ReleaseNotes.LoadCurrentAsync(Ct);
        if (notes.Length == 0) return;

        try
        {
            await ShowDialogAsync(new WhatsNewDialog(Root.XamlRoot, Strings.JustUpdatedTitle(Net.CurrentVersion),
                Strings.JustUpdatedRange(before, now), notes, primary: null, Strings.GotIt, page: AppConfig.RepoUrl + "/releases"));
        }
        catch { /* a dialog must never stop the update check */ }
    }

    /// <summary>The "What's new in this version" link in Settings.</summary>
    private async Task ShowCurrentNotesAsync()
    {
        try
        {
            var notes = await ReleaseNotes.LoadCurrentAsync(Ct);
            await ShowDialogAsync(new WhatsNewDialog(Root.XamlRoot, Strings.WhatsNewTitle(Net.CurrentVersion), $"v{Net.Label(Net.CurrentVersion)}",
                notes.Length > 0 ? notes : Strings.NoNotes, primary: null, Strings.Close));
        }
        catch { }
    }
}
