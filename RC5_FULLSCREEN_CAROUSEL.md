# WinXotic Unified — RC5 Fullscreen, Playback and Carousel Report

Date: 2026-12-17
Branch: `unified-fullscreen-repair-2026-12-17`
Baseline: `v3.1.1-rc.4` (`f976f62`, docs `49c4afc`)
RC5 source commit: `0035c73` (`RC5 fullscreen workspace, restored collections, simultaneous previews and carousel`)
Version: `3.1.1-rc.5` (private prerelease)
Release: `https://github.com/ItzReallyExotic/WinXotic/releases/tag/v3.1.1-rc.5`

## 1. Preserved behavior

No redesign, architecture replacement or feature removal was made. Fullscreen Home opens with the same ConsoleHome surface and `Library` still opens the Genesis fullscreen library. Original WinXotic services, hardware controls, G-Helper integrations, Ally repairs, streaming, library/ROM metadata, hidden scrollbars and trailer/media pipeline remain. `v3.1.1-rc.4` and `v3.1.1-rc.3` remain the rollback releases.

## 2. Fullscreen navigation parity (final follow-up)

- **Root cause found in runtime validation:** the original RC5 `IFullscreenHandoff` path closed `ConsoleHome` and dispatched HUD actions after the route closed, which exposed the side HUD layout/rail instead of showing the feature inside the fullscreen WinXotic interface.
- **Final correction (commit `f6ad0b8`):** internal features now open as fullscreen workspaces inside the live ConsoleHome route (`app/UI/ConsoleHome.cs`, `app/Settings.FullscreenWorkspace.cs`, `app/Settings.ConsoleHome.cs`, `app/Settings.Hud.cs`). The existing side HUD controls stay parented to `SettingsForm` (no reparenting, avoiding a data-bound ComboBox BindingContext crash) and are moved above a ConsoleHome-styled overlay while a workspace is open; the fullscreen frame, rail and footer stay active and the side HUD never appears. Closing the workspace restores the original Dock, opacity and brand row.
- `ConsoleHome.Command` now has a `Workspace` callback and executes `Handoff` inline (`Stay`); `OpenExternalWorkspace`/`CloseWorkspace`/`HandleBack` keep the route alive. `IHomeNavigation.HandleBack` and `WorkspaceNavigationScope`, `ScreenNavigation.HasBlockingChildRoute`/`Route.Back`/`ShowAsync` let `← Back`, Esc, controller Back and nested-route Back return to the previous fullscreen menu, and let keyboard/controller navigation target the active workspace. Side HUD page/filter activation uses the new `navigateHudPage` action instead of `Button.PerformClick`.
- Profile commands stay in fullscreen Home and apply immediately; sidebar shortcuts open fullscreen HUD page workspaces; performance cards/brightness open a fullscreen Performance workspace; Add ROM/Add game/Edit sidebar open existing nested fullscreen routes over ConsoleHome; Library keeps the approved Genesis transition; Play/Details/All games keep their non-workspace Library behavior. Explicit **Return to HUD** restores the independent side HUD geometry.

## 3. Restored platform/custom-collection row

- Restored the horizontal category row inside the Genesis shelf border (`app/Fullscreen/GenesisFullscreenView.cs`: `categoryHost`, `categoryStack`, `categoryChips`, `SelectCategory`, `UpdateCategoryRow`, `AddCategoryChip`, `UpdateCategoryChipState`, `FocusActiveCategoryChip`, `MoveCategoryFocus`).
- Categories are derived from the existing `LibraryGameState.Platform` values (using the same default/aggregation as the original platform list) and `LibraryGameState.Collections`; no hardcoded category list or separate database exists. Selecting a chip sets the existing platform/collection filter, clears the other filter, and refreshes the wheel immediately; the current game selection is kept if still present, otherwise the nearest relative position is used.
- Supports mouse wheel, touch panning (`PanningMode.HorizontalOnly`), keyboard focus/arrow navigation and controller focus (`GamepadDirection` enters/leaves the chip row). Scrollbars stay invisible.
- Desktop check: the row showed `All`, platform chips and collection chips; selecting **Windows** filtered to 51/916 games and preserved the selected game.

## 4. Simultaneous miniature trailers

