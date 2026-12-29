# WinXotic completion register

## Pulse 2.1.6 · 29 December 2026

See [2.1.6 device results](docs/PULSE-VALIDATION.md). Longshot, battery attribution and universal controller isolation remain open.

## 2.1.0-alpha.4 · 21 December 2026

Prerelease only. The automated series and its unresolved issues are recorded in the validation report. The prior stable release remains available.

PASS for in-place portable upgrade on the primary Ally X, all 763 file hashes, two responding startup processes and Vulkan ready. Clean setup, uninstallation and second-device acceptance remain open.

[Release notes](RELEASE-v2.1.0-alpha.4.md) · [Validation](docs/AXIOM-ISOLATED-REGRESSION.md) · [Tracker](TRACKER.md) · [Handoff](HANDOFF.md) · [Changelog](CHANGELOG.md)

## Earlier records


## Automated Ally regression · 2026-12-20

PASS for automated interruption, manual trailer restoration, explicit stop, isolated controller navigation and repeated window lifecycle. Physical validation remains distinct. [Evidence](docs/AXIOM-ISOLATED-REGRESSION.md)

PASS for owner-observed wake, pause, immediate speech, follow-up, interruption and indicator timing in the isolated Ally X panel only. [Test record](docs/AXIOM-HANDHELD.md)

## Ally X companion candidate · 2026-12-20

OPEN · Combined trailer focus, sustained battery, spoken interruption, second-device installation and release checks. [Handheld evidence](docs/AXIOM-HANDHELD.md)

## Ally companion evaluation · 2026-12-20

Observed the installed executable and verified 690cd2e, previous package hashes and real handheld inference. Stage 1 trials are separate from production acceptance. [Evidence](docs/AXIOM-COMPETITION.md)


## Engineering checkpoint · 2026-12-20

No new full-product acceptance recorded. Hardware and synthetic checks are separated in the investigation report. [Local results and rollback](docs/GENESIS-LOCAL.md) | [Earlier evidence](docs/GENESIS-READINESS.md)

Baseline commit: 30fa309ed0375951bffcfed455cbd8b7c93f4418. Each check begins unverified for this development pass. Existing baseline behavior is documented in the linked feature matrix.

[Baseline feature matrix](WINXOTIC-FEATURE-MATRIX.md)

## BAT

UI: Performance → Battery. Source: app/HardwareControl.cs, app/Battery, app/Library. Dependencies: ASUS ACPI, Windows battery class driver and tracked sessions. Approach: Reuse existing samples and aggregate finished sessions.

| ID | Feature and acceptance check | Existing / missing | Automated | Runtime | Hardware | Limitations | Status |
|---|---|---|---|---|---|---|---|
| BAT-001 | Verify Percentage | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-002 | Verify Remaining energy | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-003 | Verify Full capacity | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-004 | Verify Design capacity | Implementation present | See milestone evidence | Pending | Pending | See milestone evidence | IMPLEMENTED |
| BAT-005 | Verify Health | Implementation present | See milestone evidence | Pending | Pending | See milestone evidence | AUTOMATED TEST PASSED |
| BAT-006 | Verify Cycles | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-007 | Verify Voltage | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-008 | Verify Temperature | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-009 | Verify Charge rate | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-010 | Verify Discharge rate | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-011 | Verify Charging completion | Implementation present | See milestone evidence | Pending | Pending | See milestone evidence | AUTOMATED TEST PASSED |
| BAT-012 | Verify Runtime | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-013 | Verify AC status | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-014 | Verify Configured TDP | Implementation present | See milestone evidence | Pending | Pending | See milestone evidence | IMPLEMENTED |
| BAT-015 | Verify Measured APU power | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-016 | Verify System power | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-017 | Verify Session duration | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-018 | Verify Average system draw | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-019 | Verify Average applied TDP | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-020 | Verify Energy consumed | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-021 | Verify Percentage consumed | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-022 | Verify Average FPS | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-023 | Verify Frame-time consistency | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-024 | Verify Average temperature | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-025 | Verify Profile | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-026 | Verify Refresh rate | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-027 | Verify Resolution | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-028 | Verify Frame generation state | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-029 | Verify Full-charge playtime | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-030 | Verify Device and workload separation | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-031 | Verify Retention | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-032 | Verify Reset | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-033 | Verify TDP recommendations | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-034 | Verify Boost recommendations | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-035 | Verify Refresh recommendations | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-036 | Verify Brightness recommendations | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-037 | Verify Decoder recommendations | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-038 | Verify Background recommendations | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-039 | Verify Profile recommendations | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-040 | Verify Configurable target duration | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-041 | Verify Achievability | Implementation present | See milestone evidence | Pending | Pending | See milestone evidence | IMPLEMENTED |
| BAT-042 | Verify Adaptive TDP coordination | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-043 | Verify AC transitions | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-044 | Verify History persistence | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| BAT-045 | Verify Collection disable | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |

