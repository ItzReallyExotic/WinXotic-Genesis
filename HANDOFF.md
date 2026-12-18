# WinXotic Genesis handoff

## Current product

- Product: **WinXotic Genesis**
- Version: **2.0.0 (Axiom Intelligence 2.0 release candidate; public v1.0.1 remains stable)**
- Public repository: `https://github.com/ItzReallyExotic/WinXotic-Genesis`
- Baseline: WinXotic RC6 (`v3.1.1-rc.6`, initial branch commit `45b8bb3`) on top of the fullscreen-native RC6 baseline. The original WinXotic repository and its release history are unchanged.
- License: GPL-3.0 (existing `LICENSE` / `NOTICE.md` from the WinXotic codebase).

## Responsiveness regression repair (2026-12-17)

- **Checkpoint:** tag `checkpoint-before-responsiveness-repair-20261217` at `d60bb21`. Repair commit `a656ac4` on `public-main` (not pushed, not published).
- **Root causes found:** Axiom work could run on or block the WinForms UI thread: LLamaSharp inference was awaited on the UI SynchronizationContext; neural voice loading used sync-over-async `EnsureLoadedAsync().GetAwaiter().GetResult()`; `SpeechService.Stop()` held its lock while calling `WaveOutEvent.Stop()` on the caller thread; microphone initialization ran synchronously on the UI thread; Axiom open failure showed a modal message box; background routine continuations could call host navigation off-thread without marshaling. Full-screen Home scanned the 916-game library on the UI thread (measured 1,831 ms HUD ping stall on first open). `startup_mouse_control` was written by the installer/settings but never read, so the `startup` action did not apply mouse control before the HUD. Hidden Atomic Core controls kept rendering.
- **Fixes:** `LocalLlm.AskAsync` runs the whole inference loop on the pool and `Unload()` is non-blocking; `NeuralVoiceService` has async load/synthesis, a load semaphore and separate synthesis lock; `SpeechService` has a truly async playback loop and non-blocking cancellation; `IntelligenceService` offloads microphone start/stop; `IntelligencePanel` offloads model checksum verification; `Settings.Intelligence` uses `RunOnUi`/`RunOnUiAsync` for host navigation and a non-modal toast on Axiom open failure; `AtomicCoreControl` attaches rendering/state only when visible; `OpenConsoleHomeAsync` reads the game library in `Task.Run` with a re-entry guard; `Program.StartupMouseControlRequested` + `AllyControl.Init()` apply controller mode Mouse at startup when `startup_mouse_control=1`, before Axiom/voice/UI initialization.
- **Changed files:** `app/Intelligence/NeuralVoice.cs`, `LocalLlm.cs`, `AudioServices.cs`, `IntelligenceService.cs`, `IntelligenceService.Axiom.cs`, `IntelligencePanel.cs`, `AtomicCoreControl.cs`, `app/Settings.Intelligence.cs`, `app/Settings.ConsoleHome.cs`, `app/Program.cs`, `app/Ally/AllyControl.cs`, plus docs.
- **Build/install:** `dotnet build app/GHelper.csproj --no-restore -c Release -p:Platform=x64` (0 warnings/0 errors); publish `dist/publish-slim`; ISCC without `/DRequireModel`; silent install with `/TASKS=startup /ENABLEMOUSECONTROL=1` exit 0. Installer `dist/release-slim/WinXotic-Genesis-Setup-v2.0.0.exe` = 239,066,371 bytes, SHA-256 `6ede3497078ed5f8ee3db95bd8c5776be3b4079fa0487c4654ddf5898a9bab5f`. Installed/published `WinXoticGenesis.dll` SHA-256 `88a9149511e02631f4a8fae76ceddd8048e4d0f5b0a783063d2c9d53acdb6453`. Previous installers kept in `dist/release-slim-before-repair/` and `dist/release-slim-repair-stage1/`.
- **Acceptance results (installed build):**
  - Tests: `IntelligenceSystem all` passed (router 232/232, audio/TTS/STT, mic, LLM, service 24/24, animation). Logs: `dist/accept-full2.log`, `accept-axiom-final.log`, `accept-ping-only.log`, `accept-nav-final.log`, `accept-startup.log`.
  - Cold `startup`: process created at 116 ms; Mouse mode set at 1,692 ms, interfaces ready 2,013 ms, WS 171 MB, no Axiom/model load; config `controller_mode=0` test confirmed `Startup mouse control: controller mode set to Mouse` then config restored.
  - Side hub: Axiom closed max ping 11–18 ms; side-hub page invoke 27–193 ms; Full-screen Home first open max HUD ping 3 ms (was 1,831 ms), close max 7 ms; Genesis open max HUD ping 394 ms once (fresh WPF host; 186 ms second), Recent/Library invoke 4–10 ms, close max 86 ms.
  - Axiom: open 326 ms first (max HUD ping 319 ms once) / 61 ms reopen; first model load+generation+speech max HUD ping 22 ms, answer matched; loaded-model reply+neural speech max Axiom ping 26 ms, HUD 23 ms; ping-only 45 s run with no UIA polling: max Axiom 32 ms, HUD 30 ms; Talk invoke 21 ms, mic start max Axiom 3 ms/HUD 0 ms; close during speech 23 ms, max HUD ping 16 ms, responding true; hiding WinXotic with Axiom open closed Axiom, process alive/responding with 0 ms hidden ping.
  - Resource use: hidden side hub CPU 1.3% of one core (was about 15% in baseline); visible side hub still 65–72% of one core (continuous Atomic Core/WPF animation).
