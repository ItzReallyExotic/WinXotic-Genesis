# WinXotic architecture

## Pulse 2.1.6 · 29 December 2026

AllyControl samples workload, PulsePolicy chooses a bounded limit and PowerGate serializes APU writes with mode changes. The Windows SDK GameInput client uses process foreground policy. RecentTrailerShelf retains one audible owner. Only Pulse uses BatteryBudget, which applies reversible APU reductions. GamingPriority checks game state every five seconds and signals the Axiom agent. TrayRecovery holds a process handle through exit and launches a replacement through the existing single-instance gate.

Pulse remembers the working allowance when a 1 W trial cut causes a frame rate or pacing regression during the next six samples. It uses that value as a minimum and starting point across sessions. Temporary demand can raise the allowance. Battery budgeting respects the minimum. The actual APU reading can still fall below it when idle.

Without a saved minimum, Pulse starts at 13 W. Auto follows an FPS limit or uses the median of five samples, bounded by the refresh rate. When supported, Windows ETW provides per-process frame intervals and Pulse watches the 95th percentile for uneven delivery. AMD FPS is the fallback. Pulse tests 1 W cuts after eight stable samples, reverses a cut when delivery deteriorates, and rejects extra power if measured FPS fails to improve. Without FPS it can step down on light load and return to 13 W under demand. Pulse cannot promise a particular frame rate or total discharge.

## 2.1.0-alpha.5

Updates loads the two ASUS feeds on open. UpdatesController compares the present-device inventory and MCU registry values. AsusPackage verifies and stages one installer and UpdatePublisher checks Windows trust. ScreenNavigation hosts paged results. PreviewCosmicResolution validates Windows mode and visible geometry before and after persistence.

RouteLayout measures the working area and reserves the navigation header. ScreenNavigation fits embedded settings pages. The sidebar arranges visible icons and renders nine games per shelf page. [Release notes](RELEASE-v2.1.0-alpha.5.md) · [Validation](docs/ALLY-RENDER-AUDIT.md)

## Automated Ally regression · 2026-12-20

LocalLlm prepares the decoder under its existing inference semaphore. Neural voice loading uses a separate single-flight gate. The dashboard remembers an inactive clip only while the original game remains selected. [Evidence](docs/AXIOM-ISOLATED-REGRESSION.md)

## Ally X companion candidate · 2026-12-20

The intelligence service owns conversational state. Personality context and model templates are separate from the command router. [Handheld evidence](docs/AXIOM-HANDHELD.md)

## Ally companion evaluation · 2026-12-20

The temporary benchmark process is independent of WinXotic. Its loopback HTTP interface is excluded from the product. Axiom runs locally on the handheld. [Evidence](docs/AXIOM-COMPETITION.md)


## Engineering checkpoint · 2026-12-20

The tray owns local HUD and console activation. Axiom remains independent. ADLX transactions run in bounded child processes. [Local results and rollback](docs/GENESIS-LOCAL.md) | [Earlier evidence](docs/GENESIS-READINESS.md)

## 2026-12-16 - Genesis fullscreen transplant

Fullscreen presentation is now a WPF `UserControl` (`app/Fullscreen/GenesisFullscreenView*.cs/.xaml`) hosted by WinForms `GenesisFullscreenForm` through `ElementHost` inside `ScreenNavigation.OpenFullscreen`. The host preserves the former Form contract used by `SettingsForm` callbacks. All state, filtering, artwork cache, launching, controller input and trailer acquisition/playback come from original WinXotic services (`GameLibrary`, `CosmicArtwork`, `LibraryLauncher`, `LibraryGamepad`, `OfflineTrailer`, `LibraryMediaQueue`, `LibraryTrailer`, `TrailerDownload`, `TrailerMigration`). Genesis contributes XAML resources, `Command.png`, layout styling, shelf/hero presentation and animation code only; no Genesis backend class is referenced. `UseWPF` is enabled in `app/GHelper.csproj` with explicit `System.IO` and `System.Net.Http` implicit usings restored. The old `CosmicLibraryForm` remains compiled as rollback/static artwork helper but is not opened by the active entry.