## TDP

UI: Performance → Adaptive Performance. Source: app/Ally/AllyControl.cs, app/Mode. Dependencies: ASUS ACPI, AMD telemetry, validated frame data. Approach: Extend the existing controller with guarded ownership and sampled policy.

| ID | Feature and acceptance check | Existing / missing | Automated | Runtime | Hardware | Limitations | Status |
|---|---|---|---|---|---|---|---|
| TDP-001 | Verify Manual priority | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-002 | Verify Dynamic ownership | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-003 | Verify Per-game ownership | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-004 | Verify Streaming ownership | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-005 | Verify CPU Boost | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-006 | Verify Fan curves | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-007 | Verify AC transitions | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-008 | Verify Sleep and resume | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-009 | Verify Game closure | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-010 | Verify Shutdown | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-011 | Verify Master toggle | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-012 | Verify Target FPS | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-013 | Verify Minimum | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-014 | Verify Maximum | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-015 | Verify Temperature ceiling | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-016 | Verify Responsiveness | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-017 | Verify Battery only | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-018 | Verify AC operation | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-019 | Verify Per-game enablement | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-020 | Verify Learning toggle | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-021 | Verify Restoration | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-022 | Verify Reset learned data | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-023 | Verify Battery Saver | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-024 | Verify Balanced | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-025 | Verify Performance | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-026 | Verify Target Playtime | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-027 | Verify Custom | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-028 | Verify Native FPS | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-029 | Verify Presented FPS | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-030 | Verify Frame times | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-031 | Verify GPU use | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-032 | Verify CPU use | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-033 | Verify CPU temperature | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-034 | Verify GPU temperature | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-035 | Verify APU power | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-036 | Verify Battery discharge | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-037 | Verify Throttling | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-038 | Verify AFMF | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-039 | Verify Lossless Scaling | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-040 | Verify Game frame generation | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-041 | Verify External limits | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-042 | Verify Rolling window | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-043 | Verify Gradual adjustments | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-044 | Verify Hysteresis | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-045 | Verify Deadbands | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-046 | Verify Cooldowns | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-047 | Verify Thermal limits | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-048 | Verify Firmware limits | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-049 | Verify Bottlenecks | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-050 | Verify Diminishing returns | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-051 | Verify Missing telemetry | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-052 | Verify Loading | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-053 | Verify Menus | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-054 | Verify Pause | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-055 | Verify Shader compilation | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-056 | Verify Alt-tab | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-057 | Verify FPS dips | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-058 | Verify Streaming issues | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-059 | Verify Learned stable TDP | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-060 | Verify Learned performance curve | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-061 | Verify Learned frame times | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-062 | Verify Learned thermal state | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-063 | Verify Learned power | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-064 | Verify Learning invalidation | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-065 | Verify Per-game reset | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-066 | Verify Streaming decoder strategy | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-067 | Verify 8 W validation | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-068 | Verify Streaming restoration | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| TDP-069 | Verify Disabled overhead | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |

## UPD

UI: App & System → Exotic Update. Source: app/AutoUpdate/AutoUpdateControl.cs, installer. Dependencies: Official GitHub repository, Inno Setup, publisher trust. Approach: Use verified staging, trusted execution and recoverable installation.

