# WinXotic security

## Pulse 2.1.6 · 29 December 2026

2.1.6 is unsigned. Verify hashes before installation. Foreground controller handling uses the Windows SDK. No controller filter driver or game injection is included. The optional boot charge task may fail without administrative permissions. Optional background close requests are per-app, user-enabled and limited to the same Windows session. The watcher checks the tray session, path and process start time. It restarts only its own executable and creates no service.

Records use a local hash of the executable path, AC or battery, target FPS setting and display refresh rate. Games sharing a host executable may share a record. With Pulse active, use Pulse settings → Reset game minimum to relearn the current combination after graphics changes. If the path is inaccessible or storage fails, protection can still apply within the current session.

## 2.1.0-alpha.5

Only explicit user actions fetch and launch setup. Packages require HTTPS on approved ASUS hosts, the ASUS catalog SHA-256 and a Windows-trusted, timestamped ASUS signature. No automatic redirects, scripts or arbitrary archive extraction. Setup eligibility and file integrity are checked again before launch. Firmware setup requires AC power.

Page fitting and game paging run locally. They require no additional access to user data. [Release notes](RELEASE-v2.1.0-alpha.5.md) · [Validation](docs/ALLY-RENDER-AUDIT.md)

## Automated Ally regression · 2026-12-20

The automated desktop is created without switching the interactive desktop. It shares the Windows account. Use disposable, microphone-off test data and local weights only. [Evidence](docs/AXIOM-ISOLATED-REGRESSION.md)

## Ally X companion candidate · 2026-12-20

Keep memory backups, local history, speech captures and model evaluation files out of release assets. Verify command confirmations after wake and resume. [Handheld evidence](docs/AXIOM-HANDHELD.md)

## Ally companion evaluation · 2026-12-20

Comparison uses a random loopback key per launch, fictional turns, pinned hashes and offline inference. Downloads use public sources. Production release still requires a separate security review. [Evidence](docs/AXIOM-COMPETITION.md)


## Engineering checkpoint · 2026-12-20

Treat old diagnostic logs and temporary speech files as private. New hands-free recognition uses memory. Push-to-talk still uses temporary files. [Local results and rollback](docs/GENESIS-LOCAL.md) | [Earlier evidence](docs/GENESIS-READINESS.md)

## 2026-12-15 - ROM discovery - Descriptor classification

Existing folder and link checks still apply to descriptor references.

## 2026-12-15 - WX-18/19 - HUD quality selection

No host mutation during D-pad preview.

## 2026-12-15 - WX-10/12 - Assignment refresh

Automatic fallback stays bounded to one attempt.

## 2026-12-15 - WX-18 - Quick Connect preferences

Changing a preference starts no client or stream.

## 2026-12-15 - WX-16 - Shared trailer files

Ignore UNC and mapped network slots in the offline resolver.

## 2026-12-15 - WX-07 - Home cancellation race

A cancelled Home route cannot dispatch a second tile command during teardown.

## 2026-12-15 - WX-04 - Interactive synthetic Home preview

Preview uses generated artwork, synthetic telemetry and local labels. No live settings, game, hardware, provider or network access.

## 2026-12-15 - WX-07 - Controller poster selection

Poster activation only selects a preview. Play needs a separate confirmation and reuses the existing library dispatch after HUD restoration.

## 2026-12-15 - WX-04 - Home layout and LCD route

The display read uses the existing local LCD reader. No writes occur in Home. The offscreen harness uses synthetic fixtures only.

## 2026-12-15 - WX-09 and WX-15 embedded playback focus

Synthetic host events drive the test without switching actual foreground apps. Decoder fixtures use temporary local silent test clips. No client, user catalog, credentials or GPU settings are involved.

## 2026-12-15 - WX-18 PlayStation streaming profile isolation

No provider network or hardware operations in tests. The new fixture denies device leases, client start, registry access, downloads and file picker actions. Client identity checks bind settings to an active process entry. They do not prove executable integrity.

## 2026-12-15 - WX-21 Lossless Scaling target lifetime

No target survives ordinary HUD deactivation. The explicit handoff checks foreground before requesting focus and cancels if an unrelated window has taken over. Tests use simulated process identities, keyboard sinks and settings storage only.

## 2026-12-15 - WX-07 and WX-09 console panel navigation

Shoulder combinations cannot also activate a focused command through the panel. The fixture uses inert throwing action callbacks and synthetic text. No game, power command or device setting was invoked.

## 2026-12-15 - WX-05, WX-07 and WX-24 telemetry painting

Uses the existing readings publisher and bounded in-process paint buffers. Synthetic UI fixtures exercise focus, check states and rendering without settings writes, game launches or hardware operations.