## 2026-12-15 - ROM discovery - Descriptor classification

Playlists use the scanned boot index. Track sheets may still reference unlisted raw tracks. Playlist-only profiles retain their existing behavior.

## 2026-12-15 - WX-18/19 - HUD quality selection

The streaming HUD uses ControllerComboBox.SelectionChangeCommitted instead of SelectedIndexChanged.

## 2026-12-15 - WX-10/12 - Assignment refresh

RefreshTrailerAssignment reconciles the player before updating Watch, independent of focus and autoplay gates.

## 2026-12-15 - WX-18 - Quick Connect preferences

Both Quick Connect preferences commit through the same atomic writer as the power profile.

## 2026-12-15 - WX-16 - Shared trailer files

Normalized Windows path equality collapses a shared sequence into one full selection.

## 2026-12-15 - WX-07 - Home cancellation race

Home tiles check the parent result before Button.OnClick can clear it. Both OK and Cancel survive the pending route interval.

## 2026-12-15 - WX-04 - Interactive synthetic Home preview

The synthetic runner hosts production ConsoleHome in ScreenNavigation. External intents return to a fresh synthetic page. No production host services are bound.

## 2026-12-15 - WX-07 - Controller poster selection

A subsequent Button click can reset DialogResult. The Home handler preserves the selected delegate and reasserts OK while the route is closing.

## 2026-12-15 - WX-04 - Home layout and LCD route

Home reads the LCD once per opening off the UI thread. The editor remains under SettingsForm ownership after route restoration. A missing, ambiguous or invalid sample shows Unavailable.

## 2026-12-15 - WX-09 and WX-15 embedded playback focus

TrackPlaybackWindow subscribes to the top-level form for the visible library and unhooks on owner change, hide, close or disposal. LibraryTrailer.Suspend releases outstanding work while retaining completed selections. Stop still resets selection state.

## 2026-12-15 - WX-18 PlayStation streaming profile isolation

Quick Connect and library launches carry the process start filename and selected profile into BackgroundActivity.StreamSession. Stale or pending cards cannot resolve settings. An empty explicit profile retains the upstream default behavior. The console page snapshots nickname, address, profile, presentation and client for pending registration checks.

## 2026-12-15 - WX-21 Lossless Scaling target lifetime

Each HUD opening has a distinct target ticket. Only an accepted request survives Hide. Reopening cancels an active request. Recheck window identity, focus, authorization and held keys before dispatch. Override and reset share a single CommitStrings write.

## 2026-12-15 - WX-07 and WX-09 console panel navigation

LibraryScrollSurfaces.Description uses the native wrapped line count. Console prompts page with one line of context on an isolated shoulder edge. Repeated and combined shoulder inputs are consumed. The existing controller navigation engine handles spatial movement, while Tab retains sequential focus.

## 2026-12-15 - WX-05, WX-07 and WX-24 telemetry painting

The existing full-size surface stores clean header artwork. On resize, count change or narrow layout, the telemetry strip resets. Otherwise the last painted labels determine which cells need copying before drawing new labels. The direct fallback remains bounded by the existing cache cap.

## 2026-12-15 - WX-04, WX-06 and WX-07 Home navigation

Home reads the shared rail order from committed HUD TabIndex values and routes the editor after HUD restoration. SidebarDestinationList handles explicit activation separately from ordinary lists. A selection change redraws the spotlight and its child margins without refreshing the header.

## 2026-12-15 - WX-09 and WX-15 Home details and trailer playback

CosmicLibraryForm.GameHub owns the shared panel, initial selection guard and Watch subscription. TrailerActionUpdated runs on footer state changes. Disposal detaches the handler. Opening Details suppresses startup trailer selection over the panel.

## 2026-12-15 - WX-11, WX-16 and WX-17 Queue and assignment recovery

LibraryMediaQueue builds a snapshot excluding only the completed manual request and related retry record. GameLibrary adds the updated catalog under its existing locks and submits the combined settings to CommitStrings. Bulk tasks retain independent follow-up work. Saved authorization is rechecked before transfer and at assignment.