| ID | Feature and acceptance check | Existing / missing | Automated | Runtime | Hardware | Limitations | Status |
|---|---|---|---|---|---|---|---|
| UPD-001 | Verify Automatic checks | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-002 | Verify Automatic downloads | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-003 | Verify Idle installation | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-004 | Verify Stable channel | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-005 | Verify Beta channel | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-006 | Verify Release notes | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-007 | Verify Download progress | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-008 | Verify Installation progress | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-009 | Verify History | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-010 | Verify Skip version | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-011 | Verify Re-enable version | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-012 | Verify Restart to update | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-013 | Verify Installer support | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-014 | Verify Portable support | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-015 | Verify Download recovery | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-016 | Verify Install recovery | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-017 | Verify Automatic rollback | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-018 | Verify Configuration preservation | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-019 | Verify Previous version recovery | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-020 | Verify Origin | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-021 | Verify Version compatibility | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-022 | Verify Size | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-023 | Verify SHA-256 | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-024 | Verify Integrity | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-025 | Verify Trusted publisher | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-026 | Verify Independent manifest | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-027 | Verify No unattended untrusted installation | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-028 | Verify Active gameplay protection | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-029 | Verify Streaming protection | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-030 | Verify Save protection | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-031 | Verify Corruption test | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-032 | Verify Interrupted download test | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-033 | Verify Interrupted install test | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| UPD-034 | Verify Failed startup test | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |

## PS

UI: Exotic PlayStation and Performance. Source: app/Streaming/PlayStation*.cs, installer. Dependencies: Verified Chiaki-ng, physical PS4 or PS5. Approach: Prefer supported upstream interfaces and scope any IPC to the current user.

| ID | Feature and acceptance check | Existing / missing | Automated | Runtime | Hardware | Limitations | Status |
|---|---|---|---|---|---|---|---|
| PS-001 | Verify Verify stable upstream | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-002 | Verify Signed or verified provisioning | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-003 | Verify Compatible version detection | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-004 | Verify Backend update checking | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-005 | Verify Safe backend updates | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-006 | Verify Configuration preservation | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-007 | Verify Repair | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-008 | Verify Rollback | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-009 | Verify Cleanup | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-010 | Verify Same-user IPC | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-011 | Verify Upstream fallback | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-012 | Verify Licensing and source | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-013 | Verify Discovery | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-014 | Verify Registered consoles | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-015 | Verify Multiple consoles | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-016 | Verify Wake | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-017 | Verify Automatic wake and connect | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-018 | Verify Quick Connect | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-019 | Verify Reconnect | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-020 | Verify Status | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-021 | Verify Presets | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-022 | Verify Resolution | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-023 | Verify FPS setting | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-024 | Verify Bitrate setting | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-025 | Verify Codec setting | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-026 | Verify Hardware decoder setting | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-027 | Verify Renderer | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-028 | Verify HDR | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-029 | Verify Direct frame mapping | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-030 | Verify Frame pacing | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-031 | Verify Upscaling | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-032 | Verify Audio settings | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-033 | Verify Microphone settings | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-034 | Verify Controller settings | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-035 | Verify Touchpad | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-036 | Verify Motion | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-037 | Verify Advanced settings | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-038 | Verify Secure registration | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-039 | Verify PSN authorization | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-040 | Verify Automatic performance | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-041 | Verify Streaming TDP | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-042 | Verify Boost | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-043 | Verify Refresh | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-044 | Verify Decoder status | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-045 | Verify Live stats | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-046 | Verify Microphone mute | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-047 | Verify Home | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-048 | Verify Disconnect | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-049 | Verify Rest mode | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-050 | Verify Received FPS | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-051 | Verify Rendered FPS | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-052 | Verify Decode latency | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-053 | Verify Network latency | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-054 | Verify Packet loss | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-055 | Verify Dropped frames | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-056 | Verify Measured bitrate | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-057 | Verify Active codec | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-058 | Verify Active decoder | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-059 | Verify Connection quality | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-060 | Verify Physical video | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-061 | Verify Physical audio | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-062 | Verify Physical input | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-063 | Verify Power restoration | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| PS-064 | Verify Refresh restoration | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |

## SYNC

UI: Settings and Game Details. Source: app/Library/ExoticSaveSync.cs, app/Library/SaveSyncPage.cs. Dependencies: Existing Syncthing and established save manifests. Approach: Resolve narrowly scoped saves and use existing authorized transport.

