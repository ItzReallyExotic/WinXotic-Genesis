# WinXotic Home verification, December 15, 2026

The optional Home & Game Library > Full-screen Home route preserves the existing startup and library paths. Reference review used the user-supplied 1672 by 941 WinXotic image. The reference remains outside this repository.

## Comparison

|Area|Implemented|Difference or remaining check|
|---|---|---|
|Header|Product version and up to five configurable live HUD readings|The reference includes additional GPU, RAM and clock indicators. This view only repeats the configured HUD readings.|
|Sidebar|Dark gradient rail, native icon glyphs and cyan and violet selection accents|Existing visible destinations determine available shortcuts. There is no independent store or downloads page here.|
|Profiles|Four slots sourced from existing performance modes, current mode highlighted|Actual available modes and driver response require target hardware.|
|Controls|Category selection, tiled performance shortcuts, paging and return to the correct HUD filter|Editing stays in existing HUD controls. This view does not duplicate in-place hardware sliders or switches.|
|Spotlight|Recent title, cached artwork, Play, library details and previous or next selection|Production uses local artwork. Tests use fictional titles and original procedural illustration. Details selects a library entry.|
|Dock|Five recent covers plus import, All games and controller hints|Manual ordering, full-screen dock editing and physical controller remapping remain unverified.|
|Responsive behavior|Visible targets were in bounds and non-overlapping at both tested sizes|Windows compositor latency, high DPI, localization and physical touch target sizing require separate checks.|

## Isolated captures

[1672 by 941 overview](screenshots/console-home-synthetic-1672.png) and [1280 by 720 after selecting Display and switching title](screenshots/console-home-synthetic-1280.png) are direct DrawToBitmap captures of production ConsoleHome controls in a hidden test host. Both display SYNTHETIC TEST. The host substitutes inert commands, fixture catalog, fixture telemetry and gamepad input. The real SettingsForm adapter compiled in the managed validation build. Hardware, user profiles, live artwork, private account information, game launch and deployment were excluded.

## Reproduction

With existing Windows .NET 10 SDK and pre-restored test assets run dotnet run -c Release --no-restore --project tests/ConsoleHome. PNGs are generated beside the test executable. The fixture links ConsoleHome, ScreenNavigation and ControllerNavigation. Button invocations exercise the production activation helper and test callbacks. No physical input or user desktop capture occurs.

## ROG Ally X acceptance

1. On an authorized installed test build, open Full-screen Home from Home & Game Library. Verify no flash or exposed desktop. Record resolution, display scaling and version.
2. Navigate each visible sidebar button, tab, tile, profile and game using D-pad, A, B and touch. Check focus visibility and a single action per press. Use Back to confirm the compact HUD bounds are restored.
3. With a disposable library check empty and populated states, missing artwork, long names, recently played ordering and game details. Confirm Play selects the intended authorized title.
4. Compare header readings with the underlying HUD. Confirm missing sensors remain unavailable. Verify selected categories open the expected controls. Test actual profile changes only under separate device supervision and restore the original profile.
5. Repeat at supported resolutions and scaling levels. Check suspended and resumed sessions, rapid navigation and return from a game. Record failures independently of the synthetic result.

## WX-07 directional navigation

The updated run enumerated four directional targets from every visible Home button in the captured 1672 by 941 overview and the 1280 by 720 Display layout. Both the forward and reverse graphs reached every visible button from the sidebar, using the production directional scoring routine. This establishes a path to each control and a path back in these layouts. It does not measure physical focus latency or gamepad transport.

## Recorded test assertions

~~~text
PASS 1 actual full-screen route dimensions
PASS 2 controls in bounds
PASS 3 no overlapping action targets
PASS 4 accessible controls
PASS 5 reach every button
PASS 6 return to sidebar
PASS 7 activate More controls    1 / 2
PASS 8 second page
PASS 9 activate Display
PASS 10 filter excludes other groups
PASS 11 activate Next game
PASS 12 activate Relay
PASS 13 activate Previous game
PASS 14 resize follows actual host
PASS 15 controls in bounds
PASS 16 no overlapping action targets
PASS 17 accessible controls
PASS 18 reach every button
PASS 19 return to sidebar
PASS 20 activate Play
PASS 21 restore HUD before dispatch
PASS 22 specified fixture only
PASS 23 no stranded route
PASS 24 dispatch and restore Library
PASS 25 dispatch and restore Add ROM
PASS 26 dispatch and restore Streaming
PASS 27 dispatch and restore Media
PASS 28 dispatch and restore Save sync
PASS 29 dispatch and restore Capture
PASS 30 dispatch and restore Shortcuts
PASS 31 dispatch and restore Tools
PASS 32 dispatch and restore Settings
PASS 33 dispatch and restore Silent
PASS 34 dispatch and restore Balanced
PASS 35 dispatch and restore Turbo
PASS 36 dispatch and restore Custom
PASS 37 dispatch and restore Power limit
PASS 38 dispatch and restore Refresh rate
PASS 39 dispatch and restore Variable refresh
PASS 40 dispatch and restore Resolution
PASS 41 dispatch and restore Frame limit
PASS 42 dispatch and restore Lossless Scaling
PASS 43 dispatch and restore Frame generation
PASS 44 dispatch and restore Super resolution
PASS 45 dispatch and restore CPU boost
PASS 46 dispatch and restore Fan curve
PASS 47 dispatch and restore Brightness
PASS 48 dispatch and restore Details
PASS 49 dispatch and restore Add game
PASS 50 dispatch and restore All games
PASS 51 dispatch and restore Return to HUD
PASS 52 empty library has no target actions
PASS 53 select category All
PASS 54 select category Display
PASS 55 select category Frames
PASS 56 select category GPU
PASS 57 select category System
PASS 58 select category Scaling
PASS 59 back does not trigger an action
~~~
