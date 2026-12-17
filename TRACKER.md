# WinXotic Genesis tracker — v1.0.0

Status key: Implemented / Compiled / Automatically tested / Installed / Published / Physically validated.

| Area | Status | Evidence / notes |
| --- | --- | --- |
| RC6 baseline preserved | Implemented / Installed | Fullscreen-native pages, side HUD independence, controller navigation, touch carousel, simultaneous muted cover trailers, main trailer audio and trailer pipeline retained. |
| TDP telemetry | Implemented / Compiled / Automatically tested | Shared `TdpTelemetry` state; HudReadings suite 21 checks; hardware ACPI probe returned 0 on this unit; configured target shown as `8W target`. |
| Transition handoff | Implemented / Compiled / Automatically tested | Home → Library handoff keeps the old surface until destination creation; ConsoleHome 92 checks; timing logs added. Frame-level 60 FPS and 100–200 ms targets not measured. |
| Startup priority | Implemented / Compiled / Installed | Input hotkeys and controller bindings initialize before heavy UI/services; High priority removed; startup task helper args fixed. Measured: hotkeys 1.33 s, controller mode requested 1.33 s, interfaces 1.50 s, bindings 173 ms. |
| Rebrand | Implemented / Compiled / Installed / Published | Product `WinXotic Genesis`, assembly/exe `WinXoticGenesis`, version `1.0.0`, update channel to `ItzReallyExotic/WinXotic-Genesis`, installer wizard and docs. |
| Public repository | Published | `https://github.com/ItzReallyExotic/WinXotic-Genesis` (sanitized public history; original WinXotic untouched). |
| Release assets | Published | `WinXotic-Genesis-Setup-v1.0.0.exe`, `WinXotic-Genesis-Portable-v1.0.0.zip`, `SHA256SUMS.txt`, release notes on GitHub release `v1.0.0`. |
| Installer wizard | Implemented / Compiled / Installed | Genesis branding, location selection, dependency check, previous WinXotic detection/backup/removal, shortcuts, startup task, uninstall registration, launch option, repair. Silent install and repair verified. Uninstall verification: pending if not run separately. |
| Single active installation | Installed | One program folder (`%LOCALAPPDATA%\Programs\WinXotic Genesis`), one uninstall entry `WinXotic.Genesis_is1`, one startup task, old folder/entry removed after backup. |
| Data preservation | Installed | 146 config keys preserved (`start_count` changed); 6,545 data files / 6,449,796,358 bytes unchanged. |
| Real reboot verification | Pending physical validation | Not performed. User must reboot and confirm startup/controller-to-mouse availability. |
| Interactive hardware validation | Pending physical validation | Touch, controller, trailer audio, sleep/resume, game launch, lossless scaling and streaming checks not run in this pass. |
| TrailerRoute runtime harness | Pending environment | Requires `ffmpeg.exe` on PATH; not executed. |
