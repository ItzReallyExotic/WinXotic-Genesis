# Compact telemetry control measurements, 2026-12-15

On the Windows development desktop at 96 DPI, run the following from the repository root after restoring the test assets and compiling Release. Each run uses a separate Windows .NET 10 process.

```powershell
foreach ($mode in @('--baseline','--new','--new','--baseline','--baseline','--new')) {
    dotnet run --no-build --no-restore -c Release --project tests/HudReadings -- $mode
}
```

The harness mounts real CosmicLabel or HudReadings controls in the same 480 by 28 panel of an offscreen form. The comparator approximates the earlier CPU and fan label. The new row additionally shows constant synthetic battery, configured TDP and APU values. Temperature and fan change each frame. Theme state is stubbed and the separate profile heading is excluded from both. Each process warms up 40 paints, idles for about 3 seconds and paints 300 synchronous DrawToBitmap frames. CPU is process time. Allocation covers the managed UI thread.

|Median across three runs|CPU and fan label|Compact row|
|---|---:|---:|
|Paint p50 ms|1.0856|0.7186|
|Paint p95 ms|1.2693|0.8888|
|Active CPU ms|406.25|203.12|
|Idle CPU ms|0|0|
|Working set MiB|41.18|42.30|
|Private MiB|11.42|12.19|
|Allocated bytes per paint|2039|1992|

The row showed shorter paint times but added 1.12 MiB working set and 0.77 MiB private memory in these harness runs. Idle CPU fell below measurement resolution. This sample excludes sensors, native bridges, input, full sidebar layout, compositor and game contention. It establishes neither a whole-app memory target nor sustained refresh rate.

## Raw runs

```text
baseline=True dpi=96 idleMs=3001.2 idleCpuMs=0.00 workingMiB=41.21 privateMiB=11.45 medianMs=1.1046 p95Ms=1.2693 activeCpuMs=421.88 bytesPerPaint=2033
baseline=False dpi=96 idleMs=3013.0 idleCpuMs=0.00 workingMiB=42.09 privateMiB=12.14 medianMs=0.7186 p95Ms=0.8888 activeCpuMs=203.12 bytesPerPaint=1992
baseline=False dpi=96 idleMs=3007.0 idleCpuMs=0.00 workingMiB=42.31 privateMiB=12.21 medianMs=0.5091 p95Ms=0.7454 activeCpuMs=140.62 bytesPerPaint=1992
baseline=True dpi=96 idleMs=3008.1 idleCpuMs=0.00 workingMiB=41.16 privateMiB=11.41 medianMs=1.0856 p95Ms=1.2647 activeCpuMs=406.25 bytesPerPaint=2046
baseline=True dpi=96 idleMs=3002.5 idleCpuMs=0.00 workingMiB=41.18 privateMiB=11.42 medianMs=1.0848 p95Ms=1.3178 activeCpuMs=406.25 bytesPerPaint=2039
baseline=False dpi=96 idleMs=3011.0 idleCpuMs=0.00 workingMiB=42.30 privateMiB=12.19 medianMs=0.7346 p95Ms=0.9981 activeCpuMs=250.00 bytesPerPaint=1992
```
