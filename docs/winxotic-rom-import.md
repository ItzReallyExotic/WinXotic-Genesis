# ROM importing

## 2026-12-15 ? Recursive discovery

Child folders use the nearest saved emulator profile. A scan stays inside its selected folder. Keep referenced tracks and playlists within that tree. A confirmed empty folder remains available for future rescans.

Open **Add ROM** from Home or the fullscreen Game Library. Choose **Add one ROM** or **Bulk import ROM folder**, pick the source and emulator executable, then select **Confirm import**. **Advanced emulator setup** is available for an emulator WinXotic cannot identify or a library that needs custom formats or arguments.

The progress screen shows file checks, discovered ROMs, confirmed imports, duplicates, unsupported files, and failures. Its list shows recently committed games. **Cancel import** stops after the current disk operation. Files already reported as imported remain in your library. Import the same folder again to resume. Support depends on the selected emulator profile and the files that Windows allows WinXotic to read.

WinXotic preserves the original ROM and emulator files. A successful batch records the launch action, platform and applicable saved scan profile together in the existing WinXotic configuration. Valid CUE sheets and playlists suppress their indexed component tracks and numbered discs are grouped where supported. Missing tracks and inaccessible paths are reported without dropping completed batches. Junctions and other reparse points are skipped during recursive scanning. Duplicate detection uses launch identity and content checks for supported single-file images. Multi-file games retain path-based identity to avoid comparing just one component as though it were the whole game.

Artwork, metadata, and trailers use the existing media queue after the import returns. The library works before these downloads finish. No network connection or FFmpeg installation is required for the import and its launch configuration.

## Emulator profiles in v3.1.1-dev.10

Choose the executable for the collection you are importing. WinXotic identifies supported standalone emulators from the executable name or version metadata and applies the associated file rules and launch arguments. With RetroArch, choose an installed core and platform in the searchable dropdown. Core choices come from installed core DLLs and their local information files. Multiple cores can be retained as separate saved scan profiles for the same directory.

Use one compatible collection per scan. Cemu recognizes supported Wii U disc images and extracted games with an RPX entry under their code folder. RPCS3 recognizes an EBOOT.BIN entry in the USRDIR folder. Xemu, Xenia, Dolphin, PCSX2, Citra, and supported Switch profiles use their own format rules. Updates, firmware, loose assets, and installation packages are outside these launch profiles.

For cores that accept ZIP natively, WinXotic passes the archive through intact. For compatible standalone ROM cores that allow frontend extraction, it checks the ZIP directory for exactly one matching standalone ROM and passes the original archive to RetroArch. WinXotic does not extract archives. Other archive formats require explicit core support. Unreadable or ambiguous archives and disc descriptors with missing tracks need attention before launch. CUE, GDI, CCD and M3U handling keeps compatible sets grouped without rewriting them.

