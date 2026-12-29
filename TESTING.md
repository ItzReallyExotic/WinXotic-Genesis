# WinXotic testing

## Pulse 2.1.6 · 29 December 2026

See [Pulse validation](docs/PULSE-VALIDATION.md). Run HudReadings with --pulse and --ally-limits. Run ShelfFocus with a local synthetic 20-second MP4 containing video and silent stereo audio. Run TrayInstance as an executable to verify real child exit, relaunch, retry limits and duplicate suppression. HudReadings --pulse also exercises persistence, floor protection, isolation, corrupted values and reset.

The Side Hub releases its GameInput request when hidden and returns focus to the previous window if WinXotic still owns focus. On the Ally X, Windows reported Longshot in the foreground after three Home closes and one Performance close. The game remained open. This verifies foreground handoff only. Physical gamepad isolation across all input APIs is unconfirmed.

## Alpha 5 controls and update checks

The Driver Center passed 23 checks. Live catalog testing verified an ASUS executable and a single-installer ZIP against the ASUS checksum and Windows signature trust. No setup or firmware flash ran. The Ally power harness exercised 138 profile edits. Display tests covered seven layout cases and six simulated save and rollback paths. Live display switching and final visual acceptance remain open.

## 2.1.0-alpha.5

HudReadings --route-fit passed 180 page geometries, 60 rail cases and one to three shelf rows. The --layout run passed 13 storage checks. These are isolated checks, not on-screen validation. [Release notes](RELEASE-v2.1.0-alpha.5.md) · [Validation](docs/ALLY-RENDER-AUDIT.md)

## Automated Ally regression · 2026-12-20

Added isolated genesis-playback and genesis-windows, reply-latency and silent-output. Input masks pass through the host controller handler. Automated controller coverage does not establish physical hardware acceptance. [Evidence](docs/AXIOM-ISOLATED-REGRESSION.md)

## Ally X companion candidate · 2026-12-20

Added hub-probe, voice-probe, owner-initiated hands-on and combined playback measurements. Physical acceptance remains separate. [Handheld evidence](docs/AXIOM-HANDHELD.md)

## Ally companion evaluation · 2026-12-20

Replay protocol and constraints are recorded under tests/CompanionEvaluation. Text trials do not validate speech, physical input, battery life or device transfer. [Evidence](docs/AXIOM-COMPETITION.md)


## Engineering checkpoint · 2026-12-20

Managed baseline, extended navigation, real media, synthetic voice and isolated AMD reads passed. Physical acceptance remains open. [Local results and rollback](docs/GENESIS-LOCAL.md) | [Earlier evidence](docs/GENESIS-READINESS.md)

## 2026-12-16 - Genesis fullscreen transplant

`Build-Exotic.ps1 -ManagedValidationOnly` passed with 0 warnings and 0 errors. Isolated synthetic probe (disposable `config.json`, synthetic game entries/artwork/MP4 clips, no installed profile or network) loaded `app/bin/managed-validation/WinXotic.dll` and captured 1600×900 renders of `GenesisFullscreenForm`: verified Genesis stage/branding, shelf covers and two animated micro previews, full trailer playback and progress, static fallback for missing content, corrupt-video failure message + poster fallback, search filter, favorite/mute toggles, Side→Wheel layout, return-to-HUD callback, and four repeated open/close cycles in one message loop (0 open forms; post-GC handles 2105–2294, private memory 429–525 MiB). Not executed: physical controller/touch, embedded HUD route, dialogs/importer, launch pipeline, network trailer search/acquisition, dependency updates, hardware/TDP/telemetry, HUD duplicate/Lossless Scaling, sleep/wake, baseline resource comparison, extended soak or Ally X acceptance tests 1–26. Manual device steps are in `docs/GENESIS-FULLSCREEN-TRANSPLANT.md`.

## 2026-12-15 - ROM discovery - Descriptor classification

RomDiscovery --playlist failed two checks before repair. All three passed after with temporary text fixtures.

## 2026-12-15 - WX-18/19 - HUD quality selection

StreamingRoute --hud-preset passed four control-level checks. No client, host connection or live preferences.

## 2026-12-15 - WX-10/12 - Assignment refresh

