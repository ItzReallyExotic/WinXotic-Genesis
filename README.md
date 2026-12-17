<p align="center">
  <img src="docs/winxotic-banner.jpg" width="1280" alt="WinXotic Genesis banner">
</p>

# WinXotic Genesis

**Version 1.0.0** · Windows handheld gaming shell for ASUS ROG Ally and compatible x64 Windows devices.

WinXotic Genesis combines the proven WinXotic RC6 backend with the fullscreen Genesis interface. It is an independent product built on the GPL-3.0 WinXotic/G-Helper foundation. Existing `%APPDATA%\GHelper` settings and `%LOCALAPPDATA%\WinXotic` data remain compatible.

## Download and install

Latest release: **https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/latest**

- `WinXotic-Genesis-Setup-v1.0.0.exe` — per-user Windows x64 installer wizard (recommended).
- `WinXotic-Genesis-Portable-v1.0.0.zip` — portable x64 package. Extract it anywhere and run `WinXoticGenesis.exe`.
- `SHA256SUMS.txt` — SHA-256 hashes for both packages.

The installer and binaries are **unsigned**. Windows SmartScreen can show a warning; verify the SHA-256 checksum before you run a package. No paid signing service is used.

### Supported devices and operating systems

- Windows 10 version 2004 (build 19041) or later, Windows 11, x64.
- ASUS ROG Ally X / ROG Ally (hardware features use the ASUS driver and ACPI interface).
- Other x64 Windows handhelds and desktops can use the library, launcher, trailers and fullscreen interface; hardware controls that depend on ASUS services are unavailable there.

### First launch

1. Run the installer and select an install folder (default `%LOCALAPPDATA%\Programs\WinXotic Genesis`).
2. Keep **Start WinXotic Genesis when I sign in** enabled. It registers one per-user scheduled task so controller hotkeys and gamepad-to-mouse work at sign-in without a terminal window.
3. Optional: enable the desktop shortcut and the Exotic PlayStation component.
4. Finish the wizard and leave **Launch WinXotic Genesis** selected.
5. If a previous WinXotic installation exists, the installer backs up `config.json` to `%APPDATA%\GHelper\config.pre-genesis-<timestamp>.json`, installs Genesis in its own folder, and removes the previous WinXotic program installation without touching user settings or media data.

## What is included

### Fullscreen Home and feature pages

The fullscreen Home interface uses the cyan/purple Genesis design. The independent sidebar opens native fullscreen feature pages: performance, GPU, display, audio, input, scaling, streaming, library maintenance and system pages. Each page uses the existing backend services. **Return to HUD** restores the independent side HUD. The legacy side HUD is never embedded or reparented inside fullscreen pages.

### Side HUD

The side HUD remains available on request from the tray icon, hotkey or **Return to HUD**. It shows battery, APU power, fan, temperature and TDP readings with the fullscreen telemetry bar.

### Game library and launcher

Scan Steam, Epic, GOG, Xbox/Game Pass, emulators, ROM folders and custom shortcuts. Games launch with per-game arguments, working directories, environment variables and optional Lossless Scaling. Library import, artwork lookup, metadata editing, save backups and Exotic save sync are preserved from RC6.

### Simultaneous live game-cover trailers

Visible game covers in the fullscreen shelf play muted preview trailers at the same time. The selected game plays its main trailer with audio. Offscreen players suspend, and artwork is the fallback when a trailer is missing. Existing yt-dlp and FFmpeg/FFprobe discovery, update and trailer cache behavior is unchanged.

### Controller, touch and carousel

The carousel supports touch drag, mouse wheel, keyboard, D-pad/stick and controller A/B/X/Y. Focus moves through explicit regions (sidebar, profiles, tabs, hardware tiles, shelf and footer) and returns to the previous focus when a page closes. The left rear paddle plus right-stick-click gamepad-to-mouse toggle and existing hotkeys are preserved.

### Hardware telemetry and performance controls

WinXotic Genesis uses the existing ASUS/G-Helper hardware backend for performance modes, fan curves, GPU mode, display refresh, brightness, charge limit and battery care. TDP telemetry uses a single shared source for the fullscreen bar and side HUD:

- A hardware-verified wattage is shown as `8W` when the backend readback is available.
- When readback is not available, the configured active limit is shown as `8W target`; battery or APU power is never substituted for TDP.
- Values refresh on startup, profile changes, TDP slider changes, Dynamic TDP, charging state changes and interface switches.

### Gamepad-to-mouse

Controller input and the gamepad-to-mouse switch initialize before library indexing, trailer preparation and heavyweight interface work. The startup task uses the normal interactive user token with no process-priority escalation and no console window.

### Lossless Scaling, streaming and remote play

Lossless Scaling integration and WinXotic process exclusions are preserved. Exotic PlayStation (Chiaki-ng), remote-play helpers and streaming sessions use the existing RC6 integrations.

### Configuration and user data

- Settings and profiles: `%APPDATA%\GHelper\config.json` (shared with G-Helper).
- Local app data, artwork, trailer cache, tools and backups: `%LOCALAPPDATA%\WinXotic`.
- Do not rename these folders if you want to keep compatibility with existing WinXotic data.

### Startup behavior