## 2026-12-15 - WX-11 Media tool identity and provider references

MediaDependencies.VerifySetAsync checks role-specific banners after probing a complete set. The cache reuses unchanged paths by timestamp and length, then revalidates expected roles. Idle provisioning consults existing tools and the explicit automatic setup preference.

## 2026-12-15 - WX-11 Per-source offline permission

TrailerPermission binds a SHA-256 URI fingerprint, full or micro destination and explicit attestations. The queue validates explicit requests at enqueue and dispatch and checks saved grants before automatic non-Steam transfer. The cache independently checks before disk or tool setup. Steam provider discovery retains its existing source policy. Only approved metadata links support future bulk retrieval.

## 2026-12-15 - WX-05 and WX-19 Battery and GPU telemetry

ReadBatteryDisplay combines raw Windows status with a single immutable sample published by the existing sensor reader. Valid native percentage wins. A seven-second expiry covers one five-second sensor interval plus a HUD refresh. GpuReading retains the existing temperature gate and validates numeric usage fields separately.

## 2026-12-15 - WX-04 and WX-20 Full-screen performance profiles

The existing mode dictionary feeds the full set into ConsoleHome. For overflow, one pinned active item and two reusable tiles share the row with a pager. Without a current selection three reusable tiles are shown. The HUD dispatches the captured ID after restoring its own view.

## 2026-12-15 - WX-07 and WX-15 Controller access to tabbed settings

ControllerNavigation maps the header to its selected tab rectangle. It enumerates only the visible page, prefers vertical moves inside it and falls back to the header or footer at page boundaries. Both LibraryDialog and hosted ScreenNavigation use this code.

## 2026-12-15 - WX-15 Manual playback and natural completion

LibraryTrailer tracks manual intent across decoder handoffs. A stopped state counts as completion only after confirmed playback without looping or with a pending full clip. A completed selection suppresses automatic replay until a new selection or explicit restart.

## 2026-12-15 - WX-18 Streaming profile recovery and measurements

RemoteSettings compares the edited host and effective settings under a process lock. AppConfig.CommitStrings publishes changes after atomic file replacement. UI refresh suppresses selection writes. One most recent StreamReport carries an optional pairing ID. Unpaired results match by address only.

## 2026-12-15 - WX-08, WX-09 and WX-24 Controller recovery and Home rendering

Home keeps one background and a header strip through 2304000 pixels and 4096 pixels of width. Larger panels use direct painting. Selection or artwork updates invalidate the background. Telemetry invalidates the strip. Resize and disposal release both surfaces. Child controls retain independent paint and focus paths.

## 2026-12-15 - WX-04 to WX-06 Home navigation and compact readings

ScreenNavigation forwards new presses only to the active IHomeNavigation route. Home routes controls through the HUD eligibility predicate. Header-only paints skip banner rendering. Compact readings cache measured caption widths until font, DPI or value changes. Numeric readings receive space before long profile names.

## 2026-12-15 - WX-23 Media session controls

MediaTransport serializes widget requests on the HUD thread. Hiding invalidates stale results. The command path checks the same session and current capabilities before calling the specific Windows transport operation. Refresh stops with the hidden panel.

## 2026-12-15 - WX-22 Save comparison and interrupted replacement recovery

ExoticSaveSync uses the transfer gate for recovery, compares the inspected local and backup revisions on restore, verifies both sides after replacement, and commits the matched digest with its timestamp through CommitStrings. Recovery retains original bytes in a private same-volume archive. Cross-volume recovery only copies verified snapshots.

## 2026-12-15 - WX-20 and WX-25 Interrupted boost recovery

PowerNative supplies BoostRecovery to CpuBoostPolicy. The existing SettingsStore flushes and atomically replaces boost.json before each temporary write. A process-held lock spans the session. Startup moves the intent to review before replay. Matching plan and expected AC-first write states permit reconciliation. A successful readback consumes the evidence. Review files prevent automatic retries.

## 2026-12-15 - WX-19 and WX-20 Overlay lifetime and session profiles

