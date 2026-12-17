# WinXotic v3.1.1-dev.15 stability and UX preview

Recovery checkpoint: checkpoint/before-stability-ux-dev15 at 645921b. This preview builds on the existing WinForms HUD, library, diagnostics, catalog and update services.

## Corrected behavior

- Home has a full-width fullscreen launcher in place of the redundant old game picker tile. The recently played shelf and adjacent Steam and ROM actions remain. Library game options support per-game power profile assignment and confirmed game removal without deleting media, saves or original game files.
- Regular HUD activation uses ordinary Windows focus. The earlier ShowAll sequence temporarily made even normal windows topmost. Related configuration and library dialogs no longer opt into global topmost behavior. Existing in-game hardware OSD remains separate.
- Dismissal unwinds owned routes and suppresses the fullscreen library's automatic return when appropriate. Reopening sets Home, resets route history and returns focus to its default control. An ordinary child Back keeps the previous view.
- The fullscreen library creates navigation and platform controls during Load, before media or provider work begins. Its header and platform buttons no longer use native layered compositor surfaces for translucency. Platform names stay visible even when a logo exists. Logo decoding runs in the background. A category change now updates filters and renders in one pass.
- The sidebar editor supports mouse drag reorder, move buttons, icon choices, optional visibility and restore defaults. Home, Performance and Settings are protected. Controller and touch still need physical verification.
- Game Details links to full- and micro-trailer management. Manual YouTube links open on YouTube and can be checked with a configured API key. Optional automatic discovery requires an API key, a user-approved channel ID, a unique exact official-title match and public availability. Local media and existing trailers retain priority. Media and metadata includes a fill-missing command for existing entries.
- Diagnostics can export plain text in addition to the existing support ZIP.

## Verification

| Check | Result |
| --- | --- |
| Fullscreen and HUD restoration through 100 cycles at 1920×1080 | PASS, actual WinForms library with isolated fixtures |
| Return, Console Settings, Library Tools and PlayStation 3 labels before hovering or scrolling | PASS, visible control state and text in the runtime fixture |
| Nested Back and prior control selection | PASS |
| Game removal and retention of playtime and favorites | PASS, isolated catalog |
| Canonical YouTube links and approved-channel/title matching | PASS, fixture results, no credentialed request |
| Micro trailer generation and local import, original file preservation, corrupt-video rejection | PASS, FFmpeg fixtures |
| Text and ZIP diagnostic export, redaction and corrupted-artwork recovery | PASS, isolated fixtures |
| Visual proof of zero flashes across every screen, 60/120 Hz measurements and other DPI configurations | NOT TESTED |
| Real YouTube, Steam or IGDB traffic, live library media backfill, trailer viewing and physical controller/touch input | NOT TESTED |
| Sidebar editor full handheld workflow, external application switching and hardware/integration regression | NOT TESTED |

Remaining limitations include source-specific micro-trailer acquisition, embedded YouTube playback, and full verified coverage of every historical feature and provider. Browser playback and authorized downloading are separate. Existing signing and in-app updater verification remain in force.

Provider reference: [YouTube videos.list](https://developers.google.com/youtube/data/reference/rest/v3/videos/list). No Playnite code or external browser runtime was added.
`n## Modified source and documentation
- app/Extra.cs
- app/GHelper.csproj
- app/Helpers/Logger.cs
- app/Library/CosmicLibraryForm.Console.cs
- app/Library/CosmicLibraryForm.cs
- app/Library/CosmicLibraryForm.Media.cs
- app/Library/CosmicLibraryForm.Trailer.cs
- app/Library/GameLibrary.cs
- app/Library/LibraryDialog.cs
- app/Library/LibraryMediaQueue.cs
- app/Library/LibraryTrailer.cs
- app/Library/YouTubeTrailerSearch.cs
- app/Program.cs
- app/Settings.Cosmic.cs
- app/Settings.Cosmic.Media.cs
- app/Settings.cs
- app/Settings.Diagnostics.cs
- app/Settings.Hud.cs
- app/Settings.HudController.cs
- app/Settings.HudSidebar.cs
- app/UI/RColorPicker.cs
- app/UI/ScreenNavigation.cs
- docs/winxotic-dev15-stability.md
- README.md
