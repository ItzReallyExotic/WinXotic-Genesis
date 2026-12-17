# WinXotic Unified — Reconciliation Report

Date: 2026-12-16
Repository: `ItzReallyExotic/WinXotic` (private)
Unified branch: `winxotic-unified-2026-12-16`
Candidate version: `3.1.1-rc.3`
Release title: `WinXotic Unified — Genesis + Ally Repairs` (private prerelease)

## 1. Baselines and history

| Role | Commit / ref | Notes |
|---|---|---|
| Original shared ancestor | `ff48250` | `Point the main download link to Build 20` |
| Desktop Genesis integration (authoritative foundation) | `ee9a2db` on `omega/genesis-fullscreen` | Verified before changes; checkpoint tag `checkpoint/unified-start-ee9a2db` |
| Ally repair baseline | `d9776a9` on `ally-repairs-2026-12-16` | Checkpoint: validated 3.1.1-rc.2 working tree |
| Ally repair code | `b4ad9c7` | Stabilize HUD lifecycle, Lossless Scaling compatibility, telemetry, and library performance |
| Ally repair docs | `b5ca45d` | Repair documentation |
| Ally reconciliation report | `1e1fbc6` | `ALLY_RECONCILIATION_REPORT.md` and handoff notes |
| Unified branch start | `ee9a2db` | Created without modifying `omega/genesis-fullscreen`, `ally-repairs-2026-12-16` or `main` |
| Stage 1 | `d650cac` | Harden HUD lifecycle and keep games foreground for Lossless Scaling |
| Stage 2 | `f067201` | Harden hardware overlay thread and GDI lifecycle |
| Stage 3 | `306908b` | Move library state snapshots and discovery off blocking paths |
| Stage 4 | `2c068bc` | Show compact Battery and Power HUD indicators |
| Release candidate source commit | HEAD of `winxotic-unified-2026-12-16` at packaging | Built artifacts come from this commit |

Backup before integration (kept outside the repository): `WinXotic-pre-unified.bundle`, `WinXotic-source-ee9a2db.tar.gz`. The Ally report was read from commit `1e1fbc6` and preserved in the audit folder.

## 2. Preservation

The Genesis fullscreen presentation is unchanged as the active fullscreen destination: `GenesisFullscreenForm` hosts `GenesisFullscreenView` (WPF via `ElementHost`), with Genesis brand art, glass/aurora stage, spotlight metadata, animated cover shelf, trailer stage, layouts, transitions, search, and controller navigation. No Genesis backend class was imported.

Original WinXotic remains the only backend: G-Helper hardware/TDP/profiles/telemetry, GameLibrary/launch/metadata, the original YouTube/yt-dlp/FFmpeg trailer pipeline and cache, controller router, streaming, HUD settings and startup. The Ally branch was not merged; only its repairs were classified and adapted.

## 3. Repair reconciliation matrix

Classification key: Already present, Safe direct transfer, Requires adaptation, Conflicting implementation, Machine-specific and excluded, Blocked pending evidence. No repair is silently omitted.

