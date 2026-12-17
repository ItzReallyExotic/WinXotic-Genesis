# WinXotic Unified — Physical ROG Ally X Acceptance Checklist

Candidate: `v3.1.1-rc.4` (`WinXotic Unified — Fullscreen Integration Repair`)
Previous rollback candidate: `v3.1.1-rc.3` (`WinXotic Unified — Genesis + Ally Repairs`)
Status: **not yet physically accepted**. Automated, synthetic and isolated installer checks are complete; the owner must perform the items below on the Ally X.

## Physical interaction required

- [ ] Download `WinXotic-Unified-Setup-x64.exe` on the Ally and run it. This requires the owner physically using the device; automated packaging could not click through the installer on the Ally or launch the installed app on handheld hardware.
- [ ] Confirm existing settings and game library remain intact after install (settings in `%APPDATA%\GHelper`, library, profiles, artwork and trailer cache in `%LOCALAPPDATA%\WinXotic`).
- [ ] Open Genesis fullscreen from the HUD/library action. Verify Genesis branding, stage, shelf, layout switching and exit behavior.
- [ ] Confirm the HUD sidebar, fullscreen Home and Genesis show no visible scrollbars while wheel, touch and controller scrolling still work.
- [ ] Verify animated game-cover trailers (full trailer, micro preview, audio, fallback when a trailer is missing or corrupt). This requires real local media and network/provider access on the device.
- [ ] Navigate fullscreen and HUD with the physical controller (D-pad, stick, A/B/X/Y, LB/RB, Menu, paddles/back). Synthetic probes and in-process suites did not press physical buttons.
- [ ] Launch a real game from the library and confirm normal launch and return behavior.
- [ ] Activate Lossless Scaling from WinXotic while the game is running. Confirm Lossless Scaling scales the game and remains attached to the game.
- [ ] Open and close the WinXotic HUD over the running game. Confirm the HUD is non-activating, stays usable with controller/touch, and does not become the Lossless Scaling target.
- [ ] Confirm WinXotic itself is not incorrectly scaled by Lossless Scaling.
- [ ] Confirm game focus returns correctly after HUD close, shortcut send, and fullscreen exit.
- [ ] Verify hardware controls and telemetry (performance profiles, TDP, fans/overlay, Battery/Power HUD labels, APU draw labeling). Compare displayed power against a trusted meter/independent reading while discharging and while charging/plugged.
- [ ] Test sleep and wake, plus a graceful restart; confirm HUD, overlay, startup task and settings remain healthy.
- [ ] Check extended navigation and memory behavior: repeated fullscreen/HUD transitions, controller input, library browsing, and idle/working-set/handle growth; inspect `%APPDATA%\GHelper\log.txt` and `%LOCALAPPDATA%\WinXotic\CrashReports`.
- [ ] Run a full regression pass of touch, controller mappings, streaming/remote play, settings/profiles, startup, dependency updates and existing integrations.

Record evidence (screenshots, timestamps, logs, device model) before approving a stable release. The owner retains final stable-release approval.
