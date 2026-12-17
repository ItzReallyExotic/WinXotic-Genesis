# Exotic G-Helper — Phase 2

This package adds two real AMD driver controls to the existing G-Helper graphics row:

- **AFMF** — reads support/current state and toggles AMD Fluid Motion Frames through AMD ADLX.
- **RSR** — reads support/current state and toggles Radeon Super Resolution through AMD ADLX.
- Unsupported or unavailable AMD features are shown as unavailable/unsupported and cannot be toggled.
- The Lossless Scaling button remains a separate Alt+S hotkey action; it does not claim to know Lossless Scaling's actual state.

## Build on Windows

Requirements: Windows 10/11 x64, .NET 10 SDK, Git for Windows, CMake, and Visual Studio 2022 C++ Build Tools (Desktop development with C++).

From this extracted folder, run PowerShell:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\Build-Exotic.ps1
```

The script clones AMD's official ADLX SDK into `third_party\ADLX`, builds the small x64 bridge DLL, builds G-Helper, locates the actual `WinXotic.exe` output (including the `net10.0-windows` folder), and copies the bridge beside it. It does not modify the AMD driver or install Armoury Crate.

The native bridge uses AMD's documented ADLX interfaces and releases all ADLX interfaces before terminating the API. AFMF uses `IADLX3DSettingsServices1`; RSR uses `IADLX3DSettingsServices`.

**Validation note:** this source package has been statically reviewed against AMD's official ADLX headers and sample projects, but it has not been compiled or run on Windows in this environment. The Ally X driver must report each feature as supported before its toggle becomes active.
