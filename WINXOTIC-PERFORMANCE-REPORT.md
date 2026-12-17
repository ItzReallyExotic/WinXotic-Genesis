# WinXotic performance and release-readiness report

## Build and baseline

Baseline: public v3.1.0-beta.1, source commit 8a1d9bd. Candidate: v3.1.0-beta.2, Windows x64, self-contained Release. No settings migration or new dependency was introduced.

## Measurements

The same Windows STA harness rendered 240 frames to a 1920×1080 GDI bitmap after 20 warm-up frames. Alternating subdued mode forced a background redraw. CPU time is process time and private memory is sampled at the end of the same run. This is a renderer microbenchmark, separate from compositor and device workload measurements.

| Sample | Wall time | Process CPU time | Private memory |
|---|---:|---:|---:|
| beta.1 | 6.863 s | 6.922 s | 30.8 MiB |
| beta.2, final candidate | 6.811 s | 6.891 s | 31.2 MiB |

The single-run difference is too small to establish an improvement. The hidden-background and reduced-motion controls stopped the animation timer during the candidate checks.

The installed beta.1 background process, with its HUD hidden, sampled at 0.036% machine-normalized CPU over 8.04 seconds, 106.8 MiB working set and 30.4 MiB private memory. The candidate was tested separately, so no application-wide idle comparison is claimed. GPU, battery discharge, managed child processes and gaming/streaming resource usage were not measured.

## Verification

- Valid configuration backup took precedence over partial recovery. Atomic writes preserved the previous file in a disposable test.
- Stream ownership survived out-of-order cleanup. Disposed process wrappers registered as inactive.
- The preview controlled live rendering enablement and reduced motion. Closing the preview restored rendering, and hiding the surface stopped the frame timer.
- Existing regression harnesses checked the real release catalog, theme package validation, Wake-on-LAN packet construction, disposable save conflict recovery, and Chiaki profile and registration preservation. The catalog harness now checks for stable v3.0.1 anywhere in the parsed results and beta.1 first, reflecting the public beta order.

## Remaining production checks

Hardware sleep/resume, live interruption recovery, controller and visual walkthroughs, forced installer failure and rollback, missing dependencies under real network failures, and a matched full-process resource and battery comparison remain unverified. This is a packaged beta candidate. The Windows UI, graphics, device and process bindings remain platform-specific. No Linux compatibility is claimed.