- **Remaining limitations:** visible animation CPU cost; one-time 320–400 ms UI delay on first Axiom window open and first Genesis fullscreen host setup; physical touch/controller/mouse, reboot sign-in, listening quality, long-duration stability and clean Windows install are still physical/open checks. Do not publish or push until Alexander's physical acceptance.

## Axiom Intelligence 2.0 (v2.0.0)

- New files: `app/Intelligence/AxiomMemory.cs`, `AxiomRoutines.cs`, `ModelProvisioner.cs`, `IntelligenceService.Axiom.cs`.
- Memory and routines are DPAPI-encrypted under `%LOCALAPPDATA%WinXoticIntelligence`. Model acquisition uses `%LOCALAPPDATA%WinXoticIntelligenceModels`.
- Slim installer: `dist/release-slim/WinXotic-Genesis-Setup-v2.0.0.exe`. Build with `dotnet publish app/GHelper.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 -p:IncludeAxiomModel=false --output dist/publish-slim`, then ISCC without `/DRequireModel`. The earlier "Atomic Core asset is missing from the installer payload" runtime error came from single backslashes in the Inno Setup path strings; `VerifyIntelligencePayload` now uses doubled backslashes, runs at `ssPostInstall`, and checks the SVG, notices, LLamaSharp and Vulkan runtime.
- Axiom open failures are isolated in `Settings.Intelligence.cs`, `GenesisFullscreenView.Panels.cs` and `AtomicCoreHost.cs`: exceptions are logged and reported as degraded, the HUD stays visible, and a clickable text fallback replaces the Atomic Core if WPF cannot create it.
- Installed v2.0.0 at `%LOCALAPPDATA%ProgramsWinXotic Genesis`; model copied to `%LOCALAPPDATA%WinXoticIntelligenceModels`.
- GitHub: source pushed to `public-main`; draft prerelease `v2.0.0` (id 487183135) has the installer and checksum. It is not published.
- Startup task `GHelper_<SID>` was replaced with the installed `WinXoticGenesis.exe` path and launched through Task Scheduler; the charge-limit task was also scheduled. Open blockers: clean Windows install, real microphone speech, Cyberpunk/PresentMon, game adapters, touch/controller regression and audio/video evidence are not validated. Release not published.

## Axiom neural voice, lifecycle and installer update (2026-12-17)

