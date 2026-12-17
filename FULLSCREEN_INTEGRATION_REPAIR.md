# WinXotic Unified — Fullscreen Integration Repair

Date: 2026-12-17
Branch: `unified-fullscreen-repair-2026-12-17`
Checkpoint commit: `1483b38` (empty checkpoint on `fafe07d`, after `v3.1.1-rc.3` / `5d61f7d`)
Fullscreen repair commit: `554dedb` (`Fix fullscreen rendering and Genesis artwork cache crash`)
Scrollbar checkpoint: `fdda997` (`Checkpoint: before scrollbar visibility correction`)
Scrollbar repair commit: `a97d95e` (`Hide native scrollbars while preserving scrolling`)
Candidate version: `3.1.1-rc.4` (private prerelease)

## Reported issue

WinXotic Unified `v3.1.1-rc.3` launched and the regular HUD worked, but entering fullscreen showed only the animated background. The fullscreen interface, cards, navigation and controls did not appear. This repair targets the Unified portable build that was running on this machine, not the older installed Preview repair build.

## Root cause and evidence

### 1. Fullscreen Home was painted over by the HUD background

- The running rc.3 portable logs contained repeated `HudSetWinEventHook` / `HudGetForegroundWindow` `EntryPointNotFoundException` failures. `app/Settings.HudOverlay.cs` had renamed managed P/Invoke methods without `EntryPoint` mappings. Restoring the eight mappings made the HUD toggle and overlay work again.
- After that fix, clicking **Full-screen Home** opened the `ConsoleHome` fullscreen route. Window inspection showed the fullscreen window and all child buttons present, visible and clickable at full-screen coordinates, but desktop capture showed only the animated CosmicLive aurora background.
- `PrintWindow` of both the fullscreen window and the owner rendered the complete ConsoleHome interface, proving the controls were painted correctly in isolation. The owner window style was `0x14010000`, which lacks `WS_CLIPCHILDREN` (`0x02000000`). `RForm.CreateParams` explicitly clears that bit.
- `SettingsForm.OnPaintBackground` paints CosmicLive on every animation frame. The normal HUD panels (`main` and `rail`) are `WS_EX_LAYERED`, so they composite above the owner. Fullscreen routes (`ConsoleHome` and the Genesis host) are ordinary non-layered child windows, so the owner's full-screen background paint overwrote them every frame. The controls stayed alive and accepted clicks, which is why the screen looked background-only.
- The fix in `app/UI/ScreenNavigation.cs` adds `WS_CLIPCHILDREN` to the owner while a fullscreen route is active and restores the original style when the route closes. This is the smallest change that stops the owner background from painting over fullscreen children without changing the HUD's layered surfaces or the Genesis layout.

### 2. Genesis artwork cache could crash on entry

- A crash report (`20261217-064334-060-15c5f77d35804d04ac803820f3f7a6a5.txt`) recorded a WPF-thread `NullReferenceException` in `GenesisFullscreenView.LoadGameArt` while trimming the `gameArt` dictionary.
- `LoadGameArt` resumes on a worker thread after `ConfigureAwait(false)`, and several cover loads can run at once. The dictionary was mutated without synchronization. `app/Fullscreen/GenesisFullscreenView.cs` now guards all `gameArt` reads, writes, trims, invalidation and clearing with `gameArtGate`.

### 3. HUD overlay P/Invoke entry points

- `app/Settings.HudOverlay.cs` now supplies the correct `EntryPoint` values for `GetForegroundWindow`, `GetWindowThreadProcessId`, `IsWindow`, `IsWindowVisible`, `ShowWindow`, `SetWindowLongW`, `SetWinEventHook` and `UnhookWinEvent`.

### 4. Intermittent white scrollbar beside the left navigation sidebar

