# WinXotic Connected Evolution development preview

## Try the local build

Run WinXotic.exe in the extracted development folder or use the wizard to install **WinXotic Preview** alongside the stable release. Before starting the preview, exit the stable tray process. The preview uses the normal WinXotic settings, but does not migrate its scheduled startup task.

- **Settings → App & System → Updates.** Check the official GitHub release, choose stable or preview releases, and optionally stage the proper installer or portable ZIP. The updater verifies the asset URL, size, and GitHub-provided SHA-256. Staging leaves the existing install intact. Installation remains manual until the release has a trusted publisher signature and an unattended rollback flow.
- **Exotic Remote → Connected PCs → Configure host wake.** Detect the MAC while the PC is online or enter it, set the wake timeout and attempts, and enable per-host automatic wake if desired. Wake PC sends a local broadcast and waits for the Sunshine port. The app catalog and stream still use Moonlight authorization.
- **Performance → System → Streaming.** Select a quality preset, client refresh matching, statistics, or a host display request for the next session. Sunshine must be configured on the host to select a previously installed virtual display and restore it. WinXotic does not install or change the host driver.
- **Settings → Save Sync, then a title's Game details → Save Sync.** First set up a dedicated send-and-receive Syncthing folder with a trusted device. Keep your live save file outside that folder. On each device choose the live file, the existing folder ID, and the same unique shared filename. Automatic synchronization runs before or after a tracked fullscreen-library game session. Conflict resolution backs up both versions before applying your selection. A local reconciliation is not confirmation that another device received the file.
- **Settings → Cosmic Live & Appearance → Theme presets → Community themes.** Search the catalog and preview or apply a theme without leaving Appearance. Use Install to My themes to customize it with the existing editor. Close a preview or select Restore previous to recover the prior appearance. The catalog accepts bounded numeric appearance JSON only.
- **Performance → System → Background Activity.** Pause starting downloads, prioritize gameplay, or pause WinXotic save reconciliation. Existing Syncthing jobs remain independent. In-progress artwork and trailer jobs can finish before their queues pause.

## Boundaries for this preview

Automatic installation, multi-file save discovery, metered-network control of Syncthing, and remote TDP and virtual driver management are outside this build. The initial community catalog is bundled locally. The GitHub catalog location is ready for publication with the approved build.
