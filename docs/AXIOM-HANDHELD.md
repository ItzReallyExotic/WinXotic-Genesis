# Axiom handheld candidate · 20 December 2026

Branch `repair/genesis-20261220`. Source checkpoint `690cd2e`, model evaluation `4b897e3`. The installed navigation build remains `4096b07`. These changes are local source and test binaries. Keep the installed executable, its user data and the previous package in place. To inspect the checkpoint independently run `git worktree add --detach ../WinXotic-baseline 690cd2e`. No installed rollback is needed for isolated tests.

## Runtime and privacy

See [the nine-candidate comparison](AXIOM-COMPETITION.md). Ally-only inference uses the Gemma 4 E4B IT Q4_K_M candidate with its own template. The runtime can reuse existing Qwen files. Auto selection depends on installed files, available memory and battery. First launch provisioning and distribution approval are outstanding. This build introduces no hosted inference. Keep model weights, test recordings, memory and benchmark logs outside source control.

Personality, selected preset, expression, humor and sarcasm are application settings. Preserve explicit choices. Maximum is the fallback preset. The prompt uses recent turns and labeled memory including project names, corrections and shared jokes. Learning, selected game context and greetings are separate permissions. Power changes, routines and memory deletion require confirmation. Validate scope again with physical input before release.

## Local observations

The integrated ten-turn text run took 10,641 ms for the first complete reply and 710–3,550 ms warm. It recalled Paper Kite, acknowledged a correction from individual to cooperative puzzles and declined to invent a childhood pet. Follow-up questions were still too frequent. These times include generation. The model-only first-content timer excludes initial load.

