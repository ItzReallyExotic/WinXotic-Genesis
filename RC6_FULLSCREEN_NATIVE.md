# WinXotic RC6 — Fullscreen-native feature pages, navigation and simultaneous trailers

Version: `3.1.1-rc.6` (private release candidate)  
Branch: `unified-fullscreen-repair-2026-12-17`  
Checkpoint: `checkpoint-before-rc6-fullscreen-20261217` (`645dff8`); backup archive `../checkpoint-before-rc6-20261217.tar`  
Code commit: `797466f` (`Replace embedded HUD workspace with fullscreen-native feature pages`)  
Rollback releases: `v3.1.1-rc.5`, `v3.1.1-rc.4`, `v3.1.1-rc.3`

## Root causes fixed

1. **Embedded legacy HUD (`Settings.FullscreenWorkspace.cs`)** — RC5 `OpenHudWorkspace` set `hudMainPanel.Dock = None`, moved the real side HUD control over ConsoleHome and called `home.OpenExternalWorkspace(...)`. That is why feature pages looked like a legacy HUD inside a futuristic frame with duplicate telemetry. The file and all production call paths (`EnterFullscreenWorkspace`, `RestoreHudFromWorkspace`, `BackToFullscreenHome`, `hudWorkspaceOpen`, `CaptureWorkspaceRestore`) were deleted. Every ConsoleHome feature now opens a native `FeaturePageView` that is created inside the ConsoleHome workspace and calls backend services through delegates. The side HUD controls are never reparented, stretched, recolored or shown for a fullscreen feature selection.
2. **Unpredictable controller focus** — `ControllerNavigation.Move` used geometric nearest-control search across unrelated ConsoleHome regions. Added explicit `IDirectionalControl`/`IDirectionalNavigator`, an explicit region graph in `ConsoleHome.NavigateFocus` (rail, profiles, hardware tabs, hardware tiles, spotlight, Quick Launch, library covers, console/platform row, footer), explicit row/column navigation in `FeaturePageView`, and a route-timer hook in `ScreenNavigation` so D-pad/stick input stays in the active region. Genesis category chips now call `EnsureCategoryChipVisible` to scroll `categoryHost` horizontally. Workspace opening records and restores focus, and focus is verified to return to the activating tile.
3. **Neighboring-only miniature trailers (`GenesisFullscreenView.Trailer.cs`, `.cs`)** — `StartShelf` filtered cards to `Offset != 0 && Math.Abs(Offset) <= 2`, started at most four decoders sequentially, and `SelectIndex` called `BuildShelf()` which called `StopShelf()` and dropped every player on selection change. Rewritten:
   - Cards stay bound to fixed carousel offsets; `SelectIndex` calls `UpdateShelfSelection()`, which rebinds games to fixed-offset cards without rebuilding cards or stopping players.
   - Miniature `MediaElement` players are keyed by game path in `shelfPlayers`; a still-playing player is reattached from its old card art grid to its new card art grid without restarting.
   - Eligibility uses actual viewport visibility (`CarouselPhysics.IsCardVisible(Canvas.Left + shelfTranslation, cardWidth, viewportWidth)`), including partially visible edge cards and all distant visible cards; offset 0 is excluded because the selected game uses the main hero trailer.
   - Completely offscreen players are dropped; newly visible cards start in one throttled sync (110 ms during drag/momentum, 60–70 ms on selection/settle) instead of 225 ms + 55 ms per decoder.
   - Mini players always stay `Volume = 0` and `IsMuted = true`; `RouteShelfAudio` keeps audio on the main trailer only. Existing trailer acquisition, downloader, FFmpeg, cache and artwork fallback code is unchanged.
4. **Category row horizontal reveal** — `MoveCategoryFocus` and `FocusActiveCategoryChip` call `EnsureCategoryChipVisible`, which computes the chip position inside `categoryStack` and scrolls `categoryHost` to reveal it while keeping the horizontal row hidden-scrollbar.

## Architecture (two independent presentations, shared backend)

- **Fullscreen path:** `ConsoleHome` → `OpenFeaturePage` → `FeaturePageView`/`FeatureTile` (cyan/purple Home design language) → existing services (`PowerNative`, `Asmodeus/AsusACPI`, `ScreenControl`, `VisualControl`, `LcdBrightness`, `BatteryControl`, `AllyControl`, `AmdGraphicsFeatures`, `RemoteSettings`, `ExoticSaveSync`, `KeyboardHook`, `LibraryTrailer`, etc.).
- **Side HUD path:** unchanged sidebar/HUD controls → existing HUD pages → the same services.
- **Shared:** settings/config, hardware/telemetry services, streaming, save sync, trailer/media backend, library. No HUD presentation surface is shared or embedded.

## Fullscreen destination inventory

