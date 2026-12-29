# WinXotic roadmap

## Pulse 2.1.1 · 29 December 2026

Check physical input isolation in games using different input APIs, capture a Longshot load trace and compare battery rundown under a controlled workload.

## 2.1.0-alpha.5

Verify update center navigation and display switching in a future interactive session. Validate the vendor setup handoff only during a separately authorized real update.

Verify touch targets and label readability on device across all three Fans tabs, all nine settings routes and a library spanning multiple pages. [Release notes](RELEASE-v2.1.0-alpha.5.md) · [Validation](docs/ALLY-RENDER-AUDIT.md)

## Automated Ally regression · 2026-12-20

Reduce latency before standby finishes. Compare isolated mixed rendering with a matched isolated baseline and validate provisioning separately. [Evidence](docs/AXIOM-ISOLATED-REGRESSION.md)

## Ally X companion candidate · 2026-12-20

Resolve mixed playback stability, test physical conversation, then verify clean-device provisioning and rollback. [Handheld evidence](docs/AXIOM-HANDHELD.md)

## Ally companion evaluation · 2026-12-20

Handheld-only Axiom supersedes desktop model plans. Continue independent local operation with existing streaming integrations preserved. [Evidence](docs/AXIOM-COMPETITION.md)


## Engineering checkpoint · 2026-12-20

Controlled local installation performed. Keep Atmosphere, packaging and distribution blocked until stability and integration acceptance. [Local results and rollback](docs/GENESIS-LOCAL.md) | [Earlier evidence](docs/GENESIS-READINESS.md)

## 2026-12-16 - Genesis fullscreen transplant

Stage 6 device validation and Stage 7 deployment remain open. Required next work: production native build, Ally X acceptance tests 1–26 (manual steps in `docs/GENESIS-FULLSCREEN-TRANSPLANT.md`), performance/resource comparison against the pre-transplant baseline, rollback-safe deployment preserving settings/library/trailer cache, and visual side-by-side confirmation against a running Genesis reference.

## 2026-12-15 - ROM discovery - Descriptor classification

Verify target launch with an authorized disc library on device.

## 2026-12-15 - WX-18/19 - HUD quality selection

Confirm physical HUD behavior with the assigned streaming controller.

## 2026-12-15 - WX-10/12 - Assignment refresh

Confirm mid-playback replacement and decoder teardown on hardware.

## 2026-12-15 - WX-18 - Quick Connect preferences

Verify session changes on a supported display when available.

## 2026-12-15 - WX-16 - Shared trailer files

Verify shared-path playback on the handheld.

## 2026-12-15 - WX-07 - Home cancellation race

Verify rapid Home dismissal on the device when available.

## 2026-12-15 - WX-04 - Interactive synthetic Home preview

Compare the interactive synthetic view against the native device when available.

## 2026-12-15 - WX-07 - Controller poster selection

Verify handheld poster selection, deliberate second press and return to the physical HUD on the native candidate.

## 2026-12-15 - WX-04 - Home layout and LCD route

Confirm the real ordered performance cards, user library art, LCD readback and controller travel on an authorized device.

## 2026-12-15 - WX-09 and WX-15 embedded playback focus

Exercise Alt-Tab and controller switching while a real fullscreen clip is pending, playing and naturally complete. Confirm both inactive playback choices and return focus on a designated device.

## 2026-12-15 - WX-18 PlayStation streaming profile isolation

Check real profile binding and registration after client switching, confirm default profile behavior and verify reconnect, display restoration and gamepad control on an authorized device. Synthetic checks provide no live decoding evidence.

## 2026-12-15 - WX-21 Lossless Scaling target lifetime

On an authorized test system confirm the application shortcut, open HUD over a visible game and verify actual scaling state after each explicit activation and deactivation. Verify focus diversion cancels the request.

## 2026-12-15 - WX-07 and WX-09 console panel navigation

Confirm LB/RB text movement and no launch on focus recovery in the installed handheld application. Check real long metadata, mixed DPI and populated collections.

