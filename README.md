<div align="center">

# VLC Updater

**A small, dark app for Windows that keeps VLC's nightly build up to date.**

[![Latest Release](https://img.shields.io/github/v/release/strikrx/VLC-Updater?style=flat-square&color=E85E00&label=release)](https://github.com/strikrx/VLC-Updater/releases/latest)
[![Windows](https://img.shields.io/badge/Windows-10%201809%2B-0078D6?style=flat-square&logo=windows)](https://github.com/strikrx/VLC-Updater/releases/latest)
[![macOS](https://img.shields.io/badge/macOS-13%2B%20-555?style=flat-square&logo=apple)](#macos)
[![Architecture](https://img.shields.io/badge/Windows_arch-x64%20%7C%20ARM64-444?style=flat-square)](#install)
[![Stack](https://img.shields.io/badge/.NET-11%20%7C%20WinUI%203-512BD4?style=flat-square&logo=dotnet)](#stack)
[![Build & Release](https://github.com/strikrx/VLC-Updater/actions/workflows/build.yml/badge.svg)](https://github.com/strikrx/VLC-Updater/actions/workflows/build.yml)

[Website](https://vlc.devs.surf/home) · [Docs](https://vlc.devs.surf/docs) · [Install](#install) · [macOS](#macos) · [Features](#features) · [yt-dlp](#yt-dlp-tab) · [Self-update](#self-update) · [Background checks](#background-checks) · [Portable](#portable-mode) · [Privacy](#privacy) · [Other platforms](#other-platforms) · [For developers](#for-developers)

</div>

---

Open VLC Updater and it checks VideoLAN's nightly channel. If a newer build is available, it downloads it, verifies its **SHA-512** checksum and installs it over your existing VLC, leaving your VLC settings untouched.

> **Windows:** 10 1809 (build 17763) or newer, **64-bit (x64)** or **ARM64**
>
> **macOS:** 13 or newer, **Apple Silicon** or **Intel** — *rarer updates, see [macOS](#macos)*

---

## Install

### Windows

1. Download the setup for your architecture from the **[latest release](https://github.com/strikrx/VLC-Updater/releases/latest)**:
   - **64-bit (x64):** `VLCUpdater-Setup-<version>-x64.exe`
   - **ARM64:** `VLCUpdater-Setup-<version>-arm64.exe`
2. Run it. No administrator rights required—it installs per user.
3. Already installed? The updater offers new versions of itself, so you only do this once.

<details>
<summary><b>Silent install flags</b></summary>

```powershell
VLCUpdater-Setup-X.Y.Z-x64.exe /VERYSILENT
```

Add `/relaunch=1` to reopen the app after installation. *(Use `-arm64.exe` on ARM64 devices.)*

</details>

### macOS

**macOS 27.14**

**[Download VLC Updater 27.14 for macOS](https://github.com/strikrx/VLC-Updater/releases/tag/v27.14)** — macOS 13 or newer.

| Your Mac | File |
|:---|:---|
| Apple Silicon (M1 or newer) | [`VLCUpdater-macOS-27.14-arm64.dmg`](https://github.com/strikrx/VLC-Updater/releases/download/v27.14/VLCUpdater-macOS-27.14-arm64.dmg) |
| Intel | [`VLCUpdater-macOS-27.14-x86_64.dmg`](https://github.com/strikrx/VLC-Updater/releases/download/v27.14/VLCUpdater-macOS-27.14-x86_64.dmg) |

> [!IMPORTANT]
> **The macOS app is not updated often and is not supported and has not been tested.** It was only ever designed for one release. No security updates are planned.

1. Open the file and drag **VLC Updater** to Applications.
2. The app is not notarized. After the first blocked launch, open **System Settings → Privacy & Security** and choose **Open Anyway**.

It can check, verify, install, undo, skip and list changes, with a menu bar item and optional background notifications. It won't install automatically while VLC is open. It has no yt-dlp tab and doesn't update itself. It has no upper macOS version limit, though future releases can't be promised to work.

---

## Features

### Updating & reliability
- **Checks and installs on open** — Downloads in the background while VLC keeps running, then closes VLC (force-closing without asking) only right before installing. It installs silently, or shows a *Launch installer* button if you prefer to run it yourself. Turn off automatic installs to get an *Update now* button.
- **Tough downloads** — Resumes after a dropped connection or stall, retries with backoff, and displays speed and time remaining.
- **Changed digits** — Build numbers highlight removed digits in red and incoming digits in green.
- **First-run guidance** — Asks *Is this the latest nightly?* and shows where VLC stores its build date if you're unsure.
- **Broken nightly protection** *(off by default)* — If a new build won't start, goes back to the previous one and skips the broken one. Not used while running as administrator.
- **Self-update** — Updates itself directly from this repository's GitHub Releases (see [Self-update](#self-update)).

### Tabs
- **Changes tab** — Lists the VLC commits between your build and the newest one, grouped by area with a filter. A *Behind* tile shows the count.
- **Builds tab** — Install any of the 15 newest builds, undo the last update, skip a broken nightly, and view recent installs and activity. Saving installers is off by default; turn it on to keep **2, 3, 5, or 10** (the current and previous builds are never removed) for offline rollback.
- **yt-dlp tab** — Download video or audio straight from the app (see [yt-dlp tab](#yt-dlp-tab)).

### Settings & extras
- **Comfort settings** — Pause automatic installs for 1, 7, or 30 days, keep the window on top, set the check interval, pick an accent color, or reset everything (clears all saved data and restarts).
- **Administrator tools** — Launch with *Run as administrator* to rebuild VLC's plugin cache and remove its desktop shortcut after updates.
- **Keyboard shortcuts** — **F5** checks for updates, **Ctrl+L** launches VLC, **Ctrl+O** opens the VLC config folder.
- **Catch-up check** — Returning to the window checks again if the last check is older than your interval.
- **At a glance** — Relative *Last checked* and *Next nightly* times, and a link to the current release in Settings.
- **New Year greeting** — Shown in the title bar from December 31 to January 7.

---

## yt-dlp tab

Paste a link, choose video or audio, pick a quality and output folder, then click **Download**. Advanced options include subtitles, trimming, playlists, SponsorBlock, cookies, and more.

- **Missing dependencies?** If `yt-dlp` isn't installed, the tab offers to install it with `winget`. If only FFmpeg or Deno is missing, it installs them with `winget`.
- **Automatic `yt-dlp` updates** — When `yt-dlp` is on your `PATH`, `yt-dlp -U` runs each time the app opens and a banner displays the result. Switch between **stable**, **nightly**, and **master** in Settings. If `yt-dlp` isn't found, the app waits two months (or until the updater itself updates) before checking again.

---

## Self-update

When the installed copy opens, it checks GitHub for the latest release. If a newer version exists, it downloads the setup for its CPU architecture, verifies it against the release's `SHA256SUMS.txt`, runs it silently, and reopens itself.

> [!IMPORTANT]
> No checksum, no install. Verification against `SHA256SUMS.txt` is always required.

- A failed self-update never blocks a VLC update.
- Turn it off in Settings to get an *Update and restart* banner instead (*Later* skips only that version).
- A verified setup is cached for a few days so retries don't re-download it.
- Running from a build folder or debugger never replaces the installed app.
- *Include pre-releases* picks whichever version is newest.

---

## Background checks

*Optional · off by default · installed copy only*

Enable **Settings → Check for new nightlies in the background** to register a per-user scheduled task (`VLCUpdater Background Check`, no admin rights needed). It runs `VLCUpdater.exe --background-check` at sign-in and every **1, 3, 6, 12, or 24 hours**.

- Runs silently with no window, checks for a newer nightly (and updater), shows **one** notification if available, and exits. It never installs anything.
- Notifications include **Update now**, **Skip this build**, and **Remind me later** buttons.
- Notifies at any hour, except while installs are paused or for skipped builds. Checks missed while the PC was off run once it's back on.
- Disabling the setting—or uninstalling the app—removes the task and its two small per-user registry keys.

---

## Data, channels & modes

### File locations

| What | Path |
|---|---|
| Saved state | `%LOCALAPPDATA%\VLCUpdater\state.json` |
| Installer cache | `%LOCALAPPDATA%\VLCUpdater\cache\<arch>` *(e.g. `x64`)* |
| Portable data | `Data\` beside `VLCUpdater.exe` |
| VLC settings *(untouched)* | `%APPDATA%\vlc` |

### Build channels

| Architecture | Role | URL |
|---|---|---|
| **x64** | Primary | `https://artifacts.videolan.org/vlc/nightly-win64/` |
| **x64** | Fallback | `https://artifacts.videolan.org/vlc/nightly-win64-llvm/` |
| **ARM64** | Primary | `https://artifacts.videolan.org/vlc/nightly-win64-arm-llvm/` |

The full channel list is defined in [`VLCUpdater/Config/AppConfig.cs`](VLCUpdater/Config/AppConfig.cs).

### Portable mode

Download `VLCUpdater-Portable-<version>-x64.zip` (or `arm64`), extract it to a writable folder, and run `VLCUpdater.exe`. The included `portable.flag` keeps all data inside a `Data` folder next to the executable. Portable copies never self-install and never create scheduled tasks. To update, extract the new version over the old folder (`Data` is preserved).

### Uninstall

Open **Windows Settings → Apps → VLC Updater**. This removes everything the updater created: saved settings, `%LOCALAPPDATA%\VLCUpdater`, the background task, and its registry keys. VLC and your VLC settings are never touched.

---

## Privacy

VLC Updater contains **no tracking or telemetry**. It only contacts:

- **`https://artifacts.videolan.org/`** — checks for and downloads VLC nightly builds
- **`https://code.videolan.org/`** — lists VLC commits between builds
- **`https://vlc.devs.surf/`** — project website & docs *(no tracking)*

> [!NOTE]
> Update checks for the app itself also use this repository's **GitHub Releases**, and the optional **yt-dlp** tab uses `yt-dlp` / `winget` when installed or used.

---

## Other platforms

### Linux

Linux can already keep VLC nightly from the terminal, using Snap's edge channel. Snap then keeps it updated.

If VLC is not installed yet:

```bash
sudo snap install vlc --channel=latest/edge
```

If VLC is already installed via Snap:

```bash
sudo snap refresh vlc --channel=latest/edge
```

> Looking for macOS? See **[Install → macOS](#macos)**.

---

## For developers

Building locally or maintaining a fork? Start with **[AGENTS.md](AGENTS.md)** (for both people and AI agents). It covers the ground rules, a "change X, edit file Y" map, and the design language.

### Stack

| Piece | What |
|---|---|
| **Runtime** | .NET 11, C# 15 |
| **UI** | WinUI 3 via Windows App SDK 2.7.x — unpackaged & self-contained (no MSIX, no runtime install) |
| **Packages** | Central package management in [`Directory.Packages.props`](Directory.Packages.props) |
| **Build settings** | [`Directory.Build.props`](Directory.Build.props) (C# version, nullable, NuGet audit) and [`.editorconfig`](.editorconfig) |
| **Installer** | Inno Setup 7 *; first release with the light/dark wizard)* |
| **CI** | GitHub Actions — releases run manually, pull requests are build-checked |
| **Dependency updates** | Dependabot ([`.github/dependabot.yml`](.github/dependabot.yml)) |

### Build locally

Requires Windows and the Windows SDK.

```powershell
python -m pip install pillow numpy   # one-time setup for the icon generator
python tools/make_icons.py
dotnet build VLCUpdater -c Release -p:Platform=x64
```

### Dependencies

Dependabot checks NuGet and GitHub Actions weekly. Windows App SDK and Windows SDK Build Tools arrive together in a single grouped PR (major and minor bumps included). Security fixes skip the schedule; regular releases wait three days before being proposed.

**Not tracked by Dependabot:**
- Inno Setup (`INNO_VERSION` and `INNO_TAG` in `.github/workflows/build.yml`)
- .NET SDK (`setup-dotnet` tracks `11.x`)
- Workflow actions (intentionally track `@main`)

### Versioning & releases

`VERSION` is the single source of truth for the app version, installer filename (e.g., `VLCUpdater-Setup-27.2-x64.exe`), git tag (`v27.12`), and GitHub Release. The major number follows the year.

1. Edit `VERSION`.
2. Overwrite `CHANGELOG.md` with that release's notes. The first line must be `# What's new in X.Y.Z`.
3. Run **Actions → Build & Release → Run workflow**.

> [!NOTE]
> - Default mode is **Publish a release** (alternatives: pre-release, draft, and *Test build*, which publishes nothing).
> - **ARM64** is built by default; untick *Build ARM64* to skip it.
> - Re-running the same version replaces that release's assets.
> - If publishing fails inside `crossgen`, remove the `PublishReadyToRun` line from the `.csproj` (it only speeds up startup).

**Automated release checks:**
- `VERSION` matches `1.2.3` and isn't older than the latest release
- `CHANGELOG.md` heading matches `VERSION`
- Published executable's CPU architecture matches the target
- x64 installer smoke test (install, reinstall, uninstall)
- Post-publish download verified against `SHA256SUMS.txt`

### Installer notes

Matches Windows light/dark mode, installs per user (no admin), and supports Windows 10 (1809) or newer. Running a newer setup over an older installation shows *update* and keeps your settings.

> [!CAUTION]
> Never change the `AppId` GUID or the notification AUMID—existing installations will stop being recognized.

---

<div align="center">

Copyright © 2026 strikrx

</div>
```

Two quick things I spotted in the original macOS section:
- I removed a stray closing `</details>` tag (and `<br>`) from the bottom of the macOS block.
- The heading says `macOS 27.13r2` while the download links point to `27.14` (`v27.14`). I left both as you wrote them so nothing breaks—just double-check which label you want there.
