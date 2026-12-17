# WX-24 Home paint measurements

On December 15, 2026 the WinXotic managed harness exercised the production ConsoleHome form and screen route with five synthetic titles. Reproduce from a restored Release harness with the commands below. Use the order direct, cached, cached, direct in fresh processes.

```powershell
dotnet run --project tests/ConsoleHome -c Release --no-restore -- --measure --direct
dotnet run --project tests/ConsoleHome -c Release --no-restore -- --measure --cached
```

A transparent, nonactivating test host kept the WinForms loop and controller polling timer running. It used fixture inputs without hardware polling or real game launch. Each run used a one-second warmup then measured three seconds of idle time. All idle windows recorded zero form invalidations.

|Order|Drawing path|Idle elapsed ms|Idle process CPU ms|Idle working MiB|Idle private MiB|
|---|---|---:|---:|---:|---:|
|1|Direct|3009.7|93.75|62.87|23.59|
|2|Cached|2999.7|15.62|68.97|36.05|
|3|Cached|3002.4|15.62|68.85|36.00|
|4|Direct|3020.3|15.62|54.45|22.55|

The active test ran 12 warmup paints and 100 measured paints per clip. Every paint changed the battery reading. Both paths draw the same managed parent surface at 1672 by 941 into a reused bitmap. The second clip covers the top 76 pixels. Times exclude child button painting, sensor acquisition, GPU presentation and frame scheduling.

|Order|Clip|Median ms|p95 ms|Process CPU ms|Managed bytes per paint|Working MiB|Private MiB|GDI before / after|
|---|---|---:|---:|---:|---:|---:|---:|---:|
|1|Full|58.017|73.391|5953.12|15295|87.64|47.74|55 / 55|
|1|Header|14.290|15.003|1421.88|6344|88.30|48.44|55 / 55|
|2|Full|6.637|11.258|1062.50|6648|85.78|52.24|54 / 54|
|2|Header|3.372|4.833|375.00|6400|87.18|53.60|54 / 54|
|3|Full|5.771|10.726|906.25|6651|85.85|52.25|54 / 54|
|3|Header|2.932|3.353|343.75|6400|87.27|53.61|54 / 54|
|4|Full|61.925|68.999|6187.50|15288|79.82|46.70|52 / 52|
|4|Header|14.777|20.200|1562.50|6344|80.79|48.03|52 / 52|

Caching reduced measured redraw cost at the expense of additional idle memory. One direct run had higher idle CPU and working set. This short series cannot establish an idle CPU improvement. The cache is limited to a single background and telemetry strip below the pixel cap. Resizing and closing release both. The ordinary ConsoleHome test compares sampled RGB values with direct rendering on initial draw, new telemetry, new selected artwork and resize.

Do not use these process-level samples to assert the complete application meets the 85 to 90 MB target or that a physical device sustains 60 or 120 Hz. Installed-app measurements require a matched release, device, library size, power profile and physical presentation trace. No installed application, user library, external player or hardware control was exercised.
