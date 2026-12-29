# WinXotic dependencies

## Pulse 2.1.1 · 29 December 2026

2.1.1 uses GameInput.h and gameinput.lib from the Windows SDK, tested with 10.0.28000.0. The native bridge uses the in-box GameInput runtime.

## 2.1.0-alpha.5

The center reuses the existing ASUS model feeds, Windows Configuration Manager, System.Management and WinVerifyTrust. Downloads use HttpClient and the built-in ZIP reader. No new runtime service.

Sidebar fitting reuses WinForms controls and the existing HUD pager. No package changes. [Release notes](RELEASE-v2.1.0-alpha.5.md) · [Validation](docs/ALLY-RENDER-AUDIT.md)

## Automated Ally regression · 2026-12-20

Standby initialization uses the existing LLamaSharp, KokoroSharp and NAudio versions. No new runtime dependency or paid service was added. [Evidence](docs/AXIOM-ISOLATED-REGRESSION.md)

## Ally X companion candidate · 2026-12-20

Gemma 4 E4B IT Q4_K_M is under local evaluation. Redistribution and offline provisioning remain open. [Handheld evidence](docs/AXIOM-HANDHELD.md)

## Ally companion evaluation · 2026-12-20

Benchmark-only llama.cpp b13559 and pinned GGUF revisions are listed in tests/CompanionEvaluation/catalog.json. The product dependency baseline remains LLamaSharp 0.30.0. [Evidence](docs/AXIOM-COMPETITION.md)


## Engineering checkpoint · 2026-12-20

No dependency versions changed. Existing local Sherpa, Whisper, LLamaSharp, Kokoro, FFmpeg and AMD bridge dependencies remain in scope. [Local results and rollback](docs/GENESIS-LOCAL.md) | [Earlier evidence](docs/GENESIS-READINESS.md)

## 2026-12-17 - WinXotic Genesis v1.0.1

No new managed NuGet package or paid service was added. Runtime media tools verified on the Ally X: FFmpeg/FFprobe 9.1, yt-dlp 2026.12.06 and Deno 2.9.9 under `%LOCALAPPDATA%\WinXotic\MediaTools` (official sources, verified downloads, rollback retained). Playnite's `LiteDB.dll` (4.1.4) is loaded by reflection at runtime from an installed Playnite copy to read `library/games.db`; it is not redistributed. Trailer storage default raised to 64 GB. All packages remain unsigned.

## 2026-12-17 - WinXotic Genesis v1.0.0

No new runtime package or paid service was added. The release uses the existing .NET 10 self-contained Windows x64 publish, WPF/WinForms, Microsoft.Win32.TaskScheduler, HidSharpCore, NAudio, FftSharp, NvAPIWrapper and the unchanged `ExoticAdlxBridge.dll` native bridge. Inno Setup 6 compiles the installer. yt-dlp, FFmpeg/FFprobe and optional Chiaki-ng remain runtime-managed components with their own licenses. All packages are unsigned.

## 2026-12-16 - Genesis fullscreen transplant

No new package, tool or runtime dependency. `app/GHelper.csproj` enables WPF (`UseWPF`) and embeds `Fullscreen/Assets/Command.png`; WPF assemblies are part of the existing .NET 10 Windows Desktop runtime. yt-dlp, FFmpeg/FFprobe detection, updates and trailer cache stay in the existing `MediaDependencies`, `LibraryMediaQueue` and `TrailerDownload` paths.

## 2026-12-15 - ROM discovery - Descriptor classification

Uses the active emulator extension list.

## 2026-12-15 - WX-18/19 - HUD quality selection

Uses the existing controller choice implementation.

## 2026-12-15 - WX-10/12 - Assignment refresh

Uses existing local media validation.

## 2026-12-15 - WX-18 - Quick Connect preferences

Uses existing local configuration transactions.

## 2026-12-15 - WX-16 - Shared trailer files

Path and drive checks use System.IO.

## 2026-12-15 - WX-07 - Home cancellation race

Uses existing WinForms button handling.

## 2026-12-15 - WX-04 - Interactive synthetic Home preview