OfflineTrailers --reassign passed five synthetic checks before decoder start.

## 2026-12-15 - WX-18 - Quick Connect preferences

StreamingRoute --toggles passed 38 checks using an isolated synthetic profile, including locked writes and reload.

## 2026-12-15 - WX-16 - Shared trailer files

OfflineTrailers --same-asset passed six synthetic selection checks. Decoder excluded.

## 2026-12-15 - WX-07 - Home cancellation race

ConsoleHome --return-race failed before the fix and passed three checks after. Six --spotlight checks also passed. Synthetic inputs only.

## 2026-12-15 - WX-04 - Interactive synthetic Home preview

ConsoleHome.exe --preview-check passed six offscreen checks including resize, keyboard handler navigation, action return and exit. --spotlight passed six. No visible preview window was opened.

## 2026-12-15 - WX-07 - Controller poster selection

ConsoleHome.exe --spotlight reproduced the rapid second-click overwrite before the fix. Six checks passed after it with synthetic titles and no game launch.

## 2026-12-15 - WX-04 - Home layout and LCD route

ConsoleHome --profiles --sidebar --readings --reference passed 169 checks. Inspected console-reference-1672.png and console-reference-1280.png beside the test executable. TrailerRoute --paging --activation passed 76. In one 100-paint offscreen run p95 was 3.462 ms full and 0.863 ms header, GDI count stayed 54, idle window 3.014 s showed zero invalidations and 46.88 ms process CPU. Hardware behavior remains untested.

## 2026-12-15 - WX-09 and WX-15 embedded playback focus

TrailerRoute --paging --activation reproduced a pending request surviving outer deactivation before the fix. After the fix all 76 checks passed including native decoder release, exclusive file access, optional background playback, completed selection behavior, pause, explicit replay and listener cleanup. OfflineTrailers --player passed 83 and --migration passed 30. Host events are synthetic and tests do not establish physical app switching.

## 2026-12-15 - WX-18 PlayStation streaming profile isolation

StreamingRoute passed 32 isolated UI checks including saved power restoration, cancel, storage contention, console and profile changes, late replies and settings revocation. Streaming --origins --profiles passed 104. ScreenOff --streams passed 27. TrailerRoute --paging passed 58. StreamingRoute writes synthetic-console.png beside the test executable. The screenshot uses a fixture theme and synthetic profile, not the installed client.

## 2026-12-15 - WX-21 Lossless Scaling target lifetime

ScalingTarget --guards --handoff --settings passed 66, including two distinct simulated toggles, same-title reopen, cancellation, stale target identity, focus refusal and atomic override failure cases. Default suite passed 12. No --installed flag, real key delivery, process control or physical-device validation.

## 2026-12-15 - WX-07 and WX-09 console panel navigation

dotnet run -c Release --no-restore --project tests/TrailerRoute -- --paging passed 58 checks. The offscreen route exercised long and wrapped text, conditional hints, controller chords, Page Up/Down, focus recovery, resize, 36 wrapped commands, disabled targets, scroll return, playback and release. FullscreenRoute --shelf --tabs --toggles exited zero. Physical input was simulated.

## 2026-12-15 - WX-05, WX-07 and WX-24 telemetry painting

ConsoleHome --profiles --sidebar --readings passed 138, including eight exact RGB comparisons per size (1672x941 and 1280x720) against opaque direct painting plus unchanged full-surface checks. TrailerRoute passed 36. ConsoleHome --measure --sidebar changed one battery reading per iteration, 12 warmups then 100 paints per case at 1672x941. Comparing 8fd6c25 rerun to this revision, full-surface p50/p95 ms moved from 6.499/11.121 to 2.431/2.853, header from 2.950/3.086 to 0.750/0.899. Bytes per paint moved from 6,674 to 1,542 and 6,432 to 1,480 respectively. GDI count remained 54. Baseline idle 3,006.3 ms, CPU 62.50 ms, 69.41 MiB working set. Final idle 2,994.3 ms, CPU 46.88 ms, 69.16 MiB. Both had zero invalidations. Idle samples are short and variable. This measures offscreen parent painting, excluding child drawing, physical presentation and title changes.

