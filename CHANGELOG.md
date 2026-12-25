# Changelog

## 3.0.2

Safety release. Updating is recommended, above all if you open lists made by other people.

### Security
- Lists (`.phonexis`) are no longer trusted: a pick is reduced to its YouTube video ID and the link is rebuilt from it, so a crafted list cannot pass options to yt-dlp or extra lines to JDownloader. Anything that is not a YouTube video is dropped and the song goes back in the queue.
- A list that points to files on a network server asks before contacting it.
- The readable key file left behind by Phonexis V1 can be deleted, on a yes, once its keys are stored encrypted.

### Your work
- Opening another list, a playlist or a folder asks before replacing a list in progress and keeps a copy of it in the `backups` folder (last 20), which *Open list* can reopen. *New session* keeps a copy too.
- Picking another video after a download now replaces the file Phonexis made. A file it did not make is left alone and the new video gets " (2)".
- Songs with the same file name saved to one folder each get their own file, in downloads and in *Rename & archive*.
- *Rename & archive* never overwrites a file unless that is your setting, goes on when one file is locked and says which, and can always be undone, even after an interruption.
- A damaged cache or session no longer stops the app from starting: it is put aside and Phonexis starts. If it still cannot start, it says why and closes completely.
- One unreadable setting no longer resets all the others. API keys that cannot be read are put aside, with a notice.

### Fixes
- FFmpeg could hang a download for good on damaged audio files.
- One unusable folder no longer stops the whole download run.
- Signed in to Windows twice with the same user, Phonexis could use a whole CPU core.
- Closing the preview while it was loading showed an error.
- Lists with files on a sleeping or missing drive no longer freeze the window.

## 3.0.1

Not released on its own: these changes ship with 3.0.2.


- **Update check:** at startup Phonexis asks GitHub Releases for the latest version and shows a banner when there is a newer one, with *Download* (the right file for this copy: the installer for installed copies, the single exe for portable ones), *What's new* and *Skip this version*. Also *Check for updates* in About, and an on/off switch in Settings › General. Nothing is sent but the request. The check lives in a new platform-neutral `Phonexis.Core` library, ready for future macOS and Linux builds.
- **One window at a time:** opening a list while Phonexis is already open hands it to the open window (and brings it forward) instead of starting a second copy on the same data.
- **Own data folder:** data moves to `%LOCALAPPDATA%\Phonexis\V3`. On first start the V2 data (settings, keys, session, cache) is copied once; the V2 folder stays as it was.
- Fixed: the rail button *Import YouTube playlist* did nothing (its command was never created); a test now checks every command bound in the main window.
- Rail and icon buttons are announced by name to screen readers.
- Downloads are tagged with the audio file's metadata: artist, title and embedded cover art are written into the video with a stream-copy FFmpeg pass (no re-encode), before the audio's dates are copied. Best effort — files without tags stay untouched (Settings › Download, on by default).
- Import a YouTube playlist without an API key: paste a playlist link (rail button) or drop one on the window, and every video becomes a song (`Channel - Title`). Optionally the playlist videos are taken straight as picks, with no searches and no quota.
- Queries are cleaned before searching: track numbers, bitrates (`320kbps`), codec names, underscores, stray extensions and promo tags like `(Official Video)` are dropped, so file names become precise searches. The title in the queue is never changed. Removing mix/version tags like `(Original Mix)` is a separate option, off by default (Settings › General).

## 3.0.0

Complete interface redesign and video features on top of the V2 engine.

### Search
- Search without an API key: free search through YouTube's public search page (YoutubeExplode), with views and upload date read from each video page.
- Choose the engines and their order: Free then API (default), API then free, Free only, API only — in Settings › General or from the title-bar picker.
- Automatic fallback to the other engine when one fails; the status bar reports it. When all fail, the error card explains why per engine and offers *Retry with …* and *Always try … first*.
- An engine failing 3 times in a row is tried last for 10 minutes. Empty answers never trigger the fallback, so no API quota is spent on songs YouTube does not have.
- When free search finds nothing, the "no results" card offers *Retry with YouTube API* (with a key set).
- Result descriptions stay on one line so every card keeps the same size; *Show full description* opens the whole text.
- The "no API key" banner appears only in *API only* mode; the first-run guide lets you pick the engines and presents the key as optional; the quota pill hides in *Free only* mode.

### Interface
- New "Obi" design system (see `DESIGN.md`): purple rail that fills as you work, custom window chrome, light/dark themes, Segoe UI + Bahnschrift, motion that respects Windows "Show animations".
- Catalog-numbered queue with status marks; result cards with fixed-scale thumbnails, tabular spec line and compact layout on narrow windows.
- Skeleton loading, empty and error states, drag & drop overlay, dialogs restyled, first-run guide.

### Picking
- Automatic preselection of the most likely video (file name, audio duration, artist/title, official channel, unwanted versions, popularity); `Enter` picks it.
- Hover frames on thumbnails (YouTube storyboards) and an in-app video preview (WebView2).
- Keyboard shortcuts for every step (`1`–`9`, `S`, `←`, `E`, `R`, `P`, `Ctrl+O/S/E/D`, `Ctrl+Shift+S`, `F1`).

### Lists
- `.phonexis` list files keep audio paths, edited queries, picks and download state; the audio-folder dialog saves them directly.

### Videos
- Download the picked videos named after their tracks, next to the audio, in a `video` subfolder or in one folder.
- Built-in downloader (YoutubeExplode + FFmpeg), yt-dlp, JDownloader 2 (`.crawljob`), and link handoff to MediaHuman (automatic "Paste link"), IDM, 4K Video Downloader+, Free Download Manager, Stacher, Parabolic, Open Video Downloader, ClipGrab, YTD, Freemake.
- Rename & archive: recognises files saved by any downloader (video ID, or title + duration) and renames/moves them; undoable.
- Optional: videos take the creation and modification dates of their audio files.
- Stalled downloads are detected (no progress for 90 s), retried twice, then marked failed so the queue keeps going; "Retry failed" reruns only those.

### Engineering
- xUnit test project (`tests/Phonexis.Tests`).
- `PHONEXIS_DATA_DIR` points the app at a separate data folder (portable use, demos, tests); real keys are never imported into it.
- Publish script produces a single `Phonexis.exe` without symbols or package docs.
- Installer (Inno Setup): per-user by default, five languages, `.phonexis` file association, "Open with" for `.txt` lists; the app opens a list passed on the command line.

## 2.0.0

Complete rewrite of V1 in .NET 8 WPF: light/dark themes, five languages switchable live, fixed duration/view filters, real quota accounting, DPAPI-encrypted API keys, per-song selections, visible queue, TXT/CSV/M3U export, autosave and resume, drag & drop and audio-folder lists.
