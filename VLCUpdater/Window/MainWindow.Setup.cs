using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;
using VLCUpdater.Services;
using VLCUpdater.Views;

namespace VLCUpdater;

/// <summary>First-run choices, also available from Settings.</summary>
public sealed partial class MainWindow
{
    private async Task RunSetupAsync()
    {
        static ToggleSwitch Switch(string header, bool on) => new() { Header = header, IsOn = on };
        static StackPanel Option(ToggleSwitch toggle, string hint) => new()
        {
            Spacing = 2,
            Children =
            {
                toggle,
                new TextBlock { Text = hint, TextWrapping = TextWrapping.Wrap, Opacity = 0.7 }
            }
        };
        var auto = Switch("Install VLC updates automatically", _state.AutoUpdate);
        var launch = Switch("Open VLC after an update", _state.LaunchAfterUpdate);
        var protect = Switch("Go back if a new nightly won't start", _state.BrokenBuildProtection);
        var background = Switch("Notify me about new nightlies in the background", _state.BackgroundCheck);
        var backgroundAvailable = !Portable.IsPortable && SelfUpdater.IsInstalledCopy();
        background.IsEnabled = backgroundAvailable;
        var self = Switch("Update the Updater automatically", _state.AutoUpdateSelf);
        var clock = Switch("Use 24-hour time", _state.Use24HourTime);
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
        var more = new StackPanel { Spacing = 12 };
        more.Children.Add(protect);
        more.Children.Add(launch);
        more.Children.Add(installer);
        more.Children.Add(ytDlp);
        more.Children.Add(accent);
        var panel = new StackPanel { Spacing = 16 };
        panel.Children.Add(new TextBlock
        {
            Text = "Choose how updates work on this PC. You can change these options later in Settings.",
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(Option(auto, "Installs a newer nightly when the app checks."));
        panel.Children.Add(Option(background, backgroundAvailable
            ? "Get a notification when the app is closed. You can leave this off."
            : Strings.BackgroundInstalledOnly));
        panel.Children.Add(Option(self, "Keeps VLC Updater current when a new version is available."));
        panel.Children.Add(Option(clock, "Off uses 12-hour time with AM and PM."));
        panel.Children.Add(new Expander
        {
            Header = "More options",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = more
        });
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = _state.SetupDone ? "VLC Updater settings" : "Welcome to VLC Updater",
            Content = new ScrollViewer { Content = panel, MaxHeight = 440 },
            PrimaryButtonText = _state.SetupDone ? "Save changes" : "Save and continue",
            CloseButtonText = _state.SetupDone ? "Cancel" : "Use defaults",
            DefaultButton = ContentDialogButton.Primary
        };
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
            _state.Use24HourTime = clock.IsOn;
            _state.YtDlpEnabled = ytDlp.IsOn;
            _state.YtDlpAsked = true;
            if (accent.SelectedIndex >= 0) _state.AccentColor = accents[accent.SelectedIndex];
        }
        StateStore.Save(_state);
        RefreshDisplayPreferences();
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