## 2026-12-15 - WX-04, WX-06 and WX-07 Home navigation

Editor invocation uses existing HUD controls. Opening it writes no settings. The synthetic route uses callback spies, no hardware input, profile updates or installed games.

## 2026-12-15 - WX-09 and WX-15 Home details and trailer playback

The route uses only FFmpeg test patterns, fixture configuration and a temporary game library. Launch, unrelated actions and provider operations cannot run via the harness. Web links alone never enable Watch.

## 2026-12-15 - WX-11, WX-16 and WX-17 Queue and assignment recovery

Bulk assignment requires the saved permission and source to remain unchanged after acquisition. Revocation does not delete already acquired files. Export rows use job numbers and general failure categories. Review any diagnostic file before sharing.

## 2026-12-15 - WX-11 Media tool identity and provider references

Version probes verify expected output and roles only. They cannot authenticate executables. Use trusted local paths. The [upstream review](docs/OFFLINE-TRAILERS-EVIDENCE.md) records separate license and content permission boundaries.

## 2026-12-15 - WX-11 Per-source offline permission

The local consent record is a desktop user attestation. It cannot independently verify licensing or resist an actor able to rewrite the entire trusted user settings store. Confirm rights and YouTube platform permission independently. API endpoints, unsupported video URL forms, embedded credentials and altered grants fail closed. Do not treat public availability, a search result or the old authorization flag as permission. No API media copying is supported.

## 2026-12-15 - WX-05 and WX-19 Battery and GPU telemetry

Telemetry uses existing local read paths and memory-only display state. Fixtures simulated flags, timestamps and measurements. No hardware controls invoked.

## 2026-12-15 - WX-04 and WX-20 Full-screen performance profiles

Profile choices are supplied by the existing mode dictionary and cross-checked by ID and name at dispatch. No live device commands were executed in tests.

## 2026-12-15 - WX-07 and WX-15 Controller access to tabbed settings

Controller tests use hidden synthetic forms. Entering the downloads tab focuses the first command without executing it. No real clients, downloads or device changes were involved.

## 2026-12-15 - WX-15 Manual playback and natural completion

All playback checks used silent test patterns and local temporary files. No online provider, library, personal media or login was used.

## 2026-12-15 - WX-18 Streaming profile recovery and measurements

New numeric entries must pass private endpoint validation. Duplicate canonical addresses and duplicate pairing identifiers are rejected. Existing unrelated legacy addresses remain stored. Connection checks still validate destinations. Measurements are advisory and never authorize a connection.

## 2026-12-15 - WX-08, WX-09 and WX-24 Controller recovery and Home rendering

Controller adjustments ignore hidden, disabled and disposed controls. Manual-only checks remain under their own handlers. The harness uses synthetic commands, artwork, controller input and settings.

## 2026-12-15 - WX-04 to WX-06 Home navigation and compact readings

Home displays configured profile limits when auto-apply is enabled. It never infers sensor values from them. X routes to the selected details page. The harness binds actions to synthetic callbacks and never opens games or changes hardware.

## 2026-12-15 - WX-23 Media session controls

Transport matching excludes unrelated IDs that happen to contain the player name. It is a routing check, not publisher authentication. The widget does not log track names or fall back to global key presses.

## 2026-12-15 - WX-22 Save comparison and interrupted replacement recovery

Recovery touches only the mapped save and its two deterministic recovery files. It leaves unrelated temporary files alone. Storage failure prevents a success report. Conflicting local edits invalidate the restore comparison. Keep snapshots and review files private.

## 2026-12-15 - WX-20 and WX-25 Interrupted boost recovery

The recovery checksum detects accidental corruption. It does not authenticate a user-writable file. Recovery accepts only the active plan and known values from 0 through 6. No plan switch, command execution, customer data or credentials are part of the record.

## 2026-12-15 - WX-19 and WX-20 Overlay lifetime and session profiles

Overlay shutdown releases tracing by the handle obtained during its own startup. No search for or termination of unrelated tracing sessions. A launch without a confirmed process cannot take control of a temporary game profile.

## 2026-12-15 - WX-18 and WX-21 Stream and shortcut targets

Stale controls cannot redirect a disconnect to a newly selected client. A launcher path alone does not silently authorize a shortcut when a different tracked game is configured. Process identity checks do not authenticate a binary or prove activation.

## 2026-12-15 - WX-12 through WX-16 Local trailer migration

Migration rejects network destinations, links and offline placeholders. No media is removed during migration or undo. Local settings contain private paths and must remain private. Direct trailer downloads reject embedded URI credentials and inconsistent reported lengths.

