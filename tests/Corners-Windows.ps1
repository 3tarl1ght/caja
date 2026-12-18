[CmdletBinding()]
param([Parameter(Mandatory)][string]$Exe)

# Interactive desktop test. Sample the corners and the outer shadow against a
# known background. PrintWindow cannot see a shadow outside the client area.
$ErrorActionPreference = 'Stop'
if ([Environment]::OSVersion.Version.Build -lt 26100) {
    Write-Host 'SKIP  This system uses native window corners.'
    return
}
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
if (-not ('CajaFrameProbe' -as [type])) {
    Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class CajaFrameProbe {
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int L,T,R,B; }
    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X,Y; }
    [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr mode);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out Rect bounds);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int mode);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wp, IntPtr lp, uint flags, uint ms, out IntPtr result);
    public static void CheckTarget(IntPtr hwnd, int x, int y) {
        if (GetAncestor(WindowFromPoint(new Point { X=x, Y=y }), 2) != hwnd)
            throw new InvalidOperationException($"Unexpected pointer target at ({x}, {y})");
    }
    public static void CheckGrip(IntPtr hwnd, int x, int y, int expected) {
        // Query the actual pointer target. The top-level HWND alone can report
        // a working grip even if the XAML child swallows the pointer.
        var target = WindowFromPoint(new Point { X=x, Y=y });
        var coords = new IntPtr((y << 16) | (x & 65535));
        if (GetAncestor(target, 2) != hwnd) throw new InvalidOperationException("Test window occluded");
        IntPtr result;
        if (SendMessageTimeout(target, 0x84, IntPtr.Zero, coords, 2, 1000, out result) == IntPtr.Zero ||
            result.ToInt32() != expected)
            throw new InvalidOperationException($"At ({x}, {y}) expected hit {expected}, got {result}");
    }
}
'@
}

function Test-MarkerHue([Drawing.Color]$sample) {
    $markerColor = $marker.BackColor
    return $sample.G -gt 120 -and
        [Math]::Abs($sample.R - $sample.G * $markerColor.R / $markerColor.G) -le 3 -and
        [Math]::Abs($sample.B - $sample.G * $markerColor.B / $markerColor.G) -le 3
}

function Assert-CajaCorners([string]$stage) {
    $rect = New-Object CajaFrameProbe+Rect
    if (![CajaFrameProbe]::GetWindowRect($handle, [ref]$rect)) { throw 'No test window bounds' }
    $scale = [CajaFrameProbe]::GetDpiForWindow($handle) / 96.0
    $pad = [int][Math]::Ceiling($scale * 14)
    $marker.Bounds = [Drawing.Rectangle]::new($rect.L-$pad,$rect.T-$pad,$rect.R-$rect.L+2*$pad,$rect.B-$rect.T+2*$pad)
    $marker.Show()
    $marker.Refresh()
    [Windows.Forms.Application]::DoEvents()
    $null = [CajaFrameProbe]::SetWindowPos($handle, [IntPtr](-1), 0, 0, 0, 0, 3)
    $null = [CajaFrameProbe]::SetForegroundWindow($handle)
    Start-Sleep -Milliseconds 450
    $cx = [int](($rect.L+$rect.R)/2)
    $cy = [int](($rect.T+$rect.B)/2)
    [CajaFrameProbe]::CheckGrip($handle,$rect.L+1,$cy,10)
    [CajaFrameProbe]::CheckGrip($handle,$rect.R-2,$cy,11)
    [CajaFrameProbe]::CheckGrip($handle,$cx,$rect.T+1,12)
    [CajaFrameProbe]::CheckGrip($handle,$cx,$rect.B-2,15)
    # A black halo darkens the green marker while preserving its hue.
    $delta = [int][Math]::Ceiling(6 * $scale)
    foreach ($edge in @(@(($rect.L-$delta), $cy), @(($rect.R+$delta), $cy),
                         @($cx, ($rect.T-$delta)), @($cx, ($rect.B+$delta)))) {
        $graphics.CopyFromScreen($edge[0],$edge[1],0,0,$pixel.Size)
        $sample = $pixel.GetPixel(0,0)
        if ($sample.G -gt ($marker.BackColor.G - 6) -or !(Test-MarkerHue $sample)) {
            throw "Missing outer shadow at ($($edge[0]), $($edge[1])) during $stage"
        }
        [CajaFrameProbe]::CheckTarget($marker.Handle,$edge[0],$edge[1])
    }
    foreach ($sx in 1,-1) {
        foreach ($sy in 1,-1) {
            $x = if ($sx -eq 1) { $rect.L } else { $rect.R-1 }
            $y = if ($sy -eq 1) { $rect.T } else { $rect.B-1 }
            # Check both sides of the HWND boundary, then confirm that the
            # interior is visible. A marker covering the app must fail too.
            foreach ($d in -3,-1,0,1,3,5,14) {
                $offset = [int]($scale * $d)
                $graphics.CopyFromScreen($x+$sx*$offset,$y+$sy*$offset,0,0,$pixel.Size)
                $matches = Test-MarkerHue ($pixel.GetPixel(0,0))
                if ($matches -ne ($d -lt 14)) {
                    throw "Unexpected composition during $stage at corner ($x,$y), offset $offset"
                }
            }
        }
    }
    Write-Host "PASS  $stage at $scale scale"
}

$binary = (Resolve-Path -LiteralPath $Exe).Path
$folder = Join-Path ([IO.Path]::GetTempPath()) ('Caja-Frame-' + [guid]::NewGuid().ToString('N'))
$previous = [CajaFrameProbe]::SetThreadDpiAwarenessContext([IntPtr](-4))
$marker = [Windows.Forms.Form]::new()
$marker.FormBorderStyle = 'None'
$marker.StartPosition = 'Manual'
$marker.TopMost = $false
$marker.ShowInTaskbar = $false
$marker.BackColor = [Drawing.Color]::FromArgb(157,242,159)
$pixel = [Drawing.Bitmap]::new(1,1)
$graphics = [Drawing.Graphics]::FromImage($pixel)
$app = $null
try {
    $saved = $env:CAJA_TEST_PROFILE
    try {
        $env:CAJA_TEST_PROFILE = $folder
        $app = Start-Process -FilePath $binary -WorkingDirectory (Split-Path $binary) -WindowStyle Hidden -PassThru
    }
    finally { $env:CAJA_TEST_PROFILE = $saved }
    for ($n = 0; $n -lt 100; $n++) {
        if ($app.HasExited) { throw "Test instance exited. See $folder" }
        $app.Refresh()
        $handle = $app.MainWindowHandle
        if ($handle -ne [IntPtr]::Zero) { break }
        Start-Sleep -Milliseconds 100
    }
    if ($handle -eq [IntPtr]::Zero) { throw 'No test window' }
    Start-Sleep -Milliseconds 500
    Assert-CajaCorners 'Initial activation'
    $null = [CajaFrameProbe]::ShowWindow($handle,3)
    Start-Sleep -Milliseconds 450
    $null = [CajaFrameProbe]::ShowWindow($handle,9)
    Start-Sleep -Milliseconds 450
    Assert-CajaCorners 'Restore from maximized'
}
finally {
    $marker.Dispose()
    $graphics.Dispose()
    $pixel.Dispose()
    $null = [CajaFrameProbe]::SetThreadDpiAwarenessContext($previous)
    if ($app -and !$app.HasExited) {
        $null = $app.CloseMainWindow()
        $null = $app.WaitForExit(5000)
    }
}
