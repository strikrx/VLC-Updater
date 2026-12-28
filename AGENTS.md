# VLC Updater development guide

WinUI 3 app for keeping VLC's nightly build current. Targets .NET 11, Windows App SDK 2.x and Windows 10 1809 (build 17763) or newer. x64 and ARM64 are enabled by default.
Personal tool for 1-2 PCs: keep it small, stable and quiet. Fixing and polishing beats adding features nobody asked for.
Repo and releases: https://github.com/strikrx/VLC-Updater (`AppConfig.Repo`).
This file is a guide, not a contract. Open the file you need (see the map) instead of reading the whole repo.

## 1. Ground rules
Use judgment. Everything below is a default; break one when the task clearly needs it and mention it in your summary.
* **Safety first.** Rules marked **(keep)** protect users or releases. Other guidance is flexible.
* **(keep) Launch links are untrusted input.** Anything can open `vlcupdater:...`. `LaunchIntent` accepts only known actions and a build
  name like `yyyyMMdd-HHmm`; a link should never do more than the app would do when opened normally.
* **(keep) Saving installers is off by default.** When it is on, keep `AppConfig.CacheKeepChoices` at 2 or more and let `PruneCache` protect the current and previous build. When off, Undo downloads again.
* **(keep) Installers are pinned** (`InstallerCache.PinAsync`) from the last hash check until they have run. Don't launch one without it.
* **(keep) Installer sync:** names in `Config/AppConfig.cs` marked "keep in sync with installer.iss" (task name, AUMID, uninstall key) must match `installer/installer.iss`.
  The `AppId` GUID and the AUMID never change, or old installs and notifications break.
* **(keep) VLC settings:** don't touch `%APPDATA%\vlc` from code.
* **Dependencies:** versions live in `Directory.Packages.props` (central package management). When you add or touch a package, look up the real
  latest stable version instead of guessing; leave things that are already unpinned (workflow `@main` actions, pip packages) unpinned.
  Dependabot handles routine bumps. Upgrading the Windows App SDK is fine when asked or needed; Dependabot groups it with the Windows SDK build tools.
* **Version:** the single source is `VERSION` (`MAJOR.MINOR`, plus `.PATCH` only when not 0, never `.0.0`; the major number follows the year: 27.x). Bump it when asked or when shipping.
* **Build revisions:** for a small follow-up to a release, add `-rN` instead of a longer version: `27.8` → `27.8-r1` → `27.8-r2` → `27.8.1`.
  1. Set `VERSION` to e.g. `27.8-r1` and make the first line of `CHANGELOG.md` `# What's new in 27.8-r1`.
  2. Leave the default versions in `VLCUpdater.csproj` and `installer/installer.iss` at the base (`27.8`). CI passes the real number.
  3. Run Build & Release. Tag and file names use the label (`v27.8-r1`); .NET and Windows use `27.8.0.1`.
  In code, compare `Version` values and show them with `Net.Label`. Never show a raw `Version`. Apps older than 27.8 ignore the revision part.
* **(keep) Name:** files, folders and namespaces are `VLCUpdater`. The single-instance mutex and the AUMID keep the old spelling `VlcUpdater`, because changing them breaks installed copies.
* **Full build:** `full-build.yml` works for any version, always publishes a release, and runs heavy tests on x64 and ARM64. It is slow and rarely used; `build.yml` is the everyday one.
  A change to the release steps in one of the two files usually belongs in the other too.
* **CHANGELOG.md:** holds the notes of the version in `VERSION` only, in short plain English. Update it when users would notice a change.
  First line `# What's new in X.Y.Z`, then `## New`, `## Improved`, `## Fixed` (skip empty ones). It feeds the in-app "What's new" dialog
  and the top of the GitHub release, and CI checks the first line.
* **Workflows:** edit `.github/workflows/` freely when the task touches CI, the release or the build inputs. Otherwise leave them alone.
* **Removing a feature:** remove all of it (code, strings, config, docs, changelog). Leftovers are what break CI.

* **(keep) Release tags:** `ReleaseTags.cs` and the "Write release notes" step in `build.yml` must agree.
* **Versions list:** when you change any dependency version, update `.github/DEPENDENCIES.md` and say so in your summary (Dependabot bumps are exempt from the summary).