[Kokoro](https://huggingface.co/hexgrad/Kokoro-82M) produced six local waveforms at 1.06 and 0.94 pace with am_michael, am_puck and af_heart. Cold generation took 4,392 ms and subsequent generation 483–817 ms. These measure complete synthesis. Acoustic latency, expressiveness and interruption remain unverified. [Chatterbox](https://github.com/resemble-ai/chatterbox), [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx), [Silero VAD](https://github.com/snakers4/silero-vad), [AIRI](https://github.com/moeru-ai/airi) and [PersonaPlex](https://huggingface.co/nvidia/personaplex-7b-v1) were reviewed as alternatives. None demonstrated a measured improvement here. No replacement speech stack shipped.

## Reproduction

Build the test project with `dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release`. Use a separate fixture directory with microphone, background host and automatic downloads disabled. Set WINXOTIC_INTELLIGENCE_MODEL to the verified local GGUF. Run IntelligenceSystem.exe with one mode at a time. Modes include service, guard, segmenter, privacy, hub-probe, voice-probe and companion-bench. Keep WAV fixture overrides out of physical tests.

For combined testing set GENESIS_FRAME_PROBE and GENESIS_CHAT_PROBE to 1 and GENESIS_CLIMATE_SHOTS to an empty private output directory. Run `IntelligenceSystem.exe genesis-playback <fixture-library> <trailer-directory>`. The original run exceeded the test deadline. The second aborted on an audio-focus assertion during loading. The diagnostic run logs observed focus gaps and checks for recovery for up to 1.5 seconds. Any observed gap merits review. WPF render events and MediaElement mute flags cannot establish audible continuity. No physical acceptance or publication is implied.


## Combined dashboard measurements

AC run ac3 and unplugged run battery1 both exited 0 on the same Ally X. Each completed ten generated text turns, four 50-second windows, 13 preset previews and 39 programmatic navigation steps. A foreground trailer and four shelf players were active. No sampled focus gaps appeared on those repeats. The earlier failure remains unresolved. The workload used generated text and ambient audio. It did not include live microphone interaction or synthesized replies. The owner listener remained installed. These short runs do not establish sustained stability.

|Scene|AC p95 ms|Battery p95 ms|AC GPU %|Battery GPU %|Reported discharge W|
|---|---:|---:|---:|---:|---:|
|Off|37.44|26.78|26.26|26.04|16.94|
|Midnight Snowfall|38.04|26.79|27.89|32.24|29.33|
|Thunderstorm|38.42|26.54|33.18|32.43|31.52|
|Battery Saver|37.75|26.32|16.07|15.85|33.00|

Run `tests/CompanionEvaluation/Measure-Playback.ps1 <run-directory>` for per-window counters. Exact launch commands are in private run.ps1 files with the raw logs and dashboard captures. GPU percentages average each sample's busiest process engine, restricted to the first 50 seconds of each scene. They exclude transition samples and supersede preliminary grouped numbers. Peak process counters were about 3,498 MiB dedicated and 2,414 MiB shared. Peak working set among window-end readings was 2,973 MiB. The first window included model loading and render intervals of 263 ms AC and 252 ms unplugged. Maximum storm intervals were 52 and 63 ms. The first complete response took 21.50 s AC and 14.51 s unplugged. Scene order, changing inference load and sensor lag confound comparisons. BatteryStatus reported unchanged capacity throughout and started at only 112 mW. Treat discharge as raw system telemetry. A longer controlled measurement is required. No inference about battery life or reproduction of the earlier 16.6% test is justified.

The five Companion Hub pages opened in the WPF probe. A separate hands-on launcher requires an explicit tap after suppressing the existing listener. This conversation check disables command routing and history writes. Follow-up restraint was revised after the mixed runs and needs fresh conversational assessment.


## Regression checkpoint

Test build succeeded with zero errors or warnings. IntelligenceSystem modes guard 15/15, segmenter 17/17, privacy exit 0, service 72/72 and kws zero fixture failures. The service checks include refusal of a TDP action during the voice check and no saved chat on reopen. The command `dotnet run --project tests/<suite> -c Release --no-restore` passed for GamepadIsolation, TrayInstance, ConsoleHome, Sidebar and OverlayIsolation. `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Test-ManagedRegression.ps1` passed 240 checks across nine suites. These are automated results. Physical gamepad input, sensor accuracy, clean installation, long-duration stability and full installed executable coverage remain open.


## Owner microphone check on e2059be

The owner confirmed wake, a natural pause and spoken interruption on the Ally X with the isolated panel and real microphone. Local state changes included Standby at 23:11:17.773, Listening at 23:11:28.188, Transcribing at 23:11:36.950, a false Speaking transition at 23:11:52.365, return to Thinking 22 ms later and sustained Speaking at 23:12:00.292. This is 23.34 seconds from transcription start to sustained playback state. Two later intervals were 4.59 and 7.00 seconds. These state times are proxies for physical first audio. A later interruption returned to standby. The test closed and the installed agent reported Listening true, Suppressed false and Standby.

Follow-up changes move Speaking after WaveOut.Play, detach the static visual-state event at disposal, and overlap local Gemma checksum verification with wake listening when follow-ups are enabled and battery is above the low threshold. Existing file verification remains on the load path. No model provisioning or GPU allocation is triggered by this preflight. The automated wake-turn test used synthesized command audio with gaps of 0, 1800 and 6300 ms. All three decoded the intended time request. Guard 15/15, segmenter 17/17, privacy, service 72/72 and KWS passed again.


The second live run used the revised code. The owner confirmed a single-breath wake plus request, follow-up without re-waking, and a speaking indicator synchronized with sound. Three transcription-to-Speaking intervals were 16.631, 1.743 and 1.747 seconds. No premature Speaking transition appeared. These runs used different prompts and cache states, so the cold difference cannot be attributed solely to checksum overlap. A 15.081-second speech segment needs investigation. No content was captured in the timing log. The test exited 0. Installed listener restored to unsuppressed Standby. Both sessions used the real panel, model and voice components in a test process. Physical acceptance with the complete executable, concurrent trailers, device changes and gameplay remains outstanding. The owner reports only one Ally connected.


Native validation used `powershell -NoProfile -ExecutionPolicy Bypass -File Build-Exotic.ps1 -AdlxSdkRoot $sdk -NativeGenerator "Visual Studio 18 2026" -PublishOutput $payload` with IncludeAxiomModel=false and a fresh private destination. Build reported zero errors and warnings. The candidate's `WinXoticGenesis.exe --genesis-adlx read` returned 0x522B. Authenticode reported NotSigned. Candidate DLL SHA-256 41227D82E1BD57733AF1B6BB9E04AC7714B4FEF789259AF291A2DCEA6932A1BF. Installed DLL unchanged at 803754E97E57C6F6E35CFB159A6FF81FF0EA170581E6708614A330CF21D14503. This output omits the model and is unsuitable for distribution.
