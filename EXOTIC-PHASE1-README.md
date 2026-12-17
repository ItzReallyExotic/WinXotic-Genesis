# Exotic G-Helper — Phase 1

This is based on the original G-Helper 0.291 source archive.

## Phase 1 change
- Adds a Lossless Scaling button directly below the existing screen refresh-rate controls.
- Clicking the button sends the configured global `Alt+S` shortcut using Windows `SendInput`.
- The button intentionally does not display an ON/OFF state because this integration does not query Lossless Scaling's actual state.

## Build on Windows
From this folder, run:

```powershell
dotnet build .\app\GHelper.csproj -c Release -p:Platform=x64
```

The project targets `net10.0-windows`; install the matching .NET 10 SDK and Windows Desktop targeting components before building.

## Validation note
The source archive and project XML were checked, and the ZIP integrity test passed. A compiled Windows executable was not produced in the packaging environment because the .NET SDK is not installed there. Test the button with Lossless Scaling installed and its hotkey set to `Alt+S`.

AFMF and RSR controls are not included in this Phase 1 package; those require the separate AMD ADLX integration.
