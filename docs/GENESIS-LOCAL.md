# Genesis controlled deployment · 20 December 2026

**Release blocked.** Continued repair/genesis-20261220 from 2cd80d1d980fb641cb82f05796b80c5bb1ef0fc0. Application checkpoint 44f08b1f8a2847c4ae6e26beafb32dad30fee0fd. The earlier baseline and readiness notes describe the machine before this local deployment. The stage 1 inventory and stage 2 stability gate remain open. Later subsystem probes are evidence for those gates. No Atmosphere work, package, publication, paid service, remote infrastructure change or dependency update.

## Evidence by subsystem

* **AMD** · An isolated read-only reproduction using three calls per refresh exited 21035 twice then 0xC0000005. Events 1026 and 1000 at 12:47:19 place the fault on the GetFeatureState path with the previously observed coreclr offset 0x35916f. Serializing those calls alone was inadequate. Neither the exact vendor defect nor every application hang is established. 3bd96d3 uses one SDK lifetime for a complete read, runs native work outside the tray, moves reads off the UI thread, avoids native field polling, limits wait to six seconds, and backs off after faults without replaying writes. Real Radeon 32.0.32015.14001 returned 21035 for 30 development and 60 final reads. Last set averaged 187 ms (165–231), versus 391 and 317 ms before the fault. Too few baseline samples for a general performance claim. AFMF enabled, RSR and RIS supported and off. Simulated healthy, access violation and stalled workers passed including timeout at 6024 ms. No live feature changes or driver reset tested.
* **Navigation** · 44f08b1 corrects WM_NCCALCSIZE handling. A 962 × 338 panel kept a 150 × 1 client area. The old rectangle blocked layout and directional navigation. Preserving proposed bounds passed all 58 paging checks including disabled buttons, scrolling and resize. A separate process test passed 32 launches including 11 HUD and 10 console requests. One installed intermediate Side Hub open logged 163 ms. Desktop inspection could not target it. No claim of a complete fix for focus, hangs, real input or command center behavior.
* **Media** · e0f44ff preserves source audio when making new previews. Earlier previews explicitly stripped audio. Existing files left intact. Steam and YouTube each imported Portal 2 individually then Terraria and Stardew Valley in one missing-only batch in disposable libraries. Restart checks found the linked files. Six full H.264/AAC videos decoded with nonzero sound. Original six previews decoded but lacked audio. Six regenerated previews decoded with AAC and nonzero sound. In six fixture windows actual WPF playback advanced with an unmuted selected video and four muted moving shelf players. No human listening or visual content verification. Provider reliability, interruptions, long playback and shared device audio still need testing.
* **Axiom** · Kept the existing integrated agent. Standby uses local keyword detection before command recognition, bounded memory pre-roll and authorization checks. The prior repair addresses authorization expiring during slow recognition. Windows mute untouched. Two synthetic voices at five rates gave 10 wake detections, 10 priority stops and zero hits across 50 unrelated utterances. Virtual capture passed 20 shutdown cycles, manual exclusion, mute, acknowledgement cancellation and unavailable output cleanup. Guard 15/15, router 243/243, matcher 38/38, segmenter 10/10, analyzer and diagnostic redaction passed. This does not establish microphone performance, echo rejection, end-to-end cancellation, latency improvement or a real-world false trigger rate. Standby alone does not prove model readiness.
* **Regression** · Build-Exotic succeeded with zero warnings and errors. Managed regression passed 240 checks across nine suites. All 21 supplemental invocations passed after repairing three test dependency lists and the shared scroll layout defect. Activation passed 54 checks and migration 32. See [commands](GENESIS-LOCAL-COMMANDS.md). These include simulated controller, screen-off, scaling, telemetry, profile, save, ROM metadata and stream routing tests. No live remote sessions, signed installer or desktop certification. Changes cannot be reliably attributed to individual agents.

## Remaining gates

