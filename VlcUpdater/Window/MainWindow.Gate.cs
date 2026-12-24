using Microsoft.UI;
using Microsoft.UI.Xaml;
using VlcUpdater.Services;

namespace VlcUpdater;

/// <summary>
/// Forced releases. The requirement is saved as soon as it is seen, so closing the app or going offline does not
/// get past it. A successful check that no longer finds the tag (you removed it on GitHub) lifts it.
/// </summary>
public sealed partial class MainWindow
{
    private Version? RequiredVersion =>
        (Portable.IsPortable || SelfUpdater.IsInstalledCopy())
        && Version.TryParse(_state.RequiredVersion, out var v) && Net.Normalize(v) > Net.CurrentVersion
            ? Net.Normalize(v) : null;

    /// <summary>Shows or hides the gate to match the saved requirement. True = the app is blocked.</summary>
    private bool RefreshGate()
    {
        var required = RequiredVersion;
        Gate.Visibility = required is null ? Visibility.Collapsed : Visibility.Visible;
        Nav.Visibility = required is null ? Visibility.Visible : Visibility.Collapsed;
        AppTitleBar.IsPaneToggleButtonVisible = required is null;
        PaintCaptionButtons(onGate: required is not null);
        if (required is not null)
            Gate.Show(required, _state.RequiredManual || Portable.IsPortable,
                _selfUpdate?.PageUrl ?? AppConfig.RepoUrl + "/releases/latest");
        return required is not null;
    }

    /// <summary>White window buttons disappear on the orange gate, so they turn black while it is up.</summary>
    private void PaintCaptionButtons(bool onGate)
    {
        var bar = AppWindow.TitleBar;
        Windows.UI.Color? ink = onGate ? Colors.Black : null;
        bar.ButtonForegroundColor = bar.ButtonInactiveForegroundColor = ink;
        bar.ButtonHoverForegroundColor = bar.ButtonPressedForegroundColor = ink;
        Windows.UI.Color? shade = onGate ? Windows.UI.Color.FromArgb(0x33, 0, 0, 0) : null;
        bar.ButtonHoverBackgroundColor = bar.ButtonPressedBackgroundColor = shade;
    }

    /// <summary>The gate's button.</summary>
    private async Task UpdateFromGateAsync()
    {
        if (_state.RequiredManual || Portable.IsPortable)
        {
            OpenUrl(_selfUpdate?.PageUrl ?? AppConfig.RepoUrl + "/releases/latest");
            return;
        }
        await RunGuardedAsync(async () =>
        {
            if (_selfUpdate is { InstallerUrl.Length: > 0 } info) await InstallRequiredAsync(info);
            else await CheckFlowAsync(); // offline earlier: look again
        });
    }

    private async Task InstallRequiredAsync(SelfUpdateInfo info)
    {
        try { await ApplySelfUpdateAsync(info, new Progress<DownloadProgress>(Gate.SetProgress)); }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested) { throw; }
        catch (Exception ex) { Gate.ShowError(Strings.SelfFailed(ex.Message)); }
    }
}
