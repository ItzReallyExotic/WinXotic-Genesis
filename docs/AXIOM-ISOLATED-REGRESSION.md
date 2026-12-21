# Isolated Ally X regression · 2026-12-20

Source baseline e6f7ca7. Testing ran locally on one Ally X with no live microphone or human controller input. No change to the installed listener, model location or existing game library was required. No clean-device, acoustic or physical-controller acceptance is inferred.

## Voice timing

The initial offline Gemma E4B / Kokoro run reproduced a 17,431 ms first response. Text took 12,790 ms including loading. Synthesis took 4,641 ms. Warm responses took 3,609 and 4,296 ms. The prompt sequence was a short joke, a follow-up and the original request. Generated answers varied between runs.

The new standby path prepares verified local weights and the neural voice concurrently, runs a short token batch through the local decoder and clears its working context. The path requires enabled follow-ups, the new advanced setting, at least 7.5 GB free, no model suspension and sufficient battery. It cannot download files. The existing idle unload still applies. Spoken requests can also overlap local voice loading with generation. Replies with a suitable sentence break start with one segment and prepare the remainder during playback. The full text is generated and checked first.

|Measurement|First|Second|Third|
|---|---:|---:|---:|
|Baseline whole waveform, ms|17431|3609|4296|
|Prepared first playable segment, ms|3555|3616|3455|
|Immediate request with cold resources, ms|14888|3807|3133|

Standby initialization cost 5,744 ms on that prepared run. A previous run took 12,808 ms. The prepared test also allows a three-second wake interval. These are text submission to waveform readiness, excluding microphone recognition and physical output latency. The first response can still be slow before preparation finishes. The immediate series includes a three-second wake interval before submission with no wait for readiness. The split responses in the prepared run had subsequent segments ready in 917 and 2264 ms against 2978 and 2979 ms of opening audio. A shorter first segment does not guarantee gap-free playback for arbitrarily long replies.

A separate driver run applied zero gain to the Axiom stream. It played both parts for 6.57 s, analyzed 215 frames and stopped in 52 ms after cancellation. An immediate stop prevented queued playback. Voice gain now applies to the sample stream instead of changing the WaveOut endpoint. The old 15-second speech observation matched the maximum utterance limit. A new test confirms spaced single-frame clicks no longer hold the turn open. Without a recording the original trigger cannot be identified.

## Dashboard and controller

A separate, non-interactive Windows desktop runs the real Genesis forms with a temporary six-game library and local trailer files. The fixture injects controller button masks through the form polling path and checks actual WPF focus. A disposable desktop in this session uses the same Windows installation and audio devices. It does not test another machine.

The manual trailer case failed before the fix. With autoplay off, deactivation closed the decoder and activation had no way to restart it. The view now remembers the playing clip, game and position, releasing players while inactive and restoring only a matching selection. Three returns advanced playback with one unmuted main trailer and muted shelf players. Explicit stop remained stopped. An early active-form-only controller guard rejected valid input when WPF still had focus. The corrected guard also checks child and keyboard focus. All 39 directional steps passed. A prior inference-time audio failure had no focus diagnostics, so its cause is still uncertain.

Reusing the populated fixture for the single-game window lifecycle check caused a selection assertion. Running it in a fresh folder passed ten cycles and retained zero of nine earlier windows. Keep these libraries separate.

## Reproduction

Build with `dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release`. Use a new private copy of the test output with genesis_fixture 1 and intelligence_microphone_enabled, intelligence_background_host, intelligence_voice_commands and intelligence_allow_model_download set to 0. Set WINXOTIC_INTELLIGENCE_MODEL to the verified Gemma file. Run these separate fixture commands.

```powershell
& $test reply-latency standby
& $test reply-latency standby immediate
& $test silent-output
& $test isolated genesis-windows
$env:GENESIS_FOCUS_PROBE='1'
& $test isolated genesis-playback $mediaA $mediaB
```

