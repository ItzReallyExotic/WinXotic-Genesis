# Genesis engineering checkpoint · 2026-12-20

Historical snapshot before the controlled local upgrade. See [current evidence and rollback](GENESIS-LOCAL.md) for updated installation, AMD, media, navigation and Axiom results.

**Release blocked.** Stage 0 recorded. Stage 1 inventory and Stage 2 stabilization remain open. Subsystem tests below were targeted crash and integration checks. They do not certify Stages 3–8. Atmosphere (Stage 9) and RC (Stage 10) have not started.

## Provenance and rollback

Clean releases/v2.0.0-stable-20261218 at c3214636216eac21c47964f6985a1b4db733ea19. Local branch repair/genesis-20261220. Last application and test commit b0ac6b0081e28344a0b2a284a2cad51cf30dfe24. The documentation checkpoint is identified by local tag genesis-investigation-20261220. Resolve its exact SHA with git rev-parse genesis-investigation-20261220. See [baseline](GENESIS-BASELINE.md), [matrix](GENESIS-MATRIX.md) and [commands](GENESIS-COMMANDS.md). No package or dependency versions changed.

To inspect the original without disturbing repairs, run git worktree add --detach ../GenesisOriginal safety/genesis-20261220 from this repository. For a branch rollback, preserve current edits separately and switch to safety/genesis-20261220 with a clean tree. No installer rollback is necessary. Do not start both versions at once. The installed tray predates the new instance protocol.

## Freebuff and prior implementation audit

Recent history uses a shared author identity. Attribution to an individual agent is unverified. Compared f2a466b through c321463 and indexed 323 C# files. The index is a triage aid. Individual behavior, older commits, visual acceptance and every dependency have not been fully audited. Existing work under 5fb6a05, bf332e0, ff12f38 and 7a88df0 was retained. No repository reset, restoration of obsolete UI, new providers or changes to remote services. Existing platforms, carousel, branding, catalog, stream profiles, hardware controls, local inference and dual video remain in source. Their presence does not establish compatibility.

## Crash evidence and repair

* Ten retained HUD reports cite GetCurrentThreadId from user32. Source already uses kernel32. Two menu reports point to CloseNativePanel, already null guarded. These predate the installed DLL timestamp. Do not ascribe these historical fixes to this pass.
* Two .NET events implicate GetFeatureState during the AMD refresh worker. Windows recorded an access violation in coreclr.dll and a separate AppHangB1. This is not evidence of a missing core DLL. No conclusive driver dump or hang stack. No matching missing-core message in the two application logs inspected.
* Refresh excluded other refresh workers but fullscreen and toggle calls bypassed it. Each native export initializes and terminates ADLX. The mixed-call fixture rejected 319/320 calls before serialization and 0/320 afterward. Nine read-only installed-bridge calls on RC72LA took 77–94 ms each. AFMF supported and enabled, RSR and RIS supported and disabled. No hardware writes. This proves an overlap defect and its mitigation, not that the access violation is resolved. Fullscreen feature reads still run synchronously. Driver isolation and sustained device tests remain open.
* The old tray path killed processes by executable name, with a command-line exception for the agent. Replaced it with a session mutex and separate activation events. Agent, helper and guard entry points stay separate. The HUD startup route now has one opener. Isolated test passed 32 child launches including 11 HUD and 10 console signals. Actual elevated relaunch, upgrade from the installed version and simultaneous hotkey input remain unverified.
* Diagnostic reports keep up to 16 recent navigation entries, build module ID, process, OS, working set, GDI count, exception types, HRESULTs and bounded frames. Existing 12-report pruning retained. Exception messages and Data are excluded. Historical voice-event redaction is best effort. Existing files, history and backups were not scrubbed. Do not share logs without inspection.

## Axiom, privacy and measurements

