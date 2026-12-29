# WinXotic Genesis 2.1.0 · Pulse

Windows x64 · Unsigned · 29 December 2026

Choose **Pulse** next to Turbo in the Ally Performance menu. Pulse starts at 15 W and adjusts the requested APU limit according to load. The range is 8–25 W on battery and 8–30 W on AC. Set a frame target in Pulse settings or let it follow the frame limiter. With no valid target it uses workload demand. Selecting a fixed profile or editing profile power ends Pulse.

- Silent, Balanced and Turbo request matching sustained and boost limits on the Ally X. Firmware acceptance and actual APU draw can differ. Device power includes the screen and other hardware.
- The Side Hub takes foreground focus and requests exclusive foreground input through Windows GameInput. Games using independent input paths may still respond. Pause those games first.
- Recently Played keeps simultaneous previews on battery and AC. Only the hovered or controller-selected game can play audio. The app avoids overlapping sensor refreshes and reduces peripheral polling.
- Shelf refresh releases cancelled artwork operations and handles stale selections. The overlay stops controller polling when it loses focus.

## Installation and rollback

Close WinXotic and its Axiom agent. Back up your settings and library. Compare the download with SHA256SUMS.txt. Run the installer or extract the full portable ZIP into a fresh folder. Use one copy at a time. Chat models are optional downloads. To roll back, exit both processes and reinstall the previous version. Restore your settings backup if needed.

## Verification and limits

The Release build compiled with zero warnings and errors. All 32 automated runs passed on the Ally X, including controller routing, tray restart, recovery, media interruption, navigation, power policy and fixed target tests. The portable archive matched all 763 payload files.

The Longshot exit has no matching crash report. Long gameplay stability, universal gamepad isolation, sustained wattage under load and battery runtime remain unverified. See [validation](https://github.com/ItzReallyExotic/WinXotic-Genesis/blob/v2.1.0/docs/PULSE-VALIDATION.md).

The Ally X also completed 12 Home and Performance round trips under a short CPU load. The separate nine-player test verified audio ownership. Windows denied the optional boot charge-limit task on the test device.
