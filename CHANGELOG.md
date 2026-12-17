# Changelog

## WinXotic Genesis v1.0.1 — 2026-12-17

Targeted functional repair of the Genesis trailer system and menu routing on top of v1.0.0. All RC6/Genesis functionality, settings, library and media are preserved.

- **Genesis menu routing:** every action started inside Genesis now opens a native WPF Genesis overlay panel instead of the old WinForms dialogs or legacy side HUD. Replaced Trailer settings, Trailer queue, Game options, Import games, Artwork/title, Metadata, Launch actions, Collections, Game power profile, platform, trailer search/URL fallbacks, microtrailer dialogs and confirmation/message boxes. Back/Escape/controller B closes the top panel first; the independent side HUD remains available only through **Return to HUD**.
- **One-click trailer actions:** added **Trailer actions** to the left rail, the game context menu and Game options with Import YouTube Trailer, Import Steam Trailer, Import Local Trailer, Find Trailer Automatically, Preview Trailer, Replace Trailer and Remove Trailer. Normal use needs no URLs, IDs, search terms or forms.
- **Autonomous YouTube import:** deterministic candidate ranking by normalized title, platform, release year, publisher/channel and negative keywords; rejects unrelated games, wrong editions and non-trailer content; downloads real media with yt-dlp + Deno, merges/converts with FFmpeg, validates with FFprobe, generates a microtrailer, stores it locally, associates it and refreshes playback without restart. Ambiguous results show ranked candidates for one-tap selection. No LLM or paid API is used.
- **Autonomous Steam import:** resolves the Steam App ID (including confidently matched non-Steam entries), prefers modern HLS/DASH delivery with MP4 fallback, downloads, validates, generates a microtrailer and associates it; offers YouTube import when no Steam trailer exists.
- **Playnite recovery:** new `PlayniteRecovery` discovers local, portable and removable/SD Playnite installations, reads Playnite's LiteDB database via runtime reflection, matches by Steam App ID, identifiers, normalized titles, ROM names and platform, copies verified full/micro trailers into WinXotic storage without moving or deleting originals, reuses duplicates by checksum and reports unavailable drives. Recovered 734 existing trailers for the owner's library instead of redownloading them.
- **Library completion and coverage:** new `TrailerImporter` coverage audit classifies every game and records per-game reasons; automatic completion uses bounded workers, cancellation, retries, disk checks and resumable progress. Trailer settings exposes recovery, completion, coverage, microtrailer generation, verification, storage migration and tool repair.
- **Dependencies:** restored verified Deno runtime support alongside yt-dlp and FFmpeg/FFprobe; default trailer storage limit raised from 4 GB to 64 GB so large recovered collections fit.
- **Tests:** managed validation build 0 warnings/0 errors; 8 regression suites / 204 checks; ConsoleHome 92 checks; TrailerRoute 36 checks with FFmpeg on PATH. Real downloads verified: fresh YouTube ROM trailer (Mega Man Zero 4, 14.6 MB, 139.3 s, H.264 640x480 + AAC, 6 s microtrailer) and fresh Steam HLS trailer (Terraria, 28.4 MB, 81.8 s, H.264 1280x720 + AAC, 6 s microtrailer). Playnite recovery scanned `%LOCALAPPDATA%\Playnite` and `D:\Playnite` (1,016 games, 881 with media) and recovered 734 trailers with 0 failures. Final coverage: 916 games — 49 existing, 734 recovered, 1 Steam, 37 YouTube, 22 ambiguous, 73 no suitable source, 0 missing, 0 failed; automatic completion attempted all 123 games still lacking a trailer after recovery and imported 28 in the final pass.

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
