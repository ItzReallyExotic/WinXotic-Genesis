# WinXotic Genesis 2.2.9 source validation

The Windows x64 candidate built with zero errors and warnings. The installed functional build was checked on a ROG Ally before the version update. The user confirmed the volume controls, System meter, Hub overlay and screenshot button. The versioned build has not been installed as a signed package.

- The capture panel passed 92 checks. Synthetic Windows Graphics Capture tests verified every pixel of a saved image and confirmed that preview resumed after restore.
- Overlay tests covered the controller timer, shared input, mouse and touch, cancellation, target changes and unchanged Hub position, selection and scroll. Physical gamepad coverage is incomplete.
- Game routing, recorder isolation, microphone restoration and gallery discovery passed their automated checks. A minimized game produced no new frames. Live preview requires the game to render.
- The first Settings run reported a skipped row. Concurrent test windows reproduced focus loss. Six isolated runs passed at all five sizes, and the final build passed the isolated Settings suite.
- The final local build was activated on the Ally. Both application files matched the tested build. The independent Axiom agent reported wake detection, speech recognition and spoken responses enabled.
- A synthetic test ran 64 wake cycles. Concurrent detections produced one cue decision. Kokoro generated a speech sample, Whisper recognized it three times, and local chat returned an answer on Vulkan. The wake cue remained inaudible in the user test. Audible replies and repeated real-world wake reliability remain unverified.
- Production signing, installer validation, longer gameplay sessions and coverage across exclusive fullscreen games remain open.

# WinXotic Genesis 2.2.4 and Mixer 1.0.1

Windows x64, unsigned. Source is included at the v2.2.4 tag.

## 2.2.4 link maintenance

Genesis now uses the public Genesis repository for the community theme catalog and support button. The active installer already used the correct publisher URL. The legacy installer script now matches it. Mixer 1.0.1 is unchanged. Hardware observations below are from the 2.2.3 cycle. No new hardware validation is implied.

## Mixer and controller validation

