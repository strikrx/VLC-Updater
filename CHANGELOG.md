# What's new in 27.2.1

## New
- yt-dlp updating is back. It runs each time the app opens and shows a banner with the result. If yt-dlp isn't installed, it waits two months before looking again. Turn it off in Settings.
- A required update now fills the whole window.
- Switch yt-dlp between stable, nightly and master, with each channel's newest version shown.

## Improved
- VLC is force closed before an update, without asking. The "wait for VLC" setting is gone.
- The side navigation starts compact.
- "Reset everything" now clears all saved data, then restarts the app.
- Clearer messages when GitHub's hourly limit is reached. The app makes no more than 60 requests an hour.

## Fixed
- Required updates install even with "Keep this updater up to date" off.
- A required update that fails no longer risks reinstalling over and over.
- "VLC is running" no longer stops an update.
- The status card asks for permission only while Windows is waiting for it, and the prompt is tied to the app window.