## 2026-12-15 - WX-06 and WX-15 Pacing and playback cleanup

No system-wide timer adjustment or global audio setting change. The pacing helper exists only in tests/Sidebar. Muted playback used generated local test signals and synthetic preferences.

## 2026-12-15 - WX-06 to WX-08 Sidebar responsiveness and persistence

Sidebar persistence warnings omit paths and preference data. The timing harness uses a hidden synthetic form with no controller hooks, profile access, hardware changes or network calls.

## 2026-12-15 - WX-09 Fullscreen titles and navigation

A displayed legacy title cannot replace a launch action. URI fallback excludes query data. Direct startup launch requires the original selected path to remain active.

## 2026-12-15 - WX-17 Durable media queue decisions

Full and micro overrides reject embedded URI user information and non-HTTPS links before enqueue. Queue data can contain private locations and provider URLs. Keep it local with the settings backup. Provisioning events only expedite eligible missing-tool jobs.

## 2026-12-15 - WX-25 Bounded recovery and diagnostics

New failure reports use predetermined actions and exception categories. They omit raw exception text, local paths and connection targets. Store damaged configuration copies with the same protection as current settings. Do not include them in diagnostic uploads.

## 2026-12-15 - WX-22 Recovery at save replacement

The remaining interval between comparison and replacement now has an atomic backup of the displaced destination. Unexpected content triggers a bounded recovery attempt and stops the transfer. External writers are independent. A further write or backup failure requires manual review. Preserve transient sidecars immediately.

## 2026-12-15 - WX-22 Save Sync conflict review

Check the requested share ID against the returned folder. Reject ambiguous mappings, paused or unpaired shares, pending index differences and flagged entries. A manual choice binds both full digests, lengths and timestamps. The prompt shows only short digest prefixes. A separate process could still write between the final checks and filesystem replacement.

## 2026-12-15 - WX-18 Streaming PC safeguards

WX-18 rejects scoped addresses, ambiguous IPv4 spellings and conflicting paired registry entries. Private routing is checked by WinXotic through client dispatch. Moonlight controls its own subsequent transport. No guarantee of connection privacy after handoff has been tested here.

## 2026-12-15 - WX-07 / WX-28 controller handoff and settings confirmation

The input fixture injects samples without calling the native XInput reader or opening device controls. Tests count commit events without connecting to the hardware handlers.

## 2026-12-15 - WX-19 and WX-21 overlay positioning and shortcut validation

ScalingTarget --guards uses an in-memory key receiver. The overlay test creates a hidden zero-alpha native window with no sensor or foreground activation request. The application preserves anti-cheat compatibility checks.

## 2026-12-15 - WX-04 / WX-28 full-screen Home and capture evidence

Home captures contain only synthetic inputs and original fixture artwork. The user reference image, real software library, hardware data and session details are excluded. The production view delegates sensitive operations through existing owners.

## 2026-12-15 - WX-10 through WX-17 local assignment and recovery

Cache cleanup is restricted to recognized generated asset names in the current cache root, rejects linked ancestors and checks reviewed path, size and write time. These checks reduce accidental deletion and do not authenticate untrusted concurrent filesystem writers.

## 2026-12-15 - WX-22 / WX-06 screen-off completion and responsive wake

The sleep fixture substitutes callbacks for preparation, suspend and resume. It calls no device power API and opens no game or streaming client.

## 2026-12-15 - WX-16 / WX-25 automatic trailer source recovery

No new authorization is inferred from timeout. The synthetic provider adapter supplies fixture responses without contacting any real provider.

## 2026-12-15 - WX-08 / WX-25 durable sidebar lock and layout recovery

Damaged layout diagnostics avoid logging saved values. The test harness substitutes in-memory settings only.

## 2026-12-15 - WX-22 in managed regression

The gated SaveSync suite avoids real profile access and network calls. Its only saves are generated in a temporary directory.

## 2026-12-15 - WinXotic save transfer and restore guards

Snapshot validation checks the selected game's folder, extension, path components and content digest. Digest names detect corruption and do not authenticate an untrusted source. Live saves and service credentials stayed outside the fixture.

## 2026-12-15 - WX-03 and WX-23 comparison

Inspect-Settings reads tracked application source only. The inventory excludes live values, account credentials and external application data.

## 2026-12-15 - WX-05 compact telemetry and regression command

The synthetic regression command omits installed profiles, real power queries, hardware writes and decoder playback. It outputs per-suite pass counts only and exits nonzero on failure or missing evidence.

## 2026-12-15 - Display controls

