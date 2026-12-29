# WinXotic build instructions

## Pulse 2.1.5 · 29 December 2026

Build the 2.1.5 bridge with the Windows SDK GameInput headers and x64 import library. Use Build-Exotic.ps1 and scripts/Package-WinXotic.ps1. Generate SHA256SUMS.txt for both unsigned assets after packaging.

## 2.1.0-alpha.5

Use Build-Exotic.ps1 for the application. Run dotnet run --project tests/DriverCenter -c Release for offline comparison and status tests. This test does not launch setup.

Build with Build-Exotic.ps1. The route geometry helper is shared with the HudReadings harness. [Release notes](RELEASE-v2.1.0-alpha.5.md) · [Validation](docs/ALLY-RENDER-AUDIT.md)

## Automated Ally regression · 2026-12-20

Use a fresh temporary test output for each library fixture. Build the native candidate through Build-Exotic.ps1. Store all logs, personal assets and binaries outside this repository. [Evidence](docs/AXIOM-ISOLATED-REGRESSION.md)

## Ally X companion candidate · 2026-12-20

The handheld candidate is under test. Keep existing package outputs separate from test fixtures. [Handheld evidence](docs/AXIOM-HANDHELD.md)

## Ally companion evaluation · 2026-12-20

The comparison lives under tests/CompanionEvaluation and requires no WinXotic rebuild. Never package its workspace, downloads or transcripts. [Evidence](docs/AXIOM-COMPETITION.md)


## Engineering checkpoint · 2026-12-20

Local application checkpoint 44f08b1 used Build-Exotic, existing ADLX sources and cached packages. No installer built. [Local results and rollback](docs/GENESIS-LOCAL.md) | [Earlier evidence](docs/GENESIS-READINESS.md)

## 2026-12-16 - Genesis fullscreen transplant

`Build-Exotic.ps1 -ManagedValidationOnly` passed on `omega/genesis-fullscreen` with 0 warnings and 0 errors (`app/bin/managed-validation/WinXotic.dll`). Full production native build, packaging and deployment were not run; the native CMake/MSVC/ADLX toolchain and an installed original executable were not confirmed on this machine. No extra build step is required for the WPF presentation beyond the existing project build.

## 2026-12-15 - ROM discovery - Descriptor classification

Managed validation passed. Test restore used only cached packages.

## 2026-12-15 - WX-18/19 - HUD quality selection

Managed validation passed after binding the preset handler after panel construction.

## 2026-12-15 - WX-10/12 - Assignment refresh

Managed validation passed with no warnings or errors.

## 2026-12-15 - WX-18 - Quick Connect preferences

Managed validation passed. Settings scanner counted 1,041 direct calls and 388 distinct names after consolidating three calls.

## 2026-12-15 - WX-16 - Shared trailer files

Managed validation passed without warnings or errors.

## 2026-12-15 - WX-07 - Home cancellation race

ManagedValidationOnly passed with zero warnings and errors.

## 2026-12-15 - WX-04 - Interactive synthetic Home preview

ConsoleHome Release test executable supports --preview and --preview-check. No application build or installation changes.

## 2026-12-15 - WX-07 - Controller poster selection

ManagedValidationOnly passed. Native packaging blocked locally by absent CMake, ADLX headers and Inno Setup. No release generated.

## 2026-12-15 - WX-04 - Home layout and LCD route

Build-Exotic.ps1 -ManagedValidationOnly produced app/bin/managed-validation/WinXotic.dll with zero warnings and errors. No native release or installation was attempted.

## 2026-12-15 - WX-09 and WX-15 embedded playback focus

ManagedValidationOnly passed with zero warnings or errors. Inventory verified 268 sources, 1,044 occurrences and 388 distinct literal or constant names. The inactive playback preference moved into the playback partial.

## 2026-12-15 - WX-18 PlayStation streaming profile isolation

ManagedValidationOnly passed with zero errors or warnings. Settings inventory verified 268 sources, 1,044 direct calls and 388 distinct literal or constant names. The seven removed direct Set calls are now atomic writes. All preference names remain.

## 2026-12-15 - WX-21 Lossless Scaling target lifetime

ManagedValidationOnly passed without warnings or errors. Settings scanner passed 268 sources and 1,051 calls. The two removed Set calls were both symbolic shortcut writes. All literal, constant and symbolic names remain. See docs/WINHANCED-COVERAGE.md.

## 2026-12-15 - WX-07 and WX-09 console panel navigation