The implementation uses the existing WinXotic library and atomic import batches. It follows the documented approaches of [Playnite emulator profiles](https://api.playnite.link/docs/manual/features/emulationSupport/addingNewEmulators.html), [RetroBat game setup](https://github.com/RetroBat-Official/retrobat-wiki/blob/master/lang/en/get-started/adding-a-game.md), [LaunchBox disc and archive handling](https://feedback.launchbox-app.com/en/help/articles/8991839-compressed-roms-and-disc-images-zip-7z-cuebin-chd-rvz), and [ES-DE system rules](https://gitlab.com/es-de/emulationstation-de/-/blob/master/USERGUIDE.md). The core launcher follows the [Libretro CLI documentation](https://docs.libretro.com/guides/cli-intro/). No upstream source module or emulator binary was incorporated.

## Implementation and verification

- `LibraryImportForm.cs`, `Settings.Cosmic.cs` and `CosmicLibraryForm.cs` connect the same import choice, confirmation and progress flow to both library entry points. `CosmicLibraryForm.Browsing.cs` defers refresh while a child route is active.
- `RomImport.cs`, `LibraryImport.cs` and `RomDuplicates.cs` run discovery and duplicate checks on one serialized worker. Simple ROMs stream as they are found. Profiles with cross-folder descriptors need a path index before grouped items can be committed.
- `GameLibrary.cs` and `AppConfig.cs` persist the catalog, game state and scan configuration in atomic checkpoints. The first checkpoint contains up to 256 candidates and subsequent checkpoints contain up to 1,024.
- `ScreenNavigation.cs` and `ScreenNavigation.Files.cs` keep ROM selection in the active owner and restore focus without spinning a nested message loop. `LibraryMediaQueue.cs` adds imported games in batches.

The Windows verification harness uses disposable ROMs, an isolated configuration and a test emulator executable. It checks individual and bulk imports through 10,000 ROMs, a deeply nested folder, inaccessible folders, invalid and duplicate files, multi-disc groups, missing executables, interrupted imports and failed writes. It also exercises real WinForms route opening and closing, file selection, focus restoration, rapid reentry, embedded fullscreen minimize and restore, and the Windows process launcher. Emulator compatibility, physical controller and touchscreen behavior, external drives or live shares, and physical Alt+Tab still depend on device testing.

## Measured results

The Windows harness ran with disposable 128-byte image fixtures on local storage. These results describe the harness, including the host process, and do not predict throughput for large optical images, removable drives or network shares.

| Fixture workload | dev.7 | dev.8 |
| --- | ---: | ---: |
| 1,000 images, scan and duplicate check | 455 ms | 383 ms |
| 10,000 images, scan and duplicate check | 5,678 ms | 3,414 ms |
| 10,000 images, managed memory sampled at the end of scan and duplicate check | 31.5 MiB | 12.2 MiB |

The original 1,000-game catalog and per-game state persistence benchmark took another 1,768 ms. The new end-to-end run scanned 1,000 files, skipped 100 existing games and committed 900 new games in 485 ms. At 10,000 files it skipped 1,000 existing games and committed 9,000 new ones in 4,200 ms. The WinForms heartbeat recorded 265 ticks and a largest sampled interval of 38 ms during that run. The process working set sampled at completion was 234.3 MiB. The in-screen import route became visible in 111 ms in the same harness. These are separate measurements from the scan-only benchmark.

Verified on the final self-contained Release binaries. Both complete import screens passed through selection, confirmation, saved launch actions and return. The stress run also passed repeat import, durable cancellation and resume, a denied subfolder, a failed atomic write, missing emulator, missing descriptor tracks, numbered discs, and fullscreen minimize/restore. WinXotic launched a disposable emulator substitute with the exact expanded ROM path. Production emulators and handheld input still require testing.

Local harness source is available in navigation-check/RomImportOverhaulSmoke.cs.txt. It uses the WinForms navigation-check project and runs against a copy of the Release binaries in navigation-check/RomOverhaulReleaseTest.

## dev.10 verification on the ROG Ally X

The read-only test against the original D: directories saved 859 entries across 13 collections in a disposable WinXotic configuration. GBA, Nintendo 64, and Nintendo DS yielded 544, 118, and 100 entries using installed RetroArch cores. The Wii U and PS3 folder layouts yielded five and three boot entries. Six Xbox 360 disc launch actions were retained across four game entries. No production emulator was started.

The three unresolved PS1 CUE sheets reference missing tracks. Two have ECM versions of missing tracks present. WinXotic preserved those files and did not substitute compressed tracks into CUE sheets. The selected PS1 core's format definition also excludes CCD.

Synthetic tests verified a corrupt and ambiguous ZIP, uppercase ROM names inside an archive, GDI and CCD track suppression, the searchable core dropdown, controller selection via WinXotic's navigation handler, and parent focus restoration. Physical controller input and real gameplay remain separate checks.

## KytyPS5 in dev.11

The installed KytyPS5 0.3.0 profile uses its documented game argument for standalone ELF files, ZArchive candidates, and unpacked games identified by eboot.bin. The scanner excludes PS3 boot layouts and unrelated BIN files. This does not install packages, convert dump formats, or verify that a particular game will play. No compatible PS5 candidate was found in the read-only D: game inventory, so classification and launch arguments were checked using fixtures and the real installed emulator path without executing it. [KytyPS5 documentation](https://github.com/KytyPS5/KytyPS5#running-games)
