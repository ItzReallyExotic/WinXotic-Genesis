# WinXotic Phase 4.1 media

The library's **Media and metadata** menu manages the download queue and its settings. Automatic metadata lookup and matching trailer jobs are enabled for new imports. WinXotic can resolve or install missing media tools when a supported download needs them. Background tool installation and update checks are opt-in. The manual update command installs missing tools and checks installed versions.

Open **Trailer Settings** from the fullscreen library or from **Settings → Library and media**. Cached trailers can play behind the translucent library panels as you browse. The Trailer Settings tab controls autoplay, sound, volume, looping, selection delay, background dimming, panel opacity, playback when the library loses focus, and battery behavior. Download quality, storage, provider credentials, and tool maintenance have their own tabs. The player stops when you leave the library or launch a game.

**Fullscreen browsing** puts the selected game's background behind the cover carousel. WinXotic Default puts the carousel at the top. The optional TrailerLovers-inspired look moves it toward the bottom. Select **Library tools** to access Appearance, filters, grid view, and import tools. **F11** switches between browsing and library tools. Follow the [WinXotic walkthrough](guide/README.md) for step-by-step instructions.

The queue stores pending requests across restarts. Pause stops the current request and retains it. Retry restarts failed requests. An interrupted transfer restarts from the beginning. WinXotic fills missing artwork and metadata fields and keeps existing local trailers unless a replacement is selected.

The automatic trailer search uses public Steam store records and exact local Steam title or installation matches. It can cache direct MP4s and public H.264 adaptive manifests. Publisher MP4 and authorized YouTube links can be supplied manually, and local MP4, M4V, and WMV files can be imported. The search dialog opens the Steam page for preview or a browser search if a match is unavailable. An unmatched game still displays its available artwork.

WinXotic installs the media tools under `%LOCALAPPDATA%\WinXotic\MediaTools`. Tools are launched as separate processes. The installer verifies published SHA-256 checksums and runs version checks before switching versions. It stores the previous installation alongside the current one. Existing explicit tool paths remain supported. New trailer files use the directory selected in library settings, while existing entries continue to use their saved paths. Storage cleanup only removes unused trailer files in the active cache.

SteamGridDB credentials can be provided through `STEAMGRIDDB_API_KEY`, and IGDB uses `IGDB_CLIENT_ID` and `IGDB_ACCESS_TOKEN`. Library settings also accept these values for the current process. Session credentials are kept out of the WinXotic configuration.

## References and licensing

- Winhanced's [Shards library screenshot](https://www.winhanced.com/assets/images/news/winhanced-1-0/shards.jpg) informed the artwork and cover shelf presentation. WinXotic uses its own controls, colors and artwork.
- [Playnite Extra Metadata Loader](https://github.com/darklinkpower/PlayniteExtensionsCollection/wiki/Extra-Metadata-Loader) informed the workflow. The [Playnite Extensions Collection](https://github.com/darklinkpower/PlayniteExtensionsCollection/blob/master/LICENSE) is MIT-licensed. WinXotic's Phase 4.1 implementation does not incorporate extension code or binaries.
- [yt-dlp](https://github.com/yt-dlp/yt-dlp#license) standalone releases contain components under multiple licenses. Windows release assets come from the project's GitHub releases.
- [FFmpeg](https://ffmpeg.org/legal.html) and [FFprobe](https://ffmpeg.org/ffprobe.html) come from the Windows [Gyan Essentials build](https://www.gyan.dev/ffmpeg/builds/), which is linked by the [FFmpeg project](https://ffmpeg.org/download.html).
- [Deno](https://github.com/denoland/deno/blob/main/LICENSE.md) is MIT-licensed and comes from the project's GitHub releases.

The Windows application package does not bundle media tool binaries. WinXotic downloads them from their release publishers when requested. Playback uses the Windows Media Player component, whose availability and decoder acceleration depend on Windows and its video drivers.