All destinations below use the native `FeaturePageView`/`FeatureTile` presentation with the ConsoleHome palette, typography, focus glow, spacing and footer. `Legacy HUD involved?` is **No** for every row: `Settings.FullscreenWorkspace.cs` is deleted and no HUD control is reparented.

| Feature / destination | ConsoleHome route | Presentation | Legacy HUD | Connected backend | Controller result | Functional check | Visual check | Remaining |
|---|---|---|---|---|---|---|---|---|
| Capture | rail `page:Capture` | `CapturePage` (3 action tiles) | No | `KeyboardHook.KeyKeyKeyPress` Win+Shift+S / Win+Alt+R, `KeyKeyPress` Win+G | Synthetic page: right/down/left/activate pass (ConsoleHome 90) | Builds; action delegates call existing hooks | Framework style verified in synthetic render; production page not individually launched | Device capture/Game Bar behavior pending |
| Streaming | rail `page:Remote`, section `section:Streaming` | `StreamingPage` (choices, toggles, section actions) | No | `ExoticPlayStationPage`, `OpenRemoteSection`, `RemoteSettings`, `StreamOptions` | Native page grid; not individually on device | Builds; delegates call existing pages/settings | Framework style verified; production page pending | Real streaming session pending |
| Media | rail `page:Media` | `MediaPage` (media keys + Spotify) | No | `KeyboardHook.KeyPress`, `OpenSpotify` | Native page grid | Builds; delegates call existing keys | Framework style verified; production page pending | Device media-key test pending |
| Save Sync | rail `page:SyncSave` | `SaveSyncPage` (toggles, manage, device check) | No | `AppConfig`, `ExoticSaveSync`, `OpenSaveSyncManagement` | Native page grid | Builds; delegates aligned with HUD code | Framework style verified; production page pending | Syncthing device test pending |
| Shortcuts | rail `page:Shortcuts` | `ShortcutsPage` (add/launch/remove) | No | `cosmic_shortcuts` JSON, `OpenFileDialog`, `Process.Start` | Native page grid | Builds; serialization matches existing schema | Framework style verified; production page pending | Real launch test pending |
| Tools | rail `page:Tools`; sections `AniMe Matrix`, `Rear Lighting`, `Utilities` | `ToolsPage` | No | matrix/color/extra handlers, sidebar layout, diagnostics, updater | Native page grid | Builds; delegates call existing click handlers | Framework style verified; production page pending | Device lighting test pending |
| Settings | rail `page:Settings`; `App & System` | `SettingsPage` / `SettingsPage(title)` | No | theme/opacity/topmost/overlay/anti-cheat/Spotify/rescan/Lossless override, `LibraryTrailer`, `OpenCosmicAppearance` | Native page grid | Builds; config keys match existing HUD | Framework style verified; production page pending | Per-setting device test pending |
| HUD and overlay | section `HUD and overlay` | `OverlayPage` | No | `AppConfig`, `ToggleOverlay`, `ToggleOverlayGameOnly`, `ButtonOverlay_Click` | Native page grid | Builds | Framework style verified; production page pending | Overlay-in-game test pending |
| Library and media | section `Library and media` | `MediaSettingsPage` | No | `LibraryTrailer.Configure`, rescan, Spotify widget, nested Media | Native page grid | Builds | Framework style verified; production page pending | Real trailer/media test pending |
| Startup | section `Startup` | `StartupPage` | No | `Startup.IsScheduled/Schedule/UnSchedule`, updates | Native page grid | Builds | Framework style verified; production page pending | Sign-in startup test pending |
| Display | section `Display`; action `HDR / Auto HDR settings` | `DisplayPage` | No | `CosmicDisplayModes`, `PreviewCosmicResolution`, `ScreenNative`, `OpenCosmicTarget` | Native page grid | Builds | Framework style verified; production page pending | Real resolution/HDR test pending |
| Refresh Rate | section `Refresh Rate` | `RefreshPage` | No | `ScreenControl`, `ScreenNative` | Native page grid | Builds | Framework style verified; production page pending | Real refresh switch pending |
| FPS Limit | section `FPS Limit` | `FpsLimitPage` | No | `allyControl.ReadFrameLimit/TrySetFrameLimit/SyncFrameLimit`, `RefreshCosmicFrameSync` | Native page grid | Builds | Framework style verified; production page pending | Real frame-limit test pending |
| AFMF | action `AFMF` | `AmdFeaturePage(Afmf)` | No | `AmdGraphicsFeatures.TryGetState/TrySetState` | Native page grid | Builds; unsupported state handled | Framework style verified; production page pending | ADLX driver test pending |
| RSR | action `RSR` | `AmdFeaturePage(Rsr)` | No | same | Native page grid | Builds; unsupported state handled | Framework style verified; production page pending | ADLX driver test pending |
| RIS | action `RIS` | `AmdFeaturePage(Ris)` | No | same | Native page grid | Builds; unsupported state handled | Framework style verified; production page pending | ADLX driver test pending |
| CPU Boost | action `CPU Boost` | `CpuBoostPage` | No | `PowerNative.GetEffectiveCPUBoost/TrySetCPUBoost`, `WinXoticHealth.BoostResult`, `AppConfig` | Native page grid | Builds; replicates existing toggle logic | Framework style verified; production page pending | Windows power test pending |
| Dynamic TDP | section `Dynamic TDP` | `DynamicTdpPage` | No | `buttonAutoTDP`/`allyControl.ToggleAutoTDP`, `cosmic_target_fps`, `FansToggle` | Native page grid | Builds | Framework style verified; production page pending | Auto TDP device test pending |
| Fans + Power | action `&Fans + Power` | `FansPowerPage` | No | `Modes`, `Program.modeControl`, `AsusACPI`, `PowerNative`, `FansToggle` | Native page grid | Builds; profile stale check included | Framework style verified; production page pending | Fan curve/ACPI test pending |
| Lossless Scaling | action `Lossless Scaling` | `LosslessPage` | No | `ButtonLosslessScaling_Click`, `LosslessScalingHotkey`, `LosslessScalingTarget` | Native page grid | Builds | Framework style verified; production page pending | Real Lossless session pending |
| Brightness & Color | section `Brightness & Color` | `BrightnessPage` | No | `LcdBrightness`, `VisualControl` | Native page grid | Builds | Framework style verified; production page pending | Real panel color test pending |
| GPU Mode | section `GPU Mode` | `GpuModePage` | No | `gpuControl.SetGPUMode/AutoGPUMode`, `VisualiseGPUMode`, `AppConfig.NoGpu` | Native page grid | Builds | Framework style verified; production page pending | GPU mode switch pending |
| Battery | section `Battery` | `BatteryPage` | No | `HardwareControl.ReadBatteryDisplay/RefreshBatteryHealth`, `BatteryControl` | Native page grid | Builds | Framework style verified; production page pending | Charging test pending |
| Controller | section `Controller` | `ControllerPage` | No | `allyControl.Mode/SetControllerMode/ToggleBacklight/UseDesktopMouseMode`, `InputDispatcher` | Native page grid | Builds; `ControllerMode` accessors added | Framework style verified; production page pending | Controller hardware pending |
| Peripherals | section `Peripherals` | `ControllerPage` | No | same | Native page grid | Builds | Framework style verified; production page pending | Peripheral mapping pending |
| Keyboard & Lighting / `&Extra` | section `Keyboard & Lighting`; action `&Extra` | `LightingPage` | No | `ExtraToggle`, color handlers, `SetAura`, matrix brightness | Native page grid | Builds | Framework style verified; production page pending | Lighting hardware pending |
| Performance Overlay | action `Performance Overlay` | `OverlayPage` | No | `AppConfig`, overlay handlers | Native page grid | Builds | Framework style verified; production page pending | Overlay-in-game pending |
| AniMe Matrix / Rear Lighting / Utilities | sections | `ToolsPage` | No | matrix/color/extra/diagnostics | Native page grid | Builds | Framework style verified; production page pending | Device lighting pending |