- **Root causes fixed:**
  - Installer `startup` task had `checkedonce` and was not selected by automated installs; `[Run]` also ran `remove-startup` when the task was absent. The task is now default-checked, `/ENABLEMOUSECONTROL=1` is supported, `startup_mouse_control` is persisted with `AppConfig.Flush()`, and an explicit `0` preference is respected. Non-elevated helpers accept an existing task that already points to the installed exe or fall back to `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\WinXoticGenesis`.
  - Axiom windows survived their hub because `IntelligenceWindow` did not own the parent lifecycle. Owner `FormClosed`, `VisibleChanged` and `HandleDestroyed` now stop the service and close/hide Axiom.
  - KokoroSharp `Synthesize()` returns raw 24 kHz mono 16-bit PCM, not a WAV file, which caused `Not a WAVE file - no RIFF header`. `NeuralVoiceService` now wraps the PCM in a WAV header with `WaveFileWriter` and `KokoroPlayback.waveFormat`.
  - Publish output did not include the Kokoro `voices/` folder because the package target only copied to build output. `GHelper.csproj` now copies `$(PkgKokoroSharp)\content\voices\**\*` to both output and publish; the installer verifies `KokoroSharp.dll`, `MisakiSharp.dll`, `onnxruntime.dll`, `voices/af_heart.npy`, LLamaSharp and Vulkan.
- **Neural voice:** KokoroSharp.CPU 0.8.5 (Kokoro-82M Apache-2.0, ONNX Runtime CPU MIT), model `kokoro-fp16.onnx` cached under `%LOCALAPPDATA%\WinXotic\Intelligence\Voices`; 61 bundled voice files. Catalog: Michael (default), Fenrir, Onyx, Puck, Heart, Bella, Nova, George, Emma. SAPI remains fallback. Evaluated alternatives (KittenTTS, MeloTTS, StyleTTS2, Chatterbox, F5-TTS) were rejected for handheld CPU footprint, CUDA dependency or packaging/licensing risk; Kokoro CPU was selected for quality, speed, offline licensing and small runtime.
- **Personality and speech:** `AxiomPersonality` presets (High Energy default, Technical, Casual, Professional, Calm, Custom), `SpeechTextPreparer` strips Markdown/code/URLs/emoji and expands WinXotic terms, and the default prompt asks for plain conversational text without emoji/Markdown. `IntelligenceSettings` persists `intelligence_voice_name`, `intelligence_personality` and `intelligence_use_neural_voice`.
- **Changed files:** `app/Intelligence/NeuralVoice.cs`, `SpeechTextPreparer.cs`, `AxiomPersonality.cs`, `AudioServices.cs`, `IntelligenceSettings.cs`, `IntelligenceService.cs`, `IntelligencePanel.cs`, `IntelligenceWindow.cs`, `app/Settings.cs`, `app/Fullscreen/GenesisFullscreenForm.cs`, `app/Helpers/Startup.cs`, `app/GHelper.csproj`, `installer/WinXotic-Genesis.iss`, `app/Intelligence/Assets/THIRD_PARTY_NOTICES.md`, docs, and sample WAVs under `tools/audio-samples/`.
- **Build/package:** `dotnet build app/GHelper.csproj --no-restore -c Release -p:Platform=x64` (0 errors); `dotnet publish ... -r win-x64 --self-contained true -p:IncludeAxiomModel=false --output dist/publish-slim`; ISCC produces `dist/release-slim/WinXotic-Genesis-Setup-v2.0.0.exe` (239,062,400 bytes, SHA-256 `6d0c0f34d0dbe033166e9b928c8026b919d10d7c6ef3104033a0629109403e63`). Installed silently with `/TASKS=startup /ENABLEMOUSECONTROL=1`.
- **Validated:** silent install default and explicit mouse-control paths; explicit disable preference; per-user task points to installed exe with `startup`; installed app loaded Qwen model and answered unseen questions; neural voice loaded, previewed and spoke; state showed Speaking; voice switched Fenrir→Michael without restart and persisted; closing Side Hub and WinXotic Fullscreen closed Axiom while the process stayed alive; Genesis Fullscreen opened its embedded Axiom view. Audio samples: `tools/audio-samples/before-sapi.wav`, `tools/audio-samples/after-kokoro-am_michael.wav`.
- **Unverified:** human listening/quality scoring, physical controller paddle+stick mouse movement/clicking, Windows reboot timing, clean Windows install, installer wizard visual selection state, microphone conversation/echo tests, and long-duration resource measurements. These require device interaction or listening and were not claimed as passed.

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