| ID | Feature and acceptance check | Existing / missing | Automated | Runtime | Hardware | Limitations | Status |
|---|---|---|---|---|---|---|---|
| SYNC-001 | Verify Steam discovery | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-002 | Verify Windows executable discovery | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-003 | Verify Standalone discovery | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-004 | Verify Native ports | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-005 | Verify Recompilations | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-006 | Verify ROMs | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-007 | Verify Emulators | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-008 | Verify Custom paths | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-009 | Verify Stable identifiers | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-010 | Verify Uncertain match confirmation | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-011 | Verify Exclude sensitive paths | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-012 | Verify Secure pairing | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-013 | Verify Device management | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-014 | Verify Multiple devices | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-015 | Verify Online status | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-016 | Verify Last successful sync | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-017 | Verify Pending changes | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-018 | Verify Progress | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-019 | Verify Removal | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-020 | Verify Pause | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-021 | Verify Resume | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-022 | Verify Conflict notifications | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-023 | Verify Before launch | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-024 | Verify After closure | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-025 | Verify Offline play | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-026 | Verify Write completion | Bounded file settling before post-game sync | Disposable late write, lock and cancellation passed | Pending | Pending | One mapped file only | AUTOMATED TEST PASSED |
| SYNC-027 | Verify Backups | Implementation present | See milestone evidence | Pending | Pending | See milestone evidence | AUTOMATED TEST PASSED |
| SYNC-028 | Verify Snapshots | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-029 | Verify Manual sync | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-030 | Verify Per-game enablement | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-031 | Verify Global enablement | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-032 | Verify Game Details | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-033 | Verify Active-save protection | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-034 | Verify Hashing | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-035 | Verify Version tracking | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-036 | Verify Concurrent edits | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-037 | Verify Atomic replacement | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-038 | Verify Conflict preservation | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-039 | Verify Manual resolution | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-040 | Verify Simple versioning | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-041 | Verify Staggered versioning | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-042 | Verify Retention | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-043 | Verify Restore | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-044 | Verify Import | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-045 | Verify Export | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-046 | Verify Steam Cloud protection | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-047 | Verify First sync | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-048 | Verify Bidirectional sync | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-049 | Verify Interrupted transfer | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| SYNC-050 | Verify Preserve Syncthing config | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |

## REM

UI: Exotic Remote and Performance. Source: app/Streaming, app/Settings.ExoticRemote.cs. Dependencies: Moonlight, Sunshine and signed host display driver. Approach: Reuse authenticated streaming and add bounded host operations.

| ID | Feature and acceptance check | Existing / missing | Automated | Runtime | Hardware | Limitations | Status |
|---|---|---|---|---|---|---|---|
| REM-001 | Verify MAC discovery | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-002 | Verify Manual MAC | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-003 | Verify Wake diagnostics | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-004 | Verify Retries | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-005 | Verify Wake on launch | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-006 | Verify Sunshine readiness | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-007 | Verify Connect after wake | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-008 | Verify Authenticated private relay | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-009 | Verify Virtual display detection | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-010 | Verify Provisioning | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-011 | Verify Physical selection | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-012 | Verify Virtual selection | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-013 | Verify Activation | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-014 | Verify Match resolution | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-015 | Verify Match refresh | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-016 | Verify Custom resolution | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-017 | Verify Custom refresh | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-018 | Verify HDR | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-019 | Verify Headless | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-020 | Verify Monitor off | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-021 | Verify Normal display restore | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-022 | Verify Unexpected disconnect | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-023 | Verify Host restart recovery | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-024 | Verify Failed display recovery | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-025 | Verify Preserve Sunshine config | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-026 | Verify Low-wattage profile | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-027 | Verify Real telemetry | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-028 | Verify Power restoration | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-029 | Verify Streaming through virtual display | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-030 | Verify Existing host connection | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REM-031 | Verify LAN wake | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |

## THEME

UI: Appearance → Cosmic Community. Source: app/Library/CommunityThemesPage.cs, app/Library/CosmicAppearance*.cs. Dependencies: Validated JSON catalog, existing renderer. Approach: Extend catalog and retain data-only theme validation.

