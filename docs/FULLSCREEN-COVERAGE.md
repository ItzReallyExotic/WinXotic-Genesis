# WX-09 library and fullscreen source inventory

Review of tracked source on 2026-12-15. No installed profiles, networks or games were accessed.

| Area | Source and scope |
|---|---|
| Catalog | GameLibrary reads phase4_library_catalog, legacy cosmic_games and phase4_library_state. A matching legacy title can fill a blank display label. The primary path and actions win. |
| Discovery | LibraryImport handles executable folders, Steam manifests, Playnite exports, emulator profiles and ROM scans. RomImport and RomDuplicates support recursive discovery. EpicLibraryDiscovery and RecompiledGameDiscovery provide dedicated paths. |
| Launch | LibraryLauncher supports executable, shortcut, emulator, trusted script and PlayStation actions. Storefront URI handling includes Steam, Epic, GOG and Xbox. URI handling alone does not verify catalog discovery. |
| Enrichment | LibraryMetadata uses Steam and IGDB. CosmicArtwork, YouTubeTrailerSearch, OfflineTrailer and LibraryMediaQueue manage artwork, links, full trailers and micro clips. Live provider access remains unverified. |
| Fullscreen | CosmicLibraryForm and its partials handle Games, Recent, Favorites, Collections, platform, source, installation status, search, sort, carousel and grid navigation. Page size is 24. Routes are mounted through ScreenNavigation. |
| Acceptance | On a disposable installed profile verify initial selected title before intro completion, no duplicate Home action, presentation-ready media start, bare tiles, page 24 to 25 and back, page edges, tab switching and returning to HUD. Repeat at supported display scales. Record launch timings independently. |

## Direct library settings references

Generated from the tracked settings inventory. Repeated names are consolidated. Dynamic references require inspection of their callers. No values are included.

| Reference | Kind | Files |
|---|---|---|
| Dynamic expression | expression | CosmicAppearance.cs, ExoticSaveSync.cs, MediaDependencies.cs |
| AppConfig.AntiCheatMode | symbol | QuickResumeSession.cs |
| ExoticSaveSync.After | symbol | CosmicLibraryForm.cs |
| ExoticSaveSync.Before | symbol | CosmicLibraryForm.cs |
| configKey | symbol | TrailerDownload.cs |
| cosmic_appearance_presets | literal | CosmicAppearance.cs |
| cosmic_cinematic_idle_ms | literal | CosmicLibraryForm.Browsing.cs |
| cosmic_console_intro | literal | CosmicLibraryForm.cs |
| cosmic_console_low_power | literal | CosmicLibraryForm.Playback.cs, CosmicLibraryForm.Session.cs, CosmicLive.cs, LibraryTrailer.cs |
| cosmic_console_reduce_motion | literal | CosmicLibraryForm.Live.cs, CosmicLibraryForm.Session.cs, LibraryTrailer.cs |
| cosmic_diagnostics_verbose | literal | LibraryMediaQueue.cs |
| cosmic_enrichment_backfill_v2 | literal | CosmicLibraryForm.cs |
| cosmic_ffmpeg | literal | LibraryMetadataForm.cs |
| cosmic_games | file constant | GameLibrary.cs |
| cosmic_igdb_first | literal | LibraryMediaQueue.cs, LibraryMetadataForm.cs, LibraryTrailer.Settings.cs |
| cosmic_library_cinematic | literal | CosmicLibraryForm.Browsing.cs, CosmicLibraryForm.cs |
| cosmic_library_resize_covers | literal | CosmicLibraryForm.Browsing.cs |
| cosmic_library_theme | literal | CosmicLibraryForm.Browsing.cs |
| cosmic_live_game_accent | literal | CosmicLibraryForm.Live.cs |
| cosmic_media_auto_install | literal | MediaDependencies.cs |
| cosmic_media_auto_update | literal | MediaDependencies.cs |
| cosmic_media_failures | file constant | LibraryMediaQueue.cs |
| cosmic_media_queue | file constant | LibraryMediaQueue.cs |
| cosmic_media_queue_paused | literal | LibraryMediaQueue.cs |
| cosmic_media_save_battery | literal | LibraryMediaQueue.cs, LibraryTrailer.cs, MediaDependencies.cs |
| cosmic_metadata_auto | literal | CosmicLibraryForm.cs, LibraryMediaQueue.cs, RecompArtwork.cs |
| cosmic_micro_clips | literal | TrailerDownload.cs |
| cosmic_micro_dwell | literal | LibraryTrailer.cs |
| cosmic_micro_height | literal | TrailerDownload.cs |
| cosmic_micro_mute | literal | LibraryTrailer.cs |
| cosmic_micro_seconds | literal | CosmicLibraryForm.Media.cs, TrailerDownload.cs |
| cosmic_rescan_roms | literal | CosmicLibraryForm.cs, LibraryImportForm.cs |
| cosmic_trailer_authorized_first | literal | LibraryMediaQueue.cs, LibraryTrailer.Settings.cs |
| cosmic_trailer_auto_download | literal | CosmicLibraryForm.cs, LibraryMediaQueue.cs |
| cosmic_trailer_delay_ms | literal | LibraryTrailer.cs |
| cosmic_trailer_dim | literal | LibraryTrailer.cs |
| cosmic_trailer_enabled | literal | LibraryTrailer.cs |
| cosmic_trailer_loop | literal | LibraryTrailer.cs |
| cosmic_trailer_mute | literal | LibraryTrailer.Settings.cs, LibraryTrailer.cs |
| cosmic_trailer_panels | literal | CosmicLibraryForm.Trailer.cs |
| cosmic_trailer_presentation | literal | CosmicLibraryForm.Playback.cs, LibraryTrailer.Settings.cs |
| cosmic_trailer_quality | literal | LibraryMetadata.cs, LibraryMetadataForm.cs, LibraryTrailer.Settings.cs, TrailerDownload.cs |
| cosmic_trailer_stop_inactive | literal | CosmicLibraryForm.Playback.cs, CosmicLibraryForm.cs |
| cosmic_trailer_storage | literal | LibraryTrailer.Settings.cs, TrailerDownload.cs |
| cosmic_trailer_storage_mb | literal | TrailerDownload.cs |
| cosmic_trailer_volume | literal | LibraryTrailer.Settings.cs, LibraryTrailer.cs |
| cosmic_youtube_auto_discover | literal | LibraryMediaQueue.cs |
| cosmic_youtube_channels | literal | LibraryTrailer.Settings.cs, YouTubeTrailerSearch.cs |
| cosmic_ytdlp | literal | LibraryMetadataForm.cs |
| exotic_sync_enabled | file constant | ExoticSaveSync.cs |
| exotic_sync_paused | file constant | ExoticSaveSync.cs |
| hashKey | symbol | ExoticSaveSync.cs |
| key | symbol | CosmicLibraryForm.Session.cs, GameLibrary.cs, LibraryTrailer.Settings.cs, MediaDependencies.cs |
| phase4_emulator_scans | file constant | LibraryImport.cs |
| phase4_library_catalog | file constant | GameLibrary.cs |
| phase4_library_state | file constant | GameLibrary.cs |
| phase4_trailer_relocation | file constant | GameLibrary.cs |
| scarlett_quick_resume_on_sleep | file constant | QuickResumeSession.cs |
