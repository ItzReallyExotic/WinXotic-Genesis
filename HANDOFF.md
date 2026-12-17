# WinXotic Genesis handoff

## Current product

- Product: **WinXotic Genesis**
- Version: **1.0.0**
- Public repository: `https://github.com/ItzReallyExotic/WinXotic-Genesis`
- Baseline: WinXotic RC6 (`v3.1.1-rc.6`, initial branch commit `45b8bb3`) on top of the fullscreen-native RC6 baseline. The original WinXotic repository and its release history are unchanged.
- License: GPL-3.0 (existing `LICENSE` / `NOTICE.md` from the WinXotic codebase).

## Source map

- `app/` — complete application source (`GHelper.csproj`, assembly `WinXoticGenesis`, product `WinXotic Genesis`).
- `app/UI/TdpReading.cs`, `app/Mode/TdpTelemetry.cs`, `app/UI/HudReadings.cs`, `app/Settings.HudReadings.cs` — shared TDP telemetry state.
- `app/UI/ScreenNavigation.cs`, `app/UI/ConsoleHome.cs`, `app/Settings.ConsoleHome.cs`, `app/Settings.Cosmic.cs` — fullscreen handoff route and transition timing logs.
- `app/Program.cs`, `app/Helpers/Startup.cs` — startup priority, helper arguments and startup task management.
- `installer/WinXotic-Genesis.iss` — Inno Setup wizard for WinXotic Genesis.
- `installer/WinXotic.iss` — preserved legacy RC6 installer script for traceability; not used for new builds.
- `scripts/Package-WinXotic.ps1`, `Build-Exotic.ps1` — publish/package pipeline updated to `WinXoticGenesis.exe` and `WinXotic-Genesis-*` assets.
- `tests/` and `scripts/Test-ManagedRegression.ps1` — automated tests; current baseline 8 suites / 204 checks plus ConsoleHome 92 checks.
- `native/ExoticAdlxBridge/` — optional AMD ADLX native bridge source (built DLL used in release payload is unchanged from RC6, SHA-256 `37512DC4C42FEE6A08EF74E31F3AD61BBAFBDAEE73FDA56435BB5BE01DC50E0E`).

## Installed state on the ROG Ally X

- Install directory: `%LOCALAPPDATA%\Programs\WinXotic Genesis`
- Executable: `WinXoticGenesis.exe`, ProductName `WinXotic Genesis`, ProductVersion `1.0.0`.
- Uninstall entry: `WinXotic.Genesis_is1` (`WinXotic Genesis 1.0.0`).
- Startup task: `GHelper_S-1-5-21-129004008-532710657-2459266303-1001`, action `%LOCALAPPDATA%\Programs\WinXotic Genesis\WinXoticGenesis.exe startup`; one task only. On this upgraded machine the task is marked `Highest` because the earlier RC6 task was elevated during migration; fresh installs create a Limited interactive task.
- Previous `%LOCALAPPDATA%\Programs\WinXotic` folder and uninstall entry were removed after backup.
- User data stays in `%APPDATA%\GHelper` (146 config keys preserved; only `start_count` changed) and `%LOCALAPPDATA%\WinXotic` (6,545 files / 6,449,796,358 bytes unchanged).
- Rollback backup is kept outside the active install and startup locations on the build machine: RC6 program folder, `%APPDATA%\GHelper` copy, and the RC6 installer. Restore by uninstalling Genesis, running the RC6 installer or copying the RC6 program folder back to `%LOCALAPPDATA%\Programs\WinXotic`, and running its uninstaller/installer as needed.

## Pending verification

- Real reboot sign-in startup (not performed; requires user action).
- Interactive touch/controller/trailer/audio/sleep-resume validation on device.
- Measured frame timings for warm Home↔Library transitions (instrumented, not screen-captured).
- TrailerRoute runtime test (requires `ffmpeg.exe` on PATH).
- Hardware-verified TDP readback on this unit returned 0 through direct ACPI; the UI shows the configured target (`8W target`) unless the optional SMU readback succeeds.
- Installer and binaries are unsigned.