| ID | Feature and acceptance check | Existing / missing | Automated | Runtime | Hardware | Limitations | Status |
|---|---|---|---|---|---|---|---|
| THEME-001 | Verify Search | Implementation present | See milestone evidence | Pending | Pending | See milestone evidence | IMPLEMENTED |
| THEME-002 | Verify Categories | Implementation present | See milestone evidence | Pending | Pending | See milestone evidence | AUTOMATED TEST PASSED |
| THEME-003 | Verify Featured | Implementation present | See milestone evidence | Pending | Pending | See milestone evidence | IMPLEMENTED |
| THEME-004 | Verify Recent | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-005 | Verify Author | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-006 | Verify Descriptions | Implementation present | See milestone evidence | Pending | Pending | See milestone evidence | IMPLEMENTED |
| THEME-007 | Verify Compatibility | Implementation present | See milestone evidence | Pending | Pending | See milestone evidence | IMPLEMENTED |
| THEME-008 | Verify Version | Implementation present | See milestone evidence | Pending | Pending | See milestone evidence | AUTOMATED TEST PASSED |
| THEME-009 | Verify Preview images | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-010 | Verify Lazy previews | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-011 | Verify Installed detection | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-012 | Verify Update detection | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-013 | Verify Version comparison | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-014 | Verify Install | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-015 | Verify Apply | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-016 | Verify Update | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-017 | Verify Customize | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-018 | Verify Duplicate | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-019 | Verify Remove | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-020 | Verify Restore previous | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-021 | Verify Import | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-022 | Verify Export | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-023 | Verify Submission | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-024 | Verify Reject executable content | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-025 | Verify Reject unsafe paths | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-026 | Verify Reject shaders | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-027 | Verify Reject oversized assets | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-028 | Verify Reject invalid JSON | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-029 | Verify Reject unsupported values | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-030 | Verify Safe reset | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-031 | Verify Cached versioned catalog | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-032 | Verify Offline cache | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| THEME-033 | Verify Persistence | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |

## HUD

UI: Performance and Command Center. Source: app/Settings.Cosmic*.cs. Dependencies: Existing HUD and settings. Approach: Expose supported state through existing controls.

| ID | Feature and acceptance check | Existing / missing | Automated | Runtime | Hardware | Limitations | Status |
|---|---|---|---|---|---|---|---|
| HUD-001 | Verify Adaptive toggle | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-002 | Verify Target FPS | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-003 | Verify Current TDP | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-004 | Verify TDP bounds | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-005 | Verify Mode | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-006 | Verify Temperature ceiling | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-007 | Verify State | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-008 | Verify Advanced settings | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-009 | Verify Battery percentage | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-010 | Verify System discharge | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-011 | Verify Remaining playtime | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-012 | Verify Target Playtime | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-013 | Verify Recommendations | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-014 | Verify Battery details | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-015 | Verify History | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-016 | Verify Contextual optimization | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-017 | Verify Streaming TDP | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-018 | Verify Boost | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-019 | Verify Quality | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-020 | Verify Refresh match | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-021 | Verify Virtual display | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-022 | Verify Decoder status | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-023 | Verify Telemetry | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-024 | Verify Session actions | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-025 | Verify Gaming Priority | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-026 | Verify Pause downloads | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-027 | Verify Pause sync | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-028 | Verify Resume | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-029 | Verify Activity status | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-030 | Verify Controller navigation | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-031 | Verify Compact layouts | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| HUD-032 | Verify Editable transparency | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |

## REG

UI: Application-wide. Source: app, installer. Dependencies: Supported test devices and backends. Approach: Run isolated and physical regression checks.

| ID | Feature and acceptance check | Existing / missing | Automated | Runtime | Hardware | Limitations | Status |
|---|---|---|---|---|---|---|---|
| REG-001 | Verify Detection | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-002 | Verify ACPI | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-003 | Verify Profiles | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-004 | Verify Per-game profiles | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-005 | Verify AC switching | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-006 | Verify CPU power | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-007 | Verify TDP | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-008 | Verify Dynamic TDP | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-009 | Verify Fans | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-010 | Verify Thermals | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-011 | Verify Boost | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-012 | Verify Charge limit | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-013 | Verify Monitoring | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-014 | Verify GPU modes | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-015 | Verify Resolution | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-016 | Verify Refresh | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-017 | Verify Brightness | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-018 | Verify RGB | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-019 | Verify Peripherals | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-020 | Verify Mappings | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-021 | Verify Paddles | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-022 | Verify Mouse | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-023 | Verify AFMF | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-024 | Verify RSR | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-025 | Verify RIS | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-026 | Verify FPS limit | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-027 | Verify Alt+S | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-028 | Verify Console Mode | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-029 | Verify Cosmic Live | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-030 | Verify Cosmic Depth | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-031 | Verify Transparency | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-032 | Verify Reduced motion | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-033 | Verify Themes | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-034 | Verify Fullscreen library | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-035 | Verify Recent shelf | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-036 | Verify Favorites | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-037 | Verify Collections | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-038 | Verify Search | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-039 | Verify Filters | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-040 | Verify Details | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-041 | Verify Launch | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-042 | Verify Steam | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-043 | Verify Standalone | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-044 | Verify ROM | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-045 | Verify Recursive scan | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-046 | Verify Emulator detection | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-047 | Verify Automatic configuration | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-048 | Verify Disc grouping | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-049 | Verify Duplicates | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-050 | Verify Metadata | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-051 | Verify Artwork | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-052 | Verify Trailer retrieval | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-053 | Verify FFmpeg | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-054 | Verify Trailer playback | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-055 | Verify Cache | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-056 | Verify Back | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-057 | Verify Bottom actions | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-058 | Verify Glyphs | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-059 | Verify Trailer idle | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-060 | Verify Carousel restoration | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-061 | Verify Return after game | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-062 | Verify Setup | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-063 | Verify Portable | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-064 | Verify Version metadata | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-065 | Verify Startup | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| REG-066 | Verify Legacy version label | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |

## RES

UI: Application-wide. Source: app/BackgroundActivity.cs, app/HardwareControl.cs and managed backends. Dependencies: Comparable runtime workloads. Approach: Measure the full process tree and reuse existing lifecycle.

| ID | Feature and acceptance check | Existing / missing | Automated | Runtime | Hardware | Limitations | Status |
|---|---|---|---|---|---|---|---|
| RES-001 | Verify Shared telemetry | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-002 | Verify Shared process tracking | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-003 | Verify Shared settings | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-004 | Verify Shared coordinator | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-005 | Verify Shared rendering | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-006 | Verify Lazy initialization | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-007 | Verify Event scheduling | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-008 | Verify Bounded concurrency | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-009 | Verify Cancellation | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-010 | Verify Sampling | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-011 | Verify Compact storage | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-012 | Verify Caching | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-013 | Verify No duplicate polling | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-014 | Verify No unnecessary workers | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-015 | Verify Bounded disk writes | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-016 | Verify Hidden rendering | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-017 | Verify Bounded networking | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-018 | Verify No duplicate backend | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-019 | Verify Disabled worker cleanup | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-020 | Verify Gameplay deferral | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-021 | Verify Critical saves | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-022 | Verify Streaming protection | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-023 | Verify Process-tree resource measurements | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |
| RES-024 | Verify Reproducible tests | Baseline matrix / audit pending | Pending | Pending | Pending | Pending audit | NOT STARTED |

## Milestone evidence

- Battery health and charge-to-limit estimates passed calculation checks, including missing capacity and a battery already past the configured charge limit. Physical values and the HUD are unverified.
- Theme catalog revisions and categories parsed, and invalid revisions were rejected. Catalog filter interaction and offline UI are unverified.
- On disposable files, an active writer prevented settling and cancellation propagated. The existing save transfer and preservation harness also passed. Cross-device Syncthing remains unverified.
- Connected and PlayStation harnesses passed on this compiled candidate. Neither established a live hardware stream.

## Production refinement v3.1.0-beta.2

- Stale stream cleanup, disposed process state, valid backup precedence, atomic settings replacement, theme preview enablement, reduced-motion preview, and hidden frame timer stop passed isolated runtime checks.
- The real release catalog and existing disposable save, theme, Wake-on-LAN packet, and Chiaki configuration regression suites passed.
- The performance report records the baseline and candidate renderer benchmark and installed baseline idle sample. Whole-application candidate measurements, physical wake and reconnect, hardware controller behavior, and driver recovery are still pending.

## Master integration checkpoints

- Verified baseline bundle at 35695ca and reviewed pinned upstream source and release metadata.
- Development checks passed for native unsigned-installer rejection, RecompLauncher record and existing binary discovery, Epic manifest discovery and launch action construction, shared library state, and Longshot official stable/nightly lookup.
- Added Smart Library, Recompiled Games and Sync Save destinations to the existing HUD. Visual/controller checks on these destinations and full storefront, Quick Resume and save discovery implementation remain open.
- Production signing must pass on the enrolled runner before a production package is published or installed. See WINXOTIC-SIGNING.md.

### Ally X supervised pass · 2026-12-20

Recent speaker output confirmed on Ally X. Release acceptance is still open. [Evidence and rollback](docs/GENESIS-SUPERVISED.md)
