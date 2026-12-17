# WinXotic v3.0.0

WinXotic 3 adds **Exotic Remote**, a controller-friendly way to start a PC stream from the handheld HUD. It also brings together the Cosmic appearance, fullscreen library, media, and navigation improvements made since the v2 releases.

## Exotic Remote

- **Connected PCs and pairing.** Detect installed or configured Moonlight clients, import remembered hosts without copying pairing keys, discover compatible PCs on the local network, or enter a hostname, LAN address, or private VPN address. New pairing still requires Sunshine authorization.
- **Remote games and desktop.** Browse the applications published by an authorized Sunshine host, start the selected application, and disconnect while leaving the remote app running. WinXotic keeps the catalog and selection.
- **Live HUD backdrop.** Start with live HUD preview to see the ongoing stream behind the catalog entries. The video, text, and selection highlight are rendered together. The preview fits the source aspect ratio and omits the Moonlight statistics overlay. Use regular streaming to play with Moonlight input.
- **Editable quality presets.** Battery, Balanced, Performance, Maximum Quality, and Remote Internet all start at 1080p with requests spanning 60–120 FPS and 15–70 Mbps. Codec and hardware-decoder requests, frame pacing, presentation, stereo or surround, controller, mouse, and touchscreen settings are available. Settings persist locally.
- **Diagnostics and display.** Evaluate actual backend FPS, latency, decode time, and drops after a session when Moonlight reports them. Optional internal-panel refresh matching uses a supported Windows mode and restores the previous mode when the stream exits. Measured stats are distinct from requested quality.
- **Setup.** Reuse existing installations or explicitly approve supported upstream packages. Moonlight renders and handles input, while Sunshine serves the stream. This release does not include a host companion, Wake-on-LAN, remote power management, virtual display management, or automatic TDP switching.

## Fullscreen library and media

- Browse Steam games, Windows executables, and emulated titles in the controller-friendly library. Use search, filters, Favorites, Recent Games, Collections, and Game Details.
- Keep full-height cover artwork in standalone tiles with optional resizing. The compact metadata and action area is anchored at the bottom and includes game details and trailer controls.
- Use individual and bulk imports, supported emulator detection and profiles, custom launch actions, and local media imports. Artwork, metadata, and available trailers can be retrieved and cached in the background. Trailer controls include autoplay, looping, volume, and fallback artwork.
- Controller Back returns to the preceding screen, including from nested tools and details. In-screen navigation keeps supported flows within the HUD or fullscreen interface.

## Cosmic appearance and handheld controls

- **Cosmic Live** renders animated particles and ribbons. Appearance settings include colors, motion, transparency, reduced motion, and built-in or custom presets with JSON import and export.
- **Cosmic Depth** gives headings, tiles, and controls a consistent dimensional style. WinXotic now displays its own build version in the app.
- **Performance HUD** retains supported display resolution and refresh rate, brightness and color, battery and charge limit, controller controls, Fans + Power, CPU Boost, Extra, low-wattage TDP, AFMF, RSR, RIS, and Lossless Scaling. Supported options depend on the device and driver.

## Installation and verification

Run the Windows x64 setup wizard for a Start menu shortcut and an entry in Windows Installed Apps. A portable ZIP is available as well. The download includes the .NET runtime and the AMD bridge. To start quietly at Windows sign-in, enable background startup in WinXotic. Open the HUD through its tray icon or the default Ctrl+Shift+F12 shortcut.

Verified on a ROG Ally X with an existing paired Sunshine PC. The authenticated catalog returned Desktop and Steam Big Picture. A real Desktop stream used HEVC Main and D3D11 hardware decoding. A 120 FPS, 45 Mbps request on a mostly idle source and 60 Hz client panel produced 32.14 rendered FPS, 4 ms average RTT, 2.05 ms average decode latency, and 0.00% network frame drops. The final build was also visually checked for live backdrop rendering, catalog selection, and disconnect. These results do not establish 120 FPS gameplay, an 8 W operating point, host encoder choice, or physical controller and audio sync performance.

WinXotic incorporates G-Helper and is distributed under GPL-3.0. The corresponding source archive is provided with the public release. Moonlight and Sunshine are separate projects.

