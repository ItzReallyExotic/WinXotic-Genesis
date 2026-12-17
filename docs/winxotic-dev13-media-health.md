# WinXotic v3.1.1-dev.13 media and health preview

The recoverable baseline is checkpoint/dev12-before-library-first-frame at b92b854. The prior uncommitted fullscreen work was saved separately in winxotic-before-metadata-health.patch. Work was additive in the existing WinForms application. No external Playnite binaries or plugins were added.

## Implementation

- The original image exception was reproduced in the prior dev.12 audit. WinForms measured a button whose bitmap had already been disposed. This preview keeps the detach-before-dispose fix and adds opt-in cache repair. A repair decodes the replacement, atomically exchanges the unusable cache entry, reopens and verifies the result, and retains the original bytes.
- The fullscreen route previously resized the owner before revealing its content, queued an extra native bounds write, and slid the entire library. The new route prepares a dark surface at the owner's client size. It keeps fullscreen geometry independent of hidden dock layout and leaves normal dialog animation intact. Deferred foreground layout ignores an unchanged viewport.
- Health & Diagnostics reuses the existing bounded logger and point-in-time resource sampling. It adds structured state changes, library and dependency checks, provider failure classification, and ZIP export of the rotated log and available reports. Current health state is held in memory and its changes are persisted in the log.
- The persisted media queue schedules a one-time backfill across catalog entries on opening the fullscreen library. Per-game completion records distinguish missing associations. Transient failures may make up to two further attempts in one session. Rate limiting is bounded for IGDB requests after HTTP 429, and for YouTube requests after provider access or quota errors. Existing queue pause and retry controls remain available.
- IGDB uses an optional pasted token or Twitch app authentication through a client ID and secret. App tokens are kept in memory and renewed before expiration or once on an unauthorized response. Exact normalized titles and compatible platforms are required. Verified identifiers and IGDB cover and background associations extend the original metadata record. IGN remains unavailable because a supported and authorized integration has not been established.
- YouTube discovery uses the official search API if a key is configured. Search incorporates platform, year and publisher or developer when present. User-selected video associations open on YouTube. Browser search remains available without an API key. Saved links do not authorize downloading. The existing explicitly authorized yt-dlp workflow remains available.
- Local micro trailers and full trailers have separate fields. A micro asset passes ffprobe validation and a real first-frame FFmpeg decode before it moves into the cache. The player switches from micro to full by closing the existing player before opening another. Existing local playback settings remain available.
- Saved emulator profile path fields use the Windows file or folder dialog and support a separate Edit action or F2. The standard guided import remains available with the existing Cosmic picker.
- The existing G-Helper hardware, streaming, save, Recomp, Playnite, controller, signing, and packaging systems were kept. This work does not constitute a new physical regression test of all those integrations.

## Verification and remaining gates

| Check | Result |
| --- | --- |
| Release compilation with the combined source | PASS |
| Failure classification for provider access, rate limits and disposal | PASS, fixture exceptions |
| Diagnostic export and secret redaction | PASS, isolated support bundle |
| Artwork cache repair, committed image decoding, and preservation of valid image | PASS, invalid PNG fixture |
| Backward-compatible metadata, full/micro independence, manual description preservation | PASS |
| FFmpeg generation, local micro import, source hash preservation, corrupt-video rejection and cleanup | PASS |
| YouTube candidate parsing and invalid ID rejection | PASS, fixture JSON |
| ROM core import and launcher arguments | PASS, disposable games and emulator process |
| ROM scale through 10,000 files and inaccessible folder isolation | PASS, synthetic files. The 10,000-file scan imported 9,000 new entries in about 5.56 seconds with a 31 ms maximum sampled UI heartbeat interval. |
| Later steps in the legacy ROM UI/failure-injection suite | NOT VERIFIED, harness watchdog expired after file-count tests |
| Actual fullscreen library viewport and HUD restoration | PASS, 100 cycles at 1920×1080, 96 DPI |
| Visual white-flash verification on the actual Ally | NOT TESTED |
| Hands-on controller, physical touch, mixed DPI, HDR, multiple monitors, suspend/resume and live trailer transitions | NOT TESTED |
| Credentialed IGDB and YouTube, live Steam trailer discovery and complete real-library backfill | NOT TESTED |
| Whole-application resource measurements and long-duration leak tests | NOT TESTED |

Open Settings → Health & Diagnostics → Export ZIP for a shareable diagnostics package. Logs use %APPDATA%\GHelper\log.txt and reports use %LOCALAPPDATA%\WinXotic\CrashReports.

Native embedded YouTube playback, bulk automatic YouTube association, native Steam micro-trailer retrieval, automatic generation for an entire library, provider coverage beyond the current implementations, click-to-browse across every screen, and comprehensive subsystem health and recovery still require work. Backfill currently runs from the opened library, with per-session retry limits. The preview remains local and should not be advertised as a stable or production-signed release.

## Upstream references

- [Playnite game database source](https://github.com/JosefNemec/Playnite/blob/master/source/Playnite/Database/GameDatabase.cs)
- [Extra Metadata Loader source](https://github.com/darklinkpower/PlayniteExtensionsCollection/blob/master/source/Generic/ExtraMetadataLoader/ExtraMetadataLoader.cs)
- [Extra Metadata Loader fullscreen and theme integration notes](https://github.com/darklinkpower/PlayniteExtensionsCollection/wiki/Extra-Metadata-Loader)
- [IGDB API documentation](https://api-docs.igdb.com/)
- [YouTube search API](https://developers.google.com/youtube/data/reference/rest/v3/search/list)