## 2026-12-15 - WX-05, WX-07 and WX-24 telemetry painting

Measure installed UI responsiveness, full display frame delivery and sensor-change workloads on a designated Ally X. Keep host offscreen paint timings separate from actual refresh-rate verification.

## 2026-12-15 - WX-04, WX-06 and WX-07 Home navigation

Compare restored HUD order, controller focus, saved icons and real poster selection on an authorized handheld. Full-surface desktop p95 exceeded 8.33 ms. Measure actual presentation separately.

## 2026-12-15 - WX-09 and WX-15 Home details and trailer playback

The synthetic Home to Watch route is covered for full and micro local files. Complete installed title selection, real controller, restoration and handheld playback acceptance independently.

## 2026-12-15 - WX-11, WX-16 and WX-17 Queue and assignment recovery

WX-11, WX-16 and WX-17 isolated persistence, revocation and catalog recovery verified. Keep physical and deployed restart checks separate.

## 2026-12-15 - WX-11 Media tool identity and provider references

WX-11 upstream audit and desktop executable verification recorded. Confirm actual provider acceptance and any redistribution obligations separately.

## 2026-12-15 - WX-11 Per-source offline permission

WX-11 permission handling verified in isolated fixtures. Keep live provider access and applicable external permission evidence open. Preserve online-only use and local import where download permission is unavailable.

## 2026-12-15 - WX-05 and WX-19 Battery and GPU telemetry

WX-05 and WX-19 fallback semantics verified with controlled inputs. Keep physical sensor accuracy and live overlay validation open.

## 2026-12-15 - WX-04 and WX-20 Full-screen performance profiles

WX-04 and WX-20 profile navigation verified with synthetic inputs. Handheld activation and hardware readback still needed.

## 2026-12-15 - WX-07 and WX-15 Controller access to tabbed settings

WX-07 and WX-15 have isolated coverage of controller navigation through tabbed trailer preferences. Confirm on ROG Ally X and installed build before accepting hardware behavior.

## 2026-12-15 - WX-15 Manual playback and natural completion

WX-15 manual and non-looping decoder paths verified on desktop with generated fixtures. Confirm installed playback and 60/120 Hz presentation separately.

## 2026-12-15 - WX-18 Streaming profile recovery and measurements

WX-18 local persistence and report matching verified. Keep real private streaming, independent provider sessions and handheld UX acceptance open.

## 2026-12-15 - WX-08, WX-09 and WX-24 Controller recovery and Home rendering

Measure the installed application at idle, while navigating a real library and during physical display output. The isolated Home route had faster redraws with higher idle memory. Full application CPU, RAM, frame pacing and actual hardware behavior require separate acceptance.

## 2026-12-15 - WX-04 to WX-06 Home navigation and compact readings

Compare actual Home artwork and active controls on the installed build. Confirm the new profile chips reflect measured device configuration, check telemetry at handheld DPI and collect physical presentation timings. Home still opens specialized settings for deeper edits.

## 2026-12-15 - WX-23 Media session controls

Verify desktop and packaged players, disabled controls, delayed responses and session handoff in a dedicated device session. Keep live playback separate from the synthetic capability tests.

## 2026-12-15 - WX-22 Save comparison and interrupted replacement recovery

Exercise recovery through the installed HUD with a disposable paired share. Verify remote propagation separately from local reconciliation. Keep Ludusavi, Quick Resume and physical sleep evidence separate.

## 2026-12-15 - WX-20 and WX-25 Interrupted boost recovery

Validate interrupted boost recovery on a disposable authorized Windows power plan. Verify startup preserves the reconciled pair. Assess thermal, dynamic power, fan and display behavior separately before device acceptance.

## 2026-12-15 - WX-19 and WX-20 Overlay lifetime and session profiles

Verify rapid toggle and pin behavior on an authorized game. Inspect dynamic power, temperatures, fan response, distinct boost values and power source transitions through session exit. Assess durable recovery after forced termination separately.