FpsMonitorLifetime serializes ownership of opening, pumping and cleanup. Each monitor uses a unique session name and releases its own handles. TemporaryProfile supplies a transient Modes.GetCurrent override. Manual selection revokes ownership. The existing mode controller applies changes. CpuBoostPolicy snapshots both plan indices and avoids overwriting later values or reactivating an old plan.

## 2026-12-15 - WX-18 and WX-21 Stream and shortcut targets

BackgroundActivity captures a provider-specific StreamSession. Requests use its own callbacks, validate session identity and reserve a single pending transition. Scaling compares the Windows session, process ID and start time of the tool before dispatch, alongside the existing game window and binding checks.

## 2026-12-15 - WX-12 through WX-16 Local trailer migration

TrailerMigration prepares content-addressed copies under the configured trailer root. SHA-256 and local decode checks precede a single configuration commit of current and prior slots plus phase4_trailer_relocation. The catalog and state locks guard against stale path changes. Source hashes and unrelated preferences remain attached. The downloader accepts a test HTTP client while production uses its existing handler.

## 2026-12-15 - WX-06 and WX-15 Pacing and playback cleanup

The test harness compares Thread.Sleep pacing with scoped one-shot waitable timers. The application keeps its event-driven callbacks and UI timers. Preview requests attach a resize observer to the top-level host, detach it on reset, cancel pending playback and release the retired ActiveX control.

## 2026-12-15 - WX-06 to WX-08 Sidebar responsiveness and persistence

The sidebar maps destination slots to existing entries. It reuses the slot buffer, updates only changed bounds and stops settling when no edge scroll or animation remains. Layout and drag lock use CommitStrings. Load processes valid rows individually, merges legacy streaming entries and keeps required destinations visible.

## 2026-12-15 - WX-09 Fullscreen titles and navigation

The initial path enters filtering before the first render. Direct startup launch also rechecks the selected path. A single absolute index calculation maps arrow and D-pad movement to the 24-title pages. Carousel focus adds scroll range for the clipped native scrollbar gutter.

## 2026-12-15 - WX-17 Durable media queue decisions

The UI thread owns the shared queue. CommitStrings publishes pending jobs, failures and pause state together for user actions and worker exit. Routine updates use StageStrings under the configuration lock and coalesce disk flushes. A failure pauses dispatch and marks pending changes in memory. The settings scanner counts direct API references separately from grouped writes.

## 2026-12-15 - WX-25 Bounded recovery and diagnostics

SettingsStore validates staged and current JSON before atomic replacement. AppConfig schedules two delayed retries for a pending I/O failure and resets the budget after a successful commit or new edit. The existing health collector deduplicates observations and supplies the diagnostics panel. Save and streaming callers distinguish cancellation from client timeouts.

## 2026-12-15 - WX-22 Recovery at save replacement

Existing-file updates use File.Replace with an adjacent recovery path. If its digest differs from the reviewed destination, copy the displaced bytes to a local snapshot. Restore them only if the candidate still occupies the destination. Capture a second competing version displaced during this undo. Failure leaves outstanding recovery files blocking further sync. New destinations use non-overwriting moves.

## 2026-12-15 - WX-22 Save Sync conflict review

SyncAsync holds the transfer gate while inspecting both versions off the UI thread. Manual confirmation runs on the originating UI context. Folder, index and full revision details are checked again before reconciliation. File copies compare source, staging digest and destination before replacement. External writers are independent of the in-process transfer gate.

## 2026-12-15 - WX-18 Streaming PC safeguards

RemoteSettings parses hosts independently and guards writes if some records cannot be recovered. PrivateEndpoint checks spelling before normalization. MoonlightTarget compares every matching identity and the current numeric endpoint before catalog launch. The client retains transport control.

## 2026-12-15 - WX-07 / WX-28 controller handoff and settings confirmation

LibraryGamepad.Router tracks dead zones and eligibility per controller and limits disconnected-slot polling. ControllerNavigation.Destination supplies the same spatial choice for movement and reachability tests. ControllerComboBox separates preview from confirmation on four settings.