## 2026-12-15 - WX-04, WX-06 and WX-07 Home navigation

ConsoleHome --profiles --sidebar passed 119 checks. Inspected synthetic 1672x941 and 1280x720 captures. Four cached versus direct background comparisons had zero samples outside tolerance. TrailerRoute passed 36. ConsoleHome --measure --sidebar recorded 15.62 ms CPU, 69.92 MiB working set and zero invalidations over 2,998.4 ms idle. Over 100 paints each, full p50/p95 was 10.021/11.734 ms and header 4.577/4.930 ms. GDI count stayed at 54. This offscreen desktop sample does not establish handheld pacing or 120 Hz.

## 2026-12-15 - WX-09 and WX-15 Home details and trailer playback

dotnet run -c Release --no-restore --project tests/TrailerRoute passed 36 checks. Offscreen Home X and ScreenNavigation, late assignment, mismatched title, missing file, controller activation, full and micro Windows decoder URLs, HUD bounds and exclusive file reopening. The host, hardware, game commands, catalog, theme and selection adapter use fixtures. Related ConsoleHome --profiles passed 103, OfflineTrailers --player passed 83 and FullscreenRoute --shelf --tabs --toggles exited zero.

## 2026-12-15 - WX-11, WX-16 and WX-17 Queue and assignment recovery

OfflineTrailers --interruption passed 11 checks with a locked temporary settings file, backup and disk reload. --permissions passed 29, --bulk 13, --replay 4, --migration 30 and --player 83. Managed regression passed 184 checks in eight suites. See docs/OFFLINE-TRAILERS-EVIDENCE.md for scope.

## 2026-12-15 - WX-11 Media tool identity and provider references

MediaTools passed 14 checks including the real local FFmpeg pair and swapped paths. The final run measured 86.83 ms for both probes and 0.16 ms for immediate cache reuse. Other executables and installation choices were simulated. Managed regression passed eight suites and 184 checks. Settings inventory matched 267 files and 1,053 calls.

## 2026-12-15 - WX-11 Per-source offline permission

OfflineTrailers --permissions passed 29 checks including missing, single, mismatched, altered and legacy grants, permission dialog cancellation, independent checkboxes, bulk fallback and restart. --bulk passed 13, --replay 4, --migration 30 and --player 83. The linked dialog used hosted synthetic controls. Synthetic acquisition never reached a real provider. No external rights or provider behavior verified.

## 2026-12-15 - WX-05 and WX-19 Battery and GPU telemetry

HudReadings --battery passed 12 and --gpu passed 10. The unknown status fixture demonstrated that the no-battery flag alone gives a false positive. Stale, negative-age, invalid and zero readings were tested. --compact passed 22 and --check passed 15. The eight-suite regression passed all 184 baseline checks, including --check. Sensor accuracy is unverified.

## 2026-12-15 - WX-04 and WX-20 Full-screen performance profiles

ConsoleHome --profiles first failed at the missing pager. Final run passed 103 checks with synthetic controls, including five and 20 modes, wrap, pinned active mode, delayed dispatch and the correct rebound callback. The harness exercises 1672 by 941 and 1280 by 720 surfaces. Hardware changes were excluded.

## 2026-12-15 - WX-07 and WX-15 Controller access to tabbed settings

FullscreenRoute --tabs --toggles --shelf passed 72. Eight of the original nine new tab checks failed before repair. Two footer checks were added after discovering focus could skip a scrolled field. ConsoleHome passed 71, GamepadIsolation passed 37 and Test-ManagedRegression.ps1 passed all 184 baseline checks. No physical controller involved.

## 2026-12-15 - WX-15 Manual playback and natural completion

OfflineTrailers --migration reproduced manual refresh interruption, natural end timeout and unintended automatic restart before the respective fixes. The final run passed 30 checks using the real Windows decoder and isolated production library methods. --player passed 83 including fallback, changed followup and handoff. Settings inventory check passed.

## 2026-12-15 - WX-18 Streaming profile recovery and measurements

