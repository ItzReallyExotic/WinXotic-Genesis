# WinXotic real-world validation report

Validation date: December 9, 2026. Installed baseline: **3.1.1-rc.1**, primary ROG Ally X. The compatibility changes were first tested in an isolated Debug payload, then compiled, packaged and retested in Release mode as 3.1.1-rc.2.

**Release decision: HOLD.** Protected gameplay, three-device offline and conflict recovery, and the tray-idle RAM target have yet to be verified. The separate 3.1.1-rc.2 Release-mode candidate was installed and verified on the primary Ally. Stable promotion remains on hold.

## Checkpoint and evidence

**PASS** — Verified source bundle with all 17 refs and complete history. The adjacent working-tree patch captures pending edits relative to HEAD, and the controller patch preserves the exact pre-audit delta. No user config, catalog, real saves or existing releases were modified.

Evidence directory beside the repository: `Validation-20261209-145652`. Files include `source.bundle`, `working.patch`, `ally-idle.txt`, `ally-idle.csv`, `navigation-perf.csv`, `live-state.txt`, `syncthing-status.txt`, `regression.txt`, `sidebar.txt`, `integrations.txt`, and the disposable fixture source. To recover source, clone the bundle into a separate directory, check out the recorded baseline `ff48250`, then apply `working.patch`.

## Anti-cheat and process behavior

