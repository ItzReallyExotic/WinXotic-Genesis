<p align="center">
  <img src="docs/winxotic-banner.jpg" width="1280" alt="WinXotic Genesis banner">
</p>

# WinXotic Genesis

**Version 2.0.0 Stable (release 2026-12-18)** · Windows handheld gaming shell for ASUS ROG Ally and compatible x64 Windows devices.

WinXotic Genesis combines the proven WinXotic RC6 backend with the fullscreen Genesis interface. It is an independent product built on the GPL-3.0 WinXotic/G-Helper foundation. Existing `%APPDATA%\GHelper` settings and `%LOCALAPPDATA%\WinXotic` data remain compatible.

## Download and install

Latest stable release: **https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/tag/v2.0.0-stable-20261218** (branch `releases/v2.0.0-stable-20261218`)

> **2026-12-18 audit repair (local branch `fix/zero-regression-20261218`):** fixed the Side Hub self-closing crash (wrong `GetCurrentThreadId` DLL), main-trailer muting of micro clips, fullscreen trailer settings key mismatches, live trailer sound toggling, output-device/resume audio rebind, and the Side Hub input freeze after leaving fullscreen (`ScreenNavigation` nested fullscreen handoff now restores the pre-fullscreen Side Hub bounds and enabled controls). Installed DLL `c177fb4f…f4f4e5` matches the tested build; see `DEFECT_REGISTER.md` for evidence, automated 100-cycle acceptance and pending physical checks. The published GitHub release `v2.0.0-stable-20261218` was replaced on 2026-12-19 with a new installer built from this branch: `WinXotic-Genesis-Setup-v2.0.0.exe` SHA-256 `6d7e8f5f5f0b919053f384d27b889eab2b866d8185c3b9a2894bfd7b4f327f92`.

- `WinXotic-Genesis-Setup-v2.0.0.exe` — per-user Windows x64 installer wizard (recommended). SHA-256 `f29910860d6fea041f1d9100dc86d7a4d11a5e0a9bb917d57c2b1209f1286930`.
- `SHA256SUMS.txt` — SHA-256 hash for the installer.
- Older `v1.0.1` stable release: **https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/tag/v1.0.1** (`WinXotic-Genesis-Setup-v1.0.1.exe` and `WinXotic-Genesis-Portable-v1.0.1.zip`).

The installer and binaries are **unsigned**. Windows SmartScreen can show a warning; verify the SHA-256 checksum before you run a package. No paid signing service is used.

### Supported devices and operating systems

- Windows 10 version 2004 (build 19041) or later, Windows 11, x64.
- ASUS ROG Ally X / ROG Ally (hardware features use the ASUS driver and ACPI interface).
- Other x64 Windows handhelds and desktops can use the library, launcher, trailers and fullscreen interface; hardware controls that depend on ASUS services are unavailable there.

### First launch

1. Run the installer and select an install folder (default `%LOCALAPPDATA%\Programs\WinXotic Genesis`).
2. Keep **Start WinXotic Genesis when I sign in (enables controller-to-mouse control before the HUD opens)** enabled — it is selected by default. Silent/automated installs can pass `/ENABLEMOUSECONTROL=1`; WinXotic records `startup_mouse_control=1` in `%APPDATA%\GHelper\config.json`. If you explicitly disable it, later upgrades keep it disabled.
3. Optional: enable the desktop shortcut and the Exotic PlayStation component.
4. Finish the wizard and leave **Launch WinXotic Genesis** selected.
5. If a previous WinXotic installation exists, the installer backs up `config.json` to `%APPDATA%\GHelper\config.pre-genesis-<timestamp>.json`, installs Genesis in its own folder, and removes the previous WinXotic program installation without touching user settings or media data.

## Side Hub direct launch and Command Center lifecycle repair (2026-12-18)

- **Direct game launch:** Side Hub Recent Games, Quick Launch, shortcuts and launcher entries now start games directly through the new `SideHubGameLaunchService`. They never create or activate fullscreen WinXotic (`GenesisFullscreenForm`) as an intermediate step. Launch arguments, ROM/emulator targets, save sync, profiles, playtime tracking and launch claims are preserved, and the Side Hub dismisses after a successful start.
- **One Command Center lifecycle:** all open/close/toggle paths use one thread-safe `SideHubVisibilityController` with `Closed/Opening/Open/Closing` states, a 40 ms high-resolution duplicate guard, safe interruption during transitions and one cleanup path for routes, owned forms, timers and passive overlay state. Foreground focus restore is reliable, and passive overlay mode is used only over a game or WinXotic's own window, not over the desktop. Hotkey registration is serialized and deduplicated.
- **Responsiveness and resource fixes:** AMD ADLX feature-state queries that could block the UI thread for seconds now run on one serialized background worker throttled to 15 s; peripheral battery refresh uses the provider's 20 s throttle; rapid presses are no longer dropped by low-resolution tick timing.
- **Validation and release:** Release build 0 warnings/0 errors. Repair commit `808dc116d2b6532332c12bc139baa572cacaa060` after checkpoint `checkpoint-before-sidehub-repair-20261218` (`d523a8a`); docs commit follows on branch `releases/v2.0.0-stable-20261218`, tag `v2.0.0-stable-20261218`. Published as **WinXotic Genesis v2.0.0 Stable (2026-12-18)**; this is the first stable release of this repair line and no issues have been reported so far. `dist/accept-sidehub-repair.log` passes 59/59 checks on the installed build: one Side Hub window, 100 sequential toggles with no failures or duplicates, 0/100 foreground mismatches, rapid and transition toggles, Quick Launch and Recent shelf PC/emulator/Steam direct launches with no Genesis fullscreen surface, passive overlay style/foreground preservation, Axiom host and sidebar navigation, stable processes/handles and no lifecycle errors. Installer SHA-256 `f29910860d6fea041f1d9100dc86d7a4d11a5e0a9bb917d57c2b1209f1286930`; installed `WinXoticGenesis.dll` SHA-256 `6d62f804d3b4d60a15a7d2b28751757602f1a0cee4b21b5ef201d12adf162e93` matches publish. See `HANDOFF.md` for limits: physical Command Center/controller/touch presses, real gameplay, visual Lossless Scaling capture check, reboot and long stress were not run by the agent; Side Hub App Shortcuts, Favorites and fullscreen library launch were compiled but not runtime-tested in this pass.