dotnet run -c Release --no-restore --project tests/Streaming -- --origins --profiles passed 104 checks including simulated host switches, disk reload into real launch arguments and exclusive file locks. A synthetic AppConfig adapter calls production SettingsStore.Commit. scripts/Test-ManagedRegression.ps1 passed 184 checks across eight suites, including the 47 base Streaming checks. No real pairing or client process.

## 2026-12-15 - WX-08, WX-09 and WX-24 Controller recovery and Home rendering

ConsoleHome passed 71 checks including sampled direct and cached output after view changes. FullscreenRoute --shelf --toggles passed 61 checks and HudReadings --layout passed 13. Shared regression passed 184 checks. See docs/HOME-MEASUREMENTS.md for four matched runs. Updated synthetic captures under tests/ConsoleHome/bin/Release/net10.0-windows have SHA-256 4290BD162B7B8CFBF58AEEC4674C50E3453622456FD15FAF1B6C7A6724D906AF at 1672 and EECA59EDB3BEDEC8C26AEDC2008307459628191E6F53FCC26DA1D898F34DDDB1 at 1280.

## 2026-12-15 - WX-04 to WX-06 Home navigation and compact readings

dotnet run -c Release --no-restore --project tests/ConsoleHome passed 67 checks. Synthetic console-1672.png SHA-256 75EAE219F57C0F4F927A7A7F11C7C332722587BFF2FDB3FD0C1499322803053D and console-1280.png SHA-256 5EE965467AF353CD2C7C4C2AE7856BE73BC182C23B3140563BC26532F94329F3 came from production controls. HudReadings --compact passed 22 checks at widths 360, 420, 480 and 640. Managed regression passed 184 checks. No live game or sensor access.

## 2026-12-15 - WX-23 Media session controls

dotnet run -c Release --no-restore --project tests/HudReadings -- --media passed 18 synthetic checks. The existing --check mode passed 15. No media sessions were queried, clients started or real transport commands sent.

## 2026-12-15 - WX-22 Save comparison and interrupted replacement recovery

dotnet run -c Release --no-restore --project tests/SaveSync -- --conflicts --rollback --review passed 119 checks in a temporary tree with synthetic data and in-memory settings. These include damaged and duplicate snapshots, edited locations, rejected commits, missing targets, partial recovery and rollback races. No real synchronization or device restart was involved.

## 2026-12-15 - WX-20 and WX-25 Interrupted boost recovery

dotnet run -c Release --no-restore --project tests/PowerControls -- --sessions --recovery passed 69 checks. Fourteen temporary-directory scenarios covered lock ownership, interruption before and after writes, AC-only progress, repeated sessions, denied storage, corrupt data, plan change, controller conflict and one-shot review. Synthetic callbacks and releasing the file handle simulated restart. No external process or hardware change occurred.

## 2026-12-15 - WX-19 and WX-20 Overlay lifetime and session profiles

dotnet run -c Release --no-restore --project tests/OverlayIsolation passed 23 checks. The hidden surface retained five GDI handles across 300 redraws. dotnet run -c Release --no-restore --project tests/PowerControls -- --sessions passed 42 checks including cancellation, partial failure, source-specific rollback, plan switching, override and lease revocation. No native tracing or hardware write was attempted.

## 2026-12-15 - WX-18 and WX-21 Stream and shortcut targets

Run dotnet run -c Release --no-restore --project tests/ScreenOff -- --streams (27), tests/ScalingTarget with --guards (32) and tests/Streaming with --origins (89). All passed with inert process objects, simulated callbacks and synthetic profiles. No keys or client commands were sent.

## 2026-12-15 - WX-12 through WX-16 Local trailer migration

dotnet run -c Release --no-restore --project tests/OfflineTrailers -- --migration passed 24 checks. A generated test pattern traveled through a synthetic HTTP response, production cache, queue, catalog, path switch, catalog reload, fullscreen playback methods and native Windows decoder. Confirmed retry reuse, interrupted writes, changed originals, stale undo rejection and no staging residue. The separate --player run passed 80. This did not start the installed executable or test a second physical disk.

## 2026-12-15 - WX-06 and WX-15 Pacing and playback cleanup