Keep Windows mute under owner control. With the owner present, conduct at least 30 real wake/request/response cycles, time acknowledgement and inference separately, check unrelated speech, interruption, mute and headset handoff. Exercise sleep, reconnect, command center, touch, controller, real game return, authorized ROM launch, display scaling, live stream endpoints and audio focus. Verify physical sensors and changes against independent readings. Complete the feature inventory, visual walkthrough, prolonged idle and active battery comparisons, hang investigation and Windows desktop pass. Stage 8 requires a clean validated checkpoint. Atmosphere overhead is unmeasured. No release candidate exists.

## Installed evidence and rollback

No installer generated. On this Ally the existing self-contained application in %LOCALAPPDATA%\Programs\WinXotic Genesis retained its apphost, runtimes, assets, user profiles, library and scheduled task definitions. Only these two DLLs were replaced. Final SHA-256 values follow.

|File|SHA-256|
|---|---|
|WinXoticGenesis.exe|F11619198660E94B2321C4E7400DC602536F1522F1762AC07FBC6F9712490576|
|WinXoticGenesis.dll|C58B4BDB637D662B0A52EB4491A49730B31A011272F4A6326EBF30F04201F5E3|
|ExoticAdlxBridge.dll|203B51E4CFAB9B6399950719D569B753A4FE54CF70490E3D9193041D89BC563B|

The first installation used b0ac6b0. Restart Manager returned 351 and logged 10006 when asked to close that tray. This is an unresolved servicing issue. The scoped startup task was stopped after confirming the intermediate config backup still matched, then the voice agent received its standard shutdown request. Both tasks restarted from the same path after hash verification. The final tray logged interfaces ready at 1149 ms, compared with 1915 ms in one intermediate start. Cache and workload differed. Five additional installed reads succeeded. All 158 prior config keys remained present and microphone, voice command and background host flags were unchanged. The OS mute was never toggled. The app still requests local standby capture.

Private backup root is %LOCALAPPDATA%\GenesisRollback-2cd80d1. It contains install (764 files), settings (59), data (8091), config-after-flush.json and intermediate. Keep offline and do not attach to issues. To revert locally when no game or transfer is active, exit the tray, stop the Axiom agent via its shutdown pipe and verify no WinXoticGenesis process remains. Use the commands below from PowerShell after closing the tray. If it will not close, investigate first. Never run two versions together.

~~~powershell
$ErrorActionPreference = 'Stop'
$i = "$env:LOCALAPPDATA\Programs\WinXotic Genesis"
$bk = "$env:LOCALAPPDATA\GenesisRollback-2cd80d1"
$tasks = @(Get-ScheduledTask GHelper* | Where-Object { $_.Actions.Execute -eq "$i\WinXoticGenesis.exe" })
if ($tasks.Count -ne 2) { throw 'Check startup configuration' }
if (Get-Process WinXoticGenesis -ErrorAction SilentlyContinue) {
    function Stop-GenesisAgent {
$c=[IO.Pipes.NamedPipeClientStream]::new('.','WinXotic.Axiom.Agent.v1',[IO.Pipes.PipeDirection]::InOut,[IO.Pipes.PipeOptions]::Asynchronous)
try{$c.Connect(900);$writer=[IO.StreamWriter]::new($c);$writer.WriteLine('{"Op":"shutdown"}');$writer.Flush();$reader=[IO.StreamReader]::new($c);$task=$reader.ReadLineAsync();if($task.Wait(1500)){($task.Result|ConvertFrom-Json).Snapshot|Select-Object ProcessId,Conversation,Listening,ConversationActive,MicrophoneEnabled,WakeWord,Suppressed,WakeEngineAvailable,MessageSeq,Runtime,VisualState,LlmStatus}}finally{$c.Dispose()}}

    Stop-GenesisAgent | Out-Null
    Start-Sleep 8
}
if (Get-Process WinXoticGenesis -ErrorAction SilentlyContinue) { throw 'Still running' }
$original = @{
  'WinXoticGenesis.dll' = '9B9247DA840A427872883295DB8B64A0036302C7512A815100CD37060E4CF9C7'
  'ExoticAdlxBridge.dll' = '37512DC4C42FEE6A08EF74E31F3AD61BBAFBDAEE73FDA56435BB5BE01DC50E0E'
}
foreach ($f in $original.Keys) {
    if ((Get-FileHash "$bk\install\$f").Hash -ne $original[$f]) { throw 'Backup mismatch' }
}
foreach ($f in $original.Keys) {
    Copy-Item "$bk\install\$f" "$i\$f" -Force
    if ((Get-FileHash "$i\$f").Hash -ne $original[$f]) { throw 'Restore mismatch' }
}
$tasks | Where-Object { $_.Actions.Arguments -eq 'axiom-agent' } | Start-ScheduledTask
Start-Sleep 1
$tasks | Where-Object { $_.Actions.Arguments -eq 'startup' } | Start-ScheduledTask
~~~

