# Genesis mixer regression checks

Use PowerShell 7, Windows Desktop with Media Foundation, and the .NET 10 SDK. Run `./Run.ps1 -Dll <full-path-to-published-test-WinXoticGenesis.dll>` with the other published dependencies beside it. An optional `-Dotnet` argument selects a local SDK executable. Use a test build you trust.

The script creates its own short 440 Hz video, 1000 Hz independent signal and scratch directory. It loads the test assembly for offscreen WinForms controls, mocked levels and in-memory audio sinks. It does not launch the installed application, capture live audio or read a user's media. Examine the individual PASS lines and timings. The performance test models delayed session reads. It does not measure a game or actual GPU contention. Real hardware and guest tests remain separate.

The Fader harness tests one-point controller increments on narrow and wide masters and strips, unequal session levels, grab offsets, muted channels, balance through clipping, and actual stereo samples from the internal mixer. It checks the digital amplitude curve. Windows device output gain and downstream hardware behavior need separate measurement.

The Monitor test uses in-memory renderers to exercise Personal and Audience choices independently of the five outgoing buses. It does not open a live monitor signal. The optional --stress run measures this test process only, after warmup, across 1,000 simulated monitor toggles and 40 offscreen MixDesk creation and disposal cycles. Process private bytes include runtime reservations and can vary by machine. This is a bounded regression check, not a full application soak test.
The Meters harness renders the hidden mixer into meters.png, exercises isolated stereo levels on both faders, moves synthetic Cinema across strips, and measures managed memory and OS handles over repeated switches and reopenings. These bounded checks cannot rule out longer-term leaks.
