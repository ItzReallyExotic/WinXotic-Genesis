# WinXotic Genesis handoff

## Current product

- Product: **WinXotic Genesis**
- Version: **2.0.0 (Axiom Intelligence 2.0 release candidate; public v1.0.1 remains stable)**
- Public repository: `https://github.com/ItzReallyExotic/WinXotic-Genesis`
- Baseline: WinXotic RC6 (`v3.1.1-rc.6`, initial branch commit `45b8bb3`) on top of the fullscreen-native RC6 baseline. The original WinXotic repository and its release history are unchanged.
- License: GPL-3.0 (existing `LICENSE` / `NOTICE.md` from the WinXotic codebase).

## Axiom Intelligence 2.0 (v2.0.0)

- New files: `app/Intelligence/AxiomMemory.cs`, `AxiomRoutines.cs`, `ModelProvisioner.cs`, `IntelligenceService.Axiom.cs`.
- Memory and routines are DPAPI-encrypted under `%LOCALAPPDATA%WinXoticIntelligence`. Model acquisition uses `%LOCALAPPDATA%WinXoticIntelligenceModels`.
- Slim installer: `dist/release-slim/WinXotic-Genesis-Setup-v2.0.0.exe`. Build with `dotnet publish app/GHelper.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 -p:IncludeAxiomModel=false --output dist/publish-slim`, then ISCC without `/DRequireModel`. The earlier "Atomic Core asset is missing from the installer payload" runtime error came from single backslashes in the Inno Setup path strings; `VerifyIntelligencePayload` now uses doubled backslashes, runs at `ssPostInstall`, and checks the SVG, notices, LLamaSharp and Vulkan runtime.
- Axiom open failures are isolated in `Settings.Intelligence.cs`, `GenesisFullscreenView.Panels.cs` and `AtomicCoreHost.cs`: exceptions are logged and reported as degraded, the HUD stays visible, and a clickable text fallback replaces the Atomic Core if WPF cannot create it.
- Installed v2.0.0 at `%LOCALAPPDATA%ProgramsWinXotic Genesis`; model copied to `%LOCALAPPDATA%WinXoticIntelligenceModels`.
- GitHub: source pushed to `public-main`; draft prerelease `v2.0.0` (id 487183135) has the installer and checksum. It is not published.
- Startup task `GHelper_<SID>` was replaced with the installed `WinXoticGenesis.exe` path and launched through Task Scheduler; the charge-limit task was also scheduled. Open blockers: clean Windows install, real microphone speech, Cyberpunk/PresentMon, game adapters, touch/controller regression and audio/video evidence are not validated. Release not published.

## WinXotic Intelligence (v1.1.0)

- Source: `app/Intelligence/` (state, analyzer, settings, knowledge, Atomic Core control/host, audio/TTS, LLM, contracts, planner, router, service, panel, window), `app/Settings.Intelligence.cs`, and hub entry points in `app/Settings.Hud.cs`, `app/UI/ConsoleHome.cs`, `app/Fullscreen/GenesisFullscreenView*.cs`.
- Assets: `app/Intelligence/Assets/atomic-core.svg`, `Qwen3-4B-Instruct-2507-Q4_K_M.gguf`, `THIRD_PARTY_NOTICES.md`.
- Tests: `tests/IntelligenceSystem` (router, analyzer, TTS/STT, microphone, service, animation, LLM CPU/Vulkan). Run `dotnet tests/IntelligenceSystem/bin/x64/Release/net10.0-windows10.0.19041.0/IntelligenceSystem.dll all`.
- Build: `dotnet build app/GHelper.csproj --no-restore -c Release -p:Platform=x64`.
- Publish: `dotnet publish app/GHelper.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 --output dist/publish`.
- Installer: `ISCC.exe /DPayload=<dist/publish> /DOutput=<dist/release> installer/WinXotic-Genesis.iss`. Payload 2.7 GB; built installer 2,564,575,585 bytes (2.39 GiB, SHA-256 `4455d4c6b095b624ee16b23095753b0238bb1d0cc55accf2b19bb5eac203c6fa`); GitHub 2 GiB per-asset limit blocks publishing the single installer.
- Open gates: clean Windows install, real Cyberpunk optimization/PresentMon measurement, game configuration adapters, physical touch/controller regression, real spoken microphone commands, synchronized audio/video evidence, release authorization.
- Rollback: checkpoint `5a560eb`; rollback package at `../Unified-Genesis-Rollback-v1.0.1`.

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
