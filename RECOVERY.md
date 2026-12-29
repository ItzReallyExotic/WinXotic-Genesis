# WinXotic recovery

## Pulse 2.1.6 · 29 December 2026

Exit the tray and Axiom agent before replacing files. Restore the previous version and per-user configuration from a private backup if necessary. The foreground policy ends when the Side Hub hides. Select a fixed profile to reset Pulse.

Records use a local hash of the executable path, AC or battery, target FPS setting and display refresh rate. Games sharing a host executable may share a record. With Pulse active, use Pulse settings → Reset game minimum to relearn the current combination after graphics changes. If the path is inaccessible or storage fails, protection can still apply within the current session.

Automatic tray recovery is enabled by default. A helper waits on the tray process without polling. An abnormal exit can trigger two background restarts with short delays. Two minutes of stable operation resets the counter. Use Quit to exit intentionally. Forced termination may trigger recovery. A hung process or an exit that also kills the helper requires a manual restart.

## 2.1.0-alpha.5

Display changes request the prior mode if readback or layout verification fails. Driver setup remains a separate ASUS process once launched. Closing WinXotic does not cancel an active installer. Recheck versions after restart.

Exit both processes and restore the previous installation with its matching user data backup. [Release notes](RELEASE-v2.1.0-alpha.5.md) · [Validation](docs/ALLY-RENDER-AUDIT.md)

## Automated Ally regression · 2026-12-20

The baseline checkpoint e6f7ca7 predates the latency and controller work. These tests require no installed rollback. Disable standby preparation under Runtime if additional memory pressure occurs. [Evidence](docs/AXIOM-ISOLATED-REGRESSION.md)

## Ally X companion candidate · 2026-12-20

The candidate has no installed migration. Preserve the installed build and use source checkpoint `690cd2e` for comparison. [Handheld evidence](docs/AXIOM-HANDHELD.md)

## Ally companion evaluation · 2026-12-20

Verified the full private alpha.3 source bundle at 690cd2e and checkpoint/axiom-690cd2e. No rollback of the installed app was attempted. [Evidence](docs/AXIOM-COMPETITION.md)


## Engineering checkpoint · 2026-12-20

Original source at safety/genesis-20261220. Local backup in %LOCALAPPDATA%\GenesisRollback-2cd80d1. See verified original hashes and binary rollback instructions. [Local results and rollback](docs/GENESIS-LOCAL.md) | [Earlier evidence](docs/GENESIS-READINESS.md)

## 2026-12-16 - Genesis fullscreen transplant

To roll back the fullscreen presentation, check out `checkpoint/pre-genesis-fullscreen-e7f5b44` (or the working baseline in `omega/offline-trailers` at `e7f5b44`) and rebuild. Recoverable pre-transplant backup (kept outside the repository): `WinXotic-pre-transplant.bundle` and `WinXotic-source-pre-transplant.tar.gz`. No installed WinXotic settings/profile directory was found to alter; no deployment or user-data change was made. Do not delete the independent Genesis donor repository; it remains the reference for the original transplant.

## 2026-12-15 - ROM discovery - Descriptor classification

Correct invalid descriptors and rescan. Original game files remain untouched.

## 2026-12-15 - WX-18/19 - HUD quality selection

Cancelling restores the original index including custom resolutions without matching presets.

## 2026-12-15 - WX-10/12 - Assignment refresh

Reconciliation leaves source media and assignments intact.

## 2026-12-15 - WX-18 - Quick Connect preferences

Existing setting names and values remain compatible.

## 2026-12-15 - WX-16 - Shared trailer files

Both stored assignments survive selection unchanged.

## 2026-12-15 - WX-07 - Home cancellation race

280198c is the prior source checkpoint. No settings migration.

## 2026-12-15 - WX-04 - Interactive synthetic Home preview

Exit the preview with Escape or close its window. It saves no application state. Previous test entry point remains at 7798b80.

## 2026-12-15 - WX-07 - Controller poster selection

9838aa4 preserves the earlier poster focus behavior. No configuration migration.

## 2026-12-15 - WX-04 - Home layout and LCD route

Preserve local profiles. The predecessor e0a75c3 retains the previous Home composition. This change needs no configuration migration.

