using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;
using VLCUpdater.Services;
using VLCUpdater.Views;

namespace VLCUpdater;

/// <summary>The multi-step first-run setup. Also reachable from Settings.</summary>
public sealed partial class MainWindow
{
    private async Task RunSetupAsync()
    {
        static ToggleSwitch Switch(string header, bool on) => new() { Header = header, IsOn = on };
        var auto = Switch("Install VLC updates automatically", _state.AutoUpdate);
        var launch = Switch("Open VLC after an update", _state.LaunchAfterUpdate);
        var protect = Switch("Go back if a new nightly won't start", _state.BrokenBuildProtection);
        var background = Switch("Notify me about new nightlies in the background", _state.BackgroundCheck);
        var self = Switch("Update the Updater automatically", _state.AutoUpdateSelf);
        var ytDlp = Switch("Use yt-dlp features (if installed)", _state.YtDlpEnabled);
        var installer = new InstallerOptions();
        installer.Load(_state.RunInstallerMyself, _state.KeepInstallerIn);
        var accent = new RadioButtons { Header = "Accent color" };
        List<string> accents = ["system", "orange"];
        accent.Items.Add("Windows accent");
        accent.Items.Add("Orange");
        if (!accents.Contains(_state.AccentColor))
        {
            accents.Add(_state.AccentColor); // someone who picked another color isn't forced to change it
            accent.Items.Add("Keep my current color");
        }
        accent.SelectedIndex = accents.IndexOf(_state.AccentColor);
        (string Title, string Text, FrameworkElement[] Switches)[] pages =
        [
            ("Welcome to VLC Updater", "A few quick choices. Everything can be changed later in Settings.", []),
            ("VLC updates", "How should new nightlies be handled?", [auto, protect, launch, background]),
            ("The installer", "VLC installs silently unless you choose to run its installer yourself.", [installer]),
            ("Updater and extras", "Updates for the Updater, and yt-dlp.", [self, ytDlp]),
            ("Look", "Pick a color. You can change it in Settings.", [accent]),
            ("All set", "Press Finish to save and check for the latest VLC nightly.", [])
        ];

        var page = 0;
        var panel = new StackPanel { Spacing = 12, MinWidth = 380 };
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, Content = panel,
            CloseButtonText = "Skip setup", DefaultButton = ContentDialogButton.Primary
        };
        void Show()
        {
            var p = pages[page];
            dialog.Title = p.Title;
            panel.Children.Clear();
            panel.Children.Add(new TextBlock { Text = $"Step {page + 1} of {pages.Length}. {p.Text}", TextWrapping = TextWrapping.Wrap });
            foreach (var s in p.Switches) panel.Children.Add(s);
            dialog.PrimaryButtonText = page == pages.Length - 1 ? "Finish" : "Next";
            dialog.SecondaryButtonText = page > 0 ? "Back" : "";
        }
        dialog.PrimaryButtonClick += (_, e) => { if (page < pages.Length - 1) { e.Cancel = true; page++; Show(); } };
        dialog.SecondaryButtonClick += (_, e) => { e.Cancel = true; page--; Show(); };
        Show();
        var finished = await ShowDialogAsync(dialog) == ContentDialogResult.Primary;

        _state.SetupDone = true;
        var backgroundChanged = finished && background.IsOn != _state.BackgroundCheck;
        if (finished)
        {
            _state.AutoUpdate = auto.IsOn;
            _state.LaunchAfterUpdate = launch.IsOn;
            _state.BrokenBuildProtection = protect.IsOn;
            _state.RunInstallerMyself = installer.RunMyself;
            _state.KeepInstallerIn = installer.KeepIn;
            _state.BackgroundCheck = background.IsOn;
            _state.AutoUpdateSelf = self.IsOn;
            _state.YtDlpEnabled = ytDlp.IsOn;
            _state.YtDlpAsked = true;
            if (accent.SelectedIndex >= 0) _state.AccentColor = accents[accent.SelectedIndex];
        }
        StateStore.Save(_state);
        Settings.Load(_state);
        ApplyAccent();
        if (_started && finished) await ApplyYtDlpEnabledAsync();
        if (backgroundChanged) await ApplyBackgroundSwitchAsync(_state.BackgroundCheck);
    }
}

/// <summary>
/// First run with VLC already installed: the updater has no record of which nightly that is, so it asks once.
/// Yes = the newest. No = install the newest. "I don't know" = help find the build date in VLC's About box;
/// "Skip this" (or a date that matches nothing) installs the newest, because a possibly-old build is the riskier guess.
/// The question is asked again on the next launch if nothing was installed or recorded. Wording lives in Strings.cs.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The nightly that is installed, or null when it isn't known and the newest should be installed.</summary>
    private async Task<string?> IdentifyInstalledAsync(BuildInfo latest, VlcArch target, IReadOnlyList<string> folders)
    {
        var result = await ShowDialogAsync(new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = Strings.FirstRunQuestion,
            Content = Strings.FirstRunQuestionBody(latest.Folder, target),
            PrimaryButtonText = Strings.AnswerYes,
            SecondaryButtonText = Strings.AnswerNo,
            CloseButtonText = Strings.AnswerUnsure,
            DefaultButton = ContentDialogButton.Close // Enter never installs anything from here
        });

        if (result == ContentDialogResult.Primary) return latest.Folder;
        if (result == ContentDialogResult.Secondary) return null;

        var dialog = new BuildDateDialog(Root.XamlRoot, folders);
        dialog.OpenVlcRequested += (_, _) =>
        {
            try { VlcProcess.Launch(); } catch { /* they can open it themselves */ }
        };
        return await ShowDialogAsync(dialog) == ContentDialogResult.Primary ? dialog.Matched : null;
    }
}
