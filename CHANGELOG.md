# Changelog

## WinXotic Genesis v1.0.0 — 2026-12-17

First independent public release. Derived from the protected WinXotic RC6 baseline (`v3.1.1-rc.6`, source branch `unified-fullscreen-repair-2026-12-17`, baseline commit `45b8bb3`) without redesigning or rebuilding working systems.

- Added shared TDP telemetry state (`app/UI/TdpReading.cs`, `app/Mode/TdpTelemetry.cs`) used by fullscreen and side HUD; configured target vs verified hardware limit; no battery/APU substitution; refresh on profiles, TDP controls, Dynamic TDP and interface switches.
- Added fullscreen Home → Library handoff (`ScreenNavigation`/`ConsoleHome`) keeping the current surface visible until destination readiness; transition timing logs.
- Startup: input hotkeys and ASUS controller bindings initialize before library/trailer/UI work; High process priority removed; `schedule-startup` / `remove-startup` helper arguments return cleanly and no longer launch the UI; startup task uses the interactive Limited token without elevation.
- Rebranded to WinXotic Genesis v1.0.0: assembly/exe `WinXoticGenesis`, ProductName `WinXotic Genesis`, tray/toast/title/version strings, `WinXotic.Genesis` installer identity, updater repository `ItzReallyExotic/WinXotic-Genesis`, asset names `WinXotic-Genesis-Setup-v<tag>.exe` / `WinXotic-Genesis-Portable-v<tag>.zip`.
- New installer wizard `installer/WinXotic-Genesis.iss`: folder selection, desktop/startup tasks, previous WinXotic detection, config backup, safe old-program removal, optional PlayStation component, uninstall registration and startup cleanup, repair/upgrade.
- Updated packaging scripts and release workflow for Genesis assets; added professional README, release notes, install/rollback and handoff docs.
- Automated checks: managed validation 0 warnings/0 errors; 8 regression suites / 204 checks; ConsoleHome 92 checks.

### Baseline history (protected RC6)

- `v3.1.1-rc.6` — fullscreen-native feature pages, explicit navigation, simultaneous muted cover trailers and main trailer audio (2026-12-17).
- `v3.1.1-rc.5` — fullscreen workspace correction, trailer visibility bounds, game-wheel carousel.
- `v3.1.1-rc.4` — Ally stability repairs and native bridge integration.
- Earlier WinXotic and G-Helper changes remain in the original WinXotic repository history.