| # | Ally repair / root cause | Implementation and affected files | Classification and compatibility | Validation |
|---|---|---|---|---|
| 1 | HUD duplicate/stuck/crash lifecycle: no toggle debounce or UI-thread marshal; partial close failures; stale fullscreen owner | `Program.SettingsToggle` debounce (220 ms), UI-thread marshal, exception logging/health, passive-aware toggle; `Settings.HideAll` defensive route/owned-form cleanup via `SafeCloseOwned`; `Settings.HudOverlay.ResetHudAfterFailure`; `Settings.Cosmic.OpenFullscreenLibrary` guards and matching-owner reset (adapted to `GenesisFullscreenForm` and `BorrowProfile`) | Requires adaptation. Kept desktop `CaptureScalingTarget` and profile borrowing; no duplicate backend | Build 0 warnings/errors; Stage 1/3 checks; route suites 34+32+71+36 pass |
| 2 | UI exception kills process on first error | `Program` `Application.ThreadException` now logs, reports health, resets HUD and uses a 5-failures-per-60-second circuit breaker instead of exiting immediately | Requires adaptation. Works with desktop HUD and `ResetHudAfterFailure` | Build; code review; no fault-injection UI test run |
| 3 | Hardware overlay native crash risk: worker-thread timer painted GDI+ while UI thread stopped/disposed fonts; `WM_NCDESTROY` resurrected window; display subscription leak | `app/Overlay/HardwareOverlay.cs` now uses `System.Windows.Forms.Timer`, `SafeTick`, guarded start/stop, one tracked `DisplaySettingsChanged` subscription, no destroyed-window resurrection; `app/Helpers/OSDBase.cs` adds disposed/handle guards to Show/Hide/Dispose and checked layered update | Requires adaptation. Desktop already had `IsDisposed`, guarded `UpdateLayeredWindow`, GDI `finally` cleanup, MAA and handle-independent window creation. Ally's paint-exception swallow was excluded because `OverlayIsolation` requires the exception to propagate; `SafeTick` contains tick failures instead | Build; `OverlayIsolation` 23 checks pass (GDI handles before=5 after=5) |
| 4 | Lossless Scaling targeted HUD/WinXotic instead of game: HUD activated when opened; Scale button sent hotkey with WinXotic foreground | New `app/Settings.HudOverlay.cs`: foreground tracker, passive overlay mode (`WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW`, `ShowWithoutActivation`), `ShouldOpenHudPassive`, `PrepareHudShow`, `ShowAll` passive path, `WM_MOUSEACTIVATE -> MA_NOACTIVATE`; `Program.SettingsToggle` opens passive over external game; `LosslessScalingTarget.Inspect` excludes additional shell processes | Requires adaptation / conflicting implementation. Desktop already has newer `LosslessScalingTarget.HudSession` + `RestoreFocus` + `WaitForTargetAsync` + key-release checks; those were kept. Ally passive mode was layered on top and the Scale click accepts `PassiveOverlay` in addition to `ContainsFocus` | Build; `ScalingTarget` 12 checks pass; real Lossless Scaling process not launched |
| 5 | HUD controller poller ran only between Activated/Deactivate; passive HUD missed input | `app/Settings.HudController.cs` polls while `Visible`, starts on Visible/Activated, stops and clears held direction when hidden/disposed, tracks `hudControllerTimer` | Requires adaptation. Same startup semantics; desktop HUD partial unchanged otherwise | Build; `GamepadIsolation` 37 checks pass; no physical controller test |
| 6 | Passive HUD did not accept navigation/back | `app/UI/ScreenNavigation.cs` adds `PassiveHudAcceptsInput` and includes it in `CanHandleBack` and `Route.CanNavigate`; route test adapter gains `PassiveOverlay => false` stub | Requires adaptation. Test stub change adds only the missing member; assertions unchanged | Build; `FullscreenRoute` 34, `StreamingRoute` 32, `ConsoleHome` 71, `TrailerRoute` 36 pass |
| 7 | Library/filter latency: per-game `AppConfig`/JSON state reads and synchronous first-page work | `GameLibrary.States()` locked snapshot; used in `CosmicLibraryForm.Console.CollectionNames`, `CosmicLibraryForm.RefreshPlatforms/ResetPage`, and the active Genesis `RefreshList/SortGames/CollectionNames`; Genesis `Start` defers first list build to the dispatcher after the shell is shown | Requires adaptation. Applied to both active Genesis view and retired old form (kept for rollback/static helpers) | Build; probe rendered 7/7 games and 1/7 filtered; full suite pass; no device timing measurement |
| 8 | Game shelf discovery blocked UI thread and could hide failures | `Settings.Cosmic.RefreshShelf` builds library state, Steam history and recompiled discovery inside `Task.Run` using `States()`; failures logged/health-reported | Requires adaptation. Desktop shelf code kept; same cancellation and artwork behavior | Build; probe opened Home/Genesis cycles; no UI-frame measurement |
| 9 | Steam installation status scanned synchronously on dropdown events | `CosmicLibraryForm.RefreshSteamInstallationAsync` with coalescing dirty flag; called on dropdown/selection/Shown | Requires adaptation. Genesis view has no Steam-installation filter control, so no equivalent surface exists there | Build; old form still compiled; no Steam scan network/physical test |
| 10 | Open fullscreen library lacked guards/ownership cleanup/exception containment | `Settings.Cosmic.OpenFullscreenLibrary` guards disposed/handle/child route, tracks matching `GenesisFullscreenForm`, clears owner on close, disposes failed form and shows a real message | Requires adaptation. Preserves desktop `BorrowProfile` and Genesis host contract | Build; route suites pass; probe open/close cycles 0 open forms, disposed=True after each |
| 11 | HUD lacked compact Battery/Power indicators; battery detail mixed measurements | `Settings.Hud.cs` brand row now holds Battery and Power labels; `Settings.Cosmic.RefreshCosmicBattery` builds compact strings from existing `ReadBatteryDisplay` data, updates labels, labels battery-side draw as `(battery)`, adds separate measured APU CPU+GPU draw when available; `UpdateHudTelemetry` | Requires adaptation. Desktop `BatteryDisplay` fields used; no new timer/service/config key | Build; `HudReadings --check` 15 checks pass; no handheld charging/wattage test |
| 12 | Ally baseline extras on `d9776a9` (`AppConfig`, `GHelper.csproj`, `LibraryDialog`, `LibraryGamepad`, `QuickResumeSession`, `Settings.Cosmic.Media`, `ControllerNavigation`, rc.1/rc.2 validation notes) | Compare: `LibraryDialog`/`QuickResumeSession` identical; desktop has newer `LibraryGamepad` router, `ControllerNavigation` extensions, `AppConfig`, and media paths; docs patches are historical | Already present / superseded by newer desktop lineage. No overwrite | Git diffs inspected; desktop build and suites pass |
| 13 | Ally repair verification harness, backup folders, deploy script (`Repair-Verification`, `Repair-Backup-20261216`) | Not present in Git branch; machine-local verification tooling | Machine-specific and excluded | Not needed by app |
| 14 | Real Lossless Scaling capture/frame-gen session, physical controller/touch, sleep/wake, charging/wattage, sustained soak | Not in automated harness | Blocked pending physical evidence | Outstanding for owner on Ally X |

