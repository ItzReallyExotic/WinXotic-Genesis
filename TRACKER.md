# WinXotic Genesis tracker — v1.0.1

Status key: Implemented / Compiled / Automatically tested / Installed / Published / Physically validated.

| Area | Status | Evidence / notes |
| --- | --- | --- |
| RC6 baseline preserved | Implemented / Installed | Fullscreen-native pages, side HUD independence, controller navigation, touch carousel, simultaneous muted cover trailers, main trailer audio and trailer pipeline retained. |
| TDP telemetry | Implemented / Compiled / Automatically tested | Shared `TdpTelemetry` state; HudReadings suite 21 checks; hardware ACPI probe returned 0 on this unit; configured target shown as `8W target`. |
| Transition handoff | Implemented / Compiled / Automatically tested | Home → Library handoff keeps the old surface until destination creation; ConsoleHome 92 checks; timing logs added. Frame-level 60 FPS and 100–200 ms targets not measured. |
| Startup priority | Implemented / Compiled / Installed | Input hotkeys and controller bindings initialize before heavy UI/services; High priority removed; startup task helper args fixed. Measured: hotkeys 1.33 s, controller mode requested 1.33 s, interfaces 1.50 s, bindings 173 ms. |
| Rebrand | Implemented / Compiled / Installed / Published | Product `WinXotic Genesis`, assembly/exe `WinXoticGenesis`, version `1.0.1`, update channel to `ItzReallyExotic/WinXotic-Genesis`, installer wizard and docs. |
| Genesis native panels | Implemented / Compiled / Installed | New `GenesisFullscreenView.Panels.cs` replaces WinForms dialogs and legacy side-HUD routes inside Genesis with native WPF overlay panels; Back/Escape/controller B closes the top panel first. Interactive click-through on device not physically performed. |
| One-click trailer actions | Implemented / Compiled / Automatically tested | Trailer actions in rail, context menu and Game options: Import YouTube, Import Steam, Import Local, Find Automatically, Preview, Replace, Remove. Core import flows exercised by `tests/TrailerSystem`; UI buttons not physically clicked. |
| Autonomous YouTube import | Implemented / Compiled / Automatically tested | Deterministic ranking, negative filters, platform/year/publisher scoring, ambiguity candidates, real download with yt-dlp + Deno, FFmpeg merge/convert, FFprobe validation, microtrailer, local association. Fresh test: Mega Man Zero 4 (14.6 MB, 139.3 s, H.264 640x480 + AAC, 6 s micro). |
| Autonomous Steam import | Implemented / Compiled / Automatically tested | App ID resolution, modern HLS/DASH preference with MP4 fallback, FFmpeg download, validation, microtrailer, association, YouTube offer when absent. Fresh test: Terraria HLS (28.4 MB, 81.8 s, H.264 1280x720 + AAC, 6 s micro). |
| Playnite recovery | Implemented / Compiled / Automatically tested | Scanned `%LOCALAPPDATA%\Playnite` and `D:\Playnite` (1,016 games, 881 with media); matched 782 WinXotic games; recovered 734 trailers with 0 failures; originals untouched; checksum reuse. |
| Library coverage and completion | Implemented / Compiled / Automatically tested | Final coverage: 916 games — 49 existing, 734 recovered, 1 Steam, 37 YouTube, 22 ambiguous, 73 no suitable source, 0 missing, 0 failed. Completion attempted all 123 games lacking a trailer after recovery; 28 imported in the final pass. Per-game reasons stored in `cosmic_trailer_last_attempts`. |
| Media tools | Implemented / Compiled / Automatically tested | FFmpeg/FFprobe 9.1, yt-dlp 2026.12.06, Deno 2.9.9 verified under `%LOCALAPPDATA%\WinXotic\MediaTools`; official-source update/repair with rollback retained. |
| Public repository | Published | `https://github.com/ItzReallyExotic/WinXotic-Genesis` (sanitized public history; original WinXotic untouched). |
| Release assets | Published | `WinXotic-Genesis-Setup-v1.0.1.exe`, `WinXotic-Genesis-Portable-v1.0.1.zip`, `SHA256SUMS.txt`, release notes on GitHub release `v1.0.1`. |
| Installer wizard | Implemented / Compiled / Installed | Genesis branding, location selection, dependency check, previous WinXotic detection/backup/removal, shortcuts, startup task, uninstall registration, launch option, repair. Silent install and repair verified. |
| Single active installation | Installed | One program folder (`%LOCALAPPDATA%\Programs\WinXotic Genesis`), one uninstall entry `WinXotic.Genesis_is1`, one startup task, old folder/entry removed after backup. |
| Data preservation | Installed | Existing config keys, library catalog/state and media preserved across v1.0.0 → v1.0.1 upgrade; only trailer associations and new media were added. |
| Real reboot verification | Pending physical validation | Not performed. User must reboot and confirm startup/controller-to-mouse availability. |
| Interactive hardware validation | Pending physical validation | Touch, controller, trailer audio, sleep/resume, game launch, lossless scaling and streaming checks not run in this pass. |
| TrailerRoute runtime harness | Automatically tested | 36 checks passed with FFmpeg on PATH. |