tests/OfflineTrailers --player passed 80 checks on the native Windows decoder with silent synthetic clips, including mute and volume readback, minimization, file release and disposal. tests/FullscreenRoute --shelf passed 51. The first readback probe used an incorrect reflection flag and failed. The final test uses the public ActiveX getter directly. The paired timer results are in docs/SIDEBAR-MEASUREMENTS.md.

## 2026-12-15 - WX-06 to WX-08 Sidebar responsiveness and persistence

tests/Sidebar passed 20 linked checks after isolated restore. Run dotnet run -c Release --no-restore --project tests/Sidebar with -- --bench for the separate callback benchmark. Eight managed regression suites passed 184 checks. [Timing and limitations](docs/SIDEBAR-MEASUREMENTS.md).

## 2026-12-15 - WX-09 Fullscreen titles and navigation

After isolated restore use dotnet run -c Release --no-restore --project tests/FullscreenRoute -- --shelf and tests/RomDiscovery with --titles. 51 and 31 checks passed. The shelf test caught final-tile clipping and now verifies both normal and hidden-scrollbar layouts. Real devices and installed startup timing remain untested.

## 2026-12-15 - WX-17 Durable media queue decisions

Run dotnet run -c Release --no-restore --project tests/OfflineTrailers -- --bulk for 13 synthetic checks. Separate --replay and --fixture runs passed 4 and 58 checks. The bulk fixture simulates 12 games, a failed settings commit, late failures after replacement, partial recovery and measured progress callbacks. No actual provider or user media was used.

## 2026-12-15 - WX-25 Bounded recovery and diagnostics

dotnet run -c Release --no-restore --project tests/Recovery passed 22 checks after isolated local restore. Coverage includes locked and corrupt settings, malformed staging, retry limits, actionable status changes, deduplication and exclusion of sensitive exception text. Managed regression passed 8 suites and 184 checks. Retry intervals were verified through policy outputs. No live device or service faults were injected.

## 2026-12-15 - WX-22 Recovery at save replacement

dotnet run -c Release --no-restore --project tests/SaveSync -- --conflicts --rollback passed 76 isolated checks. The harness injects writes and a file creation at the commit boundary, interrupts recovery, and verifies preserved content, failed rollback blocking and temporary cleanup.

## 2026-12-15 - WX-22 Save Sync conflict review

Run dotnet run -c Release --no-restore --project tests/SaveSync -- --conflicts after the isolated restore. 61 checks passed including the 24 baseline checks. Tests used temporary files, in-memory settings and synthetic index and folder responses. No live Syncthing API, installed game or Ludusavi operation was used.

## 2026-12-15 - WX-18 Streaming PC safeguards

Run dotnet run -c Release --no-restore --project tests/Streaming -- --origins after restoring the isolated project. 89 checks passed, including the original 47. UI, real pairing, cloud access and console gameplay require separate acceptance.

## 2026-12-15 - WX-07 / WX-28 controller handoff and settings confirmation

dotnet run -c Release --no-restore --project tests/GamepadIsolation passed 37 checks. ConsoleHome passed 59 checks including directed reachability. The unchanged managed wrapper passed 184 checks. Hardware execution remains open.

## 2026-12-15 - WX-19 and WX-21 overlay positioning and shortcut validation

dotnet run -c Release --no-restore --project tests/OverlayIsolation passed 17 assertions. GDI handles stayed at 5 across 300 paints in the hidden test process. dotnet run -c Release --no-restore --project tests/ScalingTarget -- --guards passed 24. Managed regression still passed 184 across eight suites. No real shortcut was sent.

## 2026-12-15 - WX-04 / WX-28 full-screen Home and capture evidence

dotnet run -c Release --no-restore --project tests/ConsoleHome passed 55 checks. The unchanged central wrapper passed 184 checks. See [Home capture scope](docs/CONSOLE-HOME.md).

## 2026-12-15 - WX-10 through WX-17 local assignment and recovery

See [test evidence](docs/OFFLINE-TRAILERS-EVIDENCE.md). The --player path passed 69 assertions, --replay 4 and RomDiscovery 25. Scratch data was disposable and isolated from user settings.

## 2026-12-15 - WX-22 / WX-06 screen-off completion and responsive wake