- The configured Ally used a BEACN Mix Create with firmware 1.2.1.84. Preview testing covered USB discovery with the HUD closed, Music knob and HUD updates in both directions, app labels, colored buttons, paging, manual black frame, continued audio and wake by page arrow. Timed dim and rest transitions, held buttons and overflow recovery were tested in simulation. Long-term image retention, desktop handoff, other firmware and physical sleep recovery are unverified.
- The Cetra microphone used 16 kHz mono. The Ally user confirmed clear headphone playback through mute and unmute after selecting the Realtek array for WinXotic and Windows communications. Explicit headset mic selection and third-party software can still trigger call audio.
- Axiom now saves stable physical mic IDs. Reselect any old device-number preference once. Its automatic mic path skips Bluetooth call inputs. A silent shared playback check resolved Cetra directly, with unchanged Windows defaults, volume, mute and mixer profiles. Third-party capture and acoustic pickup remain possible. A live speech and streaming combination was not tested.
- Local discovery recognized BEACN, Voicemeeter and VB-CABLE. The Wave Link 3 query uses an [unofficial local protocol](https://github.com/Agash/WaveLink.Client/blob/main/PROTOCOL.md). A live Wave Link installation was unavailable. Discovery does not imply native control.
- Candidate checks covered relative gain, mute isolation, 100 silent sessions, 30,000 simulated MIDI callbacks, backup recovery, IPC and window controls. Fresh Windows setup and driver reboot remain unverified.

## Prior 2.2.2 baseline

These checks describe the previous release. The Streamlabs recording was not repeated for this update.

### Previous integration checks

- Verified pointer-independent title controls for minimize, maximize, restore and close. The header drawing test checked continuity across the control area.
- On the Ally, Windows selected the Mix Create headphone endpoint on USB connection. The previous build repeatedly failed to restore System. After the paired-role fix and a restart, both ordinary playback roles selected WinXotic System Sounds, communications stayed on the USB headphones, and the mixer resolved Cetra for listening and mic input. That build predated direct BEACN control.
- Tested 36 simulated Windows default recovery checks, 32 versioned remote mute transfers and 30,000 synthetic MIDI callbacks. Verified overflow, stale event isolation and reconnect behavior. A physical MIDI controller remains untested.
- Checked current-user pipe timeouts, incomplete and oversized requests, loopback authentication and one authorized command. Some local IPC clients disconnected during cold startup. Speech initialization subsequently completed. The cause of those disconnects remains unverified.
- Tested shared System exclusions and dormant rules. A shared endpoint can combine unrelated producers. A new child process can start between scans and another application can write directly to a virtual destination. Use isolated sources and check the receiving application before streaming sensitive audio.

## Earlier Ally checks and repeated regression tests

- Restarted Genesis in the tray with the standalone Mixer closed. Spotify reached the headphone and Audience outputs with the HUD hidden. Windows retained WinXotic System Sounds. Startup resumes saved app routes with microphone sends and Audience preview off.
- Device selection tests simulated Cetra loss and return. Physical unplug and reconnect during playback on this build remain unverified. Enable **Keep WinXotic System Sounds as default** for automatic playback selection when a physical listener and System route are ready.

- Matched 780 Genesis files between the installed candidate, staging folder and single-folder ZIP. Matched 287 standalone Mixer payload files with the live installation.
- Validated signatures on five prerequisite installers. Tested nine setup states in isolation. Actual vendor installation on clean Windows is still pending.
- Opened all six buses with silence, switched to Realtek and back and recovered from an invalid listening device. Default device, master level and mute stayed unchanged.
- Streamlabs Desktop 1.22.6 recorded two stereo AAC tracks at 44.1 kHz. Generated eight seconds of synthetic samples in the WinXotic mixer. Track 1 received 440 Hz from Audience and track 2 received 880 Hz from VOD 1. Both peaks were -26 dBFS. Measured separation was 44.6 and 40.5 dB respectively. No stream or microphone input. This test starts at the bus mixer. It does not verify app capture or VOD 2 and 3 signal delivery.
- Verified on the Ally that the hardware buttons lowered and raised Cetra while WinXotic System Sounds was selected. System and Audience endpoint levels stayed at 100%. This checks endpoint levels, not a live stream.
- Passed 144 simulated power slider checks, 138 lock checks and 1,380 profile round trips, including offscreen rendering. The tests did not write hardware limits.
- Passed 24 relative offset checks and 32 linked and independent fader checks in both directions across eight channels. Verified Spotify came forward after expanding the built-in Mixer and closing it restored the Hub.
- Passed 2,304 routing and mute checks, 800 shared System checks, 160 microphone relay checks, 54 listening scenarios, 64 shared profile transfers and recovery, 92 microphone, listening device and routing checks, 23 simulated recovery cases and 33 simulated default restoration checks.
- Ran 100 silent Windows sessions with four workers. Zero remaining test sessions and a maximum 32 ms UI heartbeat gap.
- Passed 72 simulated controller checks and 20 sidebar checks. The game-side XInput reader stayed neutral during B, then received D-pad, stick and trigger input with the Hub closed and returned to neutral. A reader started before filter activation could still see physical input. Start isolation before opening a game. Files-only installer tests copied and verified all 780 Genesis files and 287 Mixer files plus the guide into empty folders. These tests excluded driver installation, startup and uninstall hooks.

## Fresh Windows 11 x64 test

1. Start from a clean machine or VM snapshot with working sound. Record the playback, microphone and communications defaults. Confirm no WinXotic or VB-Audio components are already installed.
2. Compare the installer hash with SHA256SUMS.txt. Run Mixer setup on its own first. Select the audio setup check at Finish. Accept Microsoft runtime setup if required.
3. Install the included Banana and VB-CABLE packages using vendor setup. Restart as instructed. Open Mixer audio setup from Start and choose Apply WinXotic labels. Check the names for all available ports. Verify that physical microphones and listening devices remain selectable. Check the Windows defaults.
4. Play a local test signal and assign its app to a channel. Check Personal playback and record Audience locally. Verify mute, unmute, listener switching, restart, unplug and reconnect. Check that System is never used for VOD. Browser and Music share Apps when available. A device name alone does not prove audio delivery.
5. Test the optional VOD download on a separate snapshot. Choose Download VOD tracks in audio setup. Install Potato separately from VB-Audio instead of Banana. Restart, apply labels and verify Audience and each VOD destination independently. Keep monitoring off and avoid duplicate desktop and microphone capture.
6. Restore original defaults, uninstall the mixer, check for silence or broken defaults, and remove shared drivers only if no other app needs them. Restore the snapshot and repeat with Genesis. For handheld controller testing, use actual supported hardware and verify both isolation and input recovery in a game.