Additional hardware categories with no exact title match fall through to `SettingsPage(name)` rather than an empty placeholder; named controls above have dedicated pages. `CloseFeaturePage`/Back/Esc closes the native view and restores the prior fullscreen focus; the side HUD is only reached through **Return to HUD** or its own activation method.

## Commands executed

- Managed validation build: `dotnet build app/GHelper.csproj --no-restore -c Release -p:Platform=x64 -p:UseAppHost=false --output app/bin/managed-validation` → **0 warnings, 0 errors**.
- Automated regression: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Test-ManagedRegression.ps1` → **8 suites / 198 checks passed** (RomDiscovery 25, ScalingTarget 12, FullscreenRoute 48, Streaming 47, PowerControls 23, OfflineTrailers 4, HudReadings 15, SaveSync 24).
- ConsoleHome suite: `dotnet run --no-restore -c Release --project tests/ConsoleHome` → **90 checks passed** (includes native page open/navigation/toggle/action/Back/focus-restore checks and standalone framework render check). `--preview-check` → **6 checks passed**.
- TrailerRoute builds after adding the missing `HiddenScrollbars.cs` include; it cannot run in this environment because `ffmpeg.exe` is not on PATH (pre-existing harness prerequisite failure, not a test failure).
- Publish: `dotnet publish app/GHelper.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 --output ..\Unified-RC6-Payload`; `ExoticAdlxBridge.dll` reused unchanged from the validated RC5 payload (`37512DC4...`).
- Installer: Inno Setup 6 compiled `Unified-RC6-Main-Install/WinXotic-Main.iss` with ProductId `WinXotic.Desktop` (stable main install, no Preview folder); portable ZIP created with `%SystemRoot%\System32\tar.exe`.
- Package verification: `verify-rc6.ps1` extracted portable ZIP and matched hashes/version; silent installer `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART` exit 0 upgraded `%LOCALAPPDATA%\Programs\WinXotic` from 3.1.1-rc.5 to 3.1.1-rc.6; installed `WinXotic.exe`, `WinXotic.dll`, `ExoticAdlxBridge.dll` match payload; config hash (`52ACFA6E...`) and `%LOCALAPPDATA%\WinXotic` counts (6545 files / 6,449,796,358 bytes) unchanged; one `WinXotic` program folder; uninstall entry `WinXotic version 3.1.1-rc.6`; scheduled task `GHelper_S-1-5-21-129004008-532710657-2459266303-1001` Ready runs `%LOCALAPPDATA%\Programs\WinXotic\WinXotic.exe startup`. Launched installed `WinXotic.exe` (PID 10336) reported ProductVersion `3.1.1-rc.6` from the installed path, then stopped.

## Validation results (Tests A–E)

- **Test A — fullscreen visual consistency:** synthetic ConsoleHome test opened the Capture-style native page inside the live full-screen route and verified: workspace active, view fills >1000×500, no embedded HUD, native tiles/actions/toggle work, Back returns to Home and restores rail focus, route stays alive until explicit exit. A standalone 1434×688 `FeaturePageView` render was captured and inspected: dark navy gradient, cyan/purple tiles, focus glow, action arrows, toggle switch and icon typography match the Home design language. **Not yet verified:** each production hardware-bound page was not individually launched and visually inspected on-device; hardware backend interactions were not exercised. Treat per-page runtime visual/functional acceptance as pending until the desktop/normal session and ROG Ally X checks in the release notes are performed.
- **Test B — controller navigation:** explicit region graph and native page navigation exercised by ConsoleHome suite (right/down/left, toggle, action, Back focus restore) and existing FullscreenRoute checks; preview-check passes tab/arrow navigation. Real controller hardware and Genesis category/drag navigation were not tested on device — pending.
- **Test C — simultaneous trailers:** pure visibility tests pass for every visible full-shelf offset, partially visible edges and offscreen suspension (FullscreenRoute 48). Player persistence is implemented by path-keyed reattachment without restarting. Real two-frame video verification on a device with trailers was not run in this environment — pending.
- **Test D — performance:** not measured in this environment (no device run, no FPS/CPU/GPU/RAM/VRAM/decoder instrumentation). No speedup is claimed. Extended soak and decoder utilization are pending on ROG Ally X.
- **Test E — regression protection:** automated managed regression 198 checks pass; existing ConsoleHome tests (including OpenWorkspace/OpenExternalWorkspace compatibility surface, handoff, sidebar, library, details, Return to HUD) pass 90 checks; side HUD code path remains untouched and independent. Physical hardware, streaming, Lossless Scaling, Save Sync service, HUD-over-game, sleep/wake and soak remain pending.

## Packaging and checksums (SHA-256)

- `WinXotic-Unified-Setup-x64.exe`: `5654a6294ca658945171e0499f783ba17097764b1947d65d9dfc6841fbbf5f63`
- `WinXotic-Unified-Portable-x64.zip`: `fc484d33716a44b59a1e66a5905d6c04088e394b0704ea9ba701eb263b5c3537`
- Payload `WinXotic.exe`: `A6B13446AF8DB67589EE7F9F88AAD02244FC0FD309D9EED19BCB38251A48298E`
- Payload `WinXotic.dll`: `AF5A76CF4FB58B8B97E0581B9F337B8D6D6213BA35372AD892EE7E7A700446F6`
- Native bridge `ExoticAdlxBridge.dll`: `37512DC4C42FEE6A08EF74E31F3AD61BBAFBDAEE73FDA56435BB5BE01DC50E0E`

## Remaining limitations and rollback

- Physical ROG Ally X validation is unavailable; all device tests (touch gesture latency, controller hardware, audible main-only audio, real game launch/return, Lossless Scaling session, HUD over a game, sleep/wake, charging/telemetry, streaming, save sync service, extended soak) remain pending.
- Production pages were compiled and wired to existing backend calls, but each hardware-bound page was not individually exercised on device; see the inventory above for per-page status.
- Installer and app are unsigned (private release candidate).
- Rollback: keep `v3.1.1-rc.5`, `v3.1.1-rc.4`, `v3.1.1-rc.3` releases/installers; the previous installed rc.5 payload is preserved in `../Unified-RC5-Payload` and `../Unified-RC5-Release`; this release installs per-user under `%LOCALAPPDATA%\Programs\WinXotic` with ProductId `WinXotic.Desktop`.
