# WinXotic Genesis 2.1.6 · Pulse

Windows x64 · Unsigned · 29 December 2026

Pulse remembers the working allowance when a 1 W trial cut causes a frame rate or pacing regression during the next six samples. It uses that value as a minimum and starting point across sessions. Temporary demand can raise the allowance. Battery budgeting respects the minimum. The actual APU reading can still fall below it when idle.

Records use a local hash of the executable path, AC or battery, target FPS setting and display refresh rate. Games sharing a host executable may share a record. With Pulse active, use Pulse settings → Reset game minimum to relearn the current combination after graphics changes. If the path is inaccessible or storage fails, protection can still apply within the current session.

Choose **Pulse** next to Turbo in the Ally Performance menu. Without a saved minimum, Pulse starts at 13 W. Auto follows an FPS limit or uses the median of five samples, bounded by the refresh rate. When supported, Windows ETW provides per-process frame intervals and Pulse watches the 95th percentile for uneven delivery. AMD FPS is the fallback. Pulse tests 1 W cuts after eight stable samples, reverses a cut when delivery deteriorates, and rejects extra power if measured FPS fails to improve. Without FPS it can step down on light load and return to 13 W under demand. Pulse cannot promise a particular frame rate or total discharge. Selecting a fixed profile ends Pulse.

- Silent, Balanced and Turbo request matching sustained and boost limits on the Ally X. Firmware acceptance and actual APU draw can differ. Device power includes the screen and other hardware.
- The Side Hub takes foreground focus and requests exclusive foreground input through Windows GameInput. Games using independent input paths may still respond. Pause those games first.
- Recently Played keeps simultaneous previews on battery and AC. Only the hovered or controller-selected game can play audio. The app avoids overlapping sensor refreshes and reduces peripheral polling.
- Shelf refresh releases cancelled artwork operations and handles stale selections. The overlay stops controller polling when it loses focus.

- Only Pulse changes the APU allowance in response to demand. Silent, Balanced and Turbo retain their configured limits during quiet scenes and combat. Actual APU use may be lower. Total device draw may be higher. Pulse offers an optional whole-device battery target, disabled by default. Gaming priority is independent of the selected profile.
- Gaming priority defers downloads and can pause Axiom standby. Under Background Activity you can individually opt into normal close requests for Phone Link, Spotify, Teams or Discord. They may stay in the tray. WinXotic does not force termination.
- Closing the Side Hub through Windows now preserves the tray listener and allows the menu to reopen.

The Side Hub releases its GameInput request when hidden and returns focus to the previous window if WinXotic still owns focus. On the Ally X, Windows reported Longshot in the foreground after three Home closes and one Performance close. The game remained open. This verifies foreground handoff only. Physical gamepad isolation across all input APIs is unconfirmed.

Automatic tray recovery is enabled by default. A helper waits on the tray process without polling. An abnormal exit can trigger two background restarts with short delays. Two minutes of stable operation resets the counter. Use Quit to exit intentionally. Forced termination may trigger recovery. A hung process or an exit that also kills the helper requires a manual restart.

## Installation and rollback

Close WinXotic and its Axiom agent. Back up your settings and library. Compare the download with SHA256SUMS.txt. Run the installer or extract the full portable ZIP into a fresh folder. Use one copy at a time. Chat models are optional downloads. To roll back, exit both processes and reinstall the previous version. Restore your settings backup if needed.

## Verification and limits

The Release build compiled with zero warnings and errors. All 32 regression runs passed on the Ally X, including controller routing, tray restart, recovery, media interruption, navigation, power policy and fixed target tests. The portable archive matched all 763 payload files.

A direct window close reproduced a broken tray listener. The original Longshot exit has no matching crash report. Long gameplay stability, universal gamepad isolation, sustained wattage under load and battery runtime remain unverified. See [validation](https://github.com/ItzReallyExotic/WinXotic-Genesis/blob/v2.1.6/docs/PULSE-VALIDATION.md).

The Ally X also completed 12 Home and Performance round trips under a short CPU load. The separate nine-player test verified audio ownership. Windows denied the optional boot charge-limit task on the test device.