dotnet run --no-restore -c Release --project tests/ScreenOff passed 16 checks with synthetic operations. They include incomplete batches, missing display-off confirmation, resumed display, late transfer, new batch, refusal and rollback. No hardware transition was requested.

## 2026-12-15 - WX-16 / WX-25 automatic trailer source recovery

Before correction the synthetic run failed after 34 passes at approved fallback after metadata-timeout. After correction dotnet run --no-restore -c Release --project tests/OfflineTrailers -- --player passed 55 checks including three timeout or payload cases and in-flight cancellation.

## 2026-12-15 - WX-08 / WX-25 durable sidebar lock and layout recovery

dotnet run --no-restore -c Release --project tests/HudReadings -- --layout passed 9 cases including fresh instances with corrupt input. The separate --check run retained all 15 HUD checks. Static inventory now covers 255 tracked files.

## 2026-12-15 - WX-22 in managed regression

powershell.exe -NoProfile -NonInteractive -File .\scripts\Test-ManagedRegression.ps1 exited zero with PASS WinXotic suites=8 checks=184.

## 2026-12-15 - WinXotic save transfer and restore guards

dotnet run --no-restore -c Release --project tests/SaveSync passed 24 synthetic assertions covering both directions, conflicts, cancellation, snapshot integrity, rollback, game entry and mapping exclusion. No live service or user saves.

## 2026-12-15 - WX-03 and WX-23 comparison

Repeated comparison passed for 254 tracked C# files and 1,064 candidate call sites. See docs/WINHANCED-COVERAGE.md for lexical limitations and outstanding device scenarios.

## 2026-12-15 - WX-05 compact telemetry and regression command

scripts/Test-ManagedRegression.ps1 passed 160 checks across 7 synthetic suites including 15 HUD cases. See [isolated measurements](docs/HUD-BENCHMARK.md). Repeat on hardware for power accuracy and DPI. No native or handheld acceptance implied.

## 2026-12-15 - Display controls

PowerControls --read-only passed 25 checks including 7 synthetic LCD cases. No compatible desktop LCD was reported. FullscreenRoute passed 34 checks including 5 production slider adjustments. No physical display changes were made.

## 2026-12-15 - Controller sidebar scrolling

FullscreenRoute passes 29 checks over transparent Windows Forms controls, including 15 sidebar assertions. Covered 15 entries, hidden and disabled rows, changed tab order, small viewport, both edges, swipe bounds, horizontal traversal and activation. Touch tests call the displacement method directly.

## 2026-12-15 - CPU Boost controls

Ran `dotnet run -c Release --project tests/PowerControls -- --read-only`. Sixteen simulated and UI assertions plus two native read-only checks passed, including all seven modes, refresh suppression, partial writes, failed activation, silent failure, unknown supply, scheme changes and current-source comparison against powercfg.

## 2026-12-15 - Unified streaming

Ran `dotnet run -c Release --project tests/Streaming` with 36 checks covering migration, retained profiles, arguments, private IPs, synthetic DNS and cancellation. `dotnet run -c Release --project tests/FullscreenRoute` passed 14 checks including production controller navigation on transparent WinForms controls. No actual pairing, cloud session or gamepad input occurred. With the UUID refresh changes, Streaming now passes 47 checks including stale profile rejection, duplicate address conflicts, numeric fallback and preserving existing settings.

## 2026-12-15 - Media queue controls

OfflineTrailers --player passed 51 checks. A duplicate submission retried an exhausted job before the change. Regression cases now exercise duplicate suppression, manual retry, cancel, stale selection, identical replacement and persisted cancellation. Tests use offscreen controls and synthetic network responses. Run `dotnet run -c Release --project tests/OfflineTrailers -- --replay` separately. Four checks passed with a paused queue, null and duplicate entries, an exhausted full job, a pending micro job and an empty cancellation checkpoint.

## 2026-12-15 - Fullscreen startup

Run `dotnet run -c Release --project tests/FullscreenRoute`. The hidden host became visible too early twice before the change. After the fix all eight checks pass over three opens and closes, including route dismissal. This checks event order and layout, not display timing or actual gamepad input.

## 2026-12-15 - Playnite export videos