## 2. Where to change things (the map)
| I want to…                                   | Edit only this                              |
|----------------------------------------------|---------------------------------------------|
| Change a URL, size, count, timeout, task name | `VLCUpdater/Config/AppConfig.cs`    |
| Reword a status line, dialog or note          | `Config/Strings.cs`                         |
| Change a color, radius or opacity             | `Theme/Tokens.xaml`                         |
| Change a shared look (card, label, mono)      | `Theme/Styles.xaml`                         |
| Change a glyph used in code                   | `Config/Format.cs`                           |
| Change how dates/sizes/times display          | `Config/Format.cs`                          |
| Add or change a setting                       | `Services/App/AppState.cs` + `Views/Settings/SettingsPanel.xaml(.cs)` |
| Change the status card                        | `Views/Home/StatusCard.xaml(.cs)`                |
| Change the 3 tiles                            | `Views/Home/BuildTiles.xaml(.cs)`, `Views/Home/Tile.xaml(.cs)` |
| Change the commits list                       | `Views/Home/ChangesPanel.xaml(.cs)` + `Window/MainWindow.Check.cs`; area grouping in `Services/Updates/ChangelogService.cs` |
| Change the Builds tab (rollback, cache)       | `Views/Builds/BuildsPanel.xaml(.cs)`               |
| Change bottom buttons                         | `Views/Home/ActionBar.xaml(.cs)`                 |
| Add a page | `Window/MainWindow.xaml` (NavigationViewItem + panel) + one line in `Nav_SelectionChanged` |
| Change forced updates / data reset | `Window/MainWindow.SelfUpdate.cs`, `Views/Dialogs/UpdateGate.xaml(.cs)`, `Services/App/DataReset.cs`, `Services/Updates/ReleaseTags.cs` |
| Change the check / install / self-update flow | `Window/MainWindow.Check.cs` / `.Install.cs` / `.SelfUpdate.cs` |
| Change window look, size, icon choice         | `Window/MainWindow.Chrome.cs`                      |
| Change VLC channel discovery / download       | `Services/Updates/UpdateService.cs`, `Services/Updates/Downloader.cs`|
| Change updater self-update (incl. pre-releases) | `Services/Updates/SelfUpdater.cs`                 |
| Change the "updater is ready" banner          | `Views/Dialogs/UpdateBanner.xaml(.cs)`, `Window/MainWindow.SelfUpdate.cs` |
| Change the background notification            | `Services/Background/BackgroundRun.cs` (what it says), `Services/Background/Toast.cs` (toast XML) |
| Change the background schedule / task         | `Services/Background/ScheduledTask.cs`, `AppConfig.Background*` |
| Change publication estimates or smart retries | `Config/Format.cs` (`Nightly`), `Services/Background/`, `Config/AppConfig.cs` |
| Change first-run setup or startup motion      | `Window/MainWindow.Setup.cs`, `Window/MainWindow.xaml.cs`, `Views/Home/StatusCard.xaml.cs` (`Motion`) |
| Change a NuGet version or add a package       | `Directory.Packages.props` (versions) + `VLCUpdater/VLCUpdater.csproj` (references) |
| Change dependency update rules                | `.github/dependabot.yml`                    |
| Change shared build settings (C# version, nullable, audit) | `Directory.Build.props`, `.editorconfig` |
| Redraw the app icon                           | `tools/make_icons.py`, then run it          |
| Reword the release notes / what's new dialog  | `CHANGELOG.md` (text), `Views/Dialogs/WhatsNewDialog.xaml(.cs)`, `Views/Dialogs/ChangelogRenderer.cs` (Markdown subset) |
| Change when the what's new dialogs appear     | `Window/MainWindow.WhatsNew.cs`, `Window/MainWindow.SelfUpdate.cs` |
| Change portable behaviour                     | `Services/App/Platform.cs` (marker file, data folder); CI "Package portable zip" step |
| Change skip-build / install history           | `Window/MainWindow.Check.cs`, `Window/MainWindow.Install.cs`, `Views/Home/ActionBar.xaml(.cs)`, `Views/Builds/BuildsPanel.xaml(.cs)` |
| Change "Undo last update"                     | `Window/MainWindow.Install.cs`, `Views/Home/ActionBar.xaml(.cs)` (needs `PreviousBuild/Hash/Arch` in `AppState`) |
| Change how VLC is closed before an install | `Window/MainWindow.Install.cs`; poll times in `Config/AppConfig.cs` |
| Change the yt-dlp tab (downloads) | `Views/YtDlp/YtDlpPanel.xaml(.cs)`, `Window/MainWindow.YtDlp.cs`, `Services/YtDlp/YtDlp.cs` (`BuildArgs`) |
| Change yt-dlp updating / channels | `Services/YtDlp/`, `Window/MainWindow.YtDlp.cs`, `Views/YtDlp/YtDlpCard.xaml(.cs)` |
| Change the first-run "Is this the latest?" question | `Window/MainWindow.Setup.cs`, `Window/MainWindow.Check.cs`; date help in `Views/Dialogs/BuildDateDialog.xaml(.cs)`, `Config/BuildDate.cs` |
| Change the red/green changed digits            | `Window/MainWindow.Chrome.cs`, `Config/Format.cs`, `Views/Home/BuildTiles.xaml.cs` |
| Change administrator-only tools                | `Services/Vlc/AdminTools.cs`, `Services/App/Platform.cs`, `Views/Settings/AdminCard.xaml(.cs)`, `Window/MainWindow.Install.cs` |
| Change the website / docs / FAQ (only when asked) | `site/` (Vercel, `vlc.devs.surf`); app side: `AppConfig.SiteUrl`, `Views/Dialogs/SiteWindow.cs` |
| Show a dialog                                  | always through `ShowDialogAsync` (`Window/MainWindow.Chrome.cs`) |
| Change notification buttons / launch links    | `Services/Background/BackgroundRun.cs` (buttons), `Services/Background/LaunchIntent.cs` (links), `App.xaml.cs`, `Window/MainWindow.xaml.cs` |
| Change the Changes filter                     | `Services/Updates/ChangelogService.cs` (rules), `Views/Home/ChangesPanel.xaml(.cs)` |
| Change the activity log (Builds tab list)     | `Services/App/ActivityLog.cs` (file + list), `Window/MainWindow.Chrome.cs` (what gets logged), `Views/Home/StatusCard.xaml.cs` (`Settled` event), `Views/Builds/BuildsPanel.xaml(.cs)` |
| Change "Pause automatic installs"             | `Services/App/AppState.cs` (`AutoUpdatePausedUntil`), `Window/MainWindow.Check.cs`, `Views/Settings/SettingsPanel.xaml(.cs)`, `Window/MainWindow.Chrome.cs` (reset); choices in `AppConfig.PauseChoiceDays` |
| Change the background check's etiquette (snooze, one toast) | `Services/Background/BackgroundCheck.cs` (snooze), `Services/Background/BackgroundRun.cs` (`Announce`), `AppConfig.Background*` |
| Change keep-on-top, check interval, reset settings, stop skipping | `Window/MainWindow.Chrome.cs`, `Views/Settings/SettingsPanel.xaml(.cs)`, `Views/Builds/BuildsPanel.xaml(.cs)` |
| Change how many installers are cached         | `AppConfig.CacheKeepChoices`, `Views/Builds/BuildsPanel.xaml(.cs)`, `Window/MainWindow.Install.cs` (`PruneCache`) |

## 3. Structure (guidelines, keep it cheap for the next agent)
* **Folders:** `Views/` is split by page (`Home`, `Builds`, `Settings`, `YtDlp`, `Dialogs`), namespaces stay `VLCUpdater.Views`. `MainWindow` lives in `Window/`. The installer and its images are in `installer/`.
* **(keep) 100 files max** in the repository. Add to an existing file before creating a small one.
* **(keep) `site/` stays out of uploads.** When handing over or uploading the repository's files, leave out the whole `/site` folder:
  it counts toward the 100-file upload limit even when unchanged. Include it only when the task asked to update the site. The site is not updated often.
* **Small files.** Under ~150 lines is nice; consider splitting past ~250 (partial class for `MainWindow`, new `UserControl` for UI). One topic per file.
* **Views stay simple.** A view exposes a few public methods/events (`Set…`, `Show…`, `…Clicked`) and doesn't reach into another view's controls. `MainWindow` connects views.
* **Keep logic out of XAML code-behind.** Network, files, registry and processes belong in `Services/`.
* **Avoid magic values inline.** URLs and numbers go to `AppConfig`, runtime messages to `Strings`, colors to `Tokens.xaml`. Static labels (button text, tab names, setting titles) stay in the `.xaml` next to the control.
* **Services have no UI.** They take a `CancellationToken` and `IProgress<T>` and never show dialogs.
* **File headers** (`///` or `<!-- -->`) are welcome on non-trivial files; keep them true when you edit.
* **Settings:** add a property with a default to `AppState` so old state.json files keep working. Prefer fewer settings.
* **Errors:** user-facing failures normally go through `Status.Set(..., Phase.Bad)` via `RunGuardedAsync`.
* **Modern C#:** the project builds with C# 15 (`LangVersion` latest). File-scoped namespaces, collection expressions, primary constructors, `[GeneratedRegex]` and
  `[LibraryImport]`-style source generators are all welcome in code you are touching anyway. No need for drive-by rewrites.
* `ImplicitUsings` and `Nullable` are on (in `Directory.Build.props`). Warnings are not errors, but try not to add new ones.

## 3b. Verify
* Build: `dotnet build VLCUpdater -c Release -p:Platform=x64` (needs the Windows SDK; Windows only).
* If you cannot build, say so rather than claiming it compiles. Check that XAML is well-formed and every `x:Name`, handler and member you call exists. Search for leftovers of anything you removed.
* Smoke test by eye: opens, checks, tiles fill, Home, Builds and Settings switch, Settings toggles persist across restart.
* Portable: create `portable.flag` next to the exe; state must then appear in `Data\`, and no scheduled task may be created.
* What's new: with an older `LastSeenVersion` in state.json the post-update dialog shows once; "What's new in this version" in Settings always opens it.

## 4. Design language (the look to aim for)
**Feel:** calm, dark-friendly Windows 11 utility. Native controls, one warm accent, generous space, no decoration that doesn't carry information.

**Color** (all in `Theme/Tokens.xaml`; avoid hard-coding)
* Use one accent for progress, working and download icons, and primary actions. The Windows accent is the default. Orange `#FF8800` is also available.
* Use green `#6CCB5F` for good, amber `#C98A00` for warnings and red `#FF6B6B` for errors. The icon badge uses the same color at 20% (`…TintBrush`).
* The window is flat OLED black (`VnuWindowBackgroundBrush`, set on the root grid) and the app is always dark (`RequestedTheme="Dark"` in `App.xaml`). Black is the default; Mica and Acrylic are opt-in (Mica shifts shade when focus changes). Cards and controls take their fills from Windows theme resources (`CardBackgroundFillColorDefaultBrush`, etc.).

**Shape & space**
* Cards: `VnuCard` (radius 12, 1px card stroke, padding 16; status card 20; tiles 16,12).
* Page padding 24 sides / 20 bottom; 12 between blocks; 8 between buttons; 10–14 inside cards.
* Window 920×760 DIP, resizable and maximizable (snap layouts); never taller than the screen.

**Type**
* Headline: `SubtitleTextBlockStyle`. Body: default. Meta/hints: `VnuLabel` (12px, 60% opacity). Build numbers: `VnuNumber` (Segoe UI Variable, even-width digits).
* Section labels in tiles are UPPERCASE `VnuLabel`; everything else is sentence case. Use `…` (not `...`) and `→` for "from → to". Join meta with ` · ` (`Format.Join`).

**Layout**
* WinUI `TitleBar`, then `NavigationView` (Home · Builds · Settings). Banner, notice and status card sit above the page; the action bar below.
* One accent button on screen. Settings are native `Expander` groups. Hide controls that don't apply.

**Voice**
* Short, calm, plain English. Say what happened and what to do next. No exclamation marks, no jargon, no blame. Errors show the real reason in the detail line.

**Motion:** use built-in transitions and a short staggered entrance on the main blocks at startup. Respect Windows animation preferences. Nothing loops or bounces. Progress is a bar plus a text line (`12 MB of 40 MB · 6 MB/s · 8s left`).

**Setup:** focus the first screen on everyday choices. Put optional controls under More options, retain existing choices when reopening setup, and keep background checks off until enabled.

**Background timing:** estimate publication from recent UTC build names and show the time in the user's local zone. Schedule extra checks close to the estimate, space later attempts farther apart, and stop extra checks once a complete nightly for that day is found. Preserve the selected regular interval and keep portable copies free of scheduled tasks.

**Icons:** Segoe Fluent Icons glyphs only (`FontIcon`), 14px in buttons, 24px in the status badge. The app icon is generated by `tools/make_icons.py`: a flat Fluent-style orange squircle (soft gradient, no glossy rim, very light shadow), white rounded arrow into a tray, small crescent moon ("nightly") at ≥64px; December swaps in a Santa-hat variant. The script also writes `Assets/app-logo.png` (title bar and dialogs). Keep file names `app.ico` / `app-christmas.ico` / `app-logo.png` (CI, installer and the app reference them).

**Accessibility:** keep every interactive control reachable by keyboard with visible text or a tooltip, and don't convey state by color alone (the status icon glyph changes with the phase too).