Brightness writes are restricted to the same active monitor instance. Fixture tests perform writes only in memory. The desktop test used a read-only WMI query.

## 2026-12-15 - Controller sidebar scrolling

The scrolling harness invokes production movement methods with local displacement values. It does not inject keyboard, mouse or touch input into other windows.

## 2026-12-15 - CPU Boost controls

The test harness runs write scenarios only against in-memory plans. Its optional native check uses read APIs and an explicit powercfg query. No power setting was applied on this workstation.

## 2026-12-15 - Unified streaming

Private PC actions accept RFC 1918 IPv4, shared VPN range 100.64.0.0/10 and IPv6 unique local addresses. Every DNS answer must pass. Dispatch refuses changes from the loaded catalog. Private addressing alone does not authenticate a host. Moonlight and Sunshine still own pairing. Streaming does not expose Nexus desktop controls. The active client receives a validated paired UUID or private IP. Review Moonlight alternate routing in that client.

## 2026-12-15 - Media queue controls

The list validates the selected job against the current queue by identity immediately before mutation. No new network provider or authorization path was added. Replay reads only synthetic records in a new temporary configuration folder.

## 2026-12-15 - Fullscreen startup

The fullscreen test uses transparent forms without activation and replaces hardware reads, settings and theme dependencies with test adapters.

## 2026-12-15 - Playnite export videos

Sidecars must stay under the selected export folder. Absolute paths, alternate streams and reparse points along the relative path are rejected.

## 2026-12-15 - Micro trailer segment and restore

Manual clipping requires an editing rights confirmation. Reject invalid and out-of-source ranges before encoding. Restore checks local file availability and decode before reassignment.

## 2026-12-15 - Lossless Scaling focus and managed validation

The shortcut requires a same-session tool process and a stable visible target. Unknown executables need confirmation. Anti-cheat mode, modifier keys and foreground are checked before dispatch. Windows global input cannot guarantee focus remains unchanged during delivery.

## 2026-12-15 - Recursive discovery

Disc references must remain inside the selected tree and cannot traverse a reparse point beneath its root. Existing files and saves are never moved by the scan.

## Trailer assignment

Manual downloads require a permitted source. Sharing a saved link grants no automatic download permission. An explicit choice cannot silently switch providers. Source hashes support matching and provide no authorization. Keep the queue and settings private because pending jobs can hold source URLs. Tests use a temporary configuration, synthetic clips and a local transport fixture.

## Authentication and authorization

- WinXotic itself has no accounts, no login and no server side.
- GitHub access uses the founder account `ItzReallyExotic`. The credential is stored by the GitHub CLI in the Windows keyring; no token is written to a file in this repository.
- Only the founder decides which repository is public.

## Protected inference policy

- WinXotic uses no AI model. There is no OpenAI, Codex or other paid provider client in the code.
- No model call is made at build time or at run time. Spending on inference by this application is $0.

## Credential storage

| Secret | Location | In Git? |
|---|---|---|
| GitHub CLI token | Windows keyring (`gh auth login`) | no |
| Signing certificate and password | founder's certificate store, outside the project | no |
| User YouTube or Google grants (other apps) | not applicable to WinXotic | no |

No `.env`, token, key or certificate file belongs in this repository. The 2026-12-14 automated scan of the tree found 0 high and 0 medium findings.

## Network exposure

- The application opens no listening port.
- Outbound calls: GitHub release API for updates, artwork and metadata providers, and the user's own Moonlight or Sunshine hosts on the local network.
- Streaming goes to hosts the user already authorized. WinXotic does not create Sunshine pairings by itself.

## Data protection

- Settings and library data stay in `%APPDATA%` under the user profile and are not uploaded.
- The emulator, ROM and save paths are read locally.
- Exotic Sync writes only to the Syncthing folder the user mapped.

## Supply chain

- `upstream-components.json` records each reviewed upstream project, its commit and its licence.
- `scripts/Review-Upstream.ps1` re-checks them.
- The ADLX SDK is cloned from AMD's official GitHub organisation at build time.

## Incident recovery

1. If a token leaks: revoke it at https://github.com/settings/tokens, then run `gh auth login` again.
2. If a signing key leaks: withdraw the certificate, publish a new release signed with a new key, and state the change in the release note.
3. If a release asset is replaced: re-download, compare SHA-256 with the published file, and withdraw the release if they differ.

### Ally X supervised pass · 2026-12-20

History and saved facts use Windows user DPAPI. Legacy history backups remain sensitive. Clearing chat and forgetting saved facts are separate actions. [Evidence and rollback](docs/GENESIS-SUPERVISED.md)
