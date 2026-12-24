using Microsoft.UI.Xaml.Controls;
using VlcUpdater.Services;
using VlcUpdater.Views;

namespace VlcUpdater;

/// <summary>Questions for the user, and closing VLC before an install. Wording lives in Strings.cs.</summary>
public sealed partial class MainWindow
{
    /// <summary>Two-button dialog. Returns true if the main button was pressed.</summary>
    private async Task<bool> ConfirmAsync(string title, string body, string yes, bool yesIsDefault = false) =>
        await ShowDialogAsync(new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = title,
            Content = body,
            PrimaryButtonText = yes,
            CloseButtonText = Strings.Cancel,
            DefaultButton = yesIsDefault ? ContentDialogButton.Primary : ContentDialogButton.Close
        }) == ContentDialogResult.Primary;

    private Task<bool> ConfirmArchSwitchAsync(VlcArch from, VlcArch to) =>
        ConfirmAsync(Strings.SwitchDialogTitle(to), Strings.SwitchDialogBody(from, to), Strings.InstallArch(to));

    /// <summary>
    /// Force closes any VLC, without asking. A process that survives (another user's, say) doesn't block the install.
    /// Returns true if VLC had a window open, so only then is it reopened afterwards.
    /// </summary>
    private async Task<bool> CloseVlcAsync()
    {
        if (!VlcProcess.IsRunning()) return false;

        var hadWindow = VlcProcess.HasWindow();
        Status.Set(Strings.ClosingVlc, Strings.ClosingVlcDetail, Phase.Working);
        Status.SetBar(true);
        VlcProcess.Kill();
        await VlcProcess.WaitForExitAsync(AppConfig.VlcKillPolls, AppConfig.VlcKillPollMs, Ct);
        return hadWindow;
    }
}