The installed agent was active in standby with its wake engine loaded and LLM unloaded. Default Realtek capture was Windows-muted in all three roles. Frames arrived with zero signal. No transition in 65 seconds of observation. No real voice result is claimed. Founder chose synthetic audio only. Windows mute and installed settings were left alone.

Local KWS and priority detector precede segmentation. A two-second standby pre-roll exists in memory. The command guard requires activation before ASR. The five-second follow-up authorization could expire during CPU recognition. Captured requests now advance atomically to a bounded processing phase. A stale, expired or stopped token cannot rearm itself. Input silence is signaled after five seconds of exact zero samples. Hands-free startup and supervision now respect manual mode. Manual recording checks microphone permission and cancels on panel close. Independent standby still follows existing background policy.

Two older winxotic-utterance WAVs were found in TEMP by metadata only and left unchanged. Hands-free first and second passes now consume 16 kHz samples directly. Push-to-talk still uses a temporary WAV with cleanup and needs abnormal-exit testing. Removed transcript, reply, raw game query and exception-message logging from the inspected assistant paths. The installed version can still log text. A legacy opt-in model download, local SAPI fallback and inference failure paths need end-to-end review.

* Four historical acknowledgement start entries were 2343, 265, 266 and 390 ms. They measure playback submission, not acoustic onset. No controlled before/after acknowledgement or model speedup measured.
* Synthetic SAPI clips repeated 30 times each detected 30 wake phrases, 30 priority stops and zero hits on 30 neutral clips. Identical repeated fixtures cannot estimate real false-positive rates. No 30-cycle end-to-end acceptance. Synthetic PCM recognition of the time request succeeded. First run took 5911/6579 ms for base/small, later 1273/3658 ms under different load. Variability prevents a speedup claim.
* Mute and mode exclusions, 20 virtual capture shutdown cycles, 30 immediate acknowledgement cancellation requests and invalid output cleanup passed in a disposable profile. An MmException was induced deliberately. Output ownership and disposal were repaired. No live cancellation, agent IPC mute delivery, Bluetooth changes, wake after resume or model-interruption acceptance.
* Final offline checks passed for diagnostics, authorization 15/15, intent router 243/243, matcher 38/38, segmenter 10/10 and analyzer. These do not execute game launches or consequential controls.

## Windows, media and regression

* Real Genesis WPF/WinForms host with a disposable config, synthetic game and no live mic passed 10 show/resize/hide/show/close cycles per run. The last retention check found 0 of 9 earlier windows reachable after forced GC. Last observed working set grew from 206102528 to 275226624 bytes over 10 rounds. Longer memory profiling needed. No full tray-to-HUD, touch, controller or pixel-level validation.
* A failing micro-to-full handoff exposed one confirmed start and two controls while HasRequest was false. ActiveX disposal can dispatch messages. The request now stays owned throughout teardown and a newer request supersedes stale callbacks. Five consecutive offline player runs exited 0 after the change. Added a control-removal assertion. The prior migration test expected stale playback despite assignment removal. It now checks immediate stop, inability to replay and explicit stop after restoration. TrailerRoute lacked Axiom UI adapters. Added test-only adapters excluding agent startup.
* Offline bulk 13, interruption 11, reassignment 5, alias handling 6, migration 32 and TrailerRoute activation 54 checks passed. Windows decoded generated local clips. These paths include legacy playback code. Live Steam and YouTube imports, actual provider associations, dual Genesis audio and persistence after restart remain unproven. No live download was authorized.
* Nine managed suites passed at baseline and final checkpoint, 240 checks each. Includes source assertions and simulated fixtures. Prior test failures and missing references are recorded above. No full suite against user data. No desktop, sleep/wake, controller disconnect, real ROM, hardware write, streaming login or network interruption acceptance.

## Performance and build

