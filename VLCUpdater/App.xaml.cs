using Microsoft.UI.Xaml;
using VLCUpdater.Services;

namespace VLCUpdater;

/// <summary>
/// Startup only. Decides: background run (no window), a notification's Skip/Remind button (no window),
/// already open (focus it), or show MainWindow.
/// </summary>
public partial class App : Application
{
    private Window? _window;

    public App()
    {
        InitializeComponent();
#if DEBUG
        AppConfig.Validate(); // a bad constant fails here, not halfway through an install
#endif

        // Keep the window alive for runtime UI errors, but don't swallow startup crashes into a windowless process.
        UnhandledException += (_, e) =>
        {
            CrashLog.Write(e.Exception);
            e.Handled = _window is not null;
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            CrashLog.Write(e.Exception);
            e.SetObserved();
        };
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var commandLineArgs = Environment.GetCommandLineArgs();

        // The optional scheduled task starts us with --background-check: no window, check, maybe notify, exit.
        if (BackgroundCheck.IsBackgroundRun(commandLineArgs))
        {
            await RunBackgroundCheckAsync();
            return;
        }

        // A notification button: ":update", ":skip?build=..." or ":snooze?build=..." (see LaunchIntent.cs).
        // With no window open, the two quiet ones are recorded and the app exits.
        var intent = LaunchIntent.Parse(commandLineArgs);
        Action? quiet = intent switch
        {
            LaunchIntent.Skip skip => () => LaunchIntent.ApplySkip(skip.Build),
            LaunchIntent.Snooze snooze => () => LaunchIntent.ApplySnooze(snooze.Build),
            LaunchIntent.None or LaunchIntent.Open or LaunchIntent.Update => null,
        };
        if (quiet is not null && !SingleInstance.IsRunning())
        {
            try
            {
                quiet();
            }
            catch (Exception ex)
            {
                CrashLog.Write(ex);
            }

            // Application.Exit() is a no-op in WinUI 3 before any window is opened.
            Environment.Exit(0);
            return;
        }

        LaunchIntent.Current = intent;

        if (!SingleInstance.TryAcquire())
        {
            if (Elevation.IsElevated) SingleInstance.ExplainAlreadyOpen();
            else SingleInstance.FocusExisting();

            Environment.Exit(0);
            return;
        }

        DataReset.RunIfDue();
        _window = new MainWindow();
        _window.Closed += (_, _) => _window = null;
        _window.Activate();
    }

    private static async Task RunBackgroundCheckAsync()
    {
        try
        {
            using var cts = new CancellationTokenSource(AppConfig.BackgroundMaxDuration);

            // A pending #clear# waits for the window.
            var state = StateStore.Load();
            if (!SingleInstance.IsRunning() && !DataReset.IsDue(state) &&
                BackgroundCheck.ShouldRunScheduled(state, DateTime.UtcNow))
                await BackgroundRun.RunAsync(notify: true, cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Timed out; try again on the next scheduled run.
        }
        catch (Exception ex)
        {
            // Consider filtering expected offline/rate-limit errors if you don't want them in CrashLog.
            CrashLog.Write(ex);
        }
        finally
        {
            // Application.Exit() does not terminate a windowless WinUI 3 process.
            Environment.Exit(0);
        }
    }
}
