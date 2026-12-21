# WinXotic Genesis 2.1.0-alpha.5

Windows x64 · Unsigned prerelease · Supersedes Alpha 4

## Changes

- Open Settings → Drivers & Firmware for automatic checks. Green indicates current, blue pending, red a confirmed newer version and gray an uncertain comparison. Supported ASUS packages download in the hub. Run setup opens the verified vendor installer.
- Ally power sliders apply and remember limits per profile. Restore stock power clears the override without resetting fan curves.
- The resolution selector saves automatically after Windows mode and layout checks. Removed duplicate Peripherals and GPU Mode cards.

- Side Hub uses buffered painting with Atmosphere active. Recently Played retains simultaneous previews and opens a paired full trailer on focus even if the preview has audio.
- Fans and Power and eight other settings pages fit below Back. Sidebar icons resize and additional game tiles use Previous and Next.
- Atmosphere saves location separately from forecast data. The Ally X TDP bar ignores inactive saved limits.
- Recomp media discovery uses the existing importer. Automatic montages check for black footage before choosing cuts.

## Validation and limitations

The [Ally X investigation](https://github.com/ItzReallyExotic/WinXotic-Genesis/blob/v2.1.0-alpha.5/docs/ALLY-RENDER-AUDIT.md) distinguishes sampled playback and layout checks from final visual acceptance. Extended playback, game return, sleep and wake, scaling comparisons, Axiom activation and final visual checks remain outstanding.

## Upgrade and rollback

Download the installer or portable ZIP and SHA256SUMS.txt. Compare the download using Get-FileHash -Algorithm SHA256. Exit WinXotic and Axiom. Back up the installation, %APPDATA%\GHelper and %LOCALAPPDATA%\WinXotic privately. Run Setup or unpack the entire portable ZIP into a new folder. Run only one copy. Local chat weights download separately.

To roll back, exit both processes and restore your backed-up build and matching data. The [previous stable release](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/tag/v2.0.0-stable-20261218) remains available.