The preview uses the existing .NET 10 Windows desktop test runtime.

## 2026-12-15 - WX-07 - Controller poster selection

Uses WinForms button focus and the existing controller adapter. No new runtime dependency.

## 2026-12-15 - WX-04 - Home layout and LCD route

Reuses System.Management through LcdBrightness and existing WinForms rendering. Settings audit remains at 1,044 calls and 388 literal or constant names.

## 2026-12-15 - WX-09 and WX-15 embedded playback focus

Reuses the existing Windows media decoder, Form activation events and local FFmpeg fixture generator. No additional timer or background service.

## 2026-12-15 - WX-18 PlayStation streaming profile isolation

Reuses ControllerComboBox, existing settings storage and BackgroundActivity. StreamingRoute links production controls, page and session logic with simulated clients, theme and profiles. No provider or SDK installed.

## 2026-12-15 - WX-21 Lossless Scaling target lifetime

Existing Windows foreground APIs and settings writer. Requires one same-session Lossless Scaling instance. No tool installation, privileged operations or new packages.

## 2026-12-15 - WX-07 and WX-09 console panel navigation

Reuses the existing Windows edit control and message binding for line count and scrolling. No additional hooks, services or input timers.

## 2026-12-15 - WX-05, WX-07 and WX-24 telemetry painting

Reuses WinForms and System.Drawing. No timing service, driver, timer-resolution change, GPU dependency or new background thread.

## 2026-12-15 - WX-04, WX-06 and WX-07 Home navigation

The existing WinForms controller and rendering implementation covers the editor shortcut and glow. No new package, process, network or polling dependency.

## 2026-12-15 - WX-09 and WX-15 Home details and trailer playback

TrailerRoute shares existing fullscreen and offline test adapters and links the real production route, panel, selector and decoder. Requires existing FFmpeg and Windows media support. No new packages.

## 2026-12-15 - WX-11, WX-16 and WX-17 Queue and assignment recovery

The offline harness links the existing SettingsStore for isolated file locking and replacement. No new dependencies or provider access.

## 2026-12-15 - WX-11 Media tool identity and provider references

Both local Gyan 9.1-full_build-www.gyan.dev binaries reported GPLv3 or later. [See upstream license and provider links](docs/OFFLINE-TRAILERS-EVIDENCE.md). No download, tool installation or redistribution occurred.

## 2026-12-15 - WX-11 Per-source offline permission

Uses existing Windows Forms, SHA-256, queue persistence and media adapters. Tests use isolated transport handlers and locally generated silent patterns. No live calls or new tools.

## 2026-12-15 - WX-05 and WX-19 Battery and GPU telemetry

Reuses existing sensor readers and Windows status interop. No additional driver or polling thread.

## 2026-12-15 - WX-04 and WX-20 Full-screen performance profiles

Uses existing modes, controls and preferences. Settings inventory scan passed with 1,052 calls in 265 files.

## 2026-12-15 - WX-07 and WX-15 Controller access to tabbed settings

Uses existing Windows Forms TabControl and shared controller helpers. No new libraries or setting keys.

## 2026-12-15 - WX-15 Manual playback and natural completion

Uses the existing Windows Media Player control and local FFmpeg test fixture. Settings inventory now has 1,052 candidate calls in 265 files.

## 2026-12-15 - WX-18 Streaming profile recovery and measurements

Streaming tests link the existing SettingsStore for temporary disk fixtures. No new package, installed client or network access required. Settings inventory now records 1,051 calls across 265 files.

## 2026-12-15 - WX-08, WX-09 and WX-24 Controller recovery and Home rendering

Existing WinForms and System.Drawing paths provide both direct rendering and the bounded cache. No new package, service or global timer adjustment.

## 2026-12-15 - WX-04 to WX-06 Home navigation and compact readings

Uses existing WinForms controls, controller routing, GDI text measurement and atomic settings storage. Fixture artwork is generated locally by the existing ConsoleHome harness.

## 2026-12-15 - WX-23 Media session controls

Uses the existing Windows media session manager. Availability depends on the player exposing a recognized source ID and the corresponding command capability.

