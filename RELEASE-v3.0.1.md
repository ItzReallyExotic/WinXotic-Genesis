# WinXotic v3.0.1

This Windows x64 update focuses on the Home game shelf, controller navigation, and ROM importing. Exotic Remote, Cosmic appearance settings, and the Performance HUD from v3.0.0 remain available.

## Home & Game Library

- **Recently played** uses a full-width, three-column cover shelf below the existing Home controls. More rows load as you scroll, with the scrollbar hidden.
- Games are ordered by actual WinXotic launches and installed Steam play history. Browsing or importing does not count as playing. Standalone executables and ROMs appear after being launched through WinXotic.
- Clicking a cover or name starts the saved launch action. Games with multiple actions can still prompt for a choice. Steam entries outside the library launch through Steam.
- The shelf uses cached cover art and looks up available matches when automatic metadata is enabled. Right-click a library entry to choose or import a cover.
- Down stays inside the shelf, loading more games when needed. The last row retains focus instead of jumping to the sidebar. Holding Down on the controller repeats the move.

## Fullscreen library and ROMs

- Mouse-wheel and focus scrolling ease into place in the fullscreen carousel and grid. Reduced Motion keeps position changes immediate.
- **Add ROM** is available on Home, beside **Add game** in the fullscreen library, and under Bulk Import.
- Single-ROM import requires a ROM file and emulator executable. WinXotic supplies defaults and uses a supported emulator profile when available. Folder scanning and advanced emulator profiles remain available.

## Installation and verification

Run the **Windows x64 Setup** wizard to install or upgrade WinXotic. A portable ZIP, corresponding source archive, and SHA-256 checksums are included. The app and installer report version 3.0.1.

The release checks exercised horizontal and grid scrolling, two-path ROM import with an unrecognized emulator, non-Steam cover rendering and one-click launching, and repeated Down input through multiple rows. Physical controller input and individual emulator compatibility still require hardware or game-specific testing.

See [v3.0.0](https://github.com/ItzReallyExotic/WinXotic-Release/releases/tag/v3.0.0) for Exotic Remote, Cosmic customization, the fullscreen library and media system, and the original live streaming measurements.