## 2026-12-15 - WX-09 and WX-15 embedded playback focus

No settings, media or database conversion. Code rollback can use the b24e311 ancestor in an isolated checkout. Existing assigned clips stay intact.

## 2026-12-15 - WX-18 PlayStation streaming profile isolation

Profile keys remain compatible. Quick Connect commits four fields together on initial client start. A failed write retains the previous values and leaves stream cleanup active. Draft console addresses last only for the open page. Isolate a006ce0 for rollback.

## 2026-12-15 - WX-21 Lossless Scaling target lifetime

No schema change. Follow Lossless Scaling commits an empty lossless_scaling_hotkey override. A failed write leaves the previous value active. Roll back code using the tested 019363e ancestor in isolation.

## 2026-12-15 - WX-07 and WX-09 console panel navigation

No configuration migration. For rollback isolate the commit following d72706b and revert the prompt, navigation and fixture changes together.

## 2026-12-15 - WX-05, WX-07 and WX-24 telemetry painting

Before-change synthetic captures are retained under app/obj/omega-offline/8fd6c25 in this worktree. Both post-change PNG hashes match. No profile migration. Revert the isolated commit after 8fd6c25 for rollback.

## 2026-12-15 - WX-04, WX-06 and WX-07 Home navigation

No settings migration. Back out of the existing editor without saving to discard draft changes. Code rollback can use the tested 0dc1f14 ancestor in a separate worktree.

## 2026-12-15 - WX-09 and WX-15 Home details and trailer playback

Preserve settings and clips. For rollback inspect the change after d79e927 with git log -- tests/TrailerRoute and revert the whole change in an isolated branch. No schema conversion.

## 2026-12-15 - WX-11, WX-16 and WX-17 Queue and assignment recovery

A failed combined write keeps the request and prior slot. Review the storage error and retry after restoring access. A catalog miss waits for manual retry or cancellation. The interruption harness reloads a temporary primary and confirms a rollback copy exists.

## 2026-12-15 - WX-11 Media tool identity and provider references

Select a matching trusted FFmpeg and FFprobe pair from one directory. If a configured copy fails verification, check Media Tools before manually repairing. Existing managed rollback directories are retained.

## 2026-12-15 - WX-11 Per-source offline permission

Legacy requests stay visible with Permission required. Review Source displays the selected video or source path. Cancel leaves it blocked. Approve only if the stated permissions apply. Review keeps the original assignment guard and retry budget. Retry alone grants no permission. To discard a request choose Cancel Selected.

## 2026-12-15 - WX-05 and WX-19 Battery and GPU telemetry

Confirmed battery absence suppresses prior measurements. Missing telemetry expires without changing stored settings. A subsequent valid sample automatically updates the UI. No configuration migration.

## 2026-12-15 - WX-04 and WX-20 Full-screen performance profiles

Paging changes no preferences. If a selected profile changed while Home was open, reopen Home and choose again. No profile conversion or reset is required.

## 2026-12-15 - WX-07 and WX-15 Controller access to tabbed settings

Use Up from the first field to return to the header. Moving between tabs keeps pending edits in their original controls. Normal cancel and save semantics remain in effect.

## 2026-12-15 - WX-15 Manual playback and natural completion

If the media entry changes while playing, Stop trailer stays available. Missing files remain unavailable after stopping. A natural end does not trigger decoder failure recovery.

## 2026-12-15 - WX-18 Streaming profile recovery and measurements

When a profile save is refused, reopen Connected PCs, check available settings storage and reselect the intended PC before editing. Preserve damaged settings and backups for recovery. Rejected edits leave disk and memory unchanged in the locked-file fixture.

## 2026-12-15 - WX-08, WX-09 and WX-24 Controller recovery and Home rendering

A failed tile reset, reassignment or reorder reloads both saved collections and displays the storage problem. Check available space and permissions before retrying. No preference migration is needed.

## 2026-12-15 - WX-04 to WX-06 Home navigation and compact readings

A failed HUD layout write leaves the visible selection unchanged and reports the settings failure. Use the Settings reading editor to restore a preferred order. No migration is required.

## 2026-12-15 - WX-23 Media session controls