Build-Exotic.ps1 -ManagedValidationOnly passed without warnings or errors. The settings inventory still covers 268 sources and 1,053 calls.

## 2026-12-15 - WX-05, WX-07 and WX-24 telemetry painting

ManagedValidationOnly succeeded with zero warnings or errors. Settings scanner passed 268 app sources and 1,053 occurrences. Existing fixture entry points retain their default counts.

## 2026-12-15 - WX-04, WX-06 and WX-07 Home navigation

A separate worktree restored the locked project from existing offline packages. Build-Exotic.ps1 -ManagedValidationOnly produced zero warnings and zero errors. Inventory verified 268 sources and 1,053 calls.

## 2026-12-15 - WX-09 and WX-15 Home details and trailer playback

Build-Exotic.ps1 -ManagedValidationOnly succeeded with zero errors or warnings. Settings inventory verified 268 tracked app sources and 1,053 calls. No native package or deployment.

## 2026-12-15 - WX-11, WX-16 and WX-17 Queue and assignment recovery

Managed validation passed with no errors or warnings. Settings inventory check passed across 267 files and 1,053 calls. No release packaging.

## 2026-12-15 - WX-11 Media tool identity and provider references

Build-Exotic.ps1 -ManagedValidationOnly passed without errors or warnings. The MediaTools fixture restored using an isolated local package source. No release package produced.

## 2026-12-15 - WX-11 Per-source offline permission

Managed validation passed with zero warnings or errors. Settings inventory matched 267 files and 1,052 candidate calls. No release build or dependency acquisition.

## 2026-12-15 - WX-05 and WX-19 Battery and GPU telemetry

Managed validation passed with zero errors and warnings. Settings inventory verified 266 files and 1,052 calls. No device deployment or release validation.

## 2026-12-15 - WX-04 and WX-20 Full-screen performance profiles

Build-Exotic.ps1 -ManagedValidationOnly passed without warnings or errors. No device or release action.

## 2026-12-15 - WX-07 and WX-15 Controller access to tabbed settings

Managed validation passed with zero warnings and errors. No install, native build, release or hardware operations.

## 2026-12-15 - WX-15 Manual playback and natural completion

Managed validation passed with no warnings or errors after renaming the ActiveX playback state property. No installed build or native bridge changes.

## 2026-12-15 - WX-18 Streaming profile recovery and measurements

Build-Exotic.ps1 -ManagedValidationOnly passed with zero warnings or errors. This verifies managed compilation only. No native, install or release action.

## 2026-12-15 - WX-08, WX-09 and WX-24 Controller recovery and Home rendering

Managed validation succeeded with no warnings. Inventory verified 265 files, 1054 candidate accesses and 388 names. Two tile writes now use a single grouped settings commit. No native packaging or installation was performed.

## 2026-12-15 - WX-04 to WX-06 Home navigation and compact readings

Managed compile passed without warnings and the scanner verified 265 files, 1056 candidate calls and 388 names. No native or installed-app build ran.

## 2026-12-15 - WX-23 Media session controls

Managed validation passed without warnings. Inventory matched 265 source files, 1055 candidate calls and 388 names. No native bridge build or installation.

## 2026-12-15 - WX-22 Save comparison and interrupted replacement recovery

Managed validation passed without warnings. Inventory matched 264 files, 1055 candidate accesses and 388 names. The five prior direct writes now use grouped settings commits outside the per-key scanner.

## 2026-12-15 - WX-20 and WX-25 Interrupted boost recovery

Managed validation succeeded with no warnings or errors. Settings inventory verified 264 tracked C# files, 1060 candidate accesses and 388 distinct names. No native build, packaging or launch was performed.

## 2026-12-15 - WX-19 and WX-20 Overlay lifetime and session profiles

Managed build completed without warnings. Settings inventory matched 263 tracked C# files, 1060 candidate accesses and 388 distinct literal or same-file constant names. Native validation remains outstanding.

## 2026-12-15 - WX-18 and WX-21 Stream and shortcut targets

Managed validation passed without warnings. The settings inventory still has 1061 occurrences in 262 files. Native validation remains outstanding.

## 2026-12-15 - WX-12 through WX-16 Local trailer migration

Managed validation passed without warnings or errors. Linked tests use the same fullscreen playback methods as production with a synthetic form adapter.

## 2026-12-15 - WX-06 and WX-15 Pacing and playback cleanup

Managed build passed without warnings or errors. WX-15 invoked the installed Windows Media Player ActiveX control only in a separate muted synthetic fixture.

