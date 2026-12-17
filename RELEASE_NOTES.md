# WinXotic Genesis v1.0.0

Release date: 2026-12-17

WinXotic Genesis v1.0.0 is the first independent public release. It combines the protected WinXotic RC6 backend and fullscreen interface with the final TDP telemetry, transition handoff, startup priority and branding changes.

## Downloads

- `WinXotic-Genesis-Setup-v1.0.0.exe` — per-user x64 installer wizard.
- `WinXotic-Genesis-Portable-v1.0.0.zip` — portable x64 package.
- `SHA256SUMS.txt` — SHA-256 checksums.

SHA-256:

- Installer: `6218424a8eb87d970f25d72f77602dac8e9c9b0c1e795bbbb80606bee4b50d80`
- Portable: `2fc1751c60db30d33d783a4b6bf4f0a48d1279c20d03595190b0fa2ed471e6f0`

Packages are unsigned. Verify checksums before running them.

## What changed from RC6

- Rebranded product metadata, executable (`WinXoticGenesis.exe`), installer, shortcuts, tray/toast text, version display and update channel to **WinXotic Genesis v1.0.0**.
- TDP telemetry in the fullscreen bar and side HUD now shares one `TdpTelemetry` state. The configured limit is always shown when no verified hardware readback exists (`8W target`); battery/APU wattage is never substituted. Verified SMU/ACPI readback is preferred when available. TDP refreshes on startup, mode/profile changes, slider changes, Dynamic TDP toggles and interface switches.
- Fullscreen Home → Library uses a handoff route: the old fullscreen surface stays alive until the Library form is created and shown, eliminating the previous HUD restore/relayout step. Transition timings for Home build, Library request and Library content readiness are logged.
- Startup work now initializes input hotkeys and ASUS controller bindings before heavyweight library/trailer/UI work. Artificial process priority escalation (High) was removed. Startup task registration uses an interactive Limited token and does not request elevation. `schedule-startup` and `remove-startup` helper arguments no longer launch the full UI on failure.
- Installer wizard: Genesis branding, folder selection, desktop/startup tasks, previous WinXotic detection, automatic settings backup, previous program removal, optional PlayStation component, uninstall registration, startup task cleanup on uninstall, repair/upgrade behavior.
- Portable package and installer checksums generated; local install migrated from RC6 to Genesis with one active directory, one uninstall entry and one startup task.

## Validation

- Managed validation build: 0 warnings, 0 errors.
- Regression suites: 8 suites / 204 checks passed (`scripts/Test-ManagedRegression.ps1`), plus ConsoleHome 92 checks and fullscreen route 48 checks (included in the 204). TrailerRoute runtime harness remains dependent on `ffmpeg.exe` on PATH and was not executed.
- Installer: silent install/repair exit 0; installed `WinXoticGenesis.exe` ProductName `WinXotic Genesis`, ProductVersion `1.0.0`; hash matches payload; old WinXotic program folder and uninstall entry removed; config keys preserved (146/146; only `start_count` changed); data inventory unchanged (6,545 files / 6,449,796,358 bytes).
- Startup timing measured on the ROG Ally X: input hotkeys ready 1,328 ms; controller mode requested 1,333 ms; controller bindings applied 173 ms; interfaces ready 1,501 ms.
- TDP: pure resolution/formatting tests pass; direct ACPI readback returned 0 on this unit; the UI therefore distinguishes a configured target from a verified hardware limit.

## Not verified / known limitations

- Physical touch, controller, trailer audio, game launch, streaming, Lossless Scaling and sleep/resume behavior were not interactively validated in this pass.
- A real reboot was not performed; sign-in startup after reboot remains to be confirmed by the user.
- The fullscreen transition timings were instrumented and architecture-improved, but frame-by-frame 60 FPS capture and warm-transition 100–200 ms targets were not measured with screen recording.
- Installer and binaries are unsigned.
- TrailerRoute test runtime requires `ffmpeg.exe` on PATH.

## Rollback

Keep a backup of the previous WinXotic RC6 installation folder and `%APPDATA%\GHelper` before upgrading. On this build machine the verified RC6 rollback bundle is stored outside the active install directories. See `INSTALL_AND_ROLLBACK.md`.