## Axiom Intelligence, neural voice and startup mouse control

- **Local neural voice:** Axiom uses KokoroSharp/Kokoro-82M (Apache-2.0, ONNX Runtime CPU) for offline speech. The default voice is **Michael** (`am_michael`). The curated catalog includes Michael, Fenrir, Onyx, Puck, Heart, Bella, Nova, George and Emma. Voice files are bundled in the installer; the 157 MB `kokoro-fp16.onnx` model downloads on first use to `%LOCALAPPDATA%\WinXotic\Intelligence\Voices` and is cached. Windows SAPI remains a fallback when the neural engine is unavailable.
- **Voice and personality:** Axiom settings provide one-click voice preview, voice/ personality selection, speech speed, volume and animation intensity. Personality presets are High Energy (default), Technical, Casual, Professional, Calm and Custom. Voice and personality persist independently in `config.json` and apply without restarting WinXotic.
- **Speech preparation:** Markdown, code fences, URLs and emoji are removed from spoken text; common WinXotic terms and units are expanded for clearer pronunciation.
- **Axiom lifecycle:** Axiom follows its originating hub. Closing the Side Hub or WinXotic Fullscreen closes Axiom and stops speech/microphone capture; Genesis Fullscreen's Axiom view closes with its host. Closing Axiom never closes WinXotic.
- **Startup input priority:** The `startup` argument initializes controller input before the full interface, AI model or voice engine loads. When `startup_mouse_control=1` (the installer default), WinXotic applies controller mode Mouse during startup before interfaces are created and without touching Axiom, the model or the voice engine. The installer's startup task is enabled by default and is persisted with `startup_mouse_control` in `config.json`.
- **UI responsiveness and Axiom isolation (2026-12-17 repair):** model inference, model loading, neural voice synthesis, speech playback/cancellation, microphone initialization, model checksum verification and background routine host actions run asynchronously and off the WinXotic UI thread. Axiom open failures show a non-modal notification instead of blocking the side hub. Hidden Atomic Core animation detaches its render loop (hidden CPU about 1.3% of one core). Full-screen Home reads the game library off the UI thread. Corrected slim installer: `WinXotic-Genesis-Setup-v2.0.0.exe`, 239,066,371 bytes, SHA-256 `6ede3497078ed5f8ee3db95bd8c5776be3b4079fa0487c4654ddf5898a9bab5f` (commit `a656ac4`, not published). Installed acceptance measured side-hub max ping 11–30 ms across Axiom closed/loading/generating/speaking/closing, navigation and startup; see `HANDOFF.md` for details and remaining limitations (visible animation CPU cost, one-time 320–400 ms first open of Axiom/Genesis, and pending physical input/reboot/voice-quality checks).

## Axiom privacy, wake-word and wake-latency repair (2026-12-18, uncommitted source)