## 2026-12-15 - WX-19 and WX-21 overlay positioning and shortcut validation

OSDNativeForm.FitToDisplay is shared by creation, dragging and restoration. Hidden creation and delayed recreation respect the overlay lifecycle. LosslessScalingHotkey.DispatchChecked resolves the configured binding before the final eligibility check. No changes to scaling software.

## 2026-12-15 - WX-04 / WX-28 full-screen Home and capture evidence

Settings.ConsoleHome binds operations from the existing HUD and library. UI/ConsoleHome renders the view and returns one intent. ScreenNavigation.ShowFullscreenAsync restores the owner before dispatch. Existing self-navigating library routes retain their own input handling. Artwork uses bounded local cache reads.

## 2026-12-15 - WX-10 through WX-17 local assignment and recovery

OfflineTrailer availability is shared by details, action menus, queue status and player selection. LibraryTrailer tracks a single alternative on failure only. GameLibrary checks slot availability under CatalogGate and retains all stored references for cleanup.

## 2026-12-15 - WX-22 / WX-06 screen-off completion and responsive wake

ScreenOffSession owns cancellation through final sleep preparation and checks eligibility twice. A newer display wake supersedes pending callbacks. Display off or suspend cancels delayed restoration.

## 2026-12-15 - WX-16 / WX-25 automatic trailer source recovery

LibraryMediaQueue.DownloadAsync treats provider timeout independently from caller cancellation. Automatic sources are deduplicated and tried once per queue attempt. No extra provider or retry service.

## 2026-12-15 - WX-08 / WX-25 durable sidebar lock and layout recovery

Settings.LayoutPersistence is part of SettingsForm. It validates each order entry and single-filter override separately and flushes AppConfig only on explicit edits.

## 2026-12-15 - WX-22 in managed regression

The regression wrapper checks eight process results and minimum evidence counts. The save harness operates on production reconciliation code with temporary files.

## 2026-12-15 - WinXotic save transfer and restore guards

ExoticSaveSync serializes mapping edits and game entry with transfers. The library fails closed when transfer ownership is unavailable. RestoreSnapshot handles filesystem checks independently of Syncthing configuration.

## 2026-12-15 - WX-03 and WX-23 comparison

docs/WINHANCED-COVERAGE.md separates embedded features, system handoffs and unverified equivalents. The settings scanner indexes AppConfig method call sites.

## 2026-12-15 - WX-05 compact telemetry and regression command

Settings.HudReadings submits immutable samples to UI/HudReadings, which formats only changed fields. Existing hardware refresh cycles gate HUD APU sampling by visibility and selection. The overlay and HUD synchronize access to the same energy counter. No dedicated HUD timer.

## 2026-12-15 - Display controls

Debounced brightness requests run off the UI thread. Read the active WMI instance before writing and require matching identity and percentage on readback. Reject ambiguous panels and discard stale results.

## 2026-12-15 - Controller sidebar scrolling

Sidebar buttons use the committed tab order and skip disabled or hidden entries. Other controls retain spatial navigation. Touch displacement maps to a bounded vertical offset when dragging is locked.

## 2026-12-15 - CPU Boost controls

CpuBoostPolicy serializes writes, snapshots both source indices, verifies the active plan and checks readback. On failure it attempts to restore changed values still matching its request and avoids reactivating a superseded plan. The displayed state describes the Windows policy index.

## 2026-12-15 - Unified streaming

Keep the old numeric sidebar IDs for migration. Map both to one Streaming page, preserving the first visible provider's position and icon. A host without a dedicated profile uses the original shared settings. Controller focus restoration rejects hidden, disabled and out-of-scope controls. Pairing identities are checked against the active client records and retained through catalog and stream selection.

## 2026-12-15 - Media queue controls

The queue deduplicates restored jobs and retains failure records for duplicate requests. Queue selection is mapped by job object identity so replacement rows cannot inherit a stale action. Restored null and duplicate queue entries are filtered before dispatch.

## 2026-12-15 - Fullscreen startup

ScreenNavigation attaches the fullscreen route and disables prior controls before showing a hidden owner, allowing HUD visibility callbacks to see the current route. Ordinary dialogs retain their original timing.

