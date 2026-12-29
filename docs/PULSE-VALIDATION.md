# Pulse 2.1.6 on Ally X

Runtime commit e16564625e2c09f774ad97ed240ffcc5d096b938. The tag adds release documentation. The Release build completed without warnings or errors and all 33 regression checks passed. HudReadings --pulse verified a rejected trial cut, 350 steady readings across a save and reload, missing FPS, extra power on demand, separate game and power contexts, invalid records, a budget below the floor and explicit reset.

On the Ally X, an existing 13 W result from prior Longshot testing was saved locally for battery, automatic FPS and 60 Hz. On switching to Pulse and returning to Longshot, WinXotic logged restoration of that minimum and a successful 13 W write. No lower request appeared in the following 65 seconds. The harness reported one unresponsive sample during package compilation, then the tray responded and Longshot held focus. Saving after a simulated regression and loading a real saved record were tested separately. No per-game records are shipped.
# Pulse 2.1.5 on Ally X

Runtime source dc62f9efec11c57afaf828d476381d8542f0b5e4. Release commit adds documentation. Build-Exotic had zero warnings and errors. All 33 checks listed below passed, including a real nonzero child exit and helper relaunch, capped retries, no-FPS saturation, frame pacing regressions, learned targets and rejection of ineffective power increases.

The earlier recovery test exposed a lost Windows process handle. After retaining it, a forced exit of the hidden 2.1.5 tray returned code -1, the watcher launched a replacement, and the replacement had its own watcher. Hotkey initialization completed within six seconds of termination. Longshot held foreground focus at the check. UI Automation initially picked an untitled helper window. Targeting the titled Side Hub instead reopened Performance, selected Pulse and returned focus to Longshot. The harness reported one unresponsive sample during heavy packaging load. No extended soak test or confirmed root cause of the original crash. The helper handles process exits, not hangs.

Pulse applied 13 W. Windows frame timing was available. It learned 41 FPS, tested 12 W at 44 FPS (p95 interval 24.1 ms), then recovered to 13 W at 36 FPS (30.3 ms). These readings include concurrent packaging and do not measure battery savings or promise a specific frame rate. ETW measures intervals between game process presentation events, not exact display latency. Availability varies by permissions and game. Older tests below describe earlier candidates and the old ramp policy, superseded by this build.
# Pulse 2.1.3 on Ally X

Runtime source 63c10e7497d1276b4fc2559443a27257186b975c. The release tag adds documentation. Earlier candidates below were held for further changes. Only Pulse now uses the automatic power controller. Battery budgeting is optional within Pulse and disabled by default. All three fixed profiles use the normal profile writer.

Build-Exotic completed with zero managed warnings and errors. All 33 regression runs listed below passed with the final source, including the nine-player focus fixture. On the Ally X, the installed 2.1.3 menu took foreground focus, reopened three times in the same process, and returned foreground ownership to Longshot on all four closes. GameInput reported success enabling and releasing the policy. Axiom standby paused. Pulse applied 15, 17, 19, 21 and 23 W. Switching to Balanced stopped adaptive control and wrote 17 W to A3, A0 and C1. No further adaptive writes appeared over the following 20 seconds. Silent and Turbo were checked through policy tests. No long-session FPS, battery life or cross-API gamepad guarantee is implied.
# Pulse 2.1.2 on Ally X

Runtime commit 7f117c1c4bd7927febde46f8d9f36c80d84ac283. The tag adds validation and release documentation. Build-Exotic completed with zero warnings and errors. The same 32 regression cases and ShelfFocus with its synthetic video fixture ran on this version.

The Side Hub releases its GameInput request when hidden and returns focus to the previous window if WinXotic still owns focus. On the Ally X, Windows reported Longshot in the foreground after three Home closes and one Performance close. The game remained open. This verifies foreground handoff only. Physical gamepad isolation across all input APIs is unconfirmed.

In the preceding 2.1.1 test, 12 Home and Performance round trips completed with Longshot open. Pulse applied 15, 17, 19 and 21 W before returning to Balanced at 17 W on all three limits. Gaming priority activated and the agent logged Axiom standby paused. The menu remained responsive, but Windows retained a hidden child button as foreground after closing Performance. That candidate was held back and the fix retested above. The power policy is unchanged.
All 33 final checks passed. GameInput returned success on four enable and disable cycles. Longshot retained foreground ownership for all 45 subsequent samples. Hidden WinXotic and Axiom together averaged 0.067% of total logical CPU capacity over that short interval. No frame-time trace was collected. A brief dip before power recovery is possible. No live budget reduction was observed during the Longshot sample.