- The HUD sidebar is the WinForms `railLinks` panel (`AutoScroll = true`). When its content exceeded the available height, WinForms drew the default white native scrollbar. The HUD content viewport (`HudViewport`) had the same native scrollbar on non-Home pages, previously hidden only by a `Region` clip that reserved an empty scrollbar gutter.
- Added `app/UI/HiddenScrollbars.cs`. It attaches a native window procedure to WinForms `ScrollableControl` surfaces and handles `WM_NCCALCSIZE` and `WM_NCPAINT` so the native scrollbar is not painted and the client area covers the full control. `AutoScroll`, scroll range, `AutoScrollPosition`, mouse wheel, touch panning, keyboard navigation, controller `ScrollControlIntoView` and programmatic scrolling stay active.
- Applied the helper to the HUD sidebar and viewport, library carousels and pages, streaming pages, dialogs and update surfaces. Removed the HUD viewport `Region` clip and scrollbar-width reservation so there is no gutter or layout shift.
- Changed the Genesis WPF `ScrollBar` style in `GenesisFullscreenView.xaml` to zero size, zero opacity, non-focusable and non-hit-testable. No Genesis layout or trailer behavior changed.

## Modified files

- `app/Settings.HudOverlay.cs` — restore HUD overlay P/Invoke entry points.
- `app/UI/ScreenNavigation.cs` — clip owner children during fullscreen routes and restore the original style on close.
- `app/Fullscreen/GenesisFullscreenView.cs` — synchronize the Genesis artwork cache.
- `tests/FullscreenRoute/Program.cs` — regression checks that an RForm-style owner without `WS_CLIPCHILDREN` gains the bit during fullscreen and gets it back on close.
- `scripts/Test-ManagedRegression.ps1` — FullscreenRoute expected check count updated from 34 to 36.
- `app/UI/HiddenScrollbars.cs` — hidden native scrollbar window procedure for WinForms AutoScroll surfaces.
- `app/Settings.Hud.cs` — attach hidden scrollbars to the HUD sidebar and viewport; remove the viewport region clip and scrollbar gutter reservation.
- `app/UI/ScreenNavigation.cs` — attach hidden scrollbars to route dialogs and menu lists.
- `app/Library/LibraryScrollSurfaces.cs`, `app/Library/CosmicLibraryForm.cs`, `app/Library/CosmicLibraryForm.GameHub.cs`, `app/Library/CosmicAppearancePage.cs`, `app/Library/SaveSyncPage.cs`, `app/Library/LibraryImportForm.cs`, `app/Library/LibraryMetadataForm.cs`, `app/Library/LibraryTrailer.Settings.cs` — attach hidden scrollbars and remove scrollbar-width padding from carousel bounds.
- `app/Streaming/ExoticPlayStationPage.cs`, `app/Streaming/ExoticRemotePage.cs`, `app/Streaming/PlayStationSettingsPage.cs` — attach hidden scrollbars; remove scrollbar-width padding from remote row width.
- `app/AutoUpdate/AutoUpdateControl.cs`, `app/Extra.cs`, `app/Updates.cs` — attach hidden scrollbars to AutoScroll surfaces.
- `app/Fullscreen/GenesisFullscreenView.xaml` — invisible WPF ScrollBar style.
- `app/Fullscreen/GenesisFullscreenView.Actions.cs` — attach hidden scrollbars to Genesis dialog lists.
- `tests/FullscreenRoute/Program.cs`, `tests/FullscreenRoute/FullscreenRoute.csproj`, `scripts/Test-ManagedRegression.ps1` — hidden-sidebar-gutter regression check and updated suite count.
- `app/GHelper.csproj` — version `3.1.1-rc.4`.
- Release documentation: `README.md`, `TRACKER.md`, `HANDOFF.md`, `CHANGELOG.md`, `RELEASE_NOTES.md`, `INSTALL_AND_ROLLBACK.md`, `ALLY_ACCEPTANCE_CHECKLIST.md`, this report.

## Validation

### Automated

`scripts/Test-ManagedRegression.ps1` passed all 8 suites / 187 checks:

- RomDiscovery 25
- ScalingTarget 12
- FullscreenRoute 37 (includes fullscreen clipping and hidden-sidebar-gutter regression checks)
- Streaming 47
- PowerControls 23
- OfflineTrailers 4
- HudReadings 15
- SaveSync 24

### Desktop validation (not physical Ally validation)

A fresh self-contained build was launched with the real user configuration and exercised on the desktop:

