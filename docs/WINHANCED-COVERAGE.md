# WX-03 / WX-23. WinXotic source coverage on December 15, 2026

Scope is WinXotic b377831 on omega/offline-trailers. The earlier matrix is historical. Genesis needs its own source and runtime review. No third-party executable was installed, no paid feature unlocked and no visual design copied.

## Comparator evidence

The [official homepage](https://www.winhanced.com/) describes five library, store, social, overlay and sleep demos. This review covers their published descriptions. Video playback, visual quality, input timing and direct device comparisons remain open. The [FAQ](https://www.winhanced.com/faq/) describes service, device, Quick Resume, TDP, overlay, HUD, controller and Lossless Scaling options. The [stable release history](https://www.winhanced.com/support/) identified 1.0.1.3, December 11, as the latest stable hotfix at review. [Experimental 1.1](https://www.winhanced.com/news/winhanced-1-1/) stays outside the stable baseline.

## Coverage

All paths start under app/. Source means a path was located, fixture means a subset executed in an isolated test, handoff means another application owns the operation, and gap means no equivalent was established during this review. Each row lists outstanding acceptance work.

|Capability|WinXotic evidence|Outstanding acceptance|
|---|---|---|
|Startup, console navigation, layouts, docked display|Fixture. Settings.Hud*, Library/CosmicLibraryForm.Console, UI/ScreenNavigation, tests/FullscreenRoute|Start with attached gamepad, change DPI and monitor, cycle focus, inspect white flashes and return to game|
|Installed libraries, manual entries and deduplication|Source. Library/LibraryImport, EpicLibraryDiscovery, LibraryLauncher, GameLibrary|Compare Steam, Epic, GOG and Xbox imports separately. URI launch support alone cannot establish import or install|
|Search, recent games, hidden entries, playtime|Source. Library/CosmicLibraryForm.Browsing, GameLibrary, CosmicLibraryForm|Reopen filters and compare stored time across process handoff. Estimated completion time and alias matching remain gaps|
|Emulators, nested ROMs and duplicate revisions|Fixture. Library/RomImport, RomDuplicates, EmulatorProfiles, tests/RomDiscovery|Use owned games and validate per-system launch, metadata and controller return|
|Retro achievements, notifications|Gap. ROM import alone supplies no account verification|Verify authorized provider support without collecting credentials in source|
|Art, manual trailer slots, offline queue, themes|Fixture. Library/OfflineTrailer, LibraryTrailer, LibraryMediaQueue, CosmicAppearance, tests/OfflineTrailers|Verify offline startup, no unwanted download or decoder, skin changes, cache rebuild and artwork timing at scale|
|Store browsing, game purchase, install, wishlist, price alerts, recommendations, release dates and subscription departures|Gap. LibraryLauncher covers launching only|Confirm each service API and entitlement. Keep purchases outside unattended testing|
|Cloud gaming, private desktop and PlayStation streaming|Fixture. Settings.StreamingLayout, Streaming/CloudProvider, PrivateEndpoint, PlayStationSettings, tests/Streaming and tests/StreamingRoute|Test authorized client pairing, wake, reconnect and session exit individually|
|Game saves and recovery|Fixture. Library/ExoticSaveSync, SaveSyncPage and tests/SaveSync|Verify paired folder propagation and handheld recovery with disposable data|
|Sleep, selected process suspend and resume|Source. Library/QuickResumeSession, Settings.Cosmic|Check protected titles, external controller wake and resume. Process suspension cannot prove restart recovery|
|Performance modes, fan points, battery limits, lighting and hardware profiles|Source. Fans, Ally/AllyControl, USB/Aura, Settings.Cosmic.Performance|Read back each supported device and verify exit restores ownership. Other OEM fan policies remain unverified|
|Custom power, adaptive frame targets, per-title profiles|Source. Settings.Cosmic and Library/CosmicLibraryForm.Media|Check load settling, learned targets, frame cap ownership, launcher process replacement and restoration|
|CPU boost, brightness, resolution, refresh rate, GPU controls|Fixture for boost and brightness. Mode/PowerNative, Settings.Cosmic.Performance, tests/PowerControls|Verify AC and battery state, monitor readback, rollback and AMD driver behavior on Ally X|
|Overlay, telemetry and quick controls|Fixture. Overlay/HardwareOverlay, Settings.Hud*, UI/HudReadings, tests/HudReadings|Check actual game overlay, contention and sensor readings. See HUD-BENCHMARK.md for narrower paint data|
|Lossless Scaling|Fixture. LosslessScalingTarget, LosslessScalingHotkey, tests/ScalingTarget --guards --handoff --settings|Confirm active title toggles on and off. No verified live editor for interpolation, scaling algorithm, sharpness, capture or synchronization|
|Buttons, paddles, external pads, mouse mapping|Source. Handheld, Ally/AllyControl, Library/LibraryGamepad, Settings.HudController|Verify Guide, Start plus Select, B during remapping, mouse mode, paddles and USB reconnect without duplicate input|
|Audio, Bluetooth, Wi-Fi|Handoff. Library/CosmicLibraryForm.Session opens Windows settings. Settings.Cosmic sends volume and mute keys|Confirm default playback device, reconnect and focus return. Embedded device management remains unverified|
|Screenshots, recording and Game Bar|Handoff. Settings.Cosmic uses system shortcuts|Check permission denial, capture state and saved clip. Direct Game Bar widget launch into HUD remains unverified|
|Music and transport|Fixture and handoff. Settings.Cosmic.Media, UI/MediaTransport and tests/HudReadings --media. Global media keys remain separate|Verify disconnected service, changing sessions, track navigation and game focus|
|Social and chat|Handoff. Settings.Cosmic opens Discord and Steam Friends|Unified cross-network presence, messaging and invitations remain gaps|
|Guides, news and offline support|Gap. No verified in-game guide reader or offline help parity|Verify reopen behavior, cached support and title-aware article content|
|Language and accessibility|Source. 21 localized Properties/Strings resources and UI/ScreenNavigation|Audit hardcoded HUD text, fallback locale, clipping, keyboard and controller accessibility|
|Updates, version details and profile safety|Source. AutoUpdate, UpdatesController and AppConfig atomic writes and recovery|Use disposable profile corruption and update fixtures. Confirm full version, rollback and independent backup|

## Settings evidence

From repository root run python scripts/Inspect-Settings.py to check [SETTINGS-INVENTORY.csv](SETTINGS-INVENTORY.csv). Use --write only after reviewing source changes. The scanner reads tracked C# paths and never opens a live configuration. Across 268 source files it found 1,044 candidate calls, including 823 direct literals and 35 same-file constant uses, with 388 distinct names. Another 89 symbolic and 97 expression calls retain file and line numbers for manual resolution. Mode indicates the AppConfig mode API. Global denotes the other selected APIs, which may still construct per-device or per-title names.

This is lexical evidence. Inline comments, overloaded names, aliases, multi-line invocations, wrappers, serialized models, external provider settings and dynamically composed keys need separate semantic checks. It cannot establish defaults, reachable controls, saved values, migrations or complete parity. Compare each exposed setting with a disposable profile after restart and record unavailable options explicitly.

### WX-21 shortcut write coverage

Compared with d72706b, two symbolic Set calls for LosslessScalingHotkey.OverrideSetting became one shared CommitStrings dictionary write. The scanner covers direct calls only, so the count falls from 1,053 to 1,051. Ignoring line numbers, these are the only two removed occurrences. All 388 distinct literal and constant names and every symbolic name remain. The lossless_scaling_hotkey key still has direct and editor reads. ScalingTarget --guards --handoff --settings tests override, reset and failed writes against an isolated store.

### WX-18 PlayStation write coverage

Compared with a006ce0, seven direct Set calls moved to atomic CommitStrings writes outside the scanner. They cover nickname, address, profile, presentation, power mode and the two client-selection paths. Comparing the source inventory without line numbers showed no additional changes or lost preference names. The direct count fell from 1,051 to 1,044. StreamingRoute exercises the production page in an isolated host, with synthetic clients, selected profiles, deferred replies and storage contention.