## 2026-12-15 - Playnite export videos

ReadPlayniteExport resolves explicit relative sidecars before GUID-based files. The library passes each discovered video through its existing validated local import pipeline independently.

## 2026-12-15 - Micro trailer segment and restore

Manual clipping uses the existing local FFmpeg generation pipeline with one input range. Original montage mode remains available. Library metadata persists one previous path and source hash per slot. Restoration rechecks the current and previous paths under the library lock.

## 2026-12-15 - Lossless Scaling focus and managed validation

SettingsToggle captures a visible foreground window before showing the HUD. LosslessScalingTarget checks its handle, PID, start time and executable twice after hiding the HUD, then checks again at dispatch. The shortcut remains a toggle without a scaling-state API.

## 2026-12-15 - Recursive discovery

The nearest matching collection supplies the profile while the requested folder bounds discovery. The automatic cooldown now uses the full profile and applies only after a successful nonempty automatic scan.

## Offline trailer routing

`OfflineTrailer.Resolve` selects existing local files independently of web metadata. The queue and local import paths call `GameLibrary.AssignTrailer` after validation. Under the catalog and state locks this checks the expected slot, preserves other changes and publishes the cache after AppConfig.CommitStrings succeeds. Optional source hashes separate reuse from editable online links. The same Windows Media Player host handles full and micro playback. Settings and metadata types are split from the player and provider code so the linked harness can exercise production behavior.

## Components

| Component | Path | Responsibility |
|---|---|---|
| Desktop application | `app/GHelper.csproj` (WPF, `net10.0-windows10.0.19041.0`) | window, HUD, fullscreen library, settings, all user actions |
| Native bridge | `native/ExoticAdlxBridge` (C++ / CMake) | reads AMD ADLX values (AFMF, RSR, RIS, frame limits) that .NET cannot read |
| Installer | `installer/WinXotic.iss` | Inno Setup definition for the Setup EXE and the uninstaller |
| Build scripts | `Build-Exotic.ps1`, `scripts/Package-WinXotic.ps1`, `scripts/Sign-WinXotic.ps1` | build, package, sign |
| Upstream review record | `upstream-components.json` | upstream projects, reviewed commit and licence for each |
| Documentation set | `README.md`, `WINXOTIC-*.md`, `docs/` | feature matrix, completion register, signing, performance, roadmap, translations |

## Application areas inside `app/`

`Ally/`, `Battery/`, `Display/`, `AnimeMatrix/`, `AutoUpdate/` hold the feature areas. `HardwareControl.cs`, `AsusACPI.cs`, `AmdGraphicsFeatures.cs` and the `Asus*.cs` settings files talk to the hardware. The library, emulation and remote-play code sits in its own folders next to these.

## Data flow

1. The window reads the installed state from the local settings file under `%APPDATA%`.
2. Hardware reads and writes go through ASUS ACPI (WMI), the Windows battery and display APIs, and the ADLX bridge DLL.
3. The library reads Steam libraries and the user's own entries, then launches games as separate processes.
4. Artwork, metadata and trailers are fetched in the background and cached locally.
5. Updates read official releases from the public repository, stage the download and verify the GitHub SHA-256 before use.

## Security boundaries

- Nothing is sent to a paid AI provider. There is no model client in the application.
- The only network calls are the official release check, artwork and metadata lookups, and the user's own streaming hosts.
- Signing keys are held outside the repository and are used only by `scripts/Sign-WinXotic.ps1`.
- The upstream code is used under its own licence; `upstream-components.json` records the reviewed commit and the licence for each project.

## Repository split

- `ItzReallyExotic/WinXotic` — **private**. Full source, building history, unfinished branches.
- `ItzReallyExotic/WinXotic-Release` — **public**. Release notes and compiled assets only. It must not hold internal development state.

### Ally X supervised pass · 2026-12-20

Only a changed pointer position takes audio focus from directional navigation. The visible shelf owns and closes its players. [Evidence and rollback](docs/GENESIS-SUPERVISED.md)