## 2026-12-15 - WX-06 to WX-08 Sidebar responsiveness and persistence

Managed build passed with no warnings or errors. tests/Sidebar links production reorder, layout persistence, streaming migration and touch button sources with memory settings and a basic theme adapter.

## 2026-12-15 - WX-09 Fullscreen titles and navigation

WX-09 managed validation passed with zero warnings or errors. The linked WinForms harness uses invisible synthetic controls and production scroll logic.

## 2026-12-15 - WX-17 Durable media queue decisions

Managed validation passed without warnings or errors. OfflineTrailers exercises production queue sources with synthetic providers and temporary settings.

## 2026-12-15 - WX-25 Bounded recovery and diagnostics

Managed validation passed without warnings or errors. The new tests/Recovery harness links SettingsStore and WinXoticHealth and substitutes a memory logger and unavailable game database. No installer changes.

## 2026-12-15 - WX-22 Recovery at save replacement

Managed validation passed with zero warnings and errors. Rollback injection runs only in the isolated test harness.

## 2026-12-15 - WX-22 Save Sync conflict review

Managed WX-22 validation completed with zero warnings and errors. No executable was installed or packaged.

## 2026-12-15 - WX-18 Streaming PC safeguards

The managed validation target passed with zero warnings and errors for WX-18. The isolated Streaming project runs 89 checks with --origins. No native package or installer was built.

## 2026-12-15 - WX-07 / WX-28 controller handoff and settings confirmation

Managed validation passed with zero warnings or errors. GamepadIsolation links production input and combo-box code, using inert render and unrelated control adapters.

## 2026-12-15 - WX-19 and WX-21 overlay positioning and shortcut validation

Managed validation passed with zero warnings or errors. OverlayIsolation links the production OSD base directly. The managed build still excludes the native AMD bridge.

## 2026-12-15 - WX-04 / WX-28 full-screen Home and capture evidence

The managed validation build passed with zero errors and warnings. tests/ConsoleHome links production WinForms files directly and shares synthetic adapters with FullscreenRoute. The test executable never launches the application.

## 2026-12-15 - WX-10 through WX-17 local assignment and recovery

Build-Exotic.ps1 -ManagedValidationOnly passed without warnings or errors. Validated both GameLibrary consumers in tests/RomDiscovery and tests/OfflineTrailers separately.

## 2026-12-15 - WX-22 / WX-06 screen-off completion and responsive wake

Managed validation completed with zero warnings or errors. tests/ScreenOff links BackgroundActivity and ScreenOffSession using .NET 10 and no additional package.

## 2026-12-15 - WX-16 / WX-25 automatic trailer source recovery

Managed validation passed with zero errors or warnings. Windows decoder cases remain a separate test path.

## 2026-12-15 - WX-08 / WX-25 durable sidebar lock and layout recovery

Managed validation passed with zero warnings and errors. The HUD fixture links Settings.LayoutPersistence directly.

## 2026-12-15 - WX-22 in managed regression

Pre-restore tests/SaveSync from the existing offline feed alongside the seven other test projects. The gate uses --no-restore.

## 2026-12-15 - WinXotic save transfer and restore guards

Managed validation passed without warnings or errors. The new standalone SaveSync fixture links the production sync implementation and uses an in-memory AppConfig.

## 2026-12-15 - WX-03 and WX-23 comparison

Run python scripts/Inspect-Settings.py from the checkout for the static inventory check. Native build isolation remains unchanged.

## 2026-12-15 - WX-05 compact telemetry and regression command

The managed validation switch passed with zero warnings and errors. With pre-restored .NET 10 test assets run powershell.exe -NoProfile -NonInteractive -File .\scripts\Test-ManagedRegression.ps1 from the root. The command does not restore packages, build native code or run the product.

## 2026-12-15 - Display controls

Managed display changes compiled with no warnings or errors. PowerControls uses the same cached System.Management version as the main project.

## 2026-12-15 - Controller sidebar scrolling

Managed compilation passed with no warnings or errors after linking the sidebar button into the Windows Forms harness.

## 2026-12-15 - CPU Boost controls

The managed x64 compile succeeded with no warnings or errors. PowerControls is an isolated Windows test executable.

## 2026-12-15 - Unified streaming

The managed x64 build passed without warnings or errors. The Streaming test uses the existing SDK and a memory-backed settings adapter. No client installation or native build. The paired identity compatibility update also passed managed compilation.

## 2026-12-15 - Media queue controls

Managed queue changes passed Build-Exotic.ps1 -ManagedValidationOnly with zero warnings or errors. Use a separate --replay test invocation to exercise initial state loading.