- Removed the `movie == null` gate from shelf looping so neighboring micro trailers can play while the selected game's main trailer plays (`app/Fullscreen/GenesisFullscreenView.Trailer.cs`).
- `StartShelf` now starts only the visible neighbor offsets `±1` and `±2` (at most four bounded muted decoders), never the selected center card, and skips duplicate paths. Micro players are created with `Volume = 0`, `IsMuted = true`, and `RouteShelfAudio` keeps every miniature player muted; the main hero `MediaElement` owns audio according to the user's mute/volume setting.
- On selection change, `BuildShelf`/`StopShelf` cancel the old ticket, stop and close old shelf players and start the new neighbors after the settle delay; `ShowSelection` replaces the main clip. Artwork remains visible until a micro player opens and fades in, and failed players are removed to show the cover fallback.
- Desktop measurement (two full-screen frames 2 seconds apart while the main trailer played): hero changed 89.2% of sampled pixels (avg channel-delta 98.80); four neighboring cards changed 82.0%, 54.9%, 60.2% and 44.6% (avg 172.16, 134.87, 48.31, 82.87); the selected center card stayed static at 0.0%. This confirms the main trailer and four miniature previews animated simultaneously.
- Audio ownership was enforced in code and exercised by the selection changes; it was not independently measured with a loopback/microphone on this desktop.

## 5. Cleaner fullscreen library presentation

- `controlsHost` defaults to `Visibility.Collapsed` (no reserved layout space). A discreet **Media controls** glyph button in the top-right reveals the seek slider and action row; **Hide controls** collapses it again without stopping playback.
- The bottom-left details panel was reduced from 650×245 to 400×164 with a **Details** button. **Details** opens the full-information overlay (complete description, platform, collections, trailer state) with **Close**; selecting another game hides it. Scrollbars in the overlay are hidden while wheel/touch panning remains enabled.
- Desktop check: default Genesis showed no media control box; the media glyph revealed playback at `00:52 / 01:55`; Hide controls hid the box and the trailer frame continued; Details opened and closed the full-information overlay; no scrollbars were visible.

## 6. Touchscreen game-wheel carousel

- Added pure gesture math in `app/Fullscreen/CarouselPhysics.cs` (`IsDrag`, `MaxDrag`, `Steps`, `EaseOut`, `WrapIndex`) and rewrote the shelf layout as a clipped viewport with a translated canvas track and buffered cards on both sides (`BuildShelf`, `ArrangeShelfCards`, `UpdateCardTransforms` in `GenesisFullscreenView.Trailer.cs`).
- Pointer/touch drag follows horizontal movement with a 12 px horizontal-dominance threshold; slow drags snap by nearest card, fast swipes include projected velocity (`MomentumMs = 180`, velocity clamped) and can move up to four buffered cards; `EaseOut` animates the snap, then `SelectIndex` updates metadata and the main trailer once. A new press during momentum settles the pending target and consumes the press; taps pass through to card buttons, drags cancel clicks. Trailer initialization runs only after selection settles.
- Bug found during desktop testing and fixed: the shelf's `LostMouseCapture` handler was triggered by the tapped card losing capture when the viewport took capture at drag start, which immediately finished every drag. The handler now ignores bubbled capture-loss from child buttons (`ReferenceEquals(e.OriginalSource, viewport)`), and pointer events use `AddHandler(..., handledEventsToo: true)`.
- Desktop pointer-drag validation: a fast horizontal drag moved from Baldur's Gate 3 (index 0) to Crypt Custodian (index 4) with snapping and metadata/trailer update; a slower drag (`-379.9 px`, velocity `-0.64`) settled two games forward; taps/clicks still selected one card without launching a game. Physical touchscreen promotion on the ROG Ally X was not tested.

## 7. Protected functionality

- Automated managed regression (`scripts/Test-ManagedRegression.ps1`): 8 suites / 195 checks passed (`RomDiscovery 25`, `ScalingTarget 12`, `FullscreenRoute 45`, `Streaming 47`, `PowerControls 23`, `OfflineTrailers 4`, `HudReadings 15`, `SaveSync 24`). `FullscreenRoute` includes eight new `CarouselPhysics` checks for drag vs tap, drag bounds, slow/fast momentum, clamping, single-game limits, ease-out and wrapping.
- Synthetic ConsoleHome route suite (`dotnet run --no-restore -c Release --project tests/ConsoleHome`): 79 checks passed; `-- --sidebar` passed 93 checks, including inline handoff, fullscreen workspace/Back, external workspace scope and sidebar coverage.
- Managed validation build: 0 warnings, 0 errors.
- Power/Scaling/Streaming/Offline/hidden-scrollbar/ROM/save-sync behaviors are covered by the suites above; no dependency, hardware or streaming implementation was replaced.

## 8. Acceptance testing evidence

