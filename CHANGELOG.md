# VLC Updater for macOS 27.10 (final)

The last macOS release. Not supported: no security updates are planned. 27.11 may be issued only if a VLC change breaks the app. Not tested at all, on Intel or Apple Silicon.

- New app icon, sidebar header, About page, menu bar item and keyboard shortcuts (Command-R, Command-L).
- Readable build dates and download percentage.
- No automatic install while VLC is open; VLC is asked to quit before being forced.
- A VLC this app didn't install is no longer replaced without asking.
- Detects the Mac's real chip, so Rosetta isn't relied on for VLC.
- Built to keep working on future macOS releases (no upper version limit), though that can't be promised.
