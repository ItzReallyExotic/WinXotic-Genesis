# Exotic PlayStation Phase 2 development preview

## Native WinXotic controls

- **Exotic PlayStation → PlayStation Remote Play → Stream settings in WinXotic** edits the active or selected Chiaki-ng v1.10.1 profile. Choose PS5 or PS4 and LAN or remote scope before setting resolution, 30/60 FPS, bitrate, codec, and a preset. Renderer, decoder request, VSync, frame mixer, direct frame mapping, zero-copy request, volume, audio buffer, start-muted, and rumble are also available. Renderer, decoding, audio and controller options apply to the selected Chiaki-ng profile across connection scopes. Save while Chiaki-ng is closed. WinXotic reads and writes only allowlisted nonsecret QSettings fields, and the upstream client chooses actual capabilities.
- **Exotic PlayStation → Add registered console to library** checks the nickname against the selected upstream profile. A console is a launchable entry with standard artwork, favorites, collections and recent-launch history. Its library record stores the host address, nickname, profile and presentation locally. It has no PSN credentials or game catalog.
- **Performance → System → PlayStation Streaming** shows contextual CPU Boost and Fans + Power controls, access to the next-session settings, and disconnect. A session opened from Quick Connect also supports managed reconnect. Close Chiaki-ng before saving a new profile.
- **Exotic PlayStation → Auto PlayStation Performance** can apply a preconfigured WinXotic profile for a stream and return to the prior profile afterward if the stream still owns the selected mode. The existing Fans + Power interface owns TDP values. An optional internal 60 Hz setting uses the existing temporary display mode path. No default 8 W limit, driver flag, or AFMF/RSR/Lossless Scaling state is forced.
- **Check official backend updates** queries the upstream release list on demand. Setup still provisions the verified, pinned v1.10.1 package. A newly published backend is reported and requires a verified integration update before WinXotic can provision it.

## Upstream boundary

The official Windows x64 binary exposes `list` and `stream`, but its MSYS2 build disables the optional CLI discovery and wake commands. Chiaki-ng's GUI still handles network discovery, wake, rest-mode actions, registration, PSN, input and live metrics. No PINs, registration keys or PSN tokens pass through WinXotic. The official engine remains a separate process with no bundled driver or permanent service.

The upstream source exposes real counters through `StreamSession::GetMeasuredBitrate`, `StreamSession::GetAveragePacketLoss`, and `QmlMainWindow::droppedFrames`. `QmlBackend::wakeUpHost`, `stopSession(bool)`, `sessionGoHome`, and `sessionChanged` are candidate bridge entry points. A minimal fork should use a bounded, private channel tied to the launched process, keep credentials inside Chiaki-ng, and report only counters actually exposed by the backend. The stock CLI does not provide those counters or actions. This preview has no modified upstream binary or live IPC bridge. An upstream fork requires the pinned MSYS2 Qt/FFmpeg/libplacebo/SDL dependencies and a reproducible Windows build before shipping. The official backend and any fork are subject to Chiaki-ng's AGPL-3.0 terms and dependency notices.

## Test status

The local regression checks exercised the settings round trip in an isolated registry key, separate LAN and remote scopes, PS4 preset restrictions, preservation of a registration sentinel, an actual GitHub stable release check, and credential-free library launch construction. The prior backend installation, existing registration list, Cosmic theme restore, updater, Wake-on-LAN packet, and save conflict recovery checks also passed. A physical PS4 or PS5 session is still required to verify wake, connection, HDR, actual decoder choice and latency, controller/microphone, and safe power restoration. A 1080p60 HEVC 15 Mbps profile with automatic decoding is an initial test setting for a compatible PS5, with 720p60 as a lower-cost fallback.

- [Pinned upstream source and license](https://github.com/chiaki-ng/chiaki-ng/tree/v1.10.1)
- [Official release](https://github.com/chiaki-ng/chiaki-ng/releases/tag/v1.10.1)
- [Chiaki-ng configuration](https://chiaki-ng.github.io/chiaki-ng/setup/configuration/)