## 4. Automated and desktop runtime validation

- Build: `Build-Exotic.ps1 -ManagedValidationOnly` and `dotnet build app/GHelper.csproj --no-restore -c Release -p:Platform=x64 -p:UseAppHost=false --output app/bin/managed-validation` — succeeded, 0 warnings, 0 errors.
- `scripts/Test-ManagedRegression.ps1` — all 8 suites passed, 184 checks: RomDiscovery 25, ScalingTarget 12, FullscreenRoute 34, Streaming 47, PowerControls 23, OfflineTrailers 4, HudReadings 15, SaveSync 24.
- Additional suites: OverlayIsolation 23, GamepadIsolation 37, ConsoleHome 71, TrailerRoute 36, StreamingRoute 32 — passed. `tests/Sidebar` fails to compile in the baseline because its project omits `ControllerNavigation.cs` (file untouched by this work).
- Desktop runtime (synthetic isolated probe, outside repo, `Probe\bin\Release\net10.0-windows`): loaded the integrated managed DLL, rendered Genesis at 1600×900, verified brand/stage/buttons/shelf, covered game states, search filter, favorite/mute toggles, playback-failure fallback and four open/close cycles with `Application.OpenForms.Count == 0` and `Disposed=True` after each close. Screenshots `01-cinema.png` through `04-corrupt-failure.png` inspected; probe log recorded. This is synthetic desktop verification, not physical Ally testing.
- Performance: no measured comparison against a recorded desktop baseline in this session, and no claim of speedup. The library change removes repeated state reads by construction; `OverlayIsolation` GDI handles before=5 after=5 after 300 paints. Idle device footprint and soak remain outstanding.

## 5. Packaging and release

- Managed app built from the release candidate commit with `dotnet publish app/GHelper.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64`.
- Native bridge `ExoticAdlxBridge.dll` is reused from the official private `v3.1.1-rc.2` release asset because the native source is byte-identical (`git diff v3.1.1-rc.2..HEAD -- native installer` is empty) and this machine has no C++/CMake toolchain. This is documented in the release notes.
- Installer compiled with official Inno Setup 6.7.4 using existing `installer/WinXotic.iss`; portable ZIP and `SHA256SUMS.txt` generated from the same payload.
- Signing status: unsigned. No certificate was purchased or bypassed. Existing signing scripts/workflow are unchanged.
- Existing user data in `%APPDATA%\GHelper` and `%LOCALAPPDATA%\WinXotic` is not touched by the installer; installation/rollback steps are in `INSTALL_AND_ROLLBACK.md`.
- Private prerelease tag: `v3.1.1-rc.3`, published 2026-12-17T06:02:38Z as a prerelease at `https://github.com/ItzReallyExotic/WinXotic/releases/tag/v3.1.1-rc.3`. Verified tag target: annotated tag object `2641538bdecaa8d755d0a4e18138cc08178b20bc` peels to commit `5d61f7d9ddfe73bdd9078aeb0a049e20a1aa19f5`.
- Direct installer URL: `https://github.com/ItzReallyExotic/WinXotic/releases/download/v3.1.1-rc.3/WinXotic-Unified-Setup-x64.exe` (SHA-256 `3a51513787ba51c32f87a6b3b9a8b52d1d43e9b610f30d2c0111b02a04ec6e0b`, 74,740,888 bytes).
- Portable URL: `https://github.com/ItzReallyExotic/WinXotic/releases/download/v3.1.1-rc.3/WinXotic-Unified-Portable-x64.zip` (SHA-256 `1764c25e33e470fb0c1324dcd87846321a9feaf98dff7be9276ca95293e4c546`, 85,251,500 bytes).
- Release assets also include `SHA256SUMS.txt`, `RELEASE_NOTES.md`, `INSTALL_AND_ROLLBACK.md` and `UNIFIED_RECONCILIATION_REPORT.md`. Authenticated `gh release download` of the installer, portable ZIP and checksums matched local hashes; portable ZIP integrity test passed; isolated silent install over a synthetic rc.2 folder upgraded `WinXotic.exe` ProductVersion to `3.1.1-rc.3`, preserved a marker file, matched payload hashes, and uninstall removed the test folder. Packaged `WinXotic.dll` contains `GenesisFullscreenView`, `PassiveOverlay`, `InitializeHudOverlayGuard` and `RefreshSteamInstallationAsync`.

## 6. Known limitations

- Physical Ally X acceptance is not done: controller, touch, real game launch, real Lossless Scaling scaling session, embedded HUD route, provider/trailer acquisition and updates, hardware/TDP/telemetry, streaming, sleep/wake and soak remain for the owner.
- Real Lossless Scaling behavior still depends on the third-party foreground-window model; WinXotic keeps the game foreground where possible and refuses to send the shortcut without a game target.
- Automated GDI/overlay, focus, and library checks are harness/desktop synthetic checks, not device profiling.
- No stable release approval is implied; the owner retains final stable-release approval.
