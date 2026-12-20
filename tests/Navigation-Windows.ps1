[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Exe
)
# Desktop UIA integration test. Never uses a screen DC or moves the pointer.
$CaptureMs=625
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
if (-not ('CajaDirectProbe' -as [type])) {
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class CajaDirectProbe {
    [StructLayout(LayoutKind.Sequential)]
    public struct Box { public int Left,Top,Right,Bottom; }
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint process);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Box box);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd,IntPtr target,uint flags);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    public static void Verify(IntPtr hwnd,int expected) {
        uint pid; GetWindowThreadProcessId(hwnd,out pid);
        if (expected<=0 || pid!=expected) throw new InvalidOperationException("Wrong test window");
    }
    public static Box Bounds(IntPtr hwnd,int process) {
        Verify(hwnd,process);
        var old=SetThreadDpiAwarenessContext(new IntPtr(-4));
        try {
            Box box; if(!GetWindowRect(hwnd,out box)) throw new InvalidOperationException("Cannot read bounds");
            return box;
        } finally { SetThreadDpiAwarenessContext(old); }
    }
    public static void Render(IntPtr hwnd,int process,IntPtr target) {
        Verify(hwnd,process);
        if(!PrintWindow(hwnd,target,2)) throw new InvalidOperationException("PrintWindow failed");
    }
    // Mean RGB in a clear strip of the sidebar, away from glyphs and captions.
    public static double[] Sample(byte[] bgra,int stride,int left,int right,int height) {
        var colors=new double[3*height];
        for(int y=0;y<height;y++){
            for(int x=left;x<right;x++) for(int c=0;c<3;c++)
                colors[3*y+c]+=bgra[y*stride+x*4+2-c];
            for(int c=0;c<3;c++) colors[3*y+c]/=(right-left);
        }
        return colors;
    }
    // A WinUI keyboard focus outline can disappear when another window takes
    // focus. Exclude only the 4 DIP just outside the two UIA button bounds.
    // Keep the complete selection fill, and the empty space between buttons.
    public static void MaskFocusOutline(double[] rgb,int top,int height,int padding){
        int bottom=top+height;
        for(int y=Math.Max(0,top-padding);y<Math.Min(rgb.Length/3,bottom+padding);y++){
            if(y<top || y>=bottom) Array.Clear(rgb,3*y,3);
        }
    }
    // A direct frame should match one of the two stable appearances. Normalize
    // against the full before/after signal to detect a disappearing or split pill.
    public static double[] Compare(double[] now,double[] before,double[] after,int from,int to,int h){
        int lo=Math.Max(0,Math.Min(from,to)-h),hi=Math.Min(now.Length/3,Math.Max(from,to)+h);
        double errA=0,errB=0,d=0;
        for(int i=lo*3;i<hi*3;i++){
            errA+=Math.Abs(now[i]-before[i]);
            errB+=Math.Abs(now[i]-after[i]);
            d+=Math.Abs(before[i]-after[i]);
        }
        double den=Math.Max(1,d);
        return new[]{Math.Round(errA/den,4),Math.Round(errB/den,4)};
    }
    // For each row, the reference is a frame in which that row is inactive.
    // The strongest contiguous change gives the capsule's observed vertical center.
    public static double[] Locate(double[] now,double[] before,double[] after,int from,int to,int h){
        int edge=Math.Max(1,h/3);
        double sum=0,weighted=0,maximum=0;
        var delta=new double[now.Length/3+1];
        int lo=Math.Max(0,Math.Min(from,to)-h),hi=Math.Min(now.Length/3,Math.Max(from,to)+h);
        for(int y=lo;y<hi;y++){
            double value=0;
            var baseline=Math.Abs(y-from)<Math.Abs(y-to)?after:before;
            for(int c=0;c<3;c++)value+=Math.Abs(now[3*y+c]-baseline[3*y+c])/3;
            delta[y+1]=delta[y]+value;
        }
        for(int y=lo+edge;y<hi-edge;y++){
            double v=(delta[y+edge]-delta[y-edge])/(edge*2);
            maximum=Math.Max(maximum,v);
        }
        for(int y=lo+edge;y<hi-edge;y++){
            double v=(delta[y+edge]-delta[y-edge])/(edge*2);
            if (v < Math.Max(0.1,maximum*.6))continue;
            weighted+=y*v;sum+=v;
        }
        return new[]{sum>0?Math.Round(weighted/sum,1):-1,Math.Round(maximum,2)};
    }
}
"@
}
$binary = (Resolve-Path -LiteralPath $Exe).Path
if ([IO.Path]::GetFileName($binary) -ne 'Caja.exe') {throw 'Pass the path of the test Caja.exe.'}
$runDir = Join-Path $env:TEMP ('caja-navdirect-' + [Guid]::NewGuid().ToString('N'))
$profileDir = Join-Path $runDir 'profile'
$framesDir = Join-Path $runDir 'frames'
[void][IO.Directory]::CreateDirectory($profileDir)
[void][IO.Directory]::CreateDirectory($framesDir)
$process = $null
$root = $null
$frameList = [Collections.Generic.List[object]]::new()
$states = [Collections.Generic.List[object]]::new()
$clicks = [Collections.Generic.List[object]]::new()
$tree = [System.Windows.Automation.TreeScope]::Descendants
$nameProperty = [System.Windows.Automation.AutomationElement]::NameProperty
$buttonProperty = [System.Windows.Automation.PropertyCondition]::new(
    [System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Button)
$allNames = @('工作台','专注计划','日历计划','倒计时','重要事项','待办事项','文本收藏','周报记录','周期报告','临时中转','桌面组件','设置')
function Wait-NavPredicate([scriptblock]$Probe,[string]$What) {
    $until = [DateTime]::UtcNow.AddSeconds(10)
    do {
        if ($process.HasExited) {throw "Test exited ($($process.ExitCode)) while waiting for $What"}
        try { $result = & $Probe; if ($result) {return $result} }
        catch [System.Windows.Automation.ElementNotAvailableException] {}
        Start-Sleep -Milliseconds 45
    } while ([DateTime]::UtcNow -lt $until)
    throw "Timeout waiting for $What"
}
function Find-NavButton([string]$Label) {
    $byName = [System.Windows.Automation.PropertyCondition]::new($nameProperty,$Label)
    $query = [System.Windows.Automation.AndCondition]::new($buttonProperty,$byName)
    $leftMost = $null
    foreach ($node in $root.FindAll($tree,$query)) {
        $info = $node.Current
        if ($info.ProcessId -ne $process.Id -or !$info.IsEnabled -or $info.BoundingRectangle.Width -lt 2) {continue}
        if (!$leftMost -or $info.BoundingRectangle.Left -lt $leftMost.Current.BoundingRectangle.Left){$leftMost=$node}
    }
    if ($leftMost) {return $leftMost}
}
function Get-NavButton([string]$Label) {
    Wait-NavPredicate { Find-NavButton $Label } "button $Label"
}
function Get-NavRow([string]$Label) {
    $button=Get-NavButton $Label
    $box=[CajaDirectProbe]::Bounds($hwnd,$process.Id)
    $r=$button.Current.BoundingRectangle
    $row = [pscustomobject]@{Name=$Label; X=[int]($r.Left-$box.Left); Y=[int]($r.Top-$box.Top);
        W=[int]$r.Width; H=[int]$r.Height; Center=[int]($r.Top-$box.Top+$r.Height/2);
        Status=[string]$button.Current.ItemStatus}
    if ($row.X -lt 0 -or $row.Y -lt 0 -or $row.Y+$row.H -gt $box.Bottom-$box.Top -or
        $row.X -gt 105*$scale -or $row.W -lt 25*$scale -or $row.H -lt 20*$scale) {
        throw "Missing or clipped navigation row $($row|ConvertTo-Json -Compress)"
    }
    return $row
}
function Assert-NavSelection([string]$Stage,[string]$Label) {
    $null=Wait-NavPredicate { $b=Find-NavButton $Label; $b -and $b.Current.ItemStatus -eq '已选择' } "ItemStatus=已选择 on $Label"
    $row=Get-NavRow $Label
    $chosen = @(
          foreach ($node in $root.FindAll($tree,$buttonProperty)){
            $c=$node.Current
            if($c.ProcessId -eq $process.Id -and $c.ItemStatus -eq '已选择' -and $c.Name -in $allNames){
                $c.Name
            }
          }
        )
        if ($chosen.Count -ne 1 -or $chosen[0] -ne $Label){throw "Expected only $Label selected, got $($chosen -join ',')"}
    if($Label -eq '设置'){
        $null=Wait-NavPredicate { Find-NavButton '管理组件库' } 'settings content'
    }
    $states.Add([pscustomobject]@{Stage=$Stage;Row=$row})
    Write-Host "PASS $Stage $Label  x=$($row.X) y=$($row.Y) width=$($row.W) height=$($row.H) status=$($row.Status)"
}
function Get-NavFrame([int]$Right=0) {
    if ($process.HasExited) {throw 'Process exited before capture'}
    $box=[CajaDirectProbe]::Bounds($hwnd,$process.Id)
    $width=if($Right -gt 0){$Right}else{$box.Right-$box.Left}
    $height=$box.Bottom-$box.Top
    $bitmap=[Drawing.Bitmap]::new($width,$height,[Drawing.Imaging.PixelFormat]::Format32bppRgb)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $dc = $g.GetHdc()
    try { [CajaDirectProbe]::Render($hwnd,$process.Id,$dc) }
    finally { $g.ReleaseHdc($dc); $g.Dispose() }
    return $bitmap
}
function Save-NavStill([string]$Stage) {
    $shot=Get-NavFrame
    try{$shot.Save((Join-Path $runDir "$Stage.png"),[Drawing.Imaging.ImageFormat]::Png)}
    finally{$shot.Dispose()}
}
function Get-NavSignal($Image,$Row,$Destination) {
    $rect=[Drawing.Rectangle]::new(0,0,$Image.Width,$Image.Height)
    $bits=$Image.LockBits($rect,[Drawing.Imaging.ImageLockMode]::ReadOnly,[Drawing.Imaging.PixelFormat]::Format32bppRgb)
    try{
        $bytes=[byte[]]::new($bits.Stride*$bits.Height)
        [Runtime.InteropServices.Marshal]::Copy($bits.Scan0,$bytes,0,$bytes.Length)
        if ($Row.W -lt 75*$scale) {
            $x1=$Row.X+[int]($Row.W*.79)
            $x2=$Row.X+[int]($Row.W*.85)
        } else {
            $x1=$Row.X+[int]($Row.W*.65)
            $x2=$Row.X+[int]($Row.W*.81)
        }
        $signal=[CajaDirectProbe]::Sample($bytes,$bits.Stride,$x1,$x2,$bits.Height)
        foreach($endpoint in @($Row,$Destination)){
            [CajaDirectProbe]::MaskFocusOutline($signal,$endpoint.Y,$endpoint.H,[Math]::Ceiling(4*$scale))
        }
        return ,$signal
    } finally { $Image.UnlockBits($bits) }
}
function Invoke-RapidSwitch([string[]]$Labels) {
    $clock=[Diagnostics.Stopwatch]::StartNew()
    foreach($label in $Labels){
        $b=Get-NavButton $label
        if($process.HasExited -or $b.Current.ProcessId -ne $process.Id){throw 'Wrong process'}
        $start=[int]$clock.ElapsedMilliseconds
        $b.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        $clicks.Add([pscustomobject]@{Button=$label;StartMs=$start;InvokeMs=([int]$clock.ElapsedMilliseconds-$start)})
        Start-Sleep -Milliseconds 22
    }
    Start-Sleep -Milliseconds $CaptureMs
}

function Measure-DirectSwitch([string]$Stage, [string]$FromName, [string]$ToName) {
    $from=Get-NavRow $FromName
    $to=Get-NavRow $ToName
    $right=$from.X+$from.W+[int](8*$scale)
    $folder=Join-Path $framesDir $Stage
    [void][IO.Directory]::CreateDirectory($folder)
    if ($from.Status -ne '已选择' -or $to.Status -eq '已选择'){throw "Unexpected selection before $Stage"}
    $trigger=(Get-NavButton $ToName).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
    $frameList.Add([pscustomobject]@{Ms=-1;Image=(Get-NavFrame $right)})
    $watch=[Diagnostics.Stopwatch]::StartNew()
    $trigger.Invoke()
    $invokeMs=[int]$watch.ElapsedMilliseconds
    do {
        $at=[int]$watch.ElapsedMilliseconds
        $bitmap=Get-NavFrame $right
        $frameList.Add([pscustomobject]@{Ms=$at;Image=$bitmap})
        # Yield briefly only on high-throughput machines, never send mouse or keyboard input.
        if($watch.ElapsedMilliseconds-$at -lt 7){Start-Sleep -Milliseconds 4}
    } while ($watch.ElapsedMilliseconds -lt $CaptureMs -and $frameList.Count -lt 80)
    Start-Sleep -Milliseconds 205
    $frameList.Add([pscustomobject]@{Ms=[int]$watch.ElapsedMilliseconds;Image=(Get-NavFrame $right)})
    Assert-NavSelection $Stage $ToName
    $a=Get-NavSignal $frameList[0].Image $from $to
    $b=Get-NavSignal $frameList[-1].Image $from $to
    $observations=@(
        for($i=0;$i -lt $frameList.Count;$i++){
            $f=$frameList[$i]
            $s=Get-NavSignal $f.Image $from $to
            $point=[CajaDirectProbe]::Locate($s,$a,$b,$from.Center,$to.Center,$from.H)
            $diff=[CajaDirectProbe]::Compare($s,$a,$b,$from.Center,$to.Center,$from.H)
            $name='frame-{0:D2}-{1}ms.png' -f $i,$f.Ms
            $f.Image.Save((Join-Path $folder $name),[Drawing.Imaging.ImageFormat]::Png)
            [pscustomobject]@{Frame=$i;TimeMs=$f.Ms;Center=$point[0];Signal=$point[1];
                FromDelta=$diff[0];ToDelta=$diff[1];State='';File=$name}
        }
    )
    # Tolerate 3 DIP of edge rasterization in the centroid, and 10% of
    # the before/after contrast. Both tests use real, settled control geometry.
    $start=$observations[0].Center
    $finish=$observations[-1].Center
    $slop=[Math]::Max(2,[int]($from.H*.075))
    $seenTarget=$false
    $firstTarget=-1
    $settling=0
    foreach($o in $observations){
        $nearStart=[Math]::Abs($o.Center-$start) -le $slop
        $nearEnd=[Math]::Abs($o.Center-$finish) -le $slop
        if($nearStart -and $o.FromDelta -le .1 -and !$seenTarget -and $firstTarget -lt 0){$o.State='source'}
        elseif($nearEnd -and $o.ToDelta -le .1){$o.State='target';$seenTarget=$true}
        elseif(!$seenTarget -and $nearEnd -and $o.Signal -ge .75 -and $o.FromDelta -ge .7){
            # The newly focused destination can pick up its keyboard outline
            # on a later composition frame. The highlight must already be on that row.
            if($firstTarget -lt 0){$firstTarget=$o.TimeMs}
            if($o.TimeMs-$firstTarget -le 55){$o.State='target-focus';$settling++}
            else{$o.State='intermediate'}
        }
        else{$o.State='intermediate'}
    }
    $observations|Export-Csv -Encoding UTF8 -LiteralPath (Join-Path $runDir "$Stage.csv")
    $mid=@($observations|Where-Object State -eq 'intermediate')
    $checks=[Collections.Generic.List[string]]::new()
    if($observations.Count -lt 5 -or $invokeMs -gt 250){$checks.Add('Insufficient capture coverage')}
    if($observations[0].Signal -lt .75 -or $observations[-1].Signal -lt .75 -or
       [Math]::Abs($start-$from.Center) -gt .3*$from.H -or [Math]::Abs($finish-$to.Center) -gt .3*$to.H){
        $checks.Add('Selection highlight did not match its row')
    }
    if($mid.Count){$checks.Add("Intermediate frames: $($mid.Count)")}
    # Prefer the frames furthest from both endpoints when assembling the strip.
    $ids=@(0)
    $ids+=@($mid | Sort-Object { [Math]::Min($_.FromDelta,$_.ToDelta) } -Descending | Select-Object -First 4 -ExpandProperty Frame)
    $ids+=($observations.Count-1)
    $ids=@($ids|Sort-Object -Unique)
    $top=[Math]::Max(0,[int]([Math]::Min($from.Y,$to.Y)-8*$scale))
    $h=[int]([Math]::Max($from.Y+$from.H,$to.Y+$to.H)+8*$scale-$top)
    $sheet=[Drawing.Bitmap]::new($right*$ids.Count,$h)
    $g=[Drawing.Graphics]::FromImage($sheet)
    try{
        for($i=0;$i -lt $ids.Count;$i++){
            $g.DrawImage($frameList[$ids[$i]].Image,[Drawing.Rectangle]::new($i*$right,0,$right,$h),
                [Drawing.Rectangle]::new(0,$top,$right,$h),[Drawing.GraphicsUnit]::Pixel)
        }
        $sheet.Save((Join-Path $runDir "$Stage.png"),[Drawing.Imaging.ImageFormat]::Png)
    } finally { $g.Dispose();$sheet.Dispose() }
    foreach($f in $frameList){$f.Image.Dispose()}
    $frameList.Clear()
    $outcome=[pscustomobject]@{Stage=$Stage;From=$FromName;To=$ToName;FromRow=$from;ToRow=$to;
        Frames=$observations.Count;InvokeMs=$invokeMs;Intermediate=$mid.Count;TargetFocusFrames=$settling;CenterFrom=$start;CenterTo=$finish;
        ContactSheetFrames=$ids;Pass=($checks.Count -eq 0);Failures=$checks.ToArray()}
    Write-Host "$Stage ($FromName -> $ToName) frames=$($outcome.Frames)  intermediate=$($mid.Count)  Y=$start -> $finish  passed=$($outcome.Pass)"
    $results.Add($outcome)
}
$results=[Collections.Generic.List[object]]::new()
Write-Host "Artifacts: $runDir"
try {
    $previous = $env:CAJA_TEST_PROFILE
    try {
        $env:CAJA_TEST_PROFILE = $profileDir
        $process=Start-Process -FilePath $binary -WorkingDirectory ([IO.Path]::GetDirectoryName($binary)) -WindowStyle Hidden -PassThru
    } finally { $env:CAJA_TEST_PROFILE = $previous }
    Write-Host "Isolated test PID $($process.Id)"
    $root=Wait-NavPredicate {
        if(!(Test-Path -LiteralPath (Join-Path $profileDir 'caja.db'))){return}
        $process.Refresh()
        if($process.MainWindowHandle -eq [IntPtr]::Zero){return}
        [CajaDirectProbe]::Verify($process.MainWindowHandle,$process.Id)
        $candidate=[System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
        if($candidate.Current.ProcessId -eq $process.Id -and $candidate.Current.Name -eq 'Caja'){return $candidate}
    } 'isolated Caja window and database'
    $hwnd=[IntPtr]$root.Current.NativeWindowHandle
    $scale=[CajaDirectProbe]::GetDpiForWindow($hwnd)/96.0
    $box=[CajaDirectProbe]::Bounds($hwnd,$process.Id)
    $width=$box.Right-$box.Left; $height=$box.Bottom-$box.Top
    $transform=$root.GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern)
    if(!$transform.Current.CanResize){throw 'Window is not resizable'}
    $null=Get-NavButton '工作台'
    Start-Sleep -Milliseconds 450
    if ((Get-NavRow '工作台').W -lt 105*$scale) {
        $width=[int](1140*$scale)
        $transform.Resize($width,$height)
        Start-Sleep -Milliseconds 450
    }
    Assert-NavSelection 'wide-home' '工作台'
    Save-NavStill 'wide-home'
    Measure-DirectSwitch 'wide-home-transfer' '工作台' '临时中转'
    Measure-DirectSwitch 'wide-transfer-settings' '临时中转' '设置'
    Save-NavStill 'wide-settings'
    $transform.Resize([int](780*$scale),[int](560*$scale))
    Start-Sleep -Milliseconds 530
    Assert-NavSelection 'compact-resized' '设置'
    if ((Get-NavRow '设置').W -gt 68*$scale){throw 'Sidebar did not collapse'}
    Invoke-RapidSwitch @('临时中转','待办事项','重要事项','工作台')
    Assert-NavSelection 'compact-rapid' '工作台'
    Save-NavStill 'compact-home'
    Measure-DirectSwitch 'compact-home-transfer' '工作台' '临时中转'
    Measure-DirectSwitch 'compact-transfer-settings' '临时中转' '设置'
    Save-NavStill 'compact-settings'
    $transform.Resize($width,$height)
    Start-Sleep -Milliseconds 490
    Assert-NavSelection 'wide-restored' '设置'
    Invoke-RapidSwitch @('工作台','专注计划','临时中转','设置')
    Assert-NavSelection 'wide-rapid' '设置'
    Save-NavStill 'wide-rapid'
    $states | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $runDir 'states.json') -Encoding UTF8
    $clicks | Export-Csv -Encoding UTF8 (Join-Path $runDir 'rapid.csv')
    $results|ConvertTo-Json -Depth 5|Set-Content (Join-Path $runDir 'summary.json') -Encoding UTF8
    $bad=@($results|Where-Object { !$_.Pass })
    if($bad.Count){
        $diagnostics=@($bad|ForEach-Object {"$($_.Stage): $($_.Failures -join ', ')"})
        throw "Direct-switch check failed. $($diagnostics -join ' / '). See $runDir"
    }
    Write-Host "PASS all direct navigation checks. Selection stayed on the source or destination row. Artifacts: $runDir"
} finally {
    foreach($f in $frameList){$f.Image.Dispose()}
    if($process -and !$process.HasExited -and $root -and $root.Current.ProcessId -eq $process.Id) {
       $root.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
       if(!$process.WaitForExit(5000)){Write-Warning "Test PID $($process.Id) still open"}
    }
    if ($process -and !$process.HasExited -and !$root -and (Test-Path -LiteralPath (Join-Path $profileDir 'caja.db'))) {
        $process.Refresh()
        if($process.MainWindowHandle -ne [IntPtr]::Zero -and $process.Path -eq $binary){$null=$process.CloseMainWindow(); $null=$process.WaitForExit(5000)}
    }
    if($process -and $process.HasExited -and $process.ExitCode -ne 0){throw "Test process exit $($process.ExitCode)"}
}

