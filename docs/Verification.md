# WinXotic Genesis 2.2.2 and Mixer 1.0.0

Build source 7e5e129d8b63c2a22504db833c6ad8a7f310b94d. Windows x64, unsigned distribution.

## Verified on the Ally

- Matched 780 Genesis files between the installed candidate, staging folder and single-folder ZIP. Matched 287 standalone Mixer payload files with the live installation.
- Validated signatures on five prerequisite installers. Tested nine setup states in isolation. Actual vendor installation on clean Windows is still pending.
- Opened all six buses with silence, switched to Realtek and back and recovered from an invalid listening device. Default device, master level and mute stayed unchanged.
- Streamlabs Desktop 1.22.6 recorded two stereo AAC tracks at 44.1 kHz. Generated eight seconds of synthetic samples in the WinXotic mixer. Track 1 received 440 Hz from Audience and track 2 received 880 Hz from VOD 1. Both peaks were -26 dBFS. Measured separation was 44.6 and 40.5 dB respectively. No stream or microphone input. This test starts at the bus mixer. It does not verify app capture or VOD 2 and 3 signal delivery.
- Passed 2,304 routing and mute checks, 800 shared System checks, 160 microphone relay checks, 54 listening scenarios, 64 shared profile transfers and recovery, 84 mic selection and routing checks, 23 simulated recovery cases and 33 simulated default restoration checks.
- Ran 100 silent Windows sessions with four workers. Zero remaining test sessions and a maximum 47 ms UI heartbeat gap.
- Passed 72 simulated controller checks and 20 sidebar checks. The game-side XInput reader stayed neutral during B, then received D-pad, stick and trigger input with the Hub closed and returned to neutral. A reader started before filter activation could still see physical input. Start isolation before opening a game. Files-only installer tests copied and verified all 780 Genesis files and 287 Mixer files plus the guide into empty folders. These tests excluded driver installation, startup and uninstall hooks.

## Fresh Windows 11 x64 test

1. Start from a clean machine or VM snapshot with working sound. Record the playback, microphone and communications defaults. Confirm no WinXotic or VB-Audio components are already installed.
2. Compare the installer hash with SHA256SUMS.txt. Run Mixer setup on its own first. Select the audio setup check at Finish. Accept Microsoft runtime setup if required.
3. Install the included Banana and VB-CABLE packages using vendor setup. Restart as instructed. Open Mixer audio setup from Start and choose Apply WinXotic labels. Check the names for all available ports. Verify that physical microphones and listening devices remain selectable. Check the Windows defaults.
4. Play a local test signal and assign its app to a channel. Check Personal playback and record Audience locally. Verify mute, unmute, listener switching, restart, unplug and reconnect. Check that System is never used for VOD. Browser and Music share Apps when available. A device name alone does not prove audio delivery.
5. Test the optional VOD download on a separate snapshot. Choose Download VOD tracks in audio setup. Install Potato separately from VB-Audio instead of Banana. Restart, apply labels and verify Audience and each VOD destination independently. Keep monitoring off and avoid duplicate desktop and microphone capture.
6. Restore original defaults, uninstall the mixer, check for silence or broken defaults, and remove shared drivers only if no other app needs them. Restore the snapshot and repeat with Genesis. For handheld controller testing, use actual supported hardware and verify both isolation and input recovery in a game.