## 2026-12-15 - WX-18 and WX-21 Stream and shortcut targets

Validate that switching PC and console sessions never redirects a stale command. On the handheld verify the configured game receives the toggle and check actual enable and disable results in Lossless Scaling.

## 2026-12-15 - WX-12 through WX-16 Local trailer migration

WX-12 to WX-16 now have a linked download-to-playback and path migration test. Keep physical placement, installed controls, authorized providers and Genesis evidence separate.

## 2026-12-15 - WX-06 and WX-15 Pacing and playback cleanup

WX-06 test scheduling jitter was isolated locally. Preserve handheld presentation requirements. WX-15 still requires installed gameplay, audible output and physical controller acceptance.

## 2026-12-15 - WX-06 to WX-08 Sidebar responsiveness and persistence

WX-06 needs physical frame presentation evidence. WX-07 and WX-08 retain physical input and installed preference validation. Sidebar timings do not establish fullscreen media or Genesis acceptance.

## 2026-12-15 - WX-09 Fullscreen titles and navigation

WX-09 has linked shelf and title coverage. Keep physical HUD timing, provider access and separate Genesis acceptance open.

## 2026-12-15 - WX-17 Durable media queue decisions

WX-17 has synthetic bulk checkpoint and replay evidence. Validate installed restart recovery, approved acquisition and console controls separately.

## 2026-12-15 - WX-25 Bounded recovery and diagnostics

WX-25 has synthetic storage and diagnostic evidence. Confirm installed behavior on an authorized test profile and handheld. Keep separate Genesis checks open.

## 2026-12-15 - WX-22 Recovery at save replacement

WX-22 replacement race tested locally. Keep external devices, paired transport, power-loss durability and Ludusavi acceptance open.

## 2026-12-15 - WX-22 Save Sync conflict review

WX-22 local conflict controls are covered. Keep actual Syncthing delivery, Ludusavi restore, physical power behavior and separate Genesis evidence pending.

## 2026-12-15 - WX-18 Streaming PC safeguards

WX-18 has synthetic coverage of private endpoints, profile preservation and paired identity conflicts. Keep live Moonlight, Sunshine, Chiaki-ng, browser handoff and separate Genesis acceptance open.

## 2026-12-15 - WX-07 / WX-28 controller handoff and settings confirmation

Verify native dropdown popup behavior and compatibility with external gamepads after remapping, including held controls during disconnection. Keep generated input evidence separate from physical acceptance.

## 2026-12-15 - WX-19 and WX-21 overlay positioning and shortcut validation

Check visible overlay focus, resizing and position after display reconnect. Use the shortcut twice with a supported real title and verify the external tool state each time. Preserve original device settings.

## 2026-12-15 - WX-04 / WX-28 full-screen Home and capture evidence

WX-04 and WX-28 still require target device visual comparison, real touch and gamepad checks and installed integration. Confirm long translated labels and custom mode names on supported display scales.

## 2026-12-15 - WX-10 through WX-17 local assignment and recovery

Complete live acceptance only with authorized media, profile and target device. Keep source acquisition review separate from offline assignment and decoder verification.

## 2026-12-15 - WX-22 / WX-06 screen-off completion and responsive wake

Confirm responsiveness during physical wake and verify power, keyboard, overlay and profile restoration after rapid off and on cycles.

## 2026-12-15 - WX-16 / WX-25 automatic trailer source recovery

Use provider-authorized materials for live network validation. Preserve the simulated transport regression cases for offline releases.

## 2026-12-15 - WX-08 / WX-25 durable sidebar lock and layout recovery

Inspect pending profile migration and full device layout persistence. Keep Home as the established entry destination.

## 2026-12-15 - WX-22 in managed regression

Keep synthetic recovery in the routine gate and collect independent paired-device evidence separately.

## 2026-12-15 - WinXotic save transfer and restore guards

Verify paired-device propagation with disposable data and inspect external launcher handoff. In-process exclusion only covers games launched and tracked by this library.

## 2026-12-15 - WX-03 and WX-23 comparison

