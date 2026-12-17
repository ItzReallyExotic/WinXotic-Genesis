# WinXotic feature matrix

Current source comparison and settings inventory are in [WX-03 and WX-23](docs/WINHANCED-COVERAGE.md). The following matrix is historical.

The public v3.0.1 release and this private v3.1.0-dev.4 preview are separate. Source presence and successful builds establish implementation status only.

| Area | Origin and source | UI / dependencies | Implementation and verification | Remaining limitation |
|---|---|---|---|---|
| Power, fans, thermal, charge limits, profiles | G-Helper, app/Mode, app/Battery, app/AsusACPI.cs, app/HardwareControl.cs | Performance, Fans + Power, Extra; ASUS firmware | Existing source retained | Device-specific regression testing |
| Ally controller and graphics | G-Helper plus WinXotic, app/Ally, app/Settings.cs, app/Gpu, app/LosslessScalingHotkey.cs | Performance; ASUS firmware, AMD, optional Lossless Scaling | Existing source retained | Physical controller and GPU validation |
| Battery Intelligence | WinXotic, app/Battery/BatteryIntelligence.cs, app/Settings.Cosmic.cs | Performance → Battery details; existing hardware snapshots | Smoothed draw, estimated runtime, energy and target budget implemented | Cycle count, thermal/voltage detail, per-game history and recommendations outstanding |
| Dynamic and Adaptive TDP | G-Helper plus WinXotic, app/Ally/AllyControl.cs | Performance → Dynamic TDP; AMD counters and ACPI | Existing Dynamic TDP retained | Reliable native-FPS separation, learning and safe adaptive arbitration outstanding |
| Updates | WinXotic, app/AutoUpdate/AutoUpdateControl.cs | App & System; official GitHub release assets | SHA-256 staging, skip and download progress; Release build checked | Trusted signing, idle installation, persistent update history and automatic rollback outstanding |
| PC streaming | WinXotic, app/Streaming, app/Settings.ExoticRemote.cs | Exotic Remote and Performance; Moonlight/Sunshine | Existing managed integration and bounded LAN wake retained | Signed virtual display lifecycle, managed relay and telemetry regression testing |
| PlayStation streaming | WinXotic, app/Streaming/PlayStation*.cs, installer/WinXotic.iss | Exotic PlayStation; Chiaki-ng v1.10.1 | Native configuration and official executable fallback retained | Upstream screens still needed for sensitive setup and missing Windows CLI commands; live capture/IPC and console verification outstanding |
| Save sync | WinXotic, app/Library/ExoticSaveSync.cs, app/Library/SaveSyncPage.cs | Game Details and Settings; existing Syncthing | Hash and conflict protections present, existing setup retained | Manifest-based discovery, multi-device management and live two-device tests outstanding |
| Themes | WinXotic, app/Library/CosmicAppearance*.cs, app/Library/CommunityThemesPage.cs | Appearance; validated JSON catalog | Existing editor, preview, restore, and catalog retained | Catalog update/comparison features and current visual regression testing |
| Library and media | WinXotic, app/Library | Home, fullscreen library and Library Tools; optional emulator and media dependencies | Existing demos and features retained in source | Recheck ROM, providers, restoration and decoder operation on current build |
| Console and HUD | WinXotic, app/Settings.Cosmic*.cs, app/UI, app/Library | Tray, Performance, Console Mode and library | Existing navigation, Cosmic Live and Cosmic Depth retained | DPI, focus, Back and controller regression testing |
| Background activity | WinXotic, app/BackgroundActivity.cs, app/Library/MediaDependencies.cs | Performance and lifecycle hooks | Existing session-aware gating retained | Combined workload and resource testing |