## 2026-12-15 - WX-22 Save comparison and interrupted replacement recovery

Local restoration and recovery require writable private backup storage. The shared recovery option resolves the configured paired Syncthing folder with the existing local API. No new package or service is required.

## 2026-12-15 - WX-20 and WX-25 Interrupted boost recovery

Uses local Windows account storage, the existing SettingsStore and built-in JSON and SHA-256 support. No service or extra package is required. Temporary overrides need writable exclusive access to the local recovery folder.

## 2026-12-15 - WX-19 and WX-20 Overlay lifetime and session profiles

Uses the existing Windows ETW and power APIs. The overlay tests inject callbacks without starting ETW. The power tests use an in-memory plan and synthetic profile transitions.

## 2026-12-15 - WX-18 and WX-21 Stream and shortcut targets

No dependency changes. The new checks use Windows process metadata and callbacks already available to the managed HUD. Synthetic tests require no running external client.

## 2026-12-15 - WX-12 through WX-16 Local trailer migration

Uses existing SHA-256, FFmpeg, FFprobe and Windows Media Player paths. Tests supply synthetic HTTP responses through a local message handler. No provider downloads or tool installation occurred.

## 2026-12-15 - WX-06 and WX-15 Pacing and playback cleanup

The optional --clock test uses an unnamed high-resolution Windows waitable timer with timer modification and synchronization rights. It is disposed after the run. No extra package, service or driver is involved.

## 2026-12-15 - WX-06 to WX-08 Sidebar responsiveness and persistence

The sidebar uses the existing WinForms timer and Stopwatch. No display mode, system timer-resolution or input driver changes.

## 2026-12-15 - WX-09 Fullscreen titles and navigation

No provider or client installation changes. [Coverage](docs/FULLSCREEN-COVERAGE.md) separates discovery, metadata and launch support.

## 2026-12-15 - WX-17 Durable media queue decisions

Media dependency setup errors have a distinct exception type. Change notification does not reset exhausted jobs or provider backoff schedules. The fixture substitutes local cache delegates and never installs missing dependencies.

## 2026-12-15 - WX-25 Bounded recovery and diagnostics

Settings recovery uses the existing timer, .NET JSON validation and atomic file replacement. The health panel reuses the existing observation and logging infrastructure. No new services.

## 2026-12-15 - WX-22 Recovery at save replacement

Rollback uses the existing .NET filesystem APIs. Use a filesystem supporting atomic replacement with a backup on the same volume. No fallback to destructive copy.

## 2026-12-15 - WX-22 Save Sync conflict review

Synthetic save checks require no running Syncthing service. Ludusavi was absent from PATH and checked conventional Program Files, user Programs and Scoop paths. A verified executable and isolated disposable restore target are needed to test its own format.

## 2026-12-15 - WX-18 Streaming PC safeguards

WX-18 adds no dependencies. The negative tests inject lookup results, synthetic profiles and pairing metadata without invoking installed clients.

## 2026-12-15 - WX-07 / WX-28 controller handoff and settings confirmation

No service or runtime package added. GamepadIsolation uses the installed .NET 10 Windows desktop SDK.

## 2026-12-15 - WX-19 and WX-21 overlay positioning and shortcut validation

The overlay fixture uses existing Windows Forms, user32 and GDI. No game, driver, third-party tool or external package was installed.

## 2026-12-15 - WX-04 / WX-28 full-screen Home and capture evidence

Full-screen Home uses existing Windows Forms, Segoe UI, Segoe MDL2 Assets and the local artwork cache. No dependency installation or remote image request.

## 2026-12-15 - WX-10 through WX-17 local assignment and recovery

Existing FFmpeg, FFprobe and the Windows decoder exercised synthetic media. No external provider or tool download occurred.

## 2026-12-15 - WX-22 / WX-06 screen-off completion and responsive wake

No new service or package. Screen-off sessions consume the existing Windows console display notification registration.

## 2026-12-15 - WX-16 / WX-25 automatic trailer source recovery

No additional packages. The player fixture reused local FFmpeg and the Windows decoder.

## 2026-12-15 - WX-08 / WX-25 durable sidebar lock and layout recovery