- HUD opens and renders normally.
- **Full-screen Home** renders the complete interface: navigation, telemetry, performance cards, spotlight, quick-launch covers and footer controls.
- **Genesis library** renders the complete interface: brand art, tabs, search, game metadata, shelf and trailer controls.
- Trailer validation: selecting **ELDEN RING** played its cached local trailer in the hero container (observed at `00:09 / 00:30`); switching to **Lords of the Fallen** switched playback to its trailer (observed at `00:04 / 03:00`); **Sonic Heroes** (no local trailer) showed its cover art and the no-trailer state without blocking navigation.
- Repeated ConsoleHome and Genesis open/close cycles (including Escape and the Return to HUD button) returned to the HUD with WinXotic foreground. The process stayed alive with no new crash reports; working set returned to about 416 MB, handles 2355 (baseline 2347) and threads 35 (baseline 32).
- Screenshots captured during desktop validation: `rc4-home-verified.png`, `rc4-genesis-verified.png`, `rc4-elden-progress.png`, `rc4-lords-trailer.png`, `rc4-cover-fallback.png`, `rc4-cycle-final.png`.
- Scrollbar correction desktop validation: windowed HUD, fullscreen Home and Genesis were captured with no visible scrollbars (`rc4-scrollbar-windowed-hud.png`, `rc4-scrollbar-fullscreen-home.png`, `rc4-scrollbar-fullscreen-genesis.png`). The automated FullscreenRoute suite verified the sidebar keeps its scroll range and controller/touch scrolling while its client width equals its window width (no gutter).

### Packaged executable validation

- Final payload was built from release commit `f976f62` and packaged as `WinXotic-Unified-Setup-x64.exe` and `WinXotic-Unified-Portable-x64.zip`.
- The portable ZIP was extracted and `WinXotic.exe` reported ProductVersion `3.1.1-rc.4`. The packaged executable was launched on the desktop and captured for windowed HUD, fullscreen Home and Genesis (`rc4-final-windowed-hud.png`, `rc4-final-fullscreen-home.png`, `rc4-final-fullscreen-genesis.png`). All three rendered completely with no visible scrollbars.
- Earlier packaged rc.4 validation (before the scrollbar-only change) confirmed ELDEN RING and Lords of the Fallen trailer playback/switch, Sonic Heroes cover fallback, repeated fullscreen open/close cycles and no new crash reports. The scrollbar change did not touch trailer or fullscreen route logic.
- Final installer upgrade test: an isolated rc.3-style install folder with a marker file was upgraded silently by the final installer. The marker survived; `WinXotic.exe` reported `3.1.1-rc.4`; `WinXotic.dll` and `ExoticAdlxBridge.dll` hashes matched the payload; `%APPDATA%\GHelper\config.json` hash and size were unchanged; `%LOCALAPPDATA%\WinXotic` file count and total bytes were unchanged (6545 files, 6,449,791,164 bytes). Uninstall removed `WinXotic.exe` and `unins000.exe`.
- Published private prerelease: `https://github.com/ItzReallyExotic/WinXotic/releases/tag/v3.1.1-rc.4` (tag `v3.1.1-rc.4` -> `f976f62`). Downloaded installer and portable ZIP matched local SHA-256 checksums; unauthenticated API access returned 404, confirming the release is private. `v3.1.1-rc.3` release (id 485906922) and its 7 assets remain intact for rollback.

### Release checksums

- `WinXotic-Unified-Setup-x64.exe`: `a8ca20d2f6b4336fa49ad5c65e566f51983ae4781cca48a3d79cd99f6c71bd70`
- `WinXotic-Unified-Portable-x64.zip`: `cbabc724665178ab415e84f43cf09bd970a60efc16d4e97e9ad3dc917fd57718`

## Remaining physical validation

Physical ROG Ally X validation was **not** performed in this repair. The following remain for the owner:

- Controller hardware, back paddles, touchscreen and focus behavior on the device.
- Real game launch and return from a launched game.
- Real Lossless Scaling session with the HUD over a game.
- Sleep/wake, charging/wattage telemetry, streaming integrations and extended soak.
- Network trailer acquisition/update flows (YouTube/yt-dlp/FFmpeg) and provider downloads.

Desktop automation and screenshots are desktop validation only and are not a substitute for physical Ally X acceptance.
