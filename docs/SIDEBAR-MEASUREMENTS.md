# WX-06, WX-07 and WX-08 managed sidebar evidence

Measured locally on December 15, 2026. Baseline source was 5f227db. The revised source and harness are committed with this document.

The isolated harness hosts 15 synthetic sidebar controls on a transparent offscreen WinForms surface. It uses the real drag handlers with an in-memory settings adapter. No game, external application or hardware control runs. A 30-sample warmup precedes two alternating passes of 120 positions at each target frequency.

|Source|Target input Hz|Pass|p95 callback microseconds|Mean callback bytes|Late callbacks out of 120|Elapsed ms|
|---|---:|---:|---:|---:|---:|---:|
|Baseline|60|1|4173.1|886|8|2019|
|Baseline|120|1|3354.5|899|57|1005|
|Baseline|60|2|3418.0|834|8|2003|
|Baseline|120|2|5161.6|903|57|1004|
|Revised|60|1|1355.5|204|1|2013|
|Revised|120|1|1292.5|191|56|1009|
|Revised|60|2|1170.6|200|1|1995|
|Revised|120|2|1200.3|184|56|1009|

Stopwatch measures the drag preview callback. GC.GetAllocatedBytesForCurrentThread captures allocations during the callback. Neighbor animation now runs on the existing timer outside that measurement. Late callbacks include thread scheduling, Thread.Sleep(1) pacing and UI message processing. A callback is late when it finishes at or beyond the next scheduled input.

The revised callback took less time and allocated fewer bytes in both passes. The 120 Hz schedule still missed 56 deadlines per pass. No inference about actual GPU composition, display refresh, total CPU cost or handheld frame rate follows from this harness.

The separate functional run checks role and glyph restoration, malformed rows, hidden optional tiles, failed writes, focus, controller tab order, cancellation, touch drag boundaries and edge scrolling. These are synthetic UI inputs. Recheck with physical devices and an installed build.

## December 15 pacing follow-up

After isolated restore run dotnet run -c Release --no-restore --project tests/Sidebar -- --clock. Both runs feed the same handler with 120 positions per case. The original sleep loop remains available. The comparison uses a disposable one-shot high-resolution waitable timer in the test process. No machine-wide timer setting is changed.

|Input Hz|Harness clock|Run|p95 start delay ms|p95 callback microseconds|Late on entry|Late on exit|Callback exceeded interval|
|---|---|---|---|---|---|---|---|
|60|Sleep|1|14.60|1267.5|0|0|0|
|60|Local timer|1|0.50|1080.4|0|0|0|
|120|Sleep|1|13.91|1104.7|47|55|0|
|120|Local timer|1|0.52|998.2|0|0|0|
|60|Sleep|2|14.53|1347.4|0|0|0|
|60|Local timer|2|0.51|1173.9|0|0|0|
|120|Sleep|2|14.15|1152.7|48|56|0|
|120|Local timer|2|0.67|1099.2|0|0|0|

At the 120 Hz target the 8.33 ms interval was already exhausted before 47 and 48 of the sleep-paced calls respectively. Eight additional callbacks each run completed late. None took an entire interval. Both local timer runs completed on time. This isolates a pacing issue in the original harness. The measurements do not include frame presentation, total rendering costs or a physical display refresh trace. Application transitions now use Stopwatch for elapsed-time calculations without changing UI timer frequency.