No new package. The existing JSON reader and settings writer handle the sidebar lock and layout.

## 2026-12-15 - WX-22 in managed regression

The regression command now requires restored SaveSync test assets. No extra product dependencies.

## 2026-12-15 - WinXotic save transfer and restore guards

tests/SaveSync uses the existing Windows .NET 10 SDK with no package references, network requirement or Syncthing process.

## 2026-12-15 - WX-03 and WX-23 comparison

The optional inventory script uses Python 3 standard library and Git. No runtime package was added.

## 2026-12-15 - WX-05 compact telemetry and regression command

No new runtime package. Optional APU measurement reuses the existing Windows counter. Synthetic tests require the cached System.Management package for PowerControls and Windows Desktop .NET 10.

## 2026-12-15 - Display controls

Uses existing [WmiMonitorBrightness](https://learn.microsoft.com/en-us/windows/win32/wmicoreprov/wmimonitorbrightness) and [WmiSetBrightness](https://learn.microsoft.com/en-us/windows/win32/wmicoreprov/wmisetbrightness-method-in-class-wmimonitorbrightnessmethods) interfaces.

## 2026-12-15 - Controller sidebar scrolling

The route test now links the production HudSidebarButton and ControllerNavigation code without a hardware or input driver.

## 2026-12-15 - CPU Boost controls

Corrected the index output width to DWORD as documented for [PowerReadACValueIndex](https://learn.microsoft.com/en-us/windows/win32/api/powrprof/nf-powrprof-powerreadacvalueindex). No power-management dependencies added.

## 2026-12-15 - Unified streaming

The existing clients remain external. [Xbox Cloud Gaming](https://www.xbox.com/play) and [GeForce NOW](https://play.geforcenow.com/) open in the browser after confirmation. No cloud credentials or subscriptions are handled by WinXotic. The [Moonlight v6.2.0 host lookup](https://raw.githubusercontent.com/moonlight-stream/moonlight-qt/v6.2.0/app/backend/computerseeker.cpp) accepts UUID or address.

## 2026-12-15 - Media queue controls

Queue checks use a synthetic transport and existing Windows Forms controls. No additional packages. The replay test needs no network or media tools.

## 2026-12-15 - Fullscreen startup

FullscreenRoute links the production ScreenNavigation source against .NET 10 Windows Forms without added packages.

## 2026-12-15 - Playnite export videos

Checked filenames against [Extra Metadata Loader source](https://raw.githubusercontent.com/darklinkpower/PlayniteExtensionsCollection/a9dab36d994eed2b61fe903cb1ea32aa06657dbf/source/Generic/ExtraMetadataLoader/Helpers/ExtraMetadataHelper.cs). No plugin or external service required.

## 2026-12-15 - Micro trailer segment and restore

Reuses FFmpeg and FFprobe for clipping and verifying the selected range. No additional dependencies.

## 2026-12-15 - Lossless Scaling focus and managed validation

Nine locally cached NuGet archives passed dotnet nuget verify --all with offline revocation. Isolated restore followed by a forced locked restore succeeded using a new diagnostic lock under app/obj/omega-offline. No historical lock, online vulnerability check or new tool install.

## 2026-12-15 - Recursive discovery

Recursive discovery tests use the .NET SDK and an inert file with an .exe suffix to satisfy the path check. No emulator installation is needed.

## Offline media test dependencies

The linked .NET 10 Windows test harness uses the existing FFmpeg and FFprobe executables on PATH. The optional `--player` checks use the registered Windows Media Player ActiveX control on an interactive Windows desktop. No YouTube tool, provider login or network access is used by the harness.

## Axiom Intelligence 2.0 additions

- Persistent memory and routines use Windows DPAPI through `crypt32.dll`; no new third-party package is added.
- Model acquisition downloads the same Qwen3-4B-Instruct-2507 Q4_K_M GGUF from `https://huggingface.co/unsloth/Qwen3-4B-Instruct-2507-GGUF` and verifies SHA-256 `3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597`.
- The slim installer omits the model and uses the integrity-checked acquisition path on first use. A local model file in `%LOCALAPPDATA%WinXoticIntelligenceModels` is used first.

## WinXotic Intelligence (v1.1.0)

| Component | Version / artifact | Source | Licence |
|---|---|---|---|
| Qwen3-4B-Instruct-2507 Q4_K_M GGUF | 2,497,281,120 bytes; SHA-256 `3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597` | https://huggingface.co/unsloth/Qwen3-4B-Instruct-2507-GGUF | Apache-2.0 |
| LLamaSharp | 0.30.0 | https://github.com/SciSharp/LLamaSharp | MIT |
| LLamaSharp.Backend.Cpu | 0.30.0 | NuGet | MIT |
| LLamaSharp.Backend.Vulkan | 0.30.0 | NuGet | MIT |
| llama.cpp native libraries | bundled with LLamaSharp 0.30.0 | https://github.com/ggml-org/llama.cpp | MIT |
| NAudio | 2.4.0 | https://github.com/naudio/NAudio | MIT |
| NAudio.Wasapi | 2.4.0 | NuGet | MIT |
| System.Speech (Windows SAPI) | 11.0.1 | Microsoft | Windows / .NET package terms |
| FftSharp | 2.2.0 | https://github.com/swharden/FftSharp | MIT |

The LLM model, speech recognition models and native runtimes are included in the publish payload under `Intelligence/Assets/` and `runtimes/`. Third-party notices are in `app/Intelligence/Assets/THIRD_PARTY_NOTICES.md`. Offline speech recognition uses whisper.cpp through Whisper.net 1.9.0 (CPU runtime, Windows x64) with `ggml-base.en.bin` and `ggml-small.en-q5_1.bin`; Windows SAPI remains a fallback for synthesis and for recognition when the Whisper model is missing and cannot be downloaded.

## Build and runtime requirements

| Dependency | Version used | Source | Licence |
|---|---|---|---|
| Windows | 11 x64 (10.0.19041 or newer) | Microsoft | commercial |
| .NET SDK | 10.0.405 | https://dotnet.microsoft.com/download | MIT |
| .NET Windows Desktop runtime | 10 | same | MIT |
| Visual Studio Build Tools (C++ desktop) | current | https://visualstudio.microsoft.com/downloads/ | Microsoft |
| CMake | 3.2x | https://cmake.org/download/ | BSD-3-Clause |
| Inno Setup 6 | current | https://jrsoftware.org/isdl.php | Inno Setup licence |
| AMD ADLX SDK | cloned at build time | https://github.com/GPUOpen-LibrariesAndSDKs/ADLX | AMD licence |

## Hardware

- ASUS ROG Ally or Ally X for the full HUD. Other Windows handhelds show only the rows their hardware supports.
- AMD Radeon graphics for the ADLX features. The bridge reports unsupported values instead of guessing.
- The HUD rows depend on drivers and firmware; no performance number is promised.

## Upstream source reviewed

`upstream-components.json` records the reviewed commit and licence for each project. It holds, among others:

| Project | Repository | Licence |
|---|---|---|
| G-Helper | `seerge/g-helper` | MIT |
| Playnite | `JosefNemec/Playnite` | MIT |
| Ludusavi | `mtkennerly/ludusavi` | MIT |
| RecompLauncher | `elripalda/RecompLauncher` | GPL-3.0 |

`scripts/Review-Upstream.ps1` re-reads those projects for licence and API changes.

## External programs the user supplies

Moonlight and Sunshine for Exotic Remote, Chiaki-ng for Exotic PlayStation, Lossless Scaling, Syncthing for Exotic Sync, FFmpeg and FFprobe for media, and the emulators the user already installed. WinXotic does not bundle or install them.

## Integrity

- Releases carry `WinXotic-v<version>-SHA256.txt`; the in-app updater verifies the GitHub SHA-256 before it installs.
- No dependency is vendored in the repository; every one is fetched from its official source.

### Ally X supervised pass · 2026-12-20

No new runtime packages. The optional output test reads only the specified process through existing NAudio. [Evidence and rollback](docs/GENESIS-SUPERVISED.md)
