# WinXotic Genesis v1.0.1

## 2.1.0-alpha.4 · 21 December 2026

See the current release notes for installation, upgrade, model provisioning, validation limits and rollback.

[Release notes](RELEASE-v2.1.0-alpha.4.md) · [Validation](docs/AXIOM-ISOLATED-REGRESSION.md) · [Tracker](TRACKER.md) · [Handoff](HANDOFF.md) · [Changelog](CHANGELOG.md)

## Earlier records


Release date: 2026-12-17

WinXotic Genesis v1.0.1 is a targeted functional repair of the Genesis trailer system and menu routing on top of v1.0.0. All RC6/Genesis functionality, settings, library and media are preserved.

## Downloads

- `WinXotic-Genesis-Setup-v1.0.1.exe` — per-user x64 installer wizard.
- `WinXotic-Genesis-Portable-v1.0.1.zip` — portable x64 package.
- `SHA256SUMS.txt` — SHA-256 checksums.

SHA-256:

- Installer: `95e6235299636dcbb088bb22ac75cb849263917b6ffddb4376a635225fe57d37`
- Portable: `f331daa977c383b7410ab87517316a3621ed5eb7ee76b99a8a811d73dcc22ad9`

Packages are unsigned. Verify checksums before running them.

## Root causes fixed

- Genesis menu controls called legacy WinForms dialogs (`LibraryTrailer.Configure`, `media.ShowQueue`, `LibraryDialog`, `ScreenNavigation.Show/Message`, `LibraryMetadataForm`, `LibraryActionsForm`, `CosmicArtworkDialog`, `TrailerPermissionDialog`). Those routes hid the WPF ElementHost and showed the old side-HUD presentation. Genesis now uses native WPF overlay panels for every action; the independent side HUD is still available only through **Return to HUD**.
- Trailer management required manual forms, URLs and Steam IDs. Genesis now exposes one-click **Trailer actions** in the rail, context menu and Game options.
- The Deno JavaScript runtime required by current yt-dlp was missing. Verified Deno 2.9.9 is installed under `%LOCALAPPDATA%\WinXotic\MediaTools\Deno` and maintained by the existing verified tool updater.
- Steam trailer discovery preferred obsolete direct MP4 URLs. It now prefers modern HLS/DASH delivery with MP4 fallback.
- The default 4 GB trailer storage limit was too small for a recovered library. The default is now 64 GB.
- Existing Playnite trailers were not reused. New recovery scans local, portable and removable/SD Playnite installations, reads the Playnite LiteDB database, matches games and copies verified media without touching the originals.

## What changed

- **Native Genesis panels:** trailer actions, Trailer settings, Trailer queue, Game options, Import games, Artwork/title, Metadata, Launch actions, Collections, Game power profile, platform, manual trailer fallbacks, microtrailer dialogs, confirmations and results. Back/Escape/controller B closes the top panel first.
- **One-click trailer actions:** Import YouTube Trailer, Import Steam Trailer, Import Local Trailer, Find Trailer Automatically, Preview Trailer, Replace Trailer, Remove Trailer.
- **Autonomous YouTube import:** deterministic ranking by title, platform, release year, publisher/channel and negative keywords; rejects unrelated games, wrong editions and non-trailer content; downloads real media with yt-dlp + Deno, merges/converts with FFmpeg, validates with FFprobe, generates a microtrailer, stores it locally, associates it and refreshes playback without restart. Ambiguous results show ranked candidates. No LLM or paid API.
- **Autonomous Steam import:** resolves the Steam App ID (including confidently matched non-Steam entries), supports HLS/DASH/MP4, downloads, validates, generates a microtrailer and associates it; offers YouTube import when no Steam trailer exists.
- **Playnite recovery:** discovers `%LOCALAPPDATA%\Playnite`, `%APPDATA%\Playnite`, portable and removable/SD locations, reads `library/games.db` through Playnite's own `LiteDB.dll` via runtime reflection, matches by Steam App ID, identifiers, normalized titles, ROM names and platform, copies verified full/micro trailers into WinXotic storage, reuses duplicates by checksum and reports unavailable drives.
- **Coverage and completion:** classifies every game, records per-game reasons in `cosmic_trailer_last_attempts`, and runs bounded background completion with cancellation, retries and disk checks. Trailer settings exposes recovery, completion, coverage, microtrailer generation, verification, storage migration and tool repair.
- **Dependencies:** FFmpeg/FFprobe 9.1, yt-dlp 2026.12.06 and Deno 2.9.9 verified under `%LOCALAPPDATA%\WinXotic\MediaTools`; official-source update/repair with rollback retained.

## Real-world validation on the ROG Ally X

- **Fresh YouTube ROM trailer:** Mega Man Zero 4 (GBA ROM, previously without a trailer). Automatic discovery selected `Mega Man Zero 4 [GBA] - Trailer` (JYJNZdOP24M). Downloaded a new local file: 14,593,535 bytes, 139.34 s, H.264 640x480 + AAC; microtrailer 538,536 bytes, 6.00 s, H.264 480x360. Stored under `%LOCALAPPDATA%\WinXotic\Trailers\...` and associated with the ROM.
- **Fresh Steam trailer:** Terraria (Steam App 105600). Downloaded from the current HLS master (`hls_264_master.m3u8`): 28,442,251 bytes, 81.79 s, H.264 1280x720 + AAC; microtrailer 435,005 bytes, 6.00 s, H.264 640x360. (All Steam library entries already had recovered trailers; the fresh Steam download was validated through Replace Trailer.)
- **Playnite recovery:** scanned `%LOCALAPPDATA%\Playnite` and `D:\Playnite` (1,016 games, 881 with media). Matched 782 WinXotic games; recovered 734 trailers with 0 failures; originals were not moved or deleted.
- **Menu regression:** no WinForms dialog or legacy side-HUD route remains in the Genesis source; all Genesis actions use native panels. Automated regression: 8 suites / 204 checks, ConsoleHome 92 checks, TrailerRoute 36 checks (with FFmpeg on PATH). Physical click-through of every panel on the device was not performed in this pass.
- **Library coverage (final):** 916 total games — 49 existing valid trailers, 734 recovered Playnite trailers, 1 Steam trailer, 37 YouTube trailers, 0 missing/unattempted, 0 failed, 22 ambiguous matches and 73 games with no suitable permitted source. Every unresolved game has a per-game reason in the coverage report and `cosmic_trailer_last_attempts`. Automatic completion attempted all 123 games that still lacked a trailer after recovery; 28 were imported in the final pass.
- **Installation:** v1.0.1 installed over v1.0.0 in `%LOCALAPPDATA%\Programs\WinXotic Genesis`; single program folder, single uninstall entry, single startup task; settings, library and media preserved.

## Not verified / known limitations

- Physical touch, controller, trailer audio, game launch, streaming, Lossless Scaling and sleep/resume behavior were not interactively validated in this pass.
- A real reboot was not performed; sign-in startup after reboot remains to be confirmed by the user.
- Some games have no suitable permitted trailer source (unreleased recompilations, tools such as Steamworks Common Redistributables, or ambiguous YouTube results); the coverage report lists each one with its reason.
- Installer and binaries are unsigned.

## Rollback

Keep a backup of the previous installation folder and `%APPDATA%\GHelper` before upgrading. The v1.0.0 release remains available on GitHub. See `INSTALL_AND_ROLLBACK.md`.