The installer registers one scheduled task (`GHelper_<SID>`) that runs `WinXoticGenesis.exe startup` at sign-in and console connect. It starts without a PowerShell or terminal window. The app prioritizes input hotkeys, controller/gamepad-to-mouse bindings and hardware controls before fullscreen Home/library/trailer work. Sleep/resume handling is inherited from RC6.

### Sign-in, updates and uninstall

- **Startup toggle:** Settings and fullscreen System pages can enable or remove the startup task.
- **Repair/upgrade:** Run the same or a newer `WinXotic-Genesis-Setup-v<version>.exe`; files are replaced in place and settings/data remain.
- **Update checks:** Settings checks the `ItzReallyExotic/WinXotic-Genesis` release channel. Installer updates require a trusted publisher signature; unsigned portable packages are checksum-verified and staged for manual use.
- **Uninstall:** Windows Settings → Apps → WinXotic Genesis, or Start Menu → Uninstall WinXotic Genesis. The uninstaller removes the startup task and program files. User settings and `%LOCALAPPDATA%\WinXotic` data are kept.

## Screenshots

![Synthetic fullscreen Home render](docs/screenshots/console-home-synthetic-1672.png)

*Synthetic fullscreen Home render at 1672×941 (UI regression capture).*

![Side HUD on ROG Ally X](docs/screenshots/screen-5w.png)

*Side HUD telemetry capture from the Ally X baseline.*

## Troubleshooting

- **SmartScreen warning:** the packages are unsigned. Check `Get-FileHash .\WinXotic-Genesis-Setup-v1.0.0.exe -Algorithm SHA256` against `SHA256SUMS.txt`.
- **Controller-to-mouse does not work after sign-in:** confirm the task `GHelper_<SID>` is enabled in Task Scheduler and points to `%LOCALAPPDATA%\Programs\WinXotic Genesis\WinXoticGenesis.exe startup`. Re-enable startup in System settings to repair it.
- **No startup task was created during silent install:** pass `/TASKS="startup"` to the installer. The wizard selects it by default.
- **Trailers do not play:** open Trailer settings and let WinXotic Genesis install or update yt-dlp and FFmpeg/FFprobe, or add `ffmpeg.exe` to `PATH`.
- **Old WinXotic appears in Start Menu:** the installer removes the previous WinXotic installation through its uninstaller. If an old shortcut remains, run the old uninstaller or delete the stale shortcut manually.
- **TDP shows a target instead of a verified limit:** the hardware readback is unavailable on that device or driver. The configured target is still the active limit applied by the backend.
- **Settings look reset after reinstalling:** settings live in `%APPDATA%\GHelper`, not in the install folder. Restore `config.pre-genesis-*.json` over `config.json` if needed.

## Known limitations (v1.0.0)

- The packages are unsigned.
- Hardware telemetry, TDP readback, controller, touch, trailer audio, sleep/resume and game launch behavior were compiled and automatically tested in part, but final physical validation on a ROG Ally X after a real reboot is still required. See the release notes.
- Direct ACPI TDP readback can return zero on some ROG Ally X firmware/BIOS versions; the UI then reports the configured target as `target` instead of inventing a hardware value.
- The fullscreen library and trailer UI are Windows desktop/WPF; HDR and per-monitor scaling behavior follows the existing RC6 implementation.
- Some legacy WinXotic/G-Helper strings and internal identifiers remain for traceability and configuration compatibility.

## Build from source

Requirements: Windows 10/11 x64, .NET 10 SDK, Inno Setup 6, and optionally Visual Studio C++ build tools with the AMD ADLX SDK to rebuild the native bridge.

```powershell
# managed build and regression checks
dotnet build app/GHelper.csproj -c Release -p:Platform=x64
powershell -ExecutionPolicy Bypass -File scripts\Test-ManagedRegression.ps1
powershell -ExecutionPolicy Bypass -File scripts\Test-ManagedRegression.ps1 -Full

# publish a self-contained payload
dotnet publish app/GHelper.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 --output ..\WinXotic-Genesis-Payload
# copy ExoticAdlxBridge.dll from a built native bridge or the approved RC6 payload
# build installer and portable package
powershell -ExecutionPolicy Bypass -File scripts\Package-WinXotic.ps1 -Payload ..\WinXotic-Genesis-Payload -Output ..\WinXotic-Genesis-Release -InnoCompiler "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
```

See `BUILD.md`, `TESTING.md`, `ARCHITECTURE.md` and `scripts/` for details.

## Dependencies and acknowledgments

WinXotic Genesis is based on [G-Helper](https://github.com/seerge/g-helper) by Serge and contributors and on the WinXotic RC6 codebase. It uses .NET 10, WPF/WinForms, Microsoft.Win32.TaskScheduler, HidSharp, NAudio, FftSharp, NvAPIWrapper, and external tools yt-dlp and FFmpeg/FFprobe at runtime. The optional Exotic PlayStation component uses Chiaki-ng. See `NOTICE.md`, `DEPENDENCIES.md` and `upstream-components.json` for third-party notices and sources.

## License

GNU General Public License v3.0. See [LICENSE](LICENSE). WinXotic Genesis is distributed under the existing GPL-3.0 license of the WinXotic codebase; third-party components keep their own licenses.