| Requirement | Evidence | Status |
| --- | --- | --- |
| Fullscreen buttons stay in fullscreen | Desktop: all sidebar shortcuts, 10 performance cards + brightness, profiles, Add ROM/Add game/Edit sidebar, nested Streaming pages, tabs/More controls, workspace switching; route tests verify inline handoff/workspace | Desktop verified |
| Fullscreen menu opening unchanged | Desktop: HUD Full-screen Home opened 1920×1080 with v3.1.1-rc5 | Desktop verified |
| Library opens Genesis | Desktop: Library opened Genesis with restored layout | Desktop verified |
| Collections restored/filter | Desktop: Windows chip filtered 51/916; code derives from existing state | Desktop verified |
| Main + two miniature trailers simultaneous | Desktop frame-diff: hero + four neighbors moving; only main audio path unmuted | Desktop verified (audio muting code-verified) |
| Media controls hidden/reveal/dismiss | Desktop screenshots and playback continuation | Desktop verified |
| Smaller details panel/full info | Desktop: 400×164 panel and Details overlay | Desktop verified |
| Pointer drag multi-game momentum/snap | Desktop injected pointer drags moved 4 games and 2 games | Desktop verified; physical touch untested |
| Tap vs drag / launch separation | Desktop click selected one card; drags did not launch | Desktop verified |
| Controller/keyboard/mouse | Desktop: mouse/touch-style clicks, keyboard arrows/Enter/Esc and Back header verified in workspace and nested route; controller suite passed; physical controller untested | Partial (desktop keyboard/mouse verified) |
| Rapid navigation/resource stability | Regression suites and runtime session; no crashes in log | Desktop verified (limited soak) |
| Lossless Scaling/Ally repairs preserved | Regression `ScalingTarget`/`Streaming`/`PowerControls` passed; code unchanged | Automated only |
| No visible scrollbars | Desktop screenshots of HUD/Home/Genesis/details; hidden-scrollbar suite | Desktop verified |

## 9. Release delivery

- Build: `dotnet publish app/GHelper.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 --output ..\Unified-RC5-Payload`; native `ExoticAdlxBridge.dll` reused unchanged from the validated rc.4 payload.
- Packaging (final follow-up): Inno Setup 6 compiled `WinXotic-Main.iss` (ProductName `WinXotic`, ProductId `WinXotic.Desktop`, per-user `%LOCALAPPDATA%\Programs\WinXotic`) to `WinXotic-Unified-Setup-x64.exe`; portable `WinXotic-Unified-Portable-x64.zip` created from the payload.
- Corrected installer SHA-256: `525e1e78be30c0d249c1e35dd54bf9349edd6a41736563648b90c88e5f9dc125`.
- Corrected portable ZIP SHA-256: `75dea4e33b05f3835c07b71b48495aaf5becd51a14429ff8d2a2b4433782c6ad`.
- Portable check: extracted ZIP `WinXotic.dll` (`34985be4ceecb03b91bc1187cd2c1c3df06f412eb517254093e311b3c82f06e3`) and `WinXotic.exe` (`f3c79ee60fef1a8b3e7df1c5cae831df9e8e5d43cb0d6a0a43c041fc5777da1e`) hashes matched payload; `WinXotic.exe` ProductVersion `3.1.1-rc.5`; packaged README includes the final navigation follow-up.
- Installer upgrade: silent install exit code 0; installed `WinXotic.exe`, `WinXotic.dll` and `ExoticAdlxBridge.dll` matched payload hashes; only one `WinXotic` folder under `%LOCALAPPDATA%\Programs` (no Preview duplicate); `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\WinXotic.Desktop_is1` reports `WinXotic version 3.1.1-rc.5`; `%APPDATA%\GHelper\config.json` SHA-256 remained unchanged before/after install (`779F451961108485C287D3815AA8F6F0227432714F0EF008370AD06EC99C0D34`); `%LOCALAPPDATA%\WinXotic` remained 6545 files / 6,449,796,358 bytes.
- Installed-executable check: launched `%LOCALAPPDATA%\Programs\WinXotic\WinXotic.exe`, opened fullscreen Home, opened Streaming workspace inside fullscreen and used Back to return to Home; no new crash reports (newest crash files remain from the earlier abandoned reparenting attempt at 03:10–03:12, before the overlay correction).
- Startup: scheduled task `GHelper_S-1-5-21-129004008-532710657-2459266303-1001` is Ready/enabled, runs `%LOCALAPPDATA%\Programs\WinXotic\WinXotic.exe startup` in that folder.
- No WinXotic process was left running after verification.

## Remaining physical validation

Physical ROG Ally X validation was not performed. The following require the owner's device:

- Real touchscreen drag/momentum gestures (WPF pointer promotion and touch latency on the Ally X panel).
- Physical controller, back paddles, D-pad/analog stick and focus behavior.
- Audible verification of main-only audio through device speakers/headphones.
- Real Lossless Scaling session with HUD over a game, real game launch/return, sleep/wake, charging/wattage telemetry, streaming integrations, provider/trailer acquisition and extended soak.

## 10. Final fullscreen navigation follow-up evidence