For the combined scenario set GENESIS_FRAME_PROBE, GENESIS_CHAT_PROBE and GENESIS_SILENT_VOICE to 1 and GENESIS_CLIMATE_SHOTS to a private output folder. Only the Axiom speech stream is silenced. Do not use these flags with personal profiles. Prior native build and source checkpoints remain available for rollback.


## Mixed spoken playback

The first mixed run completed all ten real model generations and speech outputs but failed at the subsequent Atmosphere Hub check. Form.ActiveForm was null despite child keyboard focus. The navigation action now passes its actual dashboard owner. The hub also checks child focus before suspending its owner. One shorter run failed initial decoder readiness (no video, no audio, 0/4 shelf players). A fresh repeat and full combined run succeeded. The intermittent startup failure remains unresolved.

With adaptive performance enabled, Kokoro uses at most four intra-op workers, one inter-op worker and no operator spinning. The second combined run completed ten turns, three focus returns, thirteen previews, 39 controller steps, explicit stop and six game selections with no recorded focus gap. The same main decoder survived the hub and kept advancing. The playback callback occurred after WaveOut.Play with Axiom gain at zero. No physical sound or microphone timing was measured.

|Measure|Original thread settings|Bounded speech workers|
|---|---:|---:|
|Standby preparation ms|15242|12823|
|First submitted turn to playback ms|7009|5016|
|Median of ten turns ms|5443|4287|
|Slowest turn ms|8148|8174|
|Off p95 frame interval ms|175.35|151.59|
|Snow p95 ms|77.21|79.82|
|Storm p95 ms|75.71|75.12|
|Saver p95 ms|126.27|190.95|

Prompts were identical. Outputs differed in length and wording. Both tests ran on a non-interactive Windows desktop on battery. Neither a causal speedup nor acceptable frame pacing is established. Saver had a lower process CPU reading (0.376 vs 1.136 cores) and longer frame intervals. The windows are sequential with different model load per scene. The last long-clause change was made after this run. Keep its separate synthesis test distinct from the combined results.


## Final automated checks

For the 286-character cooperative puzzle response, the original waveform took 5,041 ms to synthesize. The first clause took 1,822 ms and contained 8.40 s of audio. The remaining segment took 2,358 ms, fitting inside that opening segment. Both pieces preserved the words. This comparison isolates synthesis from inference and wall-clock first audio. The final silent driver test played 6.56 s, analyzed 212 frames and stopped in 52 ms. Kokoro's ONNX Runtime emitted constant-folding warnings for reciprocal nodes but generated valid audio.

The final fixture build reported zero warnings and errors. Guard 15/15, segmenter and related checks 22/22, service 72/72, privacy exit 0, KWS zero fixture failures. Automated wake-turn with gaps of 0, 1800 and 6300 ms passed in the preceding timing pass. GamepadIsolation, TrayInstance, ConsoleHome, Sidebar and OverlayIsolation passed separately. The final command `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Test-ManagedRegression.ps1` passed 240 checks in nine suites. No phone, desktop PC, cloud inference, live microphone or external controller was required.



The zero-position decoder stall prompted a bounded retry in the existing position timer. After four seconds without progress it rebinds the active source once and reports a persistent failure. A fresh isolated run with GENESIS_STALL_PROBE=1 stopped the actual WPF decoder while the application expected playback. The main decoder advanced to 0.80 s after the retry. A paused zero-position player stayed stopped, three activation cycles restored playback, the hub retained the same player, all 39 controller steps succeeded and explicit stop survived a focus cycle. This reproduces the stall state. The exact Windows cause of the earlier intermittent failure remains unconfirmed.

Final native build · Build-Exotic.ps1 with the local ADLX SDK, Visual Studio 18 2026 and IncludeAxiomModel=false. Zero warnings and errors. ADLX read 0x522B. Unsigned DLL SHA-256 15CD34A4B252AAF4B68CBB177F9DE17C33D06B68A2CA1DBEF2B195E6261DF7E9. Installed DLL unchanged. No stable release.
