<p align="center">

  <img src="docs/winxotic-banner.jpg" width="1280" alt="WinXotic Genesis banner">
</p>

# WinXotic Genesis

Windows x64 gaming shell for ASUS ROG Ally and Ally X. This release includes local Axiom voice and chat, customizable atmosphere effects, simultaneous trailers and controller navigation.

## Download WinXotic Genesis 2.1.6

**[2.1.6 · Pulse](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/tag/v2.1.6)** · 29 December 2026 · Unsigned

[Installer](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/download/v2.1.6/WinXotic-Genesis-Setup-v2.1.6.exe) · [Portable ZIP](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/download/v2.1.6/WinXotic-Genesis-Portable-v2.1.6.zip) · [Checksums](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/download/v2.1.6/SHA256SUMS.txt) · [Previous stable release](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/tag/v2.0.0-stable-20261218)

[Release notes](RELEASE-v2.1.6.md) · [Validation](docs/PULSE-VALIDATION.md) · [Tracker](TRACKER.md) · [Handoff](HANDOFF.md) · [Changelog](CHANGELOG.md)

Back up your user folders before upgrading. Select a local chat model in Axiom → Runtime. Missing chat weights require an initial download. Cold replies and frame pacing under load remain open issues. See the release notes for installation and rollback.


## Automatic recovery

A separate helper waits for the tray process to exit. After an abnormal exit it can restart WinXotic in the background twice, with the retry count reset after two minutes of stable operation. Normal exits, detected Windows shutdown and installer maintenance suppress recovery. A forced process termination can trigger recovery. Use Quit for intentional exits. The helper cannot recover a frozen process or a failure that also kills the helper. Set `tray_crash_recovery` to 0 in config.json before launch to disable it.

## Pulse

Open **Performance → Silent · Balanced · Turbo · Pulse** on an Ally. Pulse remembers a game's working minimum after a lower setting causes a frame dip. It stores the minimum locally per executable, power source, FPS setting and refresh rate. This floor also applies to the optional battery budget. Use **Pulse settings → Reset game minimum** to relearn it. With no saved minimum Pulse starts at 13 W and tests 1 W changes against FPS and available frame timing. Auto follows the frame limit or learns a target from five readings. Without FPS it can save power at idle and recover to 13 W under load. Its standard range is 8–25 W on battery or 8–30 W on AC. Pulse settings offer an optional 12–35 W total-device battery target, disabled by default. Choose a fixed profile to leave Pulse. TDP is the requested limit, APU is measured chip power and Device includes the rest of the handheld.

Silent, Balanced and Turbo keep the selected APU limits throughout gameplay. Only Pulse adjusts power automatically. Actual chip use can fall below the limit and total device draw can exceed it.

**Background Activity → Gaming priority** defers WinXotic downloads and pauses Axiom standby when Suspend AI while gaming is enabled. Tracked games, supported fullscreen games and recognized game executables can trigger it. Select optional apps individually to request a normal close at game start. Apps may stay in the tray. Closing a communications app can interrupt calls.

The Side Hub takes foreground focus and requests Windows GameInput exclusivity. Some games can still read other input paths in the background. Pause gameplay before opening the menu if that happens. Recently Played keeps all visible trailers playing on battery and AC. Only the hovered or controller-selected game can play audio.

## Side Hub sizing and trailer focus

Side Hub icons fit the rail. Use Previous and Next for additional games or controls. Focusing a Recently Played game starts its full trailer when available.

## Ally X update · 21 December 2026

Home keeps simultaneous trailers and transparent Atmosphere effects. Recomp auto-import can fill missing covers and trailers for installed games. The Ally X TDP target follows the active power profile when hardware readings are unavailable. [Rendering investigation and test limits](docs/ALLY-RENDER-AUDIT.md)

## Weather location

In Atmosphere Hub, enter a city and press Enter or choose Look up city. Apply atmosphere enables the live scene. The saved city remains available when another preset is selected.

## What changed

- Open Settings → Drivers & Firmware for automatic checks. Green indicates current, blue pending, red a confirmed newer version and gray an uncertain comparison. Supported ASUS packages download in the hub. Run setup opens the verified vendor installer.
- The main Ally slider stores the chosen target per profile. Boost limits follow that target on fixed profiles. Restore stock power clears the override without resetting fan curves.
- The resolution selector saves automatically after Windows mode and layout checks. Removed duplicate Peripherals and GPU Mode cards.

- **Axiom** prepares local chat and speech in standby when memory and battery allow. It can speak the opening sentence while preparing the rest. The Companion Hub groups controls under Personality, General, Voice, Memory and Runtime.
- **Genesis** restores manually started trailers when focus returns and respects explicit pause and stop. The Atmosphere Hub now keeps the dashboard as its owner.
- **Controller navigation** follows the focused dashboard and recognizes keyboard focus inside its WPF controls.

## First launch

1. Close WinXotic and exit Axiom. Keep private backups of `%APPDATA%\GHelper` and `%LOCALAPPDATA%\WinXotic`. Verify the download against SHA256SUMS.txt.
2. Run Setup or extract the full portable ZIP into a new directory. Use one copy at a time. Both variants use local per-user data.
3. Open Axiom → Runtime. Chat weights require an initial download unless already present. Choose Gemma 4 E4B (about 4.98 GB) or Qwen3 4B (about 2.50 GB). Automatic mode considers available local weights, memory and battery. Kokoro, Whisper and keyword files are included.

See the [release notes](RELEASE-v2.1.6.md) for upgrade and rollback instructions.

## Validation on Ally X

The repaired build ran from the existing installation with both startup tasks and local Vulkan inference. All 763 payload files matched. Automated tests covered 39 controller steps, 13 atmosphere previews, ten spoken replies during trailer playback and 240 managed regression checks. No user profiles or recordings are included.

During the combined test, median text submission to playback was 4.29 seconds after preparation. A cold request can still take about 15 seconds. Frame pacing under load and clean-device installation remain open. See [test methods and limitations](docs/AXIOM-ISOLATED-REGRESSION.md).

## Project references

[Build instructions](BUILD.md) · [Architecture](ARCHITECTURE.md) · [Security](SECURITY.md) · [Testing](TESTING.md) · [Component notices](app/Intelligence/Assets/THIRD_PARTY_NOTICES.md) · [Earlier feature notes and screenshots](README-HISTORY.md)


## Dependencies and acknowledgments

WinXotic Genesis is based on [G-Helper](https://github.com/seerge/g-helper) by Serge and contributors and on the WinXotic RC6 codebase. It uses .NET 10, WPF/WinForms, Microsoft.Win32.TaskScheduler, HidSharp, NAudio, FftSharp, NvAPIWrapper, and external tools yt-dlp, FFmpeg/FFprobe and Deno at runtime. Playnite's LiteDB assembly is loaded only at runtime from an installed Playnite copy to read its library database; it is not redistributed. The optional Exotic PlayStation component uses Chiaki-ng. See `NOTICE.md`, `DEPENDENCIES.md` and `upstream-components.json` for third-party notices and sources.

## License

GNU General Public License v3.0. See [LICENSE](LICENSE). WinXotic Genesis is distributed under the existing GPL-3.0 license of the WinXotic codebase; third-party components keep their own licenses.