## 2026-12-15 - Fullscreen startup

Fullscreen changes compiled in managed validation without warnings or errors. Windows desktop is required for the route test.

## 2026-12-15 - Playnite export videos

Managed compile passed with no warnings or errors after the Playnite import updates. No change to native packaging.

## 2026-12-15 - Micro trailer segment and restore

Segment and restore changes passed Build-Exotic.ps1 -ManagedValidationOnly with no warnings or errors. Native build remains pending.

## 2026-12-15 - Lossless Scaling focus and managed validation

After restore, run `powershell.exe -NoProfile -File ./Build-Exotic.ps1 -ManagedValidationOnly` for a managed x64 compile into app/bin/managed-validation. It refuses publish options and omits the app host. Full builds still require CMake, MSVC and ADLX.

## 2026-12-15 - Recursive discovery

The linked tests/RomDiscovery validation executable targets .NET 10 Windows and requires no native bridge. The application build still requires Build-Exotic.ps1.

## Offline media validation

Use `dotnet run -c Release --project tests/OfflineTrailers -- --player` for the isolated linked test executable. It does not produce a WinXotic release. On this workstation `Build-Exotic.ps1` stopped at the CMake prerequisite before any ADLX download or native build. No installation was attempted.

Exact steps to build, package and install WinXotic from source.

## Required tools (exact versions used on the founder workstation)

| Tool | Version | Purpose |
|---|---|---|
| .NET SDK | 10.0.405 | builds `app/GHelper.csproj` (TargetFramework `net10.0-windows10.0.19041.0`) |
| Visual Studio 2022 Build Tools | current, C++ desktop workload | compiles the native bridge |
| CMake | 3.2x | configures `native/ExoticAdlxBridge` |
| Git for Windows | 2.56.1 | fetches the AMD ADLX SDK during the build |
| Inno Setup 6 | current | compiles `installer/WinXotic.iss` into the Setup EXE |
| AMD ADLX SDK | cloned by the build | `third_party/ADLX`, source `https://github.com/GPUOpen-LibrariesAndSDKs/ADLX` |

`Build-Exotic.ps1` stops with a clear error when CMake, git, .NET or the .NET 10 SDK is missing.

## One command build

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Build-Exotic.ps1
```

Optional parameters:

| Parameter | Meaning |
|---|---|
| `-AdlxSdkRoot <path>` | use an existing ADLX SDK checkout instead of cloning |
| `-NativeGenerator <name>` | pass a CMake generator, for example `"Visual Studio 17 2022"` |
| `-PublishOutput <path>` | choose the publish folder |
| `-PublisherSubject`, `-PublisherIssuer` | signing identity for a production package |

The script configures and builds the bridge with CMake, builds `app/GHelper.csproj` in Release for x64, and fails if `native/build/Release/ExoticAdlxBridge.dll` is absent.

## Package a Setup EXE and a portable ZIP

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Package-WinXotic.ps1 `
  -Payload <publish folder> -Output <empty output folder> `
  -InnoCompiler "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
```

The script writes `WinXotic-v<version>-Setup-x64.exe` and `WinXotic-v<version>-windows-x64.zip`, and refuses to write into a folder that already holds a package for that version. The version comes from the published executable's ProductVersion and must match `^[0-9]+\.[0-9]+\.[0-9]+(-prerelease)?$`.

Add `-Production` to sign `WinXotic.exe`, `WinXotic.dll` and `ExoticAdlxBridge.dll` first. Signing needs `scripts/Sign-WinXotic.ps1` and a certificate; see `WINXOTIC-SIGNING.md`.

## Verify the package

1. Compare the SHA-256 of both files against the value you publish.
2. Extract the ZIP on a clean Windows 11 x64 machine and start `WinXotic.exe`.
3. Confirm the version in the window title and in `Settings → About`.
4. A hardware-dependent HUD needs the ASUS Ally; a desktop PC shows the unsupported rows.

## Clean machine

A clean build needs the five tools above and internet access for the ADLX clone and the NuGet restore. No secret is needed to build. Signing is the only step that needs a certificate.

## What must not be committed

`bin/`, `obj/`, `native/build/`, `third_party/`, packaged output folders and any signing certificate. `.gitignore` already excludes them.

### Ally X supervised pass · 2026-12-20

Supervised builds use Build-Exotic.ps1 and the existing ADLX SDK. Installation is local only. [Evidence and rollback](docs/GENESIS-SUPERVISED.md)