Prioritize verified title handoff and profile restoration. Keep unsupported social, store, guide and provider operations explicitly unverified.

## 2026-12-15 - WX-05 compact telemetry and regression command

WX-05 still needs physical validation of sensor semantics, controller and touch layout changes, persisted selection after restart, and full-process idle and active cost.

## 2026-12-15 - Display controls

Verify target panel identity and readback on the Ally and check physical controller adjustment with rapid repeated input.

## 2026-12-15 - Controller sidebar scrolling

Check physical touch cancellation, DPI scaling, navigation during animation and icon drag behavior on the target handheld.

## 2026-12-15 - CPU Boost controls

Verify physical CPU Boost, AC transitions, battery behavior and the PlayStation streaming tile on Ally before accepting hardware control changes.

## 2026-12-15 - Unified streaming

Verify the merged sidebar, profile isolation and focus on physical hardware. Check Moonlight compatibility with private IP handoff, Chiaki-ng return behavior and browser handoff separately. Validate both DHCP updates and manually migrated private profiles with the installed client.

## 2026-12-15 - Media queue controls

Confirm durable recovery, long queues and actual controller access on a target device before accepting WX-17. The separate --replay test covers only the queue's handling of synthetic saved records.

## 2026-12-15 - Fullscreen startup

Measure real frame timing and check for any remaining flashes on handheld startup, return and display transitions.

## 2026-12-15 - Playnite export videos

Verify a fresh import, both previews and independent replacement in the native UI. Preserve original Playnite files.

## 2026-12-15 - Micro trailer segment and restore

Check existing Playnite conventions and verify segment controls with real gamepad navigation before closing WX-13.

## 2026-12-15 - Lossless Scaling focus and managed validation

Validate WX-21 with an actual game, overlay and handheld controller. Continue to require separate observed results for toggle on and off.

## 2026-12-15 - Recursive discovery

Follow up the WX-09 linked discovery checks with device verification of startup rescans and navigation after import.

## Stage 9 ? Offline media

Retain independent full and micro assignment, playback, provider fallback and retry checks across future releases. Next work includes explicit segment selection and preview, authorized live provider validation and the full controller walkthrough on the ROG Ally X. See TESTING.md for the current evidence boundary.

Only items already recorded in the repository appear here. Nothing on this page is implemented unless the tracker says so.

## Approved objectives

1. **Finish the 3.1.1 line.** Close the sidebar and stability branches into `main` and publish 3.1.1 final.
2. **Complete the completion register on the Ally.** Every `NOT STARTED` row executed once, with the result written down.
3. **Keep the two-repository split.** Private source, public releases with notes and assets only.

## Development priorities

| Priority | Item | State |
|---|---|---|
| 1 | 3.1.1 final release | in progress |
| 2 | Ally audit of battery and HUD rows | not started |
| 3 | Production signing for every public build | configured, key external |
| 4 | Translation refresh in `docs/` (cs-CZ, es-ES, ja-JP, ko-KR, zh-CN) | exists, needs update after 3.1.1 |

## Deferred features

- Exotic Remote host companion, Wake-on-LAN and remote power control — stated as out of scope in the 3.0.0 note.
- Automatic TDP switching per game — not implemented.
- Virtual display management — not implemented.

## Rejected approaches

- Bundling Moonlight, Sunshine, Chiaki-ng, Lossless Scaling or emulators in the package. The user keeps their own, licensed installations.
- Reading or editing another application's settings file beyond the documented read of the Lossless Scaling shortcut.
- Sending any data to a paid AI provider.

## Technical debt

- `main` is behind the 3.1.1 line; merging needs a review.
- The completion register is long and partly unexecuted; it is the single source of truth and must be kept current.
- Upstream review is manual. `scripts/Review-Upstream.ps1` helps but does not replace the review.

### Ally X supervised pass · 2026-12-20

Atmosphere and release packaging remain gated on core acceptance. [Evidence and rollback](docs/GENESIS-SUPERVISED.md)