- Checkpoint commit `2570ea1` (`Checkpoint: before final fullscreen navigation fix`); final source fix commit `f6ad0b8` (`Keep fullscreen menu features inside ConsoleHome workspace`).
- Implementation: `app/UI/ScreenNavigation.cs` (`IHomeNavigation.HandleBack`, `WorkspaceNavigationScope`, `HasBlockingChildRoute`, `Route.ScreenForm`, `Route.Back`, `ShowAsync`), `app/UI/ConsoleHome.cs` (`Command.Workspace`, inline `Handoff`, `OpenExternalWorkspace`/`CloseWorkspace`/`HandleBack`, external workspace scope), `app/Settings.ConsoleHome.cs` (sidebar/performance/card commands, Add ROM/Add game/Edit sidebar stay in Home), `app/Settings.Hud.cs` (`hudBrandRow`, `navigateHudPage`), `app/Settings.FullscreenWorkspace.cs` (ConsoleHome-styled overlay, `← Back`, layout/opacity/enabled handling, old capture/restore helpers retained), `app/Settings.HudController.cs` (workspace keyboard arrows).
- Tests after final edits: Release build 0 warnings / 0 errors; `scripts/Test-ManagedRegression.ps1` 8 suites / 195 checks pass; ConsoleHome 79 checks pass (`--sidebar` 93 checks pass).
- Desktop runtime audit (not physical Ally validation), against the corrected payload and then the installed executable:
  - Sidebar shortcuts: Streaming, Save sync, Capture, Media, Shortcuts, Tools and Settings each opened inside the fullscreen ConsoleHome frame with the left rail, no side HUD, and `← Back` returned to fullscreen Home. Switching Streaming workspace to Media workspace and then Back returned to Home.
  - Performance: all ten performance cards and Brightness opened the fullscreen Performance workspace and Back returned Home. Profile Silent/Balanced/Turbo selections stayed in fullscreen Home and applied there.
  - Import/edit: Add ROM opened the existing fullscreen importer route; Back returned Home. Add game opened the fullscreen Smart Library/import route; Back returned Home. Edit sidebar opened the existing fullscreen editor route; Back returned Home.
  - Nested/menu controls: Streaming → PC hosts and profiles opened fullscreen; Esc returned to Streaming workspace and Esc again returned Home. Keyboard Down moved focus inside the workspace, Enter opened the nested route, Esc returned to workspace, Esc returned Home. Display/More controls pages, All tab filters remained fullscreen.
  - Exit/independence: explicit Return to HUD from Home restored the side HUD at 575×1046; explicit Return to HUD from an open workspace restored the side HUD on the current page; Esc from Genesis restored the visible side HUD; side HUD pages remained independently usable.
  - Library/Genesis and approved Library behavior (Play, Details, All games, posters, shelf) were not redesigned; Library opened Genesis fullscreen and Esc returned to the side HUD.
- Evidence screenshots are workspace-local (`rc5n-*.jpg`), including `rc5n-ws-sheet.jpg`, `rc5n-card-sheet.jpg`, `rc5n-tabs-sheet.jpg`, `rc5n-addrom*.jpg`, `rc5n-addgame*.jpg`, `rc5n-editsidebar.jpg`, `rc5n-nested-sheet.jpg`, `rc5n-esc-back.jpg`, `rc5n-library.jpg`, `rc5n-after-library-esc.jpg`, `rc5n-switch-media.jpg`, `rc5n-exit-hud.jpg`, `rc5n-exit-workspace.jpg`, `rc5n-kb-*.jpg`, `rc5n-installed-*.jpg`.
- Corrected packaging: payload/README/NOTICE/LICENSE refreshed; installer `WinXotic-Unified-Setup-x64.exe` SHA-256 `525e1e78be30c0d249c1e35dd54bf9349edd6a41736563648b90c88e5f9dc125`; portable `WinXotic-Unified-Portable-x64.zip` SHA-256 `75dea4e33b05f3835c07b71b48495aaf5becd51a14429ff8d2a2b4433782c6ad`.
- Upload: corrected artifacts were uploaded to the existing private prerelease `https://github.com/ItzReallyExotic/WinXotic/releases/tag/v3.1.1-rc.5` (all six assets replaced and checksums verified); the tag still points to original commit `0035c73` while the release assets and notes describe the corrected follow-up build from `f6ad0b8`. Local copies remain in `Unified-RC5-Release`. Rollback releases `v3.1.1-rc.4` and `v3.1.1-rc.3` remain.
- Physical ROG Ally X acceptance remains unverified: touchscreen gestures/latency, physical controller/paddles, audible main-only audio, real game launch/return, real Lossless Scaling session, HUD over game, sleep/wake, charging/wattage telemetry, streaming, provider updates and extended soak.
