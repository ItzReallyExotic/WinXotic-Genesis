# Exercise the actual cancellation code without creating a window or taking OS capture.
$ErrorActionPreference = 'Stop'
$source = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../app/Overlay/HardwareOverlay.cs') -Raw
$start = $source.IndexOf('private const int WM_CANCELMODE')
$end = $source.IndexOf('if (m.Msg == WM_NCDESTROY)', $start)
if ($start -lt 0 -or $end -le $start) { throw 'HardwareOverlay drag handlers not found' }
$handlers = $source.Substring($start,$end-$start)
Add-Type -TypeDefinition @"
using System;
public class MockOverlay {
    protected struct Message { public int Msg; }
    protected virtual void WndProc(ref Message m) { }
}
public sealed class DragTest : MockOverlay {
    private bool _dragging, _dragKey, _dragModeActive, transparent;
    private IntPtr Handle = (IntPtr)1, capture;
    private IntPtr GetCapture() => capture;
    private void ReleaseCapture() { capture = IntPtr.Zero; }
    private void SetTransparentStyle(bool value) { transparent = value; }
    $handlers
    }
    public void Check(int message, int owner, int expected, bool dragging, bool cancel) {
        _dragging = dragging;
        _dragKey = _dragModeActive = true;
        transparent = false;
        capture = (IntPtr)owner;
        var m = new Message { Msg = message };
        WndProc(ref m);
        if (capture != (IntPtr)expected || transparent != cancel ||
            _dragKey == cancel || _dragModeActive == cancel || _dragging != (dragging && !cancel))
            throw new Exception("Unexpected drag state for " + message);
    }
}
"@
$test = [DragTest]::new()
$test.Check(0x0215, 2, 2, $true, $true) # Capture stolen by a different control
$test.Check(0x0215, 0, 0, $true, $true) # Capture lost completely
$test.Check(0x001F, 1, 0, $true, $true) # Cancel while owning capture
$test.Check(0x0215, 0, 0, $false, $false) # Normal mouse-up has already cleared dragging
$test.Check(0x0200, 1, 1, $true, $false) # Ordinary motion
Write-Output 'PASS 5 overlay capture cancellation scenarios'
