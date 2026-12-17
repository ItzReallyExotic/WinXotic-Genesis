# WinXotic Genesis — Install, repair, update and rollback

## Packages

- `WinXotic-Genesis-Setup-v1.0.1.exe` — per-user Windows x64 installer wizard (recommended).
- `WinXotic-Genesis-Portable-v1.0.1.zip` — portable x64 package; extract anywhere and run `WinXoticGenesis.exe`.
- `SHA256SUMS.txt` — SHA-256 checksums for the above.

Packages are unsigned. Check the SHA-256 before running a package:

```powershell
Get-FileHash .\WinXotic-Genesis-Setup-v1.0.1.exe -Algorithm SHA256
Get-Content .\SHA256SUMS.txt
```

## Before installing or upgrading

1. Close any running WinXotic or WinXotic Genesis instance (tray icon → Exit, or stop `WinXoticGenesis.exe` / `WinXotic.exe`).
2. Optional manual backup:
   - `%LOCALAPPDATA%\Programs\WinXotic` (old program folder, if present)
   - `%APPDATA%\GHelper` (settings and profiles)
   - `%LOCALAPPDATA%\WinXotic` (artwork, trailer cache and local app data)
3. Keep backups outside the install folder.

## Install

1. Run `WinXotic-Genesis-Setup-v1.0.1.exe`.
2. Select the install folder (default `%LOCALAPPDATA%\Programs\WinXotic Genesis`).
3. Keep **Start WinXotic Genesis when I sign in** selected for controller hotkeys and gamepad-to-mouse at sign-in.
4. Optionally select the desktop shortcut and Exotic PlayStation component.
5. Finish; leave **Launch WinXotic Genesis** selected to start the app.

The wizard uses ProductId `WinXotic.Genesis` and installs per-user without requiring administrator rights. Before installing, it copies `%APPDATA%\GHelper\config.json` to `config.pre-genesis-<timestamp>.json` when present. If a previous WinXotic installation is detected (`WinXotic.Desktop_is1` / `WinXotic.Desktop.Preview_is1` or legacy uninstall entries), the new version is installed first and then the old program uninstaller runs silently; settings and `%LOCALAPPDATA%\WinXotic` data are not deleted.

After install, the wizard registers the scheduled task `GHelper_<SID>` running `WinXoticGenesis.exe startup`, unless the startup task was cleared, in which case it removes the old startup task.

## Silent install (automation)

```powershell
Start-Process -FilePath .\WinXotic-Genesis-Setup-v1.0.1.exe -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/TASKS="startup,desktopicon"' -Wait
```

To skip startup registration, omit `startup` from `/TASKS`; the installer then removes the previous task. To choose a directory, add `/DIR="D:\Apps\WinXotic Genesis"`.

## Repair and upgrade

Run the same installer for repair or a newer `WinXotic-Genesis-Setup-v<version>.exe` for upgrade. Program files are replaced in place; `%APPDATA%\GHelper` and `%LOCALAPPDATA%\WinXotic` are preserved. The installer creates a new timestamped `config.pre-genesis-*.json` backup.

## Uninstall

Use Windows Settings → Apps → WinXotic Genesis, Start Menu → Uninstall WinXotic Genesis, or run `unins000.exe` from the install folder. The uninstaller runs `WinXoticGenesis.exe remove-startup` to delete the startup task, removes shortcuts and program files, and leaves `%APPDATA%\GHelper` and `%LOCALAPPDATA%\WinXotic` in place.

## Rollback

### From WinXotic Genesis back to RC6

1. Close WinXotic Genesis.
2. Uninstall WinXotic Genesis (this removes the startup task and program folder; user data stays).
3. Restore the backed-up RC6 program folder to `%LOCALAPPDATA%\Programs\WinXotic`, or run the RC6 installer (`WinXotic-Unified-Setup-x64.exe` / the original RC6 setup).
4. If the backup contains `%APPDATA%\GHelper`, restore `config.json` only if settings were changed unexpectedly. Data in `%LOCALAPPDATA%\WinXotic` was never moved.
5. Start RC6 from its folder/Start Menu and confirm the version. If the old startup task is missing, enable startup in RC6 settings or run the old startup helper.

On the build machine used for this release, the verified RC6 backup is kept outside active install locations as:

- `Unified-Genesis-Rollback-RC6\WinXotic-RC6-Install` (old RC6 program folder)
- `Unified-Genesis-Rollback-RC6\GHelper-Config-RC6` (pre-upgrade `%APPDATA%\GHelper`)
- `Unified-Genesis-Rollback-RC6\WinXotic-Unified-Setup-x64.exe` (RC6 installer)

### From a newer WinXotic Genesis version

Install the older `WinXotic-Genesis-Setup-v<older>.exe` over the newer one; user data stays compatible. The v1.0.0 portable ZIP can also be extracted and run directly.

## Known limitations

- Unsigned packages.
- Physical Ally X validation after a real reboot, interactive touch/controller/trailer checks and measured transition frame rates are pending; see `RELEASE_NOTES.md`.