If controls time out, inspect playback before retrying because the player may have processed the request. The visible HUD refreshes status again without repeating a command. If multiple Spotify sessions are present, select one in the player.

## 2026-12-15 - WX-22 Save comparison and interrupted replacement recovery

Close the game and stop competing writes. In Save Sync preserve interrupted local or shared saves. The shared option needs a verified available mapping. Check the restore picker for snapshots and compare the hash prefix, length and timestamp. Same-volume originals move into Recovery beside the snapshots. On another volume keep the original temporary files until the private copies are verified and safely archived. Restore explicitly and reconcile before resuming other writers.

## 2026-12-15 - WX-20 and WX-25 Interrupted boost recovery

This update supersedes the in-memory-only boost limitation below. In %LOCALAPPDATA%/WinXotic/Recovery, keep boost.json and boost.review.json private. If review is required, close WinXotic, compare Plan, Ac and Dc with the intended active plan and verify both indices before making any correction. Preserve the review file outside the recovery directory after resolving the discrepancy. Restart to allow future temporary overrides. Never rename a review file to boost.json. A second interruption during recovery requires manual review. Fan, thermal and display restoration after process death remain unverified.

## 2026-12-15 - WX-19 and WX-20 Overlay lifetime and session profiles

Temporary mode and boost snapshots live in memory. A forced exit cannot guarantee hardware restoration. After an interrupted session verify the active power plan and both CPU Boost values and reselect the intended performance profile. Check health notices for a changed plan or failed boost restore.

## 2026-12-15 - WX-18 and WX-21 Stream and shortcut targets

If the HUD reports a pending transition, inspect the client for a close prompt. Reopen the card after switching sessions. For ambiguous scaling targets, confirm one instance in the current session and reopen over the intended game. No settings migration is needed.

## 2026-12-15 - WX-12 through WX-16 Local trailer migration

Undo verifies that prior files still match the copied content and current assignments still match the last migration. Restore changed originals from a trusted backup first. Failed or canceled preparation leaves completed copies available for retry. The cleanup command excludes these copies and protects originals referenced by the active undo record. No cache migration supplies an independent backup.

## 2026-12-15 - WX-06 and WX-15 Pacing and playback cleanup

On a decoder preference failure playback stops. Reopen a verified local clip after checking decoder availability. The existing single alternate-slot attempt remains bounded and keeps the saved assignments.

## 2026-12-15 - WX-06 to WX-08 Sidebar responsiveness and persistence

Unreadable sidebar entries are skipped when loading, with valid rows and defaults retained. Preserve a private copy before saving a repaired layout. A failed commit leaves the previous stored order active. Check writable storage and retry.

## 2026-12-15 - WX-09 Fullscreen titles and navigation

Caption fallback changes the displayed label in memory. Original title and launch records stay intact. Compare the saved catalog and legacy identity before manually editing a missing title.

## 2026-12-15 - WX-17 Durable media queue decisions

For unreadable media records, preserve private settings and the known-good backup. Readable rows remain available after review. Clearing visible jobs retains unreadable rows. Recover damaged records from a trusted backup with WinXotic closed. An immediate storage failure leaves the queue paused in memory. Correct storage and resume before closing. A crash between bulk checkpoints may replay recent work.

## 2026-12-15 - WX-25 Bounded recovery and diagnostics

After repeated settings errors, keep WinXotic open while checking writable storage. Preserve private config.json, .bak and .damaged-* files. A damaged primary is stored separately to avoid destroying a readable .bak. Verify a backup offline and close WinXotic before restoring any configuration. An exhausted write may leave changes in memory only.

## 2026-12-15 - WX-22 Recovery at save replacement

Close games and pause the affected share promptly. Preserve both current saves and adjacent .syncthing.winxotic-*.tmp files in a private recovery folder before temporary-file cleanup. Verify copied SHA-256 values. The main sidecar contains the file displaced by replacement. The -undo sidecar holds the version displaced during rollback. Compare timestamps and content with WinXotic snapshots. After securing the copies and deciding which progress to keep, move remaining recovery files outside the save folders and restore the chosen version. Resume the share and compare both saves again. Sidecars are temporary protection on the same drive.

## 2026-12-15 - WX-22 Save Sync conflict review

