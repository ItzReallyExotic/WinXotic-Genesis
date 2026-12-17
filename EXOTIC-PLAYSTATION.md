# Exotic PlayStation development preview

Exotic PlayStation is an unofficial PlayStation Remote Play integration. Sony does not endorse it.

## Setup

1. Open **Exotic PlayStation → PlayStation Remote Play** in the WinXotic sidebar.
2. Choose an existing compatible Windows Chiaki-ng executable, or approve the optional download of **Chiaki-ng 1.10.1 Windows x64 MSYS2 portable**. WinXotic checks the official download origin, length, and pinned SHA-256 before extracting it to a versioned user-data folder.
3. Choose **Discover, wake, or register in Chiaki-ng** for interactive LAN discovery, wake, console PIN registration, or PSN authorization. The official Windows GUI manages authorization and credentials. WinXotic does not request or store a PIN or key.
4. For direct LAN streaming, choose **Refresh registered consoles**, select the nickname, supply the console IP address or hostname, and choose **Quick Connect**. An optional Chiaki-ng configuration profile and presentation override can be supplied. The nickname, address, profile, and presentation are remembered.

The PlayStation client renders in its own process. WinXotic hides its HUD at launch, tracks the process, and brings the HUD back when the client exits. A managed Quick Connect session exposes **Performance → System → PlayStation Streaming** for disconnect. Optional client-only 60 Hz applies to a supported internal panel and restores the original mode if it is still the mode WinXotic set.

## Settings and limitations

The official Windows 1.10.1 binary exposes the stream and registration-list CLI commands. Its interactive GUI provides discovery, wake, PSN, hardware decoder and renderer selection, libplacebo settings, display modes, audio and microphone, input mapping, gamepad and DualSense features, statistics, and rest-mode behavior. Availability depends on the console, drivers, and controller. WinXotic does not rewrite Chiaki-ng’s saved settings or copy authorization secrets out of its profile.

For initial testing on Ally X, try 1080p at 60 FPS on a compatible PS5, with a 15 Mbps starting bitrate, automatic hardware decoding, and the upstream renderer default. Start at 720p60 if frames or network stability suffer. No stable 8 W, HEVC, HDR, or frame-latency measurement is claimed for this device. This development build does not implement background backend updates, direct game catalog access, console library entries, automatic TDP changes, or native HUD controls for PS, microphone, or backend telemetry.

## Upstream

- [Official v1.10.1 release](https://github.com/chiaki-ng/chiaki-ng/releases/tag/v1.10.1)
- [Matching source and license notices](https://github.com/chiaki-ng/chiaki-ng/tree/v1.10.1)
- [Upstream installation and settings documentation](https://chiaki-ng.github.io/chiaki-ng/)

Exotic PlayStation is included in standard WinXotic builds. Windows Setup offers verified Chiaki-ng provisioning by default and reuses compatible existing installs. It retrieves the unmodified backend from upstream when needed. Portable users can provision from the sidebar. Distributed packages contain no console names, device registrations, PINs, account credentials, or saved user settings.