| Concern | Result | Implementation finding |
| --- | --- | --- |
| DLL injection, cross-process memory, DirectX/Vulkan rendering hooks | PARTIALLY VERIFIED | Static search and focused call-path review found no injection, remote memory read/write or rendering hook in the checked FPS, controller and HUD paths. This does not establish behavior of external apps, drivers or every transitive binary. |
| FPS | PARTIALLY VERIFIED | `EtwFpsMonitor` consumes Windows graphics present events via external ETW and filters by PID. The hardware overlay uses an independent WinForms window and out-of-context foreground WinEvents. Protected-game FPS was not exercised. [Microsoft ETW](https://learn.microsoft.com/en-us/windows/win32/etw/about-event-tracing) |
| Latency and system metrics | PARTIALLY VERIFIED | The reviewed network, host and decode latency measurements come from the Moonlight session backend. ASUS hardware, Windows and AMD ADLX are separate paths. No calibration or protected-game measurements were made. |
| Controller and hotkeys | PARTIALLY VERIFIED | The WinXotic navigation path polls XInput and uses focus ownership. Inherited global shortcuts use RegisterHotKey. Lossless Scaling explicitly sends a configured key chord with SendInput, which is distinct from normal navigation. Physical controller and overlay combinations still need testing. |
| Process manipulation | PASS | Confirmed by source review that Quick Resume can open and suspend a tracked game process. The existing worker resumes the game when its control pipe closes. Compatibility mode blocks manual and sleep-triggered suspension before the worker starts and releases an existing suspension when enabled. No protected game was targeted in tests. |
| Compatibility mode | PARTIALLY VERIFIED | Added an opt-in setting in Settings → HUD and overlay. It stops the hardware overlay and its ETW path, blocks overlay activation, pauses Quick Resume and suppresses the WinXotic-generated Lossless Scaling chord. Overlay preference is retained. The ordinary HUD and other controls remain available. Tests verified overlay gating, preference restore and timers not starting a suspension worker. Live ETW teardown, synthetic shortcut suppression and persistence across a production restart were inspected in code and still need hands-on testing. |
| Vendor acceptance | NOT TESTED | No anti-cheat service, binaries or policies were modified. Vendor policy and title-specific runtime behavior determine practical compatibility. [BattlEye FAQ](https://www.battleye.com/support/faq/) · [Activision enforcement policy](https://support.activision.com/articles/call-of-duty-security-and-enforcement-policy) · [Valve VAC](https://help.steampowered.com/en/faqs/view/571A-97DA-70E9-FF74) |

### Protected-game manual matrix

For each installed, authorized title, record game build, launcher, protection enabled, Windows and GPU driver versions, display mode, and connected controllers. First record the native-launch baseline. Repeat via WinXotic with Compatibility Mode enabled, confirm ordinary HUD open and dismiss, confirm the hardware overlay and Quick Resume stay off, and record gameplay, FPS availability, warnings, crashes and unexpected disconnects. Test optional monitoring separately only in a scenario and runtime configuration permitted by the publisher. Stop at the first anti-cheat warning or unexplained kick and preserve the timestamp and local logs. Never change protection settings to make a test pass.

| Title | Protection to confirm at test time | Local catalog evidence | Protected launch and gameplay |
| --- | --- | --- | --- |
| Fortnite | Easy Anti-Cheat or title-selected protection | No matching catalog entry | NOT TESTED |
| Elden Ring | Easy Anti-Cheat | Catalog name matched, installation not verified | NOT TESTED |
| GTA Online | BattlEye | Grand Theft Auto catalog name matched, edition and installation not verified | NOT TESTED |
| Rainbow Six Siege | BattlEye or title-selected protection | No matching catalog entry | NOT TESTED |
| Valorant | Vanguard | No matching catalog entry | NOT TESTED |
| Call of Duty: Warzone | RICOCHET | No matching catalog entry | NOT TESTED |
| Counter-Strike 2 | VAC | No matching catalog entry | NOT TESTED |

## Save synchronization

WinXotic's implemented path is **Exotic Sync with Syncthing**. It reconciles a manually mapped, local single save against an exchange file in a send-and-receive folder. Transferring that exchange file between devices is Syncthing's responsibility. Local state uses content hashes, guarded replacements and backup snapshots. Ludusavi is documented as an upstream reference. No native Ludusavi execution or manifest-backed discovery was found.

| Scenario | Result | Evidence or next test |
| --- | --- | --- |
| Automatic save detection and identification | FAIL | Automatic Ludusavi discovery is absent. Current UI requires a manually chosen save file, folder ID and shared filename. Real Steam, ROM and multi-file save mapping is unverified. |
| Exchange copies and duplicate prevention | PASS | Three independent disposable local paths reconciled against one exchange fixture. Identical content produced no duplicate backup. This fixture did not simulate network delivery. |
| Simultaneous edits and explicit resolution | PASS | Two diverging edits remained intact when conflict was reported. Explicit selection applied the chosen version and kept the previous content. A disposable Syncthing conflict marker blocked reconciliation. |
| Interrupted transfer and pause recovery | PARTIALLY VERIFIED | Cancellation prevented replacement in the local fixture. On the primary Ally, temporarily pausing only the scratch share blocked SyncAsync and preserved both disposable file hashes. Resuming it allowed a fresh WinXotic test process to synchronize the same revision. Mid-copy interruption, Wi-Fi interruption and filesystem failure remain untested. |
| Corrupted or incomplete game saves | PARTIALLY VERIFIED | Source review confirms staged copy hash checks and target hash rechecks. There is no game-specific validation of a save that is already corrupt. No corrupted real or disposable game-format save was propagated. |
| Backups and restoration | PARTIALLY VERIFIED | Explicit resolution retained both versions in content-addressed backup files. Restoring a known revision through the product and after a system restart was not exercised. |
| Syncthing delivery from the primary Ally to both peers | PASS | WinXotic SyncAsync published a fresh 129-byte disposable revision to the isolated scratch share. The primary source and exchange SHA-256 matched. The primary indexed the new revision, and both the desktop and second Ally reported the share valid, 100% complete, with zero items and bytes needed. Remote file hashes were not read independently. No real game save or existing share was changed. |
| Three-device reverse sync, disconnect and recovery | NOT TESTED | The successful transfer began on the primary Ally. Peer-originated edits, offline reconnection, network interruption, simultaneous physical-device writes and restart recovery remain untested. |
| Application restart and system restart | PARTIALLY VERIFIED | A fresh WinXotic test process with a disposable mapping synced after the scratch share resumed. Persistent mapping and hash state after production restart, and system reboot recovery, remain untested. |

For the remaining three-device recovery tests, keep the desktop and both Allies online and reuse the isolated scratch send-and-receive folder. Map a different local scratch save path on each device to one unique exchanged file. Compare SHA-256 after each hop, edit concurrently with a peer disconnected, reconnect, verify all original versions and conflict copies survive, cancel a large transfer, retry, then verify snapshots and restore a chosen version. Keep Steam Cloud and actual game progress outside the fixture. [Syncthing synchronization behavior](https://docs.syncthing.net/users/syncing.html)

## Integrations and recovery

| Concern | Result | Evidence |
| --- | --- | --- |
| G-Helper-derived hardware controls | PARTIALLY VERIFIED | HUD smoke suite opened all 14 destinations and all eight Performance categories. No live fan curve, power control ownership conflict, driver change or hardware writer stress test was performed. |
| Playnite-related media | PARTIALLY VERIFIED | Playnite metadata extensions are a reference. WinXotic's own queue passed cooldown handling, stale override fallback, and corrupt-trailer rejection. Coexistence with a live Playnite installation was not exercised. |
| Scarlett and Recomp Launcher | PARTIALLY VERIFIED | Quick Resume gating passed before any process suspension. Recomp route opened. Launcher import lifecycle and coexistence with Scarlett, Recomp Launcher and other power managers were not exercised. |
| Moonlight and Sunshine | PARTIALLY VERIFIED | Valid discovery fixture accepted, truncated reply rejected, launch arguments kept separated and preserved 120 Hz. Live pairing, disconnect, retries, and child process cleanup on network loss remain untested. |
| Chiaki-ng | PARTIALLY VERIFIED | Native invocation arguments constructed without connecting. Registration, remote playback and cable or Wi-Fi interruption remain untested. |
| yt-dlp, FFmpeg, FFprobe and dependency recovery | PASS | Fixture rejected missing checksums and retained the existing tool after cancellation, fell back from a stale FFmpeg override, generated and decoded a micro trailer and rejected a corrupt full trailer. A live upstream upgrade and compatibility sweep remain untested. |
| Metadata providers | PARTIALLY VERIFIED | Provider cooldown remains queued without consuming retries and reports retry timing. Live provider credentials, rate limits and current provider outages were outside the fixture. |
| Emulator and ROM management | PARTIALLY VERIFIED | Library and picker routes passed and selections restored. Individual emulator launch, exotic paths and live bulk imports were not exercised in this audit. |
| Queue cancellation and cleanup | PASS | Staging excluded from finished cache. Exact storage limit accepted. Canceling during initial scheduling did not run the job or leave a stale failure checkpoint. |
| Streaming interruption and game crashes | NOT TESTED | Exercise authorized scratch streams and a controlled disposable process exit. Record child process cleanup and confirm there is no automatic reconnect loop. |
| App hang, forced exit and system interruption | NOT TESTED | Run fault injection against an isolated profile, verify durable diagnostics and recovery, and check for duplicate processes. Existing diagnostics and retry paths were preserved. No speculative restart mechanism was added. |

## Performance and configuration

Measured Ally configuration: Windows 11 Home build 26300, AMD Radeon driver 32.0.32015.14001, 1920×1080, 16 logical processors. RAM figures are MiB. CPU is normalized to total logical processor capacity.

| Workload | Result | Measurement |
| --- | --- | --- |
| Installed running WinXotic | PARTIALLY VERIFIED | 31 observations over about 30 seconds. Mean working set 221.50 MiB, peak 227.01 MiB, mean private memory 175.62 MiB, CPU 0.1578%, handles 772 → 788. A main window handle was present, the hardware overlay preference was off, and the sample did not establish a tray-only state or an idle media queue. The memory in this sample exceeded the 85–90 MiB target. The short handle count change does not establish a leak. |
| Repeatable fullscreen navigation, before | PASS | Two isolated Debug runs with 20 enter/return cycles each. Sampled peak working sets 108.55 and 110.14 MiB, elapsed 8.64 and 9.47 seconds. |
| Repeatable fullscreen navigation, after | PASS | Identical test on the compatibility candidate. Sampled peaks 110.59 and 109.07 MiB, elapsed 8.71 and 8.89 seconds. The two short runs per configuration overlap in memory and timing and do not establish a regression or improvement. These include the test harness. |
| HUD open | PASS | A repeat 31-sample observation on the installed Ally process verified the HUD was visible and foreground throughout. Mean and peak working set 221.72 MiB, mean private memory 176.09 MiB, whole-system-normalized CPU 0.0579%, handles 783 to 783. |
| Tray-only idle | NOT TESTED | Establish a window-state-verified baseline after the queue settles. The open-HUD observations cannot establish whether the 85–90 MiB tray-idle target is met. |
| Trailer playback, launch, save sync, remote streaming and bulk import | PARTIALLY VERIFIED | Functional micro-trailer and local reconciliation tests passed. No workload-specific resource benchmark was recorded. Live game launch, streaming and bulk-import resource profiles remain unmeasured. |
| Extended gaming and leak detection | NOT TESTED | Record one-hour samples of working set, private bytes, handles and child processes, and compare return-to-idle. |
| Driver, Windows, scaling, resolutions and handheld coverage | PARTIALLY VERIFIED | One physical Ally configuration and simulated 1920×1080 fullscreen plus a short sidebar viewport were exercised. Additional AMD drivers, DPI, controllers, hardware and competing overlays need controlled runs. |

## Regression results and next release gate

**PASS** — Two isolated Debug compilations completed with zero warnings and errors. Directional stick tests, row edges, confirm, nested picker Back, 20 repeated fullscreen routes, 14 HUD destinations, eight Performance categories, sidebar drag/touch fixtures, persisted sidebar layout, media recovery and disposable conflict checks passed. The first sidebar run lacked its isolated configuration directory. Creating that fixture directory resolved the test setup failure and the complete suite passed on rerun.

**PASS** — Rechecked the primary Ally and both release endpoints. The installed and running build is 3.1.1-rc.1. The public latest stable remains v3.1.0 and the private latest stable remains v3.0.1. Each repository still has the separate v3.1.1-rc.1 prerelease with three assets.

**NOT TESTED** — No stable deployment or public update was attempted. Before promotion, complete authorized protected gameplay and three-device recovery, establish a controlled tray-idle benchmark, verify the compatibility UI and live ETW and shortcut gates after restart, and run the signed updater path. The private repository reported zero self-hosted signing runners at the final check.


## 3.1.1-rc.2 Release-mode verification

**PASS** — Built the Windows x64 self-contained Release candidate with warnings treated as errors. The Release payload passed compatibility gating, disposable save reconciliation, controller direction, 20 fullscreen transitions, all 14 HUD destinations, sidebar persistence, FFmpeg/FFprobe validation, and the integration fixtures above.

**PASS** — Replaced the app files at the primary Ally's existing startup location, retained a recoverable 3.1.1-rc.1 backup and preserved the user's configured library and saves. Verified the startup task launched 3.1.1-rc.2 and that the four installed app files matched the tested payload by SHA-256.

**NOT TESTED** — The installed RC.2 is unsigned. Protected matches, tray-only idle, full three-device offline recovery and a signed update remain open.