If a save disappears after matching, check Syncthing for a deletion, invalid entry or conflict. Keep independent copies of both versions. Confirm the expected file size and timestamp before a manual selection. If the review expires, reopen it. Restore local backup verifies WinXotic snapshot digests. Ludusavi recovery remains untested.

## 2026-12-15 - WX-18 Streaming PC safeguards

For a read-only Streaming PC list, preserve the damaged configuration first. Restore the exotic_remote_hosts value from a known-good private settings backup while WinXotic is closed. Reopen and confirm host names, pairing IDs and profiles before editing. Do not reset all settings.

## 2026-12-15 - WX-07 / WX-28 controller handoff and settings confirmation

If a reconnected controller has a held button or stick, release controls to neutral before input resumes. The router owns no saved device preferences and makes no driver changes.

## 2026-12-15 - WX-19 and WX-21 overlay positioning and shortcut validation

When a display disappears, reopen the overlay and verify its saved corner. When configuration is unavailable, correct the external shortcut or use the manual override. No automatic retry sends a second shortcut.

## 2026-12-15 - WX-04 / WX-28 full-screen Home and capture evidence

The compact HUD remains the entry point. Return to HUD exits the full-screen route. Reverting the Home change needs no configuration migration or media deletion.

## 2026-12-15 - WX-10 through WX-17 local assignment and recovery

Keep both prior and active slot references, including titles outside the active catalog. Changed, newly assigned or unreviewed cache entries survive cleanup. A user-approved deletion of an unreferenced generated entry requires separate backup to recover.

## 2026-12-15 - WX-22 / WX-06 screen-off completion and responsive wake

An interrupted or refused automatic suspension calls the existing quick-resume undo path after preparation. Existing power-profile restoration still runs after the download wait.

## 2026-12-15 - WX-16 / WX-25 automatic trailer source recovery

After provider timeout verify saved approval and current queue state before retrying. Canceling leaves the previous assignment intact. Explicit links never switch sources automatically.

## 2026-12-15 - WX-08 / WX-25 durable sidebar lock and layout recovery

Malformed order entries, undefined categories and duplicate IDs are skipped on read without rewriting the original records. Reopen Edit layout to save a corrected arrangement.

## 2026-12-15 - WX-22 in managed regression

After restoring the test workspace, rerun the regression wrapper and require all eight suites before using a paired test folder.

## 2026-12-15 - WinXotic save transfer and restore guards

Restore verifies SHA-256 against the snapshot filename and preserves a prior local file before replacement. Reconcile with the paired folder separately. A same-disk restore point offers no independent storage redundancy.

## 2026-12-15 - WX-03 and WX-23 comparison

Recreate docs/SETTINGS-INVENTORY.csv with python scripts/Inspect-Settings.py --write from the target checkout. This inventory contains no profile backup.

## 2026-12-15 - WX-05 compact telemetry and regression command

Reset the compact layout by reselecting CPU, battery flow, TDP, APU and fan in Configure HUD readings. Preserve the user profile. Reverting this change together returns to the old label renderer.

## 2026-12-15 - Display controls

If the observed brightness differs, the slider returns to that reading. Reopen Display after reconnecting a panel. Use Windows display settings when the WMI panel is unavailable.

## 2026-12-15 - Controller sidebar scrolling

Use Restore Default Sidebar Layout if the chosen icon order is no longer useful. The navigation change leaves saved order and visibility settings untouched.

## 2026-12-15 - CPU Boost controls

If boost confirmation fails, check both power-source values on the original plan. A newer controller value or unreadable state can prevent rollback. Avoid running multiple power managers.

## 2026-12-15 - Unified streaming

If Streaming was hidden under both old providers, show it in the sidebar editor. Use shared PC settings to leave a dedicated profile without deleting it. If a saved host fails the address check, confirm its LAN or private VPN IP and refresh the catalog. Leave Moonlight pairing keys and Chiaki-ng profiles in their clients. Refresh the existing PC list after DHCP changes or confirm a manual address update for the same PC. Duplicate addresses and UUID conflicts require correction before launch.

## 2026-12-15 - Media queue controls