RomDiscovery passed all 25 checks, including GUID-based filenames, independent explicit overrides and refusal of parent traversal and absolute paths. The synthetic export test checks discovery only.

## 2026-12-15 - Micro trailer segment and restore

OfflineTrailers --player passed 41 checks. A 3-second black then white synthetic video yielded exactly 45 white frames for the requested final 1.5 seconds. Tested invalid ranges, restore identity, persisted restore points, wrong-slot rejection and actual Windows decoder teardown.

## 2026-12-15 - Lossless Scaling focus and managed validation

Ran `dotnet run -c Release --project tests/ScalingTarget -- --installed`. Twelve simulated/parser checks and two read-only local checks passed with Alt+S. Omit --installed on other setups. Zero managed build warnings or errors. On Ally verify activation, deactivation, edited chord, held modifiers, focus loss, closed tool and anti-cheat mode. No real shortcut was dispatched here.

## 2026-12-15 - Recursive discovery

Run dotnet run -c Release --project tests/RomDiscovery. The initial run reproduced seven failures. All 22 checks subsequently passed, including an interrupted 300-file scan with 256 retained entries and 44 imported after resume. Only generated dummy files and isolated configuration were used. No emulator was launched.

## 2026-12-15 ? Offline media checks

`dotnet run -c Release --project tests/OfflineTrailers -- --player` exited 0 with 31 assertions. The project links the production queue, media conversion, metadata, catalog state and ActiveX player. It creates silent FFmpeg test clips in a disposable folder. The configuration writer, provider discovery, transport and unrelated UI or hardware dependencies are isolated. No third-party video was requested.

Observed local decoding of full and micro files, decoder release on stop and hidden surface, a single remaining decoder on transition, independent persisted slots, cancellation, overlength and corrupt input rejection, failed commit protection, provider fallback and stale queue rejection. Expected rejected inputs print diagnostic lines. This does not verify the installed fullscreen UI, provider connectivity, real AppConfig storage, device controls or the entire WX-27 acceptance list.

## Build check (always run first)

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Build-Exotic.ps1
```

Expected: bridge compiles, `dotnet build` reports 0 errors, and `native/build/Release/ExoticAdlxBridge.dll` exists. Non-zero output stops the release.

## Package check

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Package-WinXotic.ps1 -Payload <publish> -Output <empty> -InnoCompiler <ISCC.exe>
```

Expected: one Setup EXE and one portable ZIP, both named with the executable's ProductVersion. The script throws if the folder already holds that version.

## Manual validation on an ASUS Ally

| Check | Expected result |
|---|---|
| Launch from Start menu | window opens, version matches the package |
| Performance HUD | power profile, fan curve, charge limit and brightness rows respond |
| Battery page | percentage, AC state and estimate appear; unsupported rows say so |
| Library | a Steam game, an EXE and a ROM each launch |
| Tracker artwork | covers appear from cache, then from the metadata provider |
| Exotic Remote | an authorized Sunshine host lists apps and starts a stream |
| Update check | the newest public release is offered and its SHA-256 is verified |

## Completion register

`WINXOTIC-COMPLETION-REGISTER.md` holds one row per check with its status. Use it as the audit record; do not mark a row passed without executing it on the device.

## Latest actual results

- 2026-12-14, this preservation session: `dotnet build` of `app/GHelper.csproj` was **not** run, because the C++ Build Tools and ADLX SDK are outside the scope of a backup session. Build status is carried from the 3.1.1-rc.2 validation report inside the release.
- 2026-12-12, release build: the validation report `WINXOTIC_VALIDATION_REPORT.md` ships with the release and is the record of that run.

## Known limitations

- Hardware rows cannot be tested without the Ally.
- Streaming tests need a second machine running Sunshine.
- No automated UI test suite exists for the WPF window.

## Production acceptance criteria

1. Build exits 0.
2. Both package assets are produced and checksummed.
3. Validation report states what was executed and what was not.
4. No secret in the tree.
5. Release published as a pre-release until the device audit is complete.

### Ally X supervised pass · 2026-12-20

The live speaker result, session meter and isolated playback are separate checks. The focus test verifies 24 WPF transitions. [Evidence and rollback](docs/GENESIS-SUPERVISED.md)
