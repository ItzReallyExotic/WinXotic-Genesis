# WinXotic Genesis 2.1.0-alpha.4

Windows x64 prerelease · 21 December 2026

This build brings the repaired Ally dashboard, Axiom Companion Hub and Atmosphere Hub into one release. It is unsigned. The previous [2.0.0 stable release](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/tag/v2.0.0-stable-20261218) remains available.

## Install or upgrade

1. Download **WinXotic-Genesis-Setup-v2.1.0-alpha.4.exe** or **WinXotic-Genesis-Portable-v2.1.0-alpha.4.zip** and **SHA256SUMS.txt**. Check the file with `Get-FileHash -Algorithm SHA256 <file>` before opening it.
2. Close WinXotic and exit Axiom. Back up the existing install and the user folders `%APPDATA%\GHelper` and `%LOCALAPPDATA%\WinXotic`. Keep these private.
3. Run Setup for a per-user install, or extract the entire portable ZIP into a new folder and run WinXoticGenesis.exe. Launch only one copy. Both builds use per-user data.
4. Open Axiom → Runtime. Automatic mode uses available local models. Select Gemma 4 E4B (about 4.98 GB) or Qwen3 4B (about 2.50 GB) and load the model. Enable downloads for first use if necessary. Chat weights are separate. Network access is required to fetch missing weights. Whisper, wake-word files and Kokoro are included.

## Changes

- Prepare local chat and voice models in standby when resources permit. Start speech at a natural break and synthesize the rest during playback. Apply volume only to the Axiom stream.
- Preserve manually started trailers across focus changes. Keep the same player open when visiting Atmosphere. Retry a stalled decoder once while respecting user pause and stop.
- Route controller input through the focused dashboard. Add isolated controller, playback, voice and memory regression checks.

## Validation and open issues

The automated Ally X run completed ten generated replies alongside simultaneous trailers, all 13 preset previews and 39 controller steps. Median submission to silent playback was 4.29 seconds after preparation. Early cold requests can still take about 15 seconds. Frame pacing remains uneven under heavy load. The last clause-splitting and decoder changes passed targeted tests separately. The full installer, second-device migration, extended battery operation and all physical controls have not been certified.

For rollback, close both processes, restore your previous installation or reinstall the stable build and restore the matching private backup if necessary. Keep a copy of newer memories before reverting. See the validation report and third-party notices for coverage and component terms.

## Package checks

All 763 portable files matched the native payload by SHA-256. The installer and ZIP are unsigned. The release installer has not been tested on a clean device. See [component notices](app/Intelligence/Assets/THIRD_PARTY_NOTICES.md), including the wake-word model personal-use limitation.

    5abc195e1491bfe0af86c5eb5cc7f1252559043a4453501a4bd7baa2230472f9  WinXotic-Genesis-Portable-v2.1.0-alpha.4.zip
    a556b94ec79b81519daada6d7d3fad10fd865e7d3cce5d016ca5c982b82ca6fc  WinXotic-Genesis-Setup-v2.1.0-alpha.4.exe