Installed hidden tray and muted agent observed for 180.65 seconds, 37 samples each, zero negative Responding flags. Tray CPU 0.53125 s, working set 38289408 to 28229632 bytes, handles 724 to 723. Agent CPU 8.8125 s, working set 57131008 to 51638272 bytes, handles 453 to 430. Concurrent builds make this unsuitable for battery comparison. Historical interface ready times 1501, 1150, 1089 and 5334 ms. No paired improvement in CPU, battery, GPU, VRAM, startup, FPS or touch latency established. No extended active soak. Atmosphere overhead unmeasured.

Clean framework-dependent Release x64 build exited 0 using cached packages, local ADLX SDK and existing ignored Whisper/Qwen model assets. Three MSB8029 native warnings about the temporary build path. Managed summary zero warnings and errors. The build output is temporary, not installed or distributed.

- %TEMP%\GenesisValidation-b0ac6b0\app\bin\x64\Release\net10.0-windows10.0.19041.0\WinXoticGenesis.exe
- EXE SHA256 F11619198660E94B2321C4E7400DC602536F1522F1762AC07FBC6F9712490576
- DLL SHA256 23C6FF6BD09FB330EB25DDCEC22294D32DE934F635BAA7A5CB30911FB4CB02C6
- Build log %TEMP%\GenesisBuildb0ac6b0.log. No new installer, RC, public release or push.

## Next steps

1. Complete per-feature audit and isolate the historical hang and native failure. Exercise real startup, tray handoff, Side Hub and fullscreen on a controlled test installation with the installed version closed.
2. Profile longer active and idle runs and complete device, resume, controller, touch and desktop acceptance. Keep synthetic-only voice tests until the founder changes that instruction.
3. Finish voice and media validation, including authorized provider tests, then the remaining matrix and pre-Atmosphere regression. Keep release gates closed.

## Application, test and initial report files
- app/AmdGraphicsFeatures.cs
- app/Helpers/Logger.cs
- app/Helpers/ProcessHelper.cs
- app/Helpers/TrayInstance.cs
- app/Intelligence/AudioServices.cs
- app/Intelligence/AxiomAgentHost.cs
- app/Intelligence/AxiomAgentRuntime.cs
- app/Intelligence/AxiomBridge.cs
- app/Intelligence/AxiomGameLauncher.cs
- app/Intelligence/AxiomIpc.cs
- app/Intelligence/IntelligenceContracts.cs
- app/Intelligence/IntelligencePanel.cs
- app/Intelligence/IntelligenceService.Conversation.cs
- app/Intelligence/IntelligenceService.cs
- app/Intelligence/WakeWordEngine.cs
- app/Intelligence/WhisperRecognizer.cs
- app/Library/LibraryTrailer.cs
- app/Program.cs
- app/Settings.Intelligence.cs
- app/Settings.cs
- docs/GENESIS-BASELINE.md
- docs/GENESIS-MATRIX.md
- tests/AdlxConcurrency/AdlxConcurrency.csproj
- tests/AdlxConcurrency/Program.cs
- tests/AdlxConcurrency/Run.ps1
- tests/AdlxConcurrency/fixture.cpp
- tests/IntelligenceSystem/GenesisWindowTests.cs
- tests/IntelligenceSystem/Program.cs
- tests/IntelligenceSystem/SecurityTests.cs
- tests/IntelligenceSystem/WakeWordTests.cs
- tests/OfflineTrailers/Migration.cs
- tests/OfflineTrailers/Program.cs
- tests/TrailerRoute/Adapters.cs
- tests/TrayInstance/Program.cs
- tests/TrayInstance/TrayInstance.csproj

## Documentation checkpoint files

- README.md
- TRACKER.md
- HANDOFF.md
- CHANGELOG.md
- ARCHITECTURE.md
- BUILD.md
- RECOVERY.md
- SECURITY.md
- DEPENDENCIES.md
- TESTING.md
- ROADMAP.md
- WINXOTIC-COMPLETION-REGISTER.md
- docs/GENESIS-COMMANDS.md
- docs/GENESIS-MATRIX.md
- docs/GENESIS-READINESS.md