- **Local wake-word gate:** Axiom now runs as an independent local agent using sherpa-onnx keyword spotting for "Axiom" / "Hey Axiom" and priority commands (`Axiom stop`, `Axiom stop listening`, `Axiom go to sleep`). Whisper, the LLM and actions stay inactive until a wake match; unactivated audio is discarded and never transcribed, stored or sent. Microphone mute stops capture completely.
- **Activation and states:** Execution requires a fresh, unexpired wake activation (`CommandExecutionGuard`, 5 s awaiting / 30 s processing TTL). Runtime states are `MUTED`, `STANDBY`, `LISTENING`, `PROCESSING`, `RESPONDING`, `INTERRUPTED`; the agent returns to `STANDBY` after each interaction or 5 s with no command. Priority commands cancel speech, pending LLM/action work and active transcription immediately.
- **Wake acknowledgement latency:** Profiling the previous installed build showed a fixed 2.8 s wait, then cold Kokoro voice loading, synthesis and playback inside the conversation turn (about 12–15 s total). The spoken "Yes?" acknowledgement is now decoupled from Whisper, the LLM, network and model loading. It is pre-cached with the selected voice in a short-lived helper process (`%LOCALAPPDATA%\WinXotic\Intelligence\VoiceCache`), with a SAPI fallback cache, and played immediately after the wake beep. The 120 s idle watchdog unloads Kokoro to protect standby RAM.
- **Immediate commands and echo:** User speech right after the wake word is accepted while the acknowledgement is still playing. The wake acknowledgement is stopped when user speech starts; the echo gate now uses the measured acknowledgement level instead of blocking normal speech, and transcripts without a repeated wake word are accepted only for speech that begins immediately after a fresh keyword-spotter match (not acknowledgment echoes or late background talk).
- **Measured on the installed build:** 20 of 20 consecutive wake cycles completed on the installed `WinXoticGenesis.exe` (build with a test-only virtual microphone source, because the room's background TV prevents a repeatable acoustic 20-cycle run). Acknowledgement start latency: min 281 ms, average 550 ms, p95 672 ms, max 734 ms, all 20 under 1 s. Working set 132–152 MB, private memory 98–119 MB during the test, about 7.2% of one core average including the test source; normal standby measured 138 MB working set / 101 MB private. Tests: guard 11/11, matcher 38/38, segmenter 10/10, service 28/28. Privacy cases (ordinary talk, TV dialogue, launch phrase without wake) produced 0 wakes, 0 transcripts and 0 actions. `Axiom stop` interrupted an in-flight command transcription with no action executed.
- **Limits:** Source changes are uncommitted. The UI was not visually viewed in this pass. Earlier physical speaker-to-mic single wakes succeeded at 218–313 ms, but a physical 20-cycle run was not repeatable because of loud room audio. Details and logs are in `HANDOFF.md` and `dist/`.

## What is included

## Axiom Intelligence 2.0 (v2.0.0)

WinXotic Genesis now carries the **Powered by Axiom Intelligence** identity. The native Atomic Core icon remains above primary navigation in the Side Hub, WinXotic Fullscreen Home and Genesis Fullscreen.

- **Memory:** explicit preferences, aliases, corrections and configuration notes are stored in a DPAPI-encrypted local store with provenance, confidence, scope and revision history. Use "Remember that ...", "Remember this", "Forget that", "What have I taught you?" or "When I say PlayStation, I mean Remote Play". Memory can be exported and imported as an encrypted `.axiom` file.
- **Routines:** teach ordered routines in plain language, for example "When I say bedtime mode, lower brightness to 20 percent, enable silent mode and set the refresh rate to 60 Hz". Routines use only typed, verified actions and report failures.
- **Model acquisition:** the slim installer is 101 MB and fits GitHub. On first use, Axiom downloads the exact Qwen3-4B-Instruct-2507 Q4_K_M GGUF from the official unsloth repository and verifies its SHA-256. A local model in `%LOCALAPPDATA%WinXoticIntelligenceModels` is used first when present.
- **Local-first:** no paid APIs, cloud fallback, accounts or API keys. Memory and routines stay local and are protected with Windows DPAPI for the current account.

### Axiom validation status

Validated on this device: build succeeded; service harness 24/24 including memory and routine tests; v2.0.0 installed over v1.0.1; installed app launches from the installed path; Axiom panel and Atomic Core visually checked in the Side Hub, WinXotic Fullscreen Home and Genesis Fullscreen; Axiom opened and answered through the local model. The installer runtime error "Atomic Core asset is missing from the installer payload" was traced to single backslashes in the Inno Setup path strings; the installer now uses doubled backslashes, verifies the Atomic Core SVG, notices, LLamaSharp and Vulkan runtime after files are copied, and reinstalls cleanly. Axiom open failures are isolated so the HUD and fullscreen interfaces stay available. The per-user startup task now points to the installed `WinXoticGenesis.exe` and was launched through Task Scheduler to verify the installed path. Still open: clean Windows install, real spoken microphone commands, Cyberpunk/PresentMon measurements, game configuration adapters, physical touch/controller regression, synchronized audio/video evidence, and the full Axiom 2.0 acceptance suite. The v2.0.0 release is not published until these gates pass.

## WinXotic Intelligence (v1.1.0)

WinXotic Intelligence is a native, self-contained assistant built into WinXotic Genesis. It does not require Ollama, LM Studio, Python, Docker, API keys, accounts or internet access for core offline use.

- **Atomic Core:** the approved SVG is at `app/Intelligence/Assets/atomic-core.svg` and is rendered by the native WPF `AtomicCoreControl`. It sits above primary navigation in the Side Hub, WinXotic Fullscreen Home and Genesis Fullscreen. Every visible instance shares one state.
- **Audio-reactive animation:** the icon reacts to real microphone PCM while listening and to the actual synthesized speech playback clock while speaking. It returns to idle on silence, stops immediately on cancellation, and supports reduced motion and disabled states.
- **Local model:** Qwen3-4B-Instruct-2507 Q4_K_M GGUF through LLamaSharp 0.30.0. The default `auto` backend uses Vulkan when available and falls back to CPU. The model loads only on demand and unloads when idle.
- **Offline voice:** Windows SAPI speech synthesis and recognition. Push-to-talk, stop, mute, spoken responses and text/voice switching share one conversation history.
- **Native actions:** navigation, game launch, TDP, profiles, brightness, controller mode, trailer import, diagnostics, optimization planning with approval, undo, learned profiles and Atmosphere hooks. Actions use typed host interfaces; there is no unrestricted shell, admin or filesystem access.
- **Interfaces:** compact Intelligence panel in the Side Hub, fullscreen-native Intelligence in WinXotic Fullscreen Home, and a native Genesis overlay. Closing Intelligence returns to the previous interface.
- **Privacy:** conversation history and learned profiles stay in `%LOCALAPPDATA%WinXoticIntelligence`. No cloud fallback or background microphone monitoring is enabled by default.

### Intelligence validation status

Validated on this device: managed build 0 warnings/0 errors; 232/232 intent-router cases; audio analyzer; synthesized speech playback and cancellation; offline recognition; microphone capture; service actions 17/17; animation state/audio response; Qwen CPU and Vulkan inference; visual checks of Side Hub, Genesis, WinXotic Fullscreen Home, fullscreen Intelligence, approval/cancel, listening and settings.

Still open before release: clean Windows installation, real Cyberpunk 2077 optimization and PresentMon FPS measurement, game configuration adapters, physical touch/controller regression, real spoken microphone commands, synchronized audio/video evidence, and a compliant single-download distribution for the 2.7 GB payload (the built installer is 2,564,575,585 bytes (2.39 GiB), which exceeds GitHub's 2 GiB per-asset limit). The public v1.0.1 release is not replaced until these gates pass and release is authorized.


### Fullscreen Home and feature pages

The fullscreen Home interface uses the cyan/purple Genesis design. The independent sidebar opens native fullscreen feature pages: performance, GPU, display, audio, input, scaling, streaming, library maintenance and system pages. Each page uses the existing backend services. **Return to HUD** restores the independent side HUD. The legacy side HUD is never embedded or reparented inside fullscreen pages.

### Side HUD

The side HUD remains available on request from the tray icon, hotkey or **Return to HUD**. It shows battery, APU power, fan, temperature and TDP readings with the fullscreen telemetry bar.

### Game library and launcher

Scan Steam, Epic, GOG, Xbox/Game Pass, emulators, ROM folders and custom shortcuts. Games launch with per-game arguments, working directories, environment variables and optional Lossless Scaling. Library import, artwork lookup, metadata editing, save backups and Exotic save sync are preserved from RC6.

### Simultaneous live game-cover trailers

Visible game covers in the fullscreen shelf play muted preview trailers at the same time. The selected game plays its main trailer with audio. Offscreen players suspend, and artwork is the fallback when a trailer is missing. The trailer pipeline uses yt-dlp, FFmpeg/FFprobe and the Deno JavaScript runtime, with verified official-source updates and rollback.

### One-click trailer management

Select a game in Genesis and use **Trailer actions** (left rail, the game context menu or Game options). Every action stays inside the futuristic Genesis interface:

- **Import YouTube Trailer** — builds the search, ranks candidates deterministically by title, platform, release year and publisher, rejects unrelated or misleading results, downloads the real media, merges/converts to MP4, validates with FFprobe, generates a microtrailer, stores it locally and refreshes playback. No URL, ID or search terms are required. If matching is genuinely ambiguous, Genesis shows the ranked candidates for one-tap selection. A URL or embedded player is never treated as a finished import.
- **Import Steam Trailer** — resolves the Steam App ID (including confidently matched non-Steam entries), supports current HLS/DASH/MP4 delivery, downloads, validates, generates a microtrailer and associates it. If no Steam trailer exists, Genesis offers YouTube import.
- **Import Local Trailer** — attaches a video you already own.
- **Find Trailer Automatically** — tries Steam first, then YouTube.
- **Preview Trailer**, **Replace Trailer** and **Remove Trailer** — one click each; the previous trailer is kept for undo when possible.

Manual search, URL entry and advanced settings remain available as optional fallbacks in Game options. YouTube downloads require your confirmation that you have permission from the platform and rights holder.

### Playnite trailer recovery and library completion

Trailer settings → **Recover Playnite trailers** scans local, portable and removable/SD Playnite installations (including `%LOCALAPPDATA%\Playnite`, `%APPDATA%\Playnite`, drive roots and `ExtraMetadata` GUID folders). It reads Playnite's LiteDB game database, matches by Steam App ID, game identifiers, normalized titles, ROM names and platform, copies verified full and micro trailers into WinXotic storage without moving or deleting the originals, avoids duplicate copies by checksum, and reports unavailable drives explicitly. **Complete missing trailers automatically** audits every game and attempts the remaining ones with bounded workers, cancellation and per-game reasons. **Show library coverage report** lists exact counts and the reason for every unresolved game.

### Controller, touch and carousel

The carousel supports touch drag, mouse wheel, keyboard, D-pad/stick and controller A/B/X/Y. Focus moves through explicit regions (sidebar, profiles, tabs, hardware tiles, shelf and footer) and returns to the previous focus when a page closes. The left rear paddle plus right-stick-click gamepad-to-mouse toggle and existing hotkeys are preserved.

### Hardware telemetry and performance controls

WinXotic Genesis uses the existing ASUS/G-Helper hardware backend for performance modes, fan curves, GPU mode, display refresh, brightness, charge limit and battery care. TDP telemetry uses a single shared source for the fullscreen bar and side HUD:

- A hardware-verified wattage is shown as `8W` when the backend readback is available.
- When readback is not available, the configured active limit is shown as `8W target`; battery or APU power is never substituted for TDP.
- Values refresh on startup, profile changes, TDP slider changes, Dynamic TDP, charging state changes and interface switches.

### Gamepad-to-mouse

Controller input and the gamepad-to-mouse switch initialize before library indexing, trailer preparation and heavyweight interface work. The startup task uses the normal interactive user token with no process-priority escalation and no console window.

### Lossless Scaling, streaming and remote play

Lossless Scaling integration and WinXotic process exclusions are preserved. Exotic PlayStation (Chiaki-ng), remote-play helpers and streaming sessions use the existing RC6 integrations.

### Configuration and user data

- Settings and profiles: `%APPDATA%\GHelper\config.json` (shared with G-Helper).
- Local app data, artwork, trailer cache, tools and backups: `%LOCALAPPDATA%\WinXotic`.
- Do not rename these folders if you want to keep compatibility with existing WinXotic data.

### Startup behavior

The installer registers one scheduled task (`GHelper_<SID>`) that runs `WinXoticGenesis.exe startup` at sign-in and console connect. It starts without a PowerShell or terminal window. The app prioritizes input hotkeys, controller/gamepad-to-mouse bindings and hardware controls before fullscreen Home/library/trailer work. Sleep/resume handling is inherited from RC6.

### Sign-in, updates and uninstall

- **Startup toggle:** Settings and fullscreen System pages can enable or remove the startup task.
- **Repair/upgrade:** Run the same or a newer `WinXotic-Genesis-Setup-v<version>.exe`; files are replaced in place and settings/data remain.
- **Update checks:** Settings checks the `ItzReallyExotic/WinXotic-Genesis` release channel. Installer updates require a trusted publisher signature; unsigned portable packages are checksum-verified and staged for manual use.
- **Uninstall:** Windows Settings → Apps → WinXotic Genesis, or Start Menu → Uninstall WinXotic Genesis. The uninstaller removes the startup task and program files. User settings and `%LOCALAPPDATA%\WinXotic` data are kept.

## Screenshots

![Synthetic fullscreen Home render](docs/screenshots/console-home-synthetic-1672.png)

*Synthetic fullscreen Home render at 1672×941 (UI regression capture).*

![Side HUD on ROG Ally X](docs/screenshots/screen-5w.png)

*Side HUD telemetry capture from the Ally X baseline.*

## Troubleshooting

- **SmartScreen warning:** the packages are unsigned. Check `Get-FileHash .\WinXotic-Genesis-Setup-v1.0.1.exe -Algorithm SHA256` against `SHA256SUMS.txt`.
- **Controller-to-mouse does not work after sign-in:** confirm the task `GHelper_<SID>` is enabled in Task Scheduler and points to `%LOCALAPPDATA%\Programs\WinXotic Genesis\WinXoticGenesis.exe startup`. Re-enable startup in System settings to repair it.
- **No startup task was created during silent install:** pass `/TASKS="startup"` to the installer. The wizard selects it by default.
- **Trailers do not play:** open Trailer settings → **Update or repair media tools** to verify FFmpeg, FFprobe, yt-dlp and Deno, or use **Recover Playnite trailers** to reuse existing local media.
- **Old WinXotic appears in Start Menu:** the installer removes the previous WinXotic installation through its uninstaller. If an old shortcut remains, run the old uninstaller or delete the stale shortcut manually.
- **TDP shows a target instead of a verified limit:** the hardware readback is unavailable on that device or driver. The configured target is still the active limit applied by the backend.
- **Settings look reset after reinstalling:** settings live in `%APPDATA%\GHelper`, not in the install folder. Restore `config.pre-genesis-*.json` over `config.json` if needed.

## Known limitations (v1.0.1)

- The packages are unsigned.
- Hardware telemetry, TDP readback, controller, touch, trailer audio, sleep/resume and game launch behavior were compiled and automatically tested in part, but final physical validation on a ROG Ally X after a real reboot is still required. See the release notes.
- Some games have no suitable permitted trailer source (for example unreleased recompilations, tools such as Steamworks Common Redistributables, or titles whose YouTube results are ambiguous). The coverage report lists each one with its reason.
- The default trailer storage limit is 64 GB; large recovered collections can be managed in Trailer settings.
- Direct ACPI TDP readback can return zero on some ROG Ally X firmware/BIOS versions; the UI then reports the configured target as `target` instead of inventing a hardware value.
- The fullscreen library and trailer UI are Windows desktop/WPF; HDR and per-monitor scaling behavior follows the existing RC6 implementation.
- Some legacy WinXotic/G-Helper strings and internal identifiers remain for traceability and configuration compatibility.

## Build from source

Requirements: Windows 10/11 x64, .NET 10 SDK, Inno Setup 6, and optionally Visual Studio C++ build tools with the AMD ADLX SDK to rebuild the native bridge.

```powershell
# managed build and regression checks
dotnet build app/GHelper.csproj -c Release -p:Platform=x64
powershell -ExecutionPolicy Bypass -File scripts\Test-ManagedRegression.ps1
powershell -ExecutionPolicy Bypass -File scripts\Test-ManagedRegression.ps1 -Full

# publish a self-contained payload
dotnet publish app/GHelper.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 --output ..\WinXotic-Genesis-Payload
# copy ExoticAdlxBridge.dll from a built native bridge or the approved RC6 payload
# build installer and portable package
powershell -ExecutionPolicy Bypass -File scripts\Package-WinXotic.ps1 -Payload ..\WinXotic-Genesis-Payload -Output ..\WinXotic-Genesis-Release -InnoCompiler "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
```

See `BUILD.md`, `TESTING.md`, `ARCHITECTURE.md` and `scripts/` for details.

## Dependencies and acknowledgments

WinXotic Genesis is based on [G-Helper](https://github.com/seerge/g-helper) by Serge and contributors and on the WinXotic RC6 codebase. It uses .NET 10, WPF/WinForms, Microsoft.Win32.TaskScheduler, HidSharp, NAudio, FftSharp, NvAPIWrapper, and external tools yt-dlp, FFmpeg/FFprobe and Deno at runtime. Playnite's LiteDB assembly is loaded only at runtime from an installed Playnite copy to read its library database; it is not redistributed. The optional Exotic PlayStation component uses Chiaki-ng. See `NOTICE.md`, `DEPENDENCIES.md` and `upstream-components.json` for third-party notices and sources.

## License

GNU General Public License v3.0. See [LICENSE](LICENSE). WinXotic Genesis is distributed under the existing GPL-3.0 license of the WinXotic codebase; third-party components keep their own licenses.

## Axiom wake-word and performance quality pass (2026-12-17, local, not published)

- **Hands-free conversation:** Axiom listens in a low-power standby state for "Axiom" / "Hey Axiom" (local Whisper base.en on the segmented utterance only; no continuous Whisper or LLM). A wake word starts an active conversation that accepts follow-up turns without repeating the wake word or touching the microphone button. Goodbye phrases or the adjustable inactivity timeout (default 30 s, 5–120 s in Axiom Settings) return it to standby. A wake-only utterance gets a local "I'm here. What do you need?".
- **Voice safety:** playback-reference gate (`SpeechSegmenter.SetPlaybackReference`), a barge-in guard, and transcript-overlap echo rejection (`GameMatcher.TranscriptOverlap`, 12 s window) stop Axiom from transcribing its own speech. The microphone button is an immediate enable/disable privacy toggle; disabling it stops capture and releases the pipeline. Raw recordings are not persisted (temporary WAV deleted after each turn).
- **Speech recognition:** Whisper.net 1.9.0 + whisper.cpp runtime (CPU, no CUDA), fast `ggml-base.en.bin` default with selective second pass on `ggml-small.en-q5_1.bin` for uncertain/game-launch utterances. Audio pre-roll, trailing padding, noise gate/suppression, adaptive VAD thresholds, warm-up noise-floor learning, 900 ms end-of-speech silence and contextual prompt hints are implemented. SAPI remains a fallback.
- **Game recognition and actions:** `GameMatcher` provides normalization, token/phonetic/fuzzy ranking, Roman/numeric equivalents, abbreviations (e.g. DS3), filler stripping, ambiguity detection and confirmation. `GameLaunchVerifier` checks the real launch through the existing authorized WinXotic launch service and reports failure instead of claiming success. No arbitrary shell execution from speech; no automatic TDP/profile changes from mentioning a game.
- **CPU work:** side hub and fullscreen Home Atomic Core use the new GDI+ `AtomicCoreLite` with opaque backing; `CosmicLive` uses Eco/Balanced/Smooth/Static render scales, HALFTONE `StretchBlt`, cached haze and lower frame rates; `AtomicCoreControl` in the Axiom panel now uses a `DispatcherTimer` (4 fps standby breathing, 8 fps listening, display rate while active) instead of rendering at display rate; panel texts/brushes update only on change; standby microphone frames are not published to the visual state; microphone/analyzer skip silent bands and poll less; HUD timer 50 ms. Microphone monitoring stay costs ~1–4% one core in standby.
- **Build/install:** Release build 0 warnings/0 errors. Installer `dist/release-slim/WinXotic-Genesis-Setup-v2.0.0.exe` (551833565 bytes, SHA-256 `b0a0295e7f23309bde11e5951be8c79b229c144824a6ce3c8a0e234cc12b7423`) installed silently over the previous build; installed `WinXoticGenesis.dll` SHA-256 `2bb81f272c92f640c297f487c8b3c26219386d6cacc9eb0ce69177b38b11e87f` matches `dist/publish-slim`; bundled models verify (`ggml-base.en.bin` `a03779c8…6d002`, `ggml-small.en-q5_1.bin` `bfdff489…8ad30`).
- **Measured on the installed executable (Ally X):** visible animated side hub idle 10–14% of one core (previously ~65–72%); hidden side hub 0.0–0.4%; Axiom open in standby for ~10 s measured 9–20% total one core across runs (HUD plus panel/WPF breathing; steady sample 9.05%), microphone/standby overhead under ~1.4–6% and no continuous Whisper/LLM; typed Ask through Qwen3-4B + Kokoro speech took ~10.9 s wall, averaged ~199% of one core (~2 logical processors), and returned to `Standby · say Axiom` after playback, memory rose from ~281 MB to ~827 MB while the model was loaded. First Axiom open still takes ~0.5 s with a ~0.37–0.40 s HUD UI-thread ping; first Genesis open still shows a one-time WPF host delay. Whisper base.en transcription of "Alright, launch Dark Souls III." measured 1.4–1.7 s at 4 threads (~6 CPU-seconds). Kokoro TTS test took ~13.5 s wall for 6.55 s audio.
- **Automated tests:** build clean; matcher 20/20 (includes wake extraction, echo overlap, conversation end), segmenter 10/10 (includes playback-reference echo rejection and loud-voice barge-in), service 24/24, router 232/232, audio analyzer/TTS/STT, mic, LLM, animation. Logs in `dist/accept-final-quality7.log`, `dist/accept-axiom-standby-installed-final.log`, `dist/install-quality5.log`, `dist/iscc-quality5.log`.
- **Limitations / pending:** human microphone conversation (wake word, 10+ turns, interruptions, headphone/speaker echo, gameplay noise), physical touch/controller/mouse input, reboot startup, gameplay FPS/GPU/power and sustained 30-minute validation were not performed by the agent; real wake-word flow was not exercised by voice in this pass. Visible animated HUD is still above the 10% target in some samples; first Axiom/Genesis open is above the 100 ms target; natural neural voice quality and latency need human listening approval. `checkpoint-before-quality-pass-20261217` is at `80cef9b`; changes are committed locally only and not pushed or published.

## Fullscreen library controller and launch repair (2026-12-17, local, not published)

- **Root causes:** (1) the centered carousel card click handler called trailer-playback toggle instead of the launch pipeline, so controller A (which raises the focused button click) and mouse/touch clicks never launched a game; (2) `GamepadActivate` depended on `Keyboard.FocusedElement` being a `ButtonBase`, but focus was lost after list rebuilds, after returning from a game, or when the ElementHost did not hold WPF focus, so A fell through to trailer pause/play; (3) controller/keyboard routing had no explicit region model: filter bar left/right wrapped instead of exiting to the sidebar at the left boundary, sidebar right moved carousel selection instead of focusing the filter bar, left/right moved selection even outside the carousel, selection changes left focus on the old physical card, and rebuilt shelves destroyed focus; (4) launch action resolution ignored metadata-only storefront entries with empty actions, and invalid launch configuration errors were generic.
- **Fixes:** explicit `FocusRegion` routing (Sidebar, Filters, Carousel) in `GenesisFullscreenView.Actions.cs` with remembered last sidebar/filter focus, centered-carousel focus synchronization, `EnsureCategoryChipVisible` and `BringIntoView`; keyboard arrows and controller D-pad/analog stick share `RouteDirection`; `GamepadActivate` launches the focused/selected carousel game, activates filter chips and sidebar buttons; centered card click launches (side card click selects); `GenesisFullscreenForm` restores WPF focus when shown and ensures ElementHost focus on controller input without a prior click; duplicate frame input is suppressed; `LibraryLauncher.Actions` resolves configured actions or safe fallback exe/lnk/storefront URI; `LibraryLauncher.Build` validates executable/emulator/shortcut/script, ROM, working directory and storefront link with actionable messages; `launchPending` blocks duplicate launches; focus is restored after game exit. Trailer playback, animations, panels, Axiom and previous CPU code paths were not modified.
- **Changed files:** `app/Fullscreen/GenesisFullscreenForm.cs`, `GenesisFullscreenView.Actions.cs`, `GenesisFullscreenView.Panels.cs`, `GenesisFullscreenView.Trailer.cs`, `GenesisFullscreenView.cs`, `app/Library/LibraryLauncher.cs`, plus docs.
- **Build/install:** Release build 0 warnings/0 errors; `dist/release-slim/WinXotic-Genesis-Setup-v2.0.0.exe` = 551,836,227 bytes, SHA-256 `06669a23b538d731099797df66d73f8137ebdb9fa400506ee1c9a4e4bd63a44c`; silent install exit 0; installed `WinXoticGenesis.dll` SHA-256 `428cadd5df75fb742cbf1123a35a4b851fbd5c1bb1df745ff1cf572b141e2473` matches `dist/publish-slim`.
- **Installed runtime acceptance (Ally X):** `dist/accept_library_repair.ps1` / `dist/accept-library-repair.log` passed with 0 failures: initial focus on the carousel; carousel left/right; carousel UP -> `All categories`; right across 8 offscreen platform filters with each focused filter scrolled on screen; left boundary -> `Collections` sidebar; sidebar right -> filter bar; filter DOWN -> carousel; filter activation (Enter on focused chip) refreshed 916 -> 544 games and DOWN returned to the filtered carousel; PC game `Bloodborne PC` launched its real `Bloodborne.exe` through the library pipeline from the focused card, host hidden during play and restored with carousel focus after exit; emulated `007 - Everything or Nothing` launched `retroarch.exe` through the pipeline via UI Automation Invoke on the centered card (same button click handler as mouse/touch), host restored and focus restored after exit; navigation worked after both returns. `dist/accept-library-preserve.log`: Axiom and Return to HUD controls present; filter activation works; settled side HUD sample 6.55% one core (previous optimization preserved); fullscreen library settled sample 55.86% one core for the existing animated fullscreen presentation (unchanged by this repair). Automated tests: `GamepadIsolation` 37/37, `FullscreenRoute` all pass, `IntelligenceSystem all` pass.
- **Outstanding physical validation:** physical controller D-pad/analog stick/A/B/repeat timing/focus indicators, touch tap/scroll, and real mouse click were not exercised by a human on the Ally. The synthetic mouse click in this session was intercepted by a separate visible UWP overlay window (`Windows.UI.Core.CoreWindow`) at the test point, so activation was verified with Enter and UI Automation Invoke on the same button handler. Real controller A/Select launch, touch activation, controller focus return from a game and reboot remain for Alexander's physical acceptance. Checkpoint `checkpoint-before-library-repair-20261217` is at `676120a`; changes are committed locally only and not pushed or published.

## Axiom listening reliability pass (2026-12-17, source only, not installed or published)

- Local commit `2da3b2d` after checkpoint `checkpoint-before-axiom-reliability-20261217` (`c52d0ec`). Not packaged, installed or pushed.
- Audit of the installed app and source found the listening pipeline had no recovery path: microphone start failure stayed in `Error` forever, Windows `RecordingStopped`/device removal/sleep resume never restarted capture, the default device setting `-1` was mapped to device `0`, a transcription hang left the turn flag set so every later audio frame was dropped, and the barge-in gate let Axiom's own playback stop its speech.
- Fixes: serialized microphone start/stop with generation-guarded callbacks; Windows default input (mapper) with fallback when a configured device is absent; `CaptureStopped` notification; 5 s watchdog for capture, frame delivery (6 s stall), worker progress (150 s) and state labels; sleep/resume hook; bounded auto-recovery (1–15 s backoff, 8 attempts per 2 min, reset after 30 s healthy); 30 s transcription and 120 s turn timeouts; sticky error label repair; stronger speech echo gate and 500 ms echo tail; transcript echo rejection at 0.55 overlap.
- Checks: Release build 0 warnings/0 errors; `IntelligenceSystem` matcher 37/37, router 243/243, segmenter 10/10, service 26/26. Commands: `dotnet build app/GHelper.csproj --no-restore -c Release -p:Platform=x64`; `dotnet build tests/IntelligenceSystem/IntelligenceSystem.csproj --no-restore -c Release -p:Platform=x64`; `dotnet tests/IntelligenceSystem/bin/x64/Release/net10.0-windows10.0.19041.0/IntelligenceSystem.dll <mode>`.
- Not done: no local acoustic wake-word model (openWakeWord/Silero/sherpa-onnx) is integrated — standby still uses local Whisper on each VAD utterance, and the installed log showed a 7.8 s wake after model idle-unload; Axiom remains inside the single WinXotic tray process, not a separate agent. The new build was not installed, so no physical microphone, endurance, sleep/resume, reboot, headset, AI-outage, gameplay or echo test was run.

## Axiom system-wide pass (2026-12-17, local, not published)

- **Root causes found:** (1) `Settings.Intelligence.LaunchGameAsync` treated an exact normalized title match (`DARK SOULS™ III`, score 1.00) as uncertain whenever a fuzzy second candidate was within 0.15, and the installed log showed that exact failure; (2) `GameMatcher` mapped Roman numerals only through XIV, excluded single `I/V/X`, and did not parse general spoken numbers; (3) `SpeechTextPreparer` had no Roman-numeral pronunciation, so TTS read `III` as letters; (4) Axiom only attached/listened when an Axiom panel opened, closing the panel stopped the conversation, and closing Genesis called `Stop()`; (5) Whisper kept its model resident after transcription; (6) the router had no telemetry report or refresh-rate command, and “fullscreen” matched “screen” as display navigation.
- **Changes:** `GameMatcher` now normalizes general Roman numerals (spaced letters like `V I I` included), cardinal/ordinal spoken numbers and year readings (`twenty seventy seven` -> `2077`), punctuation/TM/case and aliases, using exact normalized matches before fuzzy ranking; `LaunchGameAsync` and `SuggestGameAsync` accept a unique exact match immediately and still ask for clarification on duplicate exact or close matches. `SpeechTextPreparer` strips trademark marks and speaks standalone valid Roman title numerals as words (e.g. `DARK SOULS III` -> three, `Final Fantasy VII` -> seven, `Final Fantasy X` -> ten) without altering words such as `Civil`/`mix` or the pronoun `I`. `Settings.Intelligence` plus `IntelligenceService.Conversation` add a headless user-session background host in the existing single WinXotic tray process: Axiom attaches at startup, stays on the one microphone/Whisper pipeline with all WinXotic windows hidden/closed, keeps listening after Axiom panels close, and only stops on explicit Exit Axiom (which also stops capture immediately and unloads speech/LLM models). `WhisperRecognizer` now releases the model after 20 s idle and on Exit Axiom. The tray menu adds Axiom status (listening/standby/speaking/processing/muted/disabled/exited), microphone mute/unmute, wake-word toggle, background-host toggle, start-with-Windows toggle, Open Axiom, and Exit/Start Axiom. Router adds `Telemetry` (battery/TDP/profile/controller report through host), `SetRefreshRate`, and fullscreen/side-HUD navigation; Axiom settings adds the background-host checkbox. Installer/startup task descriptions now mention the Axiom background assistant; startup remains one `GHelper_<SID>` task and duplicate processes remain blocked by the single-instance guard.
- **Changed files:** `app/Intelligence/GameMatcher.cs`, `SpeechTextPreparer.cs`, `IntentRouter.cs`, `IntelligenceService.cs`, `IntelligenceService.Conversation.cs`, `IntelligenceSettings.cs`, `IntelligencePanel.cs`, `IntelligenceWindow.cs`, `WhisperRecognizer.cs`, `IntelligenceContracts.cs`, `app/Settings.Intelligence.cs`, `app/Settings.cs`, `app/Program.cs`, `app/Helpers/Startup.cs`, `app/Fullscreen/GenesisFullscreenForm.cs`, `app/Fullscreen/GenesisFullscreenView.Panels.cs`, `installer/WinXotic-Genesis.iss`, `tests/IntelligenceSystem/QualityTests.cs`, `ServiceTests.cs`, `RouterTests.cs`, `Program.cs`, docs.
- **Build/install commands:** `dotnet build app/GHelper.csproj --no-restore -c Release -p:Platform=x64` (0 warnings/0 errors); `dotnet publish app/GHelper.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 -p:IncludeAxiomModel=false --output dist/publish-slim`; ISCC without `/DRequireModel`; silent install `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOCLOSEAPPLICATIONS /TASKS=startup /ENABLEMOUSECONTROL=1`. Final installer `dist/release-slim/WinXotic-Genesis-Setup-v2.0.0.exe` SHA-256 `2a3c4b9a1637410b6453e416f4110747d8981bffb3d5c3a2860cdc7e902d21f2`; installed `WinXoticGenesis.dll` SHA-256 `0241e75c4cfda426a3d4507f62f1107014fd22871ff139e96120d2a355f43ed4` matches `dist/publish-slim`. Config, voice (`am_michael`), library catalog (916 games), and single startup task preserved.
- **Automated tests:** build clean; matcher 37/37 (numeric/Roman/spoken equivalence, sequel separation, TTS Roman tests), router 243/243, service 26/26 (includes telemetry and refresh-rate), real installed catalog resolution 8/8 (Dark Souls 3/Three/III -> `DARK SOULS™ III` `steam://rungameid/374320`; Elden Ring `1245620`; Risk of Rain 2 `632360`; Resident Evil 4; exact emulator title `Final Fantasy 6 Advance GBA`; absent Final Fantasy VII not silently substituted), Whisper idle-unload `loaded=True` after transcription and `loaded=False` after 20 s, synthetic STT `Alright, launch Dark Souls III.` 1.53–1.94 s (four threads, ~6.1–6.4 CPU-seconds). Logs in `dist/test-*-final.log`, `dist/test-library-resolution.log`, `dist/stt-one-final.log`, `dist/whisper-idle-final.log`.
- **Installed runtime acceptance (final build `0241e75c…`, Ally X):** `dist/accept_library_repair.ps1` / `dist/accept-library-repair-final.log` 0 failures (fullscreen routing, offscreen filters, PC Bloodborne and emulated 007 launches, restored focus/navigation); `dist/accept_axiom_ui.ps1` / `dist/accept-axiom-ui-final.log` 0 failures (Axiom overlay opens, returns live battery/TDP telemetry, one background conversation pipeline, panel close does not stop listening); `dist/accept_axiom_mic.ps1` / `dist/accept-axiom-mic-final.log` 0 failures (mute shows Microphone off, stops session, unmute restores standby with exactly one new session). Startup with no WinXotic windows logged `Axiom background host: Starting` then `Conversation: standby listening for wake word started`.
- **Measurements:** installed pre-change `4ebe075` startup idle: 145.5 MB working set, 91.3 MB private, 0.00% one core over 10 s (0 CPU-ms), GPU 0%; installed final `0241e75c…` background standby: 148.2 MB working set, 91.3 MB private, 0.31% one core (31 CPU-ms/10 s; 0.02% all 16 logical cores), threads 29, handles 698, GPU 0%. These are short single-session samples, not long-duration averages.
- **Limits / pending physical validation:** real microphone wake word, follow-up conversation, barge-in/echo in gameplay, physical controller/touch/mouse, tray-menu clicks (including Exit Axiom), Windows reboot/startup, gameplay FPS/frame time/long stability, and human voice quality were not physically performed by the agent. Speaker-played synthetic speech was not picked up by the microphone in this session, so installed-runtime idle unload was not observed live; the idle-unload path passed in the local recognizer harness. The background host is the existing single WinXotic tray process running headless (no duplicate AI runtime/process). `checkpoint-before-axiom-system-pass-20261217` is at `4ebe075`; final changes are committed locally on `public-main` after that checkpoint and not pushed or published.
