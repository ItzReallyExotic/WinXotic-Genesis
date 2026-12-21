# Ally X rendering investigation, 21 December 2026

## Alpha 5 controls and update checks

The Driver Center passed 23 checks. Live catalog testing verified an ASUS executable and a single-installer ZIP against the ASUS checksum and Windows signature trust. No setup or firmware flash ran. The Ally power harness exercised 138 profile edits. Display tests covered seven layout cases and six simulated save and rollback paths. Live display switching and final visual acceptance remain open.

## Reproduction and isolation

RC72LA, AMD Radeon 32.0.32015.14001, 60 Hz, WPF tier 2, .NET 10. EVR, DXVA2, D3D9 and the Windows H.264 decoder were loaded. Lossless Scaling was running. Active scaling was unconfirmed. Temporary probes recorded UTC events and sampled brightness under %LOCALAPPDATA%\WinXotic\RenderAudit. No probes ship in the build.

With nine bright moving fixture trailers, a stationary Home heading disappeared while video samples stayed bright. A 40 ms UI timer sampled alternate pixels after warmup. Fewer than 50 green-channel samples above 130 counted as missing. These are samples, not presented frames.

|UTC start|Atmosphere|Missing heading|Median / p95 UI interval|
|---|---|---|---|
|06:59 fixture-ui-3160.csv|On|280/339|94 / 110 ms|
|06:59:10.923|Off|0/732|47 / 62 ms|
|06:59:30|On again|1688/1972|94 / 110 ms on baseline|
|07:00:38 fixture-buffer-20380.csv|On, buffered|0/4049|47 / 63 ms|

The buffered run ended at 07:02:22 with zero dark samples across 36,441 tile observations. Paint time per ten ticks fell from about 629 to 32 ms. The reproduced flicker came from unbuffered parent and rail repaint during Atmosphere invalidation. Settings.Hud.cs AddHudSection now uses HudPaintPanel. Settings.Cosmic.Live.cs ApplyCosmicHudLayers restores transparency. Settings.Cosmic.cs AddGameShelf.RefreshShelf keeps unchanged players. No driver or decoder switch was warranted.

Library/RecentTrailerShelf.cs Open and PresentWhenPlaying wait for playback progress and a composition pass before exposing video. PlayAudio, ReleaseFocus and Close keep the silent preview clock alive across focus changes and release the single additional audio player. Early handoff tests still saw startup darkness. The final presentation gate was added afterward and lacks a final visual run.

## Separate source video finding

In acceptance-18988.csv around 07:13 UTC, Regaliant tile 13 repeatedly went dark. FFmpeg confirmed black footage at 45.646 to 49.516 seconds in the original and 2 to 4 seconds in its automatic six-second montage. Library/TrailerDownload.cs CreateMicroTrailerAsync now probes automatic cuts at four samples per second and compares up to two nearby alternatives if two or more samples are black. Manual cuts and full videos stay unchanged. The original cut had 8/8 dark samples, the replacement at 51.24 seconds had zero. Regenerated this preview locally with FFmpeg and backed up the original. H.264 and AAC each run six seconds. No black interval detected at 98% black pixels with a 3% pixel threshold. Sampling cannot exclude every short fade.

## Hardware test limits

handoff-2152.csv and resources-2152.csv cover an intermediate build around 07:06:39 to 07:11:33 UTC. 50 fullscreen transitions with background playback, 18 rapid selections, four advancing unmuted audio switches and 32 open/close cycles completed. Nine sidebar players returned 82 times with no reported media failure. All 70 process samples responded. Private memory ranged from 497 to 766 MB, working set 81 to 621 MB, dedicated GPU memory 86 to 214 MB, shared 61 to 88 MB and 3D utilization 0.20 to 17.22%. Decode counters were inconclusive. No per-present trace or long-term leak verdict.

Acceptance remains open. The last 18 cycles, 30-minute run and final screen checks remain outstanding. No game launch, sleep/wake, controlled scaling comparison, audible verification or Axiom activation test. Agent connectivity alone does not verify activation. No claim of final visual stability.

## Alpha 5 validation scope

The results above describe development builds. The final sidebar focus change opens a paired full trailer even when the preview has sound. An isolated muted WPF playback check advanced beyond the six-second preview length on a 1920-wide full trailer with audio. The sidebar itself still needs a visual check.

The HudReadings harness passed 180 route geometry cases, 60 icon rail layouts, shelf sizing checks and 13 layout persistence checks. These tests do not assess labels or touch targets on a physical display.

The TDP reader previously selected an inactive 25 W slider in Silent. Eight isolated cases passed. A local startup log reported the expected 13 W configured fallback. This is a target, not measured consumption. Seven installed Recomp games had local artwork and clips in the test library. One needed a manual trailer match. User media is excluded from releases.