# Pulse 2.1.1 on Ally X

Runtime source 09d8f53f39c04a2f66da92c35117122db45c5f2f. The final tag adds release documentation. The earlier 2.1.0 candidate was held after a Windows close request disposed the menu handle and broke subsequent listener callbacks. The corrected handler survived three direct close and reopen cycles. There is no crash dump tying this to the original Longshot report.

Before the budget and background changes, Longshot ran continuously through three 96-second phases. After discarding the first 30 seconds per phase, mean device power was 25.87 W with both processes running hidden, 25.54 W with both stopped, and 26.47 W after restart. Mean APU power was 17.01 W in all three phases. Battery readings update in steps. This short comparison cannot estimate precise overhead or demonstrate savings in the new build.

Test battery policy with HudReadings --pulse. It covers slow reductions, the 6 W floor, missing FPS, disabled budgets, frame recovery and cooldown. No guarantee of unchanged frame times or a hard discharge cap. Test with real game FPS and power traces before claiming runtime improvements. Foreground ownership alone cannot verify input isolation in games using other APIs.

## Historical candidate evidence
# Pulse validation · ROG Ally X RC72LA · 29 December 2026

Runtime source 717e367e5b4dd28c166e37a0188d8dfbcf2aab30, based on Alpha 5 (439901e). The release tag includes this report. Windows x64, .NET 10, Windows SDK 10.0.28000.0. Build-Exotic and Package-WinXotic completed. Zero managed build warnings and errors. Unsigned packages. All 763 ZIP entries matched SHA-256 of their corresponding payload files.

## Device observations

- Backed up the previous installation and verified its files. The first setup attempt rolled back when a running process held a DLL. Setup succeeded after closing both processes. The final concurrent-trailer revision changed the installed README and managed DLL. Verified those two replacements and compared every other payload file. The rebuilt installer itself did not run a second time.
- Confirmed foreground Side Hub, successful Windows GameInput policy call and four adjacent buttons. Twelve Home and Performance round trips with a 45-second four-worker CPU workload completed with a responsive app. The log recorded nine players closing on each return to Performance. No game was launched by the test.
- With Pulse selected on battery the final run logged accepted sustained requests of 15, 14, 13 and 12 W. Balanced restored A3, A0 and C1 to 17 W. These are accepted writes. The Ally reported a configured target without independent hardware readback.
- ShelfFocus ran nine simultaneous synthetic MP4s with silent audio tracks. Checked player positions and mute state for simulated hover, directional selection, fast switching, loss of focus, mute and teardown. The focused player was the only unmuted one. No physical pad was used.
- Old build and companion averaged about 0.43% aggregate machine CPU over 20 idle seconds. One battery sample showed 11.7 W total device discharge. This cannot isolate application draw. Multiple visible video decoders still consume power.

## Open verification

No matching crash report identified the Longshot exit. Prior versions recorded shelf cancellation and fullscreen panel errors. The panel already had null guards in Alpha 5. Current changes address shelf lifetime, stale focus and sensor overlap. Recheck with a long game session. Test physical controller delivery in titles that poll independently of foreground GameInput. Verify sustained APU draw with an external readback and compare battery sessions at matched brightness and load. The optional SYSTEM boot charge-limit task returned access denied on this device. Both ordinary startup entries were present before the upgrade. No permissions were changed.

## Passed regression runs

The following fixtures ran on this Ally. Sidebar and navigation fixtures required updated references, the tray test required its own executable, and the interruption fixture required the existing FFmpeg directory on PATH. These results cover selected scenarios, not every product feature.

- ConsoleHome --edges
- ConsoleHome --return-race
- DriverCenter
- FullscreenRoute --tabs
- GamepadIsolation
- HudReadings --ally-limits
- HudReadings --battery
- HudReadings --display-fit
- HudReadings --gpu
- HudReadings --layout
- HudReadings --media
- HudReadings --pulse
- HudReadings --route-fit
- OfflineTrailers --interruption
- OverlayIsolation
- PowerControls --recovery
- PowerControls --sessions
- Recovery
- RomDiscovery --playlist
- RomDiscovery --titles
- SaveSync --conflicts
- SaveSync --rollback
- ScalingTarget --guards
- ScalingTarget --handoff
- ScalingTarget --settings
- ScreenOff --streams
- Sidebar --clock
- Streaming --origins
- Streaming --profiles
- StreamingRoute --toggles
- TrayInstance
- ZeroRegression
- ShelfFocus with synthetic media
