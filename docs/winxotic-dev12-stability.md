# Stability preview · v3.1.1-dev.12

## Corrections

- Category badges detached their logos after disposal in the previous code. A disposed bitmap could still be read by WinForms automatic button sizing. Badge refresh and shutdown now detach owned images before disposing them. Covers, hero images, preview images, and backdrop cleanup follow the same ownership order where changed.
- Library foreground resize requests coalesce on the UI thread. The mode switch applies one foreground layout pass and leaves the existing trailer player in place. Artwork requests verify that their game is still selected before assigning results. Missing art clears the previous selection's background. Existing covers use proportional fit, background art uses proportional fill, and the existing Windows Media Player path retains aspect ratio.
- Startup only opens the console library for the explicit console command. The sign-in startup task launches the resident process and leaves the HUD hidden.
- Settings has a native Diagnostics page for viewing and copying reports, exporting a redacted ZIP, opening storage directories, clearing older diagnostics and toggling verbose navigation logging. The existing app log remains in %APPDATA%\GHelper\log.txt for ordinary user sessions. Crash reports are in %LOCALAPPDATA%\WinXotic\CrashReports. The application does not transmit diagnostics.
- An invalid saved ROM extension field can no longer override a recognized emulator profile. Switch NSP and XCI and 3DS CCI files now participate in single-file content deduplication.

## Verification and limits

The Windows reproduction triggered the disposed-image exception via an autosized button. The Debug harness passed 10 warm-up cycles and 100 measured library open, mode toggle and close cycles, including category refresh with bitmap badges. The GDI count was 53 after warm-up and 48 after completion and collection, with a peak of 77. This is a test-process measurement, not a before-and-after device utilization comparison. The harness also checked parent bounds, complete stacked exceptions, nested causes, credential redaction and ZIP export.

Live trailer playback during transitions, physical input, GPU/battery measurements, multi-monitor/DPI combinations, sleep/resume, and an exhaustive integration regression pass remain unverified. This build is a development preview.