Select a failed import and use Retry Selected. Repeating a bulk request preserves existing failures. Cancel Selected removes only that job and its failure record. On resume, previously exhausted jobs retain their manual retry status.

## 2026-12-15 - Fullscreen startup

Closing or dismissing fullscreen must re-enable the previous controls and restore the original bounds. Verify the sidebar library action remains available after a restart.

## 2026-12-15 - Playnite export videos

Keep the export JSON and ExtraMetadata folder together. Import copies media for new games only. Use the local video and micro import actions for games already present.

## 2026-12-15 - Micro trailer segment and restore

Use Restore previous for the selected slot after a replacement or removal. Missing or undecodable files cannot be restored. Back up game metadata and local media together.

## 2026-12-15 - Lossless Scaling focus and managed validation

For a rejected scaling request, release held keys, bring the game back to the foreground and reopen the HUD. If focus cannot be restored, use Lossless Scaling directly. Managed validation output cannot replace a release.

## 2026-12-15 - Recursive discovery

A canceled recursive scan keeps completed catalog batches. Reconfirm the folder with the same profile to import missing items. Missing paths are reported without erasing prior entries.

## Private offline media rollback

The branch `checkpoint/omega-wx-618a841` preserves the original checkout. The release source with its archived compatibility patch is a2297ee. Use a separate worktree to compare or rebuild. Preserve the configured media root and application configuration together. Older metadata without provenance hashes is still usable. Removing a slot leaves the file available for manual reimport until the owner explicitly clears unused files.

Restore WinXotic on a fresh Windows installation. Two paths: take the published package (fast), or build from source (full).

## Path A — install the published build (about 10 minutes)

1. Install Windows 11 x64 on the target machine.
2. Install the .NET 10 Desktop Runtime from https://dotnet.microsoft.com/download/dotnet/10.0 (runtime only, no SDK).
3. Download from https://github.com/ItzReallyExotic/WinXotic-Release/releases:
   - `WinXotic-v3.1.1-rc.2-Setup-x64.exe`
   - `WinXotic-v3.1.1-rc.2-SHA256.txt`
4. Check the file:
   ```powershell
   Get-FileHash -Algorithm SHA256 .\WinXotic-v3.1.1-rc.2-Setup-x64.exe
   ```
   Compare with the value in the SHA-256 file. Stop if they differ.
5. Run the Setup EXE. It installs per user and creates the Start menu entry.
6. Start WinXotic. A portable ZIP (`WinXotic-v3.1.1-rc.2-windows-x64.zip`) gives the same program without an installer.

## Path B — build from source (about 30 minutes)

1. Retrieve the source:
   ```bash
   git clone https://github.com/ItzReallyExotic/WinXotic.git
   cd WinXotic
   git checkout production-signing-preview
   git tag --list        # v3.1.1-rc.2 marks the release build
   ```
   The repository is private; the account needs access.
2. Install the tools in `DEPENDENCIES.md`: .NET 10 SDK, Visual Studio C++ Build Tools, CMake, git, Inno Setup 6.
3. Run `Build-Exotic.ps1`. The script clones the AMD ADLX SDK into `third_party/ADLX` and builds the bridge and the app.
4. Package with `scripts/Package-WinXotic.ps1` if you need an installer.
5. Start `WinXotic.exe` from the publish folder.

## What is not in the repository

- Signing certificate. Production signing must be re-established; until then builds are unsigned.
- `bin/`, `obj/`, `native/build/`, `third_party/ADLX` — all reproducible from the build.
- User settings, saved game mappings and the artwork cache. These live in `%APPDATA%` and are rebuilt by use.

## Verification after recovery

1. Window opens and shows the version.
2. `Performance` page reads fan, power and brightness rows on an ASUS Ally.
3. `Library` shows the user's games after an import.
4. `Settings → Check for updates` reaches the public release page.

## Rollback

Install the previous release from the public repository over the current one. The user data in `%APPDATA%` is kept.

## Known limit

The Ally-only HUD rows cannot be verified on other hardware. The check reports unsupported, not a pass.

### Ally X supervised pass · 2026-12-20

Preserve encrypted history and memory separately before reverting to older builds. Follow the supervised rollback notes. [Evidence and rollback](docs/GENESIS-SUPERVISED.md)
