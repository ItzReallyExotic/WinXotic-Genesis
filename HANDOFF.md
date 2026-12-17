# WinXotic Genesis handoff

## Current product

- Product: **WinXotic Genesis**
- Version: **1.0.1**
- Public repository: `https://github.com/ItzReallyExotic/WinXotic-Genesis`
- Baseline: WinXotic RC6 (`v3.1.1-rc.6`, initial branch commit `45b8bb3`) on top of the fullscreen-native RC6 baseline. The original WinXotic repository and its release history are unchanged.
- License: GPL-3.0 (existing `LICENSE` / `NOTICE.md` from the WinXotic codebase).

## Source map

- `app/` — complete application source (`GHelper.csproj`, assembly `WinXoticGenesis`, product `WinXotic Genesis`).
- `app/Fullscreen/GenesisFullscreenView.Panels.cs` — native WPF Genesis overlay panels: trailer actions, settings, queue, recovery, coverage, artwork, metadata, launch actions, collections, import, fallbacks and confirmations.
- `app/Fullscreen/GenesisFullscreenView.Actions.cs` — launch pipeline, import commit, favorites, fallback links and controller routing with panel-aware Back/Escape.
- `app/Library/TrailerImporter.cs` — autonomous YouTube/Steam/local import, FFprobe validation, microtrailer generation, coverage audit and bounded library completion.
- `app/Library/PlayniteRecovery.cs` — Playnite discovery (local, portable, removable/SD), LiteDB runtime reflection, GUID/title/ROM/Steam matching, copy/reuse recovery and reporting.
- `app/Library/YouTubeTrailerSearch.cs` — deterministic candidate ranking, negative filters, platform/year/publisher scoring and ambiguity decisions.
- `app/Library/LibraryMetadata.cs` — Steam trailer discovery preferring modern HLS/DASH delivery with MP4 fallback.
- `app/Library/TrailerDownload.cs`, `app/Library/LibraryTrailer.Settings.cs` — default trailer storage limit raised to 64 GB.
- `app/UI/TdpReading.cs`, `app/Mode/TdpTelemetry.cs`, `app/UI/HudReadings.cs`, `app/Settings.HudReadings.cs` — shared TDP telemetry state.
- `app/UI/ScreenNavigation.cs`, `app/UI/ConsoleHome.cs`, `app/Settings.ConsoleHome.cs`, `app/Settings.Cosmic.cs` — fullscreen handoff route and transition timing logs.
- `app/Program.cs`, `app/Helpers/Startup.cs` — startup priority, helper arguments and startup task management.
- `installer/WinXotic-Genesis.iss` — Inno Setup wizard for WinXotic Genesis.
- `installer/WinXotic.iss` — preserved legacy RC6 installer script for traceability; not used for new builds.
- `scripts/Package-WinXotic.ps1`, `Build-Exotic.ps1` — publish/package pipeline updated to `WinXoticGenesis.exe` and `WinXotic-Genesis-*` assets.
- `tests/` and `scripts/Test-ManagedRegression.ps1` — automated tests; 8 suites / 204 checks plus ConsoleHome 92 checks and TrailerRoute 36 checks. `tests/TrailerSystem` is the real-data harness for recovery, coverage and fresh YouTube/Steam imports.
- `native/ExoticAdlxBridge/` — optional AMD ADLX native bridge source (built DLL used in release payload is unchanged from RC6, SHA-256 `37512DC4C42FEE6A08EF74E31F3AD61BBAFBDAEE73FDA56435BB5BE01DC50E0E`).

## Installed state on the ROG Ally X

- Install directory: `%LOCALAPPDATA%\Programs\WinXotic Genesis`
- Executable: `WinXoticGenesis.exe`, ProductName `WinXotic Genesis`, ProductVersion `1.0.1`.
- Uninstall entry: `WinXotic.Genesis_is1` (`WinXotic Genesis 1.0.1`).
- Startup task: `GHelper_S-1-5-21-129004008-532710657-2459266303-1001`, action `%LOCALAPPDATA%\Programs\WinXotic Genesis\WinXoticGenesis.exe startup`; one task only. On this upgraded machine the task is marked `Highest` because the earlier RC6 task was elevated during migration; fresh installs create a Limited interactive task.
- Previous `%LOCALAPPDATA%\Programs\WinXotic` folder and uninstall entry were removed after backup.
- User data stays in `%APPDATA%\GHelper` and `%LOCALAPPDATA%\WinXotic`. The v1.0.1 upgrade preserved settings, library catalog/state and media; trailer associations and recovered media were added.
- Media tools: `%LOCALAPPDATA%\WinXotic\MediaTools` — FFmpeg/FFprobe 9.1, yt-dlp 2026.12.06, Deno 2.9.9.
- Playnite collections found: `%LOCALAPPDATA%\Playnite` and `D:\Playnite` (1,016 games, 881 with media). Originals were not modified.
- Rollback backup is kept outside the active install and startup locations on the build machine: RC6 program folder, `%APPDATA%\GHelper` copy, and the RC6 installer. The v1.0.0 release remains available on GitHub for rollback.

## Pending verification

- Real reboot sign-in startup (not performed; requires user action).
- Interactive touch/controller/trailer/audio/sleep-resume validation on device.
- Physical click-through of every new Genesis panel (compiled and core flows tested; not clicked on device in this pass).
- Measured frame timings for warm Home↔Library transitions (instrumented, not screen-captured).
- Hardware-verified TDP readback on this unit returned 0 through direct ACPI; the UI shows the configured target (`8W target`) unless the optional SMU readback succeeds.
- Installer and binaries are unsigned.