Keep current settings and data during binary rollback. Restore individual user data only after preserving newer changes. No rollback executed. Source history is preserved. Use a separate worktree at 2cd80d1 to inspect the previous repairs.

## Supplemental validation

Six independent ten-cycle fullscreen runs took 89.34 seconds combined. Each reported zero retained earlier windows out of nine after GC. Rising working set within short runs still needs long profiling. The second 21-case extension initially exposed a hard-coded 1672 × 941 test request clamped by Windows to 1620 × 920 and an obsolete expectation of retaining fullscreen dimensions on return to HUD. Test checkpoint 85e7315 asserts exact available fixture dimensions and original HUD bounds, consistent with the nested route contract. All extension cases passed after affected reruns. ConsoleHome test build emitted nine warnings. Windows native active-source boost matched powercfg and the LCD reading was available. The running Lossless Scaling profile matched Alt+S. No scaling shortcut invoked.

Intermediate mixed-load observation spanned 921.9 seconds between 90 samples per process. No sampled unresponsive flags. Tray and agent consumed 3.23% and 4.71% of one logical core respectively. Private bytes rose from 87.8 to 131.2 MB and 112.0 to 117.0 MB. Whole-device reported discharge averaged 23.60 W during compilation, live transfers and testing, with remaining capacity from 33296 to 26912 mWh. No isolated app energy attribution or performance delta.


Final installed observation spanned 302.7 seconds with 61 samples per process, including concurrent regression tests. Zero sampled unresponsive flags. Tray and agent CPU averaged 0.42% and 5.01% of one logical core. Private memory changed from 92.6 to 87.6 MB and 111.0 to 118.6 MB respectively. System discharge averaged 16.73 W, capacity 26576 to 25232 mWh. Workloads differed. These are short observations, insufficient for battery-life comparisons, frame pacing, GPU cost, leak clearance or extended stability acceptance.

## File manifest

The following paths cover this continuation including the handoff. Resolve the exact documentation commit with git log -1 --format=%H -- docs/GENESIS-LOCAL.md.

~~~text
ARCHITECTURE.md
BUILD.md
CHANGELOG.md
DEPENDENCIES.md
HANDOFF.md
README.md
RECOVERY.md
ROADMAP.md
SECURITY.md
TESTING.md
TRACKER.md
WINXOTIC-COMPLETION-REGISTER.md
app/AmdDriverSession.cs
app/Library/TrailerDownload.cs
app/Program.cs
app/Settings.FullscreenPages.cs
app/Settings.cs
app/UI/HiddenScrollbars.cs
docs/GENESIS-LOCAL-COMMANDS.md
docs/GENESIS-LOCAL.md
docs/GENESIS-MATRIX.md
docs/GENESIS-READINESS.md
native/ExoticAdlxBridge/ExoticAdlxBridge.cpp
tests/AdlxConcurrency/AdlxConcurrency.csproj
tests/AdlxConcurrency/Program.cs
tests/ConsoleHome/ConsoleHome.csproj
tests/ConsoleHome/Program.cs
tests/IntelligenceSystem/GenesisWindowTests.cs
tests/IntelligenceSystem/Program.cs
tests/Sidebar/Adapters.cs
tests/Sidebar/Sidebar.csproj
tests/StreamingRoute/StreamingRoute.csproj
tests/TrailerRoute/Adapters.cs
tests/TrailerRoute/ConsoleAxiomAdapters.cs
tests/TrailerRoute/Program.cs
tests/TrailerSystem/Program.cs
~~~
