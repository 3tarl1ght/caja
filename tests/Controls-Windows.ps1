[CmdletBinding()]
param([Parameter(Mandatory)][string]$Exe)
# Integration tests for the custom WinUI surfaces. Only the launched test process
# gets input. No SendKeys, SendInput, screen copying or access to other profiles.
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,System.Drawing
if (-not ('CajaCustomHost' -as [type])) {
Add-Type @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class CajaCustomHost
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int L,T,R,B; }
    [StructLayout(LayoutKind.Sequential)]
    struct GuiInfo {
        public uint Size,Flags;
        public IntPtr Active,Focus,Capture,Menu,Move,Caret;
        public Rect CaretArea;
    }
    delegate bool ThreadWindow(IntPtr h,IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint id,ref GuiInfo info);
    [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint id,ThreadWindow callback,IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect box);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr p);
    [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr hwnd,uint msg,IntPtr w,IntPtr l);
    public static uint Thread(IntPtr hwnd,int expected) {
        uint owner;
        uint tid=GetWindowThreadProcessId(hwnd,out owner);
        if(hwnd==IntPtr.Zero || owner!=expected || expected<=0 || tid==0) throw new InvalidOperationException("Not a test window.");
        return tid;
    }
    public static IntPtr[] Popups(IntPtr main,int expected) {
        var popups=new List<IntPtr>();
        EnumThreadWindows(Thread(main,expected),(h,l)=>{
            uint pid;
            if (h!=main && IsWindowVisible(h) && GetWindowThreadProcessId(h,out pid)!=0 && pid==expected) popups.Add(h);
            return true;
        },IntPtr.Zero);
        return popups.ToArray();
    }
    public static Rect Bounds(IntPtr hwnd,int expected) {
        Thread(hwnd,expected);
        var prev=SetThreadDpiAwarenessContext(new IntPtr(-4));
        try {
            Rect r;
            if(!GetWindowRect(hwnd,out r)) throw new InvalidOperationException("Missing test window bounds.");
            return r;
        } finally { SetThreadDpiAwarenessContext(prev); }
    }
    public static void Capture(IntPtr hwnd,int expected,IntPtr dc) {
        Thread(hwnd,expected);
        if(!PrintWindow(hwnd,dc,2)) throw new InvalidOperationException("Test PrintWindow failed.");
    }
    public static IntPtr Focus(IntPtr main,int expected) {
        uint tid=Thread(main,expected);
        var gui=new GuiInfo { Size=(uint)Marshal.SizeOf(typeof(GuiInfo)) };
        if(GetGUIThreadInfo(tid,ref gui) && gui.Focus!=IntPtr.Zero && Thread(gui.Focus,expected)==tid) return gui.Focus;
        return IntPtr.Zero;
    }
    public static IntPtr Escape(IntPtr main,int expected,bool parent) {
        uint tid=Thread(main,expected);
        var gui=new GuiInfo { Size=(uint)Marshal.SizeOf(typeof(GuiInfo)) };
        IntPtr target=main;
        if (!parent && GetGUIThreadInfo(tid,ref gui) && gui.Focus!=IntPtr.Zero) target=gui.Focus;
        // Even when another app has focus, never send a message to its window.
        if(Thread(target,expected)!=tid) throw new InvalidOperationException("Different UI thread.");
        if(!PostMessageW(target,0x0100,(IntPtr)27,(IntPtr)0x00010001)) throw new InvalidOperationException("Esc down failed.");
        Thread(target,expected);
        if(!PostMessageW(target,0x0101,(IntPtr)27,(IntPtr)unchecked((int)0xc0010001))) throw new InvalidOperationException("Esc up failed.");
        return target;
    }
}
"@
}
$binary=(Resolve-Path -LiteralPath $Exe).Path
if([IO.Path]::GetFileName($binary) -ne 'Caja.exe'){throw 'Pass -Exe with the path of the isolated Caja.exe.'}
$run=Join-Path $env:TEMP ('caja-custom-ui-'+[guid]::NewGuid().ToString('N'))
$profileDir=Join-Path $run 'profile'
[void][IO.Directory]::CreateDirectory($profileDir)
$test=$null
$root=$null
$handle=[IntPtr]::Zero
$scope=[System.Windows.Automation.TreeScope]::Descendants
$truth=[System.Windows.Automation.Condition]::TrueCondition
$results=[Collections.Generic.List[object]]::new()
$errorsFound=[Collections.Generic.List[string]]::new()
$toggle=[System.Windows.Automation.TogglePattern]::Pattern
$invoke=[System.Windows.Automation.InvokePattern]::Pattern
$select=[System.Windows.Automation.SelectionItemPattern]::Pattern
$expand=[System.Windows.Automation.ExpandCollapsePattern]::Pattern
$valuePattern=[System.Windows.Automation.ValuePattern]::Pattern
function Wait-Custom([scriptblock]$Query,[string]$Description,[int]$Timeout=5500) {
    $until=[DateTime]::UtcNow.AddMilliseconds($Timeout)
    do {
        if($test.HasExited){throw "Process exited ($($test.ExitCode)) while waiting for $Description"}
        try { $found=& $Query; if($found){return $found} }
        catch [System.Windows.Automation.ElementNotAvailableException] {}
        Start-Sleep -Milliseconds 80
    }while([DateTime]::UtcNow -lt $until)
    throw "Timed out waiting for $Description"
}
function Get-CustomRoots {
    if($test.HasExited -or $root.Current.ProcessId -ne $test.Id){throw 'Missing test window'}
    $root
    foreach($popup in [CajaCustomHost]::Popups($handle,$test.Id)){
        try {
            $item=[System.Windows.Automation.AutomationElement]::FromHandle($popup)
            if($item -and $item.Current.ProcessId -eq $test.Id){$item}
        } catch [System.Windows.Automation.ElementNotAvailableException] {}
    }
}
function Check-CustomTarget($Node) {
    if (!$Node -or $test.HasExited -or $Node.Current.ProcessId -ne $test.Id -or !$Node.Current.IsEnabled) {
        throw 'Control no longer belongs to this test, or is disabled.'
    }
}
function Find-Custom([string]$Name='',[string]$Role='',[string]$Id='',[string]$Like='',[string]$Class='',[switch]$Focused) {
    $query=$truth
    if($Id){$query=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$Id)}
    elseif($Name){$query=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty,$Name)}
    elseif($Focused){$query=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::HasKeyboardFocusProperty,$true)}
    $best=$null
    foreach ($owner in @(Get-CustomRoots)) {
        foreach($item in $owner.FindAll($scope,$query)){
            $c=$item.Current
            if($c.ProcessId -ne $test.Id -or !$c.IsEnabled){continue}
            $kind=$c.ControlType.ProgrammaticName.Split('.')[-1]
            if(($Role -and $kind -notin $Role.Split('|')) -or ($Like -and $c.Name -notmatch $Like) -or
               ($Class -and $c.ClassName -notmatch $Class) -or ($Focused -and !$c.HasKeyboardFocus)){continue}
            if ($c.BoundingRectangle.IsEmpty -or $c.BoundingRectangle.Width -le 0){continue}
            # For duplicate button captions prefer the left navigation item.
            if(!$best -or ($Role -eq 'Button' -and $c.BoundingRectangle.Left -lt $best.Current.BoundingRectangle.Left)){$best=$item}
        }
    }
    if($best){return $best}
}
function Need-Custom([string]$Name='',[string]$Role='',[string]$Id='',[string]$Like='') {
    Wait-Custom {Find-Custom -Name $Name -Role $Role -Id $Id -Like $Like} "$Name $Role $Id $Like"
}
function Get-CustomPattern($Node,$Pattern) {
    Check-CustomTarget $Node
    $result=$null
    if($Node.TryGetCurrentPattern($Pattern,[ref]$result)){return $result}
}
function Confirm-CustomFocus($Node) {
    if ([CajaCustomHost]::Focus($handle,$test.Id) -ne [IntPtr]::Zero){return}
    Check-CustomTarget $Node
    # A flyout can light-dismiss if a concurrent UI run deactivates this window.
    # Request focus only through a focusable control in this specific test PID.
    $target=$Node
    if (!$target.Current.IsKeyboardFocusable) {
        $key=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::IsKeyboardFocusableProperty,$true)
        $target=$Node.FindFirst($scope,$key)
    }
    if($target){
        Check-CustomTarget $target
        $target.SetFocus()
        Start-Sleep -Milliseconds 180
        Write-Host "Restored test focus to $($target.Current.Name)"
    }
}
function Use-Custom($Node,[string]$Operation='invoke') {
    Check-CustomTarget $Node
    Confirm-CustomFocus $Node
    $expandable=Get-CustomPattern $Node $expand
    $selectable=Get-CustomPattern $Node $select
    $clickable=Get-CustomPattern $Node $invoke
    $switch=Get-CustomPattern $Node $toggle
    if($Operation -eq 'expand' -and $expandable){$expandable.Expand()}
    elseif($Operation -eq 'select' -and $selectable){$selectable.Select()}
    elseif($Operation -eq 'toggle' -and $switch){$switch.Toggle()}
    elseif($clickable){$clickable.Invoke()}
    elseif($selectable){$selectable.Select()}
    elseif($switch){$switch.Toggle()}
    elseif($expandable){$expandable.Expand()}
    else{throw "No action pattern on $($Node.Current.Name) $($Node.Current.ClassName)"}
    Start-Sleep -Milliseconds 330
}
function Press-Custom([string]$Name){ Use-Custom (Need-Custom $Name 'Button') }
function Nav-Custom([string]$Name){
    Press-Custom $Name
    $null=Wait-Custom { $item=Find-Custom $Name 'Button'; $item -and $item.Current.ItemStatus -eq '已选择' } "selected navigation $Name"
}
function Save-Custom([string]$Label) {
    $box=[CajaCustomHost]::Bounds($handle,$test.Id)
    $w=$box.R-$box.L; $h=$box.B-$box.T
    $bitmap=[Drawing.Bitmap]::new($w,$h,[Drawing.Imaging.PixelFormat]::Format24bppRgb)
    try{
        $canvas=[Drawing.Graphics]::FromImage($bitmap)
        $dc=$canvas.GetHdc()
        try { [CajaCustomHost]::Capture($handle,$test.Id,$dc) }
        finally {$canvas.ReleaseHdc($dc);$canvas.Dispose()}
        $bitmap.Save((Join-Path $run "$Label.png"),[Drawing.Imaging.ImageFormat]::Png)
        $light=0.0
        for($j=1;$j -le 16;$j++){for($i=1;$i -le 24;$i++){
            $p=$bitmap.GetPixel([int]($i*$w/25),[int]($j*$h/17))
            $light+=.2126*$p.R+.7152*$p.G+.0722*$p.B
        }}
        $script:brightness=[Math]::Round($light/(16*24),1)
    } finally {$bitmap.Dispose()}
}
function Get-CustomTree {
    foreach($owner in @(Get-CustomRoots)){
        foreach($item in $owner.FindAll($scope,$truth)){
            $c=$item.Current
            if($c.ProcessId -ne $test.Id){continue}
            [pscustomobject]@{Role=$c.ControlType.ProgrammaticName;Name=$c.Name;Id=$c.AutomationId;Class=$c.ClassName;
                Focus=$c.HasKeyboardFocus;Status=$c.ItemStatus;Enabled=$c.IsEnabled;Bounds=$c.BoundingRectangle.ToString()}
        }
    }
}
function Escape-Custom([scriptblock]$Dismissed,[string]$Label) {
    if (& $Dismissed){throw "The test popup for $Label was dismissed before Esc, possibly by external focus loss"}
    $localFocus=[CajaCustomHost]::Focus($handle,$test.Id)
    $focusControl=Find-Custom -Focused
    if ($focusControl) { Write-Host "Before Esc: $($focusControl.Current.Name) $($focusControl.Current.ClassName), local focus HWND $localFocus" }
    else { Write-Host "Before Esc: no focused UIA child, local focus HWND $localFocus" }
    $target=[CajaCustomHost]::Escape($handle,$test.Id,$false)
    Write-Host "Esc targeted to test HWND $target"
    Start-Sleep -Milliseconds 480
    if(!(& $Dismissed) -and $target -ne $handle){
        [void][CajaCustomHost]::Escape($handle,$test.Id,$true)
        Start-Sleep -Milliseconds 320
    }
    $null=Wait-Custom $Dismissed "Esc dismissal of $Label" 2400
}
function Describe-Custom($Node) {
    Check-CustomTarget $Node
    $parts=[Collections.Generic.List[string]]::new()
    $parts.Add($Node.Current.Name);$parts.Add($Node.Current.ItemStatus);$parts.Add($Node.Current.HelpText)
    $v=Get-CustomPattern $Node $valuePattern
    if($v){$parts.Add($v.Current.Value)}
    $group=Get-CustomPattern $Node ([System.Windows.Automation.SelectionPattern]::Pattern)
    if($group){ foreach($c in $group.Current.GetSelection()){if($c.Current.ProcessId -eq $test.Id){$parts.Add($c.Current.Name)}} }
    foreach($c in $Node.FindAll($scope,$truth)){
        if($c.Current.ProcessId -eq $test.Id -and !$c.Current.IsOffscreen -and $c.Current.ControlType -eq [System.Windows.Automation.ControlType]::Text){
            $parts.Add($c.Current.Name)
        }
    }
    return ($parts -join ' ')
}

function Compare-CustomArea([string]$Before,[string]$After,$Bounds) {
    $window=[CajaCustomHost]::Bounds($handle,$test.Id)
    $first=[Drawing.Bitmap]::new((Join-Path $run "$Before.png"))
    $last=[Drawing.Bitmap]::new((Join-Path $run "$After.png"))
    $delta=0.0; $count=0
    try {
        $x0=[Math]::Max(0,[int]($Bounds.Left-$window.L+4))
        $x1=[Math]::Min($first.Width,[int]($Bounds.Right-$window.L-4))
        $y0=[Math]::Max(0,[int]($Bounds.Top-$window.T+4))
        $y1=[Math]::Min($first.Height,[int]($Bounds.Bottom-$window.T-4))
        for ($y=$y0;$y -lt $y1;$y+=2){for($x=$x0;$x -lt $x1;$x+=2){
            $a=$first.GetPixel($x,$y); $b=$last.GetPixel($x,$y)
            $delta+=[Math]::Abs([int]$a.R-$b.R)+[Math]::Abs([int]$a.G-$b.G)+[Math]::Abs([int]$a.B-$b.B)
            $count++
        }}
    } finally { $first.Dispose();$last.Dispose() }
    return [Math]::Round($delta/[Math]::Max(1,$count*3),3)
}
function Assert-NewTaskFocus {
    $null=Need-Custom '添加' 'Button'
    $focused=Wait-Custom { Find-Custom -Focused -Role 'Edit' } 'keyboard focus inside the task title' 2800
    if($focused.Current.AutomationId -ne 'TaskTitle'){
        throw "Wrong initial text field focus $($focused.Current.Name)"
    }
    Write-Host "Task title has initial focus. Control bounds $($focused.Current.BoundingRectangle)"
    return $focused
}
function Read-ThemeSwitch {
    $node=Find-Custom -Class 'ToggleSwitch'
    if(!$node){$node=Find-Custom -Like '^(外观主题|主题切换|主题|切换主题|切换深色模式|深色模式|深色|浅色)$' -Role 'Button|CheckBox|Custom|RadioButton'}
    if($node){return $node}
}
function Run-CustomTest([string]$Name,[scriptblock]$Block) {
    $timer=[Diagnostics.Stopwatch]::StartNew()
    try{
        & $Block
        $results.Add([pscustomobject]@{Test=$Name;Passed=$true;Ms=$timer.ElapsedMilliseconds;Message=''})
        Write-Host "PASS $Name"
    }catch{
        $failure="$Name at line $($_.InvocationInfo.ScriptLineNumber): $($_.Exception.Message)"
        $results.Add([pscustomobject]@{Test=$Name;Passed=$false;Ms=$timer.ElapsedMilliseconds;Message=$failure})
        $errorsFound.Add($failure)
        Write-Warning $failure
        if($test.HasExited){throw}
        try {
            Save-Custom "$Name-failed"
            Get-CustomTree | Export-Csv -Encoding utf8 -LiteralPath (Join-Path $run "$Name-failed.csv")
            # Dismiss only a test-only modal so later independent checks still run.
            foreach($caption in @('取消','完成','关闭')){
                $node=Find-Custom $caption 'Button'
                if($node -and $node.Current.Name -ne '关闭'){ Use-Custom $node;break }
            }
        }catch {Write-Warning "Collecting evidence: $($_.Exception.Message)"}
    }
    $results|ConvertTo-Json -Depth 5|Set-Content -Encoding UTF8 -LiteralPath (Join-Path $run 'results.json')
}

Write-Host "Artifacts: $run"
try {
    $original=$env:CAJA_TEST_PROFILE
    try {
        $env:CAJA_TEST_PROFILE=$profileDir
        $test=Start-Process -FilePath $binary -WorkingDirectory $profileDir -PassThru -WindowStyle Hidden
    }finally{$env:CAJA_TEST_PROFILE=$original}
    Write-Host "Isolated PID $($test.Id)"
    $root=Wait-Custom {
        if(!(Test-Path -LiteralPath (Join-Path $profileDir 'caja.db'))){return}
        $test.Refresh()
        $h=$test.MainWindowHandle
        if($h -eq [IntPtr]::Zero){return}
        [void][CajaCustomHost]::Thread($h,$test.Id)
        $candidate=[System.Windows.Automation.AutomationElement]::FromHandle($h)
        if ($candidate.Current.ProcessId -eq $test.Id -and $candidate.Current.Name -eq 'Caja') {return $candidate}
    } 'isolated main window, working directory and new database' 16000
    $handle=[IntPtr]$root.Current.NativeWindowHandle
    $null=Need-Custom '工作台' 'Button'
    Start-Sleep -Milliseconds 550
    Run-CustomTest '00-home-default-navigation' {
        $previous=[double]::NegativeInfinity
        foreach($module in 'home','tasks','focus','star'){
            $entry=Need-Custom -Role 'Button' -Id "Navigation-$module"
            $top=$entry.Current.BoundingRectangle.Top
            if($top -le $previous){throw "Unexpected default position of $module"}
            $previous=$top
        }
        if(Find-Custom '近期动态'){throw 'Retired recent activity card is still visible'}
        Press-Custom '自定义'
        $null=Need-Custom '趋势图' 'CheckBox'
        if(Find-Custom '近期动态'){throw 'Retired card is still configurable'}
        Press-Custom '取消'
    }
    Run-CustomTest '00a-workspace-palettes' {
        $palettes=[ordered]@{'雾蓝'='mist';'烟粉'='rose';'灰绿'='sage';'灰紫'='lilac';'中性灰'='neutral'}
        foreach ($name in $palettes.Keys) {
            Press-Custom '设置'
            $choice=Need-Custom $name 'Button'
            Use-Custom $choice
            $null=Wait-Custom { (Find-Custom $name 'Button').Current.ItemStatus -eq '已选择' } 'selected palette'
            if ($name -eq '烟粉') { Save-Custom 'palette-settings' }
            Press-Custom '工作台'
            Save-Custom ("palette-" + $palettes[$name])
        }
        $window=[CajaCustomHost]::Bounds($handle,$test.Id)
        $sample=[Windows.Rect]::new($window.L+245,$window.T+42,150,64)
        foreach ($key in 'mist','rose','sage','lilac') {
            if ((Compare-CustomArea 'palette-neutral' ("palette-" + $key) $sample) -lt 1) {
                throw "The $key palette did not reach the workspace background"
            }
        }
    }
    Run-CustomTest '00b-search-glass-follows-palette' {
        $themes=[ordered]@{'灰绿'='sage';'烟粉'='rose'}
        foreach ($name in $themes.Keys) {
            Press-Custom '设置'
            Press-Custom $name
            Nav-Custom '待办事项'
            $field=Need-Custom '搜索待办' 'Edit'
            $bounds=$field.Current.BoundingRectangle
            $blank=[Windows.Rect]::new($bounds.Left+$bounds.Width*.58,$bounds.Top+7,$bounds.Width*.38,$bounds.Height-14)
            $key=$themes[$name]
            Save-Custom "$key-search-idle"
            Check-CustomTarget $field
            $field.SetFocus()
            $null=Wait-Custom { $field.Current.HasKeyboardFocus } 'focused search field'
            Save-Custom "$key-search-focused"
        }
        foreach ($state in 'idle','focused') {
            if ((Compare-CustomArea "sage-search-$state" "rose-search-$state" $blank) -lt 1) {
                throw "The $state search fill did not change with the palette"
            }
        }
        Press-Custom '设置'
        Press-Custom '中性灰'
        Nav-Custom '工作台'
    }
    Run-CustomTest '00c-custom-workspace-gradient' {
        Nav-Custom '设置'
        Press-Custom '自定义渐变'
        $hex={ Get-CustomPattern (Need-Custom '十六进制颜色' 'Edit') $valuePattern }
        (& $hex).SetValue('#9EBBFA')
        $null=Wait-Custom { (Find-Custom '起始颜色' 'Button').Current.ItemStatus -eq '已选择 #9EBBFA' } 'new start color'
        Press-Custom '结束颜色'
        (& $hex).SetValue('#F2B3B9')
        $null=Wait-Custom { (Find-Custom '结束颜色' 'Button').Current.ItemStatus -eq '已选择 #F2B3B9' } 'new end color'
        Press-Custom '起始颜色'
        if((& $hex).Current.Value -ne '#9EBBFA'){throw 'Changing the end color overwrote the start color'}
        Save-Custom '00c-background-editor'
        Press-Custom '保存'
        $null=Wait-Custom { (Find-Custom '自定义渐变' 'Button').Current.ItemStatus -eq '已选择' } 'active custom gradient'
        Press-Custom '恢复默认'
        if((Need-Custom '自定义渐变' 'Button').Current.ItemStatus -ne '已选择'){throw 'Saving sidebar settings overwrote the custom gradient'}
        Nav-Custom '工作台'
        Save-Custom '00c-background-board'
        $light=$script:brightness
        $window=[CajaCustomHost]::Bounds($handle,$test.Id)
        $area=[Windows.Rect]::new($window.L+245,$window.T+42,150,64)
        if((Compare-CustomArea 'palette-neutral' '00c-background-board' $area) -lt 3){
            throw 'Saved gradient did not reach the workspace'
        }
        Nav-Custom '设置'
        Use-Custom (Wait-Custom { Read-ThemeSwitch } 'theme switch for custom background') 'toggle'
        Nav-Custom '工作台'
        Save-Custom '00c-background-dark'
        if($light-$script:brightness -lt 80){throw 'The custom gradient was not adapted to dark appearance'}
        Nav-Custom '设置'
        if((Need-Custom '自定义渐变' 'Button').Current.ItemStatus -ne '已选择'){throw 'Theme switch lost the custom background'}
        Use-Custom (Wait-Custom { Read-ThemeSwitch } 'theme switch for custom background') 'toggle'
        Press-Custom '灰绿'
        Press-Custom '自定义渐变'
        if((& $hex).Current.Value -ne '#9EBBFA'){throw 'Switching presets lost the saved custom gradient'}
        (& $hex).SetValue('#123450')
        Press-Custom '取消'
        if((Need-Custom '灰绿' 'Button').Current.ItemStatus -ne '已选择'){throw 'Cancel changed the selected background'}
        Press-Custom '自定义渐变'
        if((& $hex).Current.Value -ne '#9EBBFA'){throw 'Cancel saved a draft start color'}
        Press-Custom '结束颜色'
        if((& $hex).Current.Value -ne '#F2B3B9'){throw 'Custom end color did not persist'}
        Press-Custom '取消'
        Press-Custom '中性灰'
        Nav-Custom '工作台'
    }
    Run-CustomTest '00d-editors-follow-workspace-palette' {
        function Editor-Patch($field) {
            $b=$field.Current.BoundingRectangle
            [Windows.Rect]::new($b.Left+$b.Width*.52,$b.Top+12,$b.Width*.34,[Math]::Min(26,$b.Height-19))
        }
        function Focus-Editor($field) {
            Check-CustomTarget $field
            $field.SetFocus()
            $null=Wait-Custom { $field.Current.HasKeyboardFocus } 'focused editor'
        }
        $areas=@{}
        foreach($palette in 'neutral','custom'){
            Nav-Custom '设置'
            if($palette -eq 'neutral'){Press-Custom '中性灰'}
            else{
                Press-Custom '自定义渐变'
                Press-Custom '保存'
            }
            Nav-Custom '临时中转'
            $transfer=Need-Custom -Id 'TransferBody' -Role 'Edit'
            $areas['transfer-idle']=Editor-Patch $transfer
            Save-Custom "00d-$palette-transfer-idle"
            Focus-Editor $transfer
            $areas['transfer-focused']=$areas['transfer-idle']
            Save-Custom "00d-$palette-transfer-focused"
            $light=$script:brightness

            Nav-Custom '周报记录'
            $report=Need-Custom '记录进展、遇到的问题，或明天想继续的事…' 'Edit'
            $areas['report']=Editor-Patch $report
            Save-Custom "00d-$palette-report"

            Nav-Custom '文本收藏'
            Press-Custom '新建收藏'
            $body=Need-Custom '输入或粘贴想收藏的文字' 'Edit'
            $areas['favorite']=Editor-Patch $body
            Save-Custom "00d-$palette-favorite"
            Press-Custom '取消'

            Nav-Custom '工作台'
            Press-Custom '新建待办'
            $task=Assert-NewTaskFocus
            $areas['task']=Editor-Patch $task
            Save-Custom "00d-$palette-task"
            Press-Custom '取消'

            Nav-Custom '设置'
            Press-Custom '配置模型'
            $password=Need-Custom 'API 密钥' 'Edit'
            Focus-Editor $password
            $areas['password']=Editor-Patch $password
            Save-Custom "00d-$palette-password"
            Press-Custom '取消'
        }
        foreach($type in $areas.Keys){
            $change=Compare-CustomArea "00d-neutral-$type" "00d-custom-$type" $areas[$type]
            Write-Host "Input palette change for ${type}: $change"
            if($change -lt .7){throw "The $type editor surface did not follow the selected palette"}
        }
        Use-Custom (Wait-Custom { Read-ThemeSwitch } 'appearance for editor dark preview') 'toggle'
        Nav-Custom '临时中转'
        Focus-Editor (Need-Custom -Id 'TransferBody' -Role 'Edit')
        Save-Custom '00d-custom-transfer-dark'
        if($light-$script:brightness -lt 65){throw 'The transfer page did not adapt to dark appearance'}
        Nav-Custom '设置'
        Use-Custom (Wait-Custom { Read-ThemeSwitch } 'restore appearance') 'toggle'
        Press-Custom '中性灰'
        Nav-Custom '工作台'
    }
    Run-CustomTest '00e-period-switches-follow-workspace' {
        $patches=@{}
        foreach($palette in @('灰绿','烟粉')){
            Nav-Custom '设置'
            Press-Custom $palette
            Nav-Custom '工作台'
            Press-Custom '近 7 天'
            if((Need-Custom '近 7 天' 'Button').Current.ItemStatus -ne '已选择'){throw 'The seven-day trend was not selected'}
            Press-Custom '近 30 天'
            $selected=Need-Custom '近 30 天' 'Button'
            if($selected.Current.ItemStatus -ne '已选择'){throw 'The thirty-day trend was not selected'}
            $patches['trend-selected']=$selected.Current.BoundingRectangle
            $patches['trend-idle']=(Need-Custom '近 7 天' 'Button').Current.BoundingRectangle
            Save-Custom "00e-$palette-trend"

            Nav-Custom '周报记录'
            Use-Custom (Need-Custom -Id 'ReportTab-day' -Role 'Button')
            $null=Need-Custom '记录进展、遇到的问题，或明天想继续的事…' 'Edit'
            Use-Custom (Need-Custom -Id 'ReportTab-week' -Role 'Button')
            $null=Need-Custom '填写周报' 'Button'
            $selected=Need-Custom -Id 'ReportTab-week' -Role 'Button'
            if($selected.Current.ItemStatus -ne '当前周期'){throw 'The weekly report was not selected'}
            $patches['reports-selected']=$selected.Current.BoundingRectangle
            $patches['reports-idle']=(Need-Custom -Id 'ReportTab-day' -Role 'Button').Current.BoundingRectangle
            Save-Custom "00e-$palette-reports"
        }
        foreach($name in $patches.Keys){
            $page=$name.Split('-')[0]
            $change=Compare-CustomArea "00e-灰绿-$page" "00e-烟粉-$page" $patches[$name]
            Write-Host "Period switch palette change for ${name}: $change"
            if($change -lt .6){throw "The $name surface did not follow the selected palette"}
        }
        Use-Custom (Need-Custom -Id 'ReportTab-day' -Role 'Button')
        Nav-Custom '设置'
        Press-Custom '中性灰'
        Nav-Custom '工作台'
    }
    Run-CustomTest '01-widget-library' {
        $entry=Need-Custom '桌面组件' 'Button'
        $settings=Need-Custom '设置' 'Button'
        $a=$entry.Current.BoundingRectangle
        $b=$settings.Current.BoundingRectangle
        if($a.Top -ge $b.Top -or [Math]::Abs($a.Left-$b.Left) -gt 12){throw 'Not a bottom sidebar entry'}
        Use-Custom $entry
        $null=Need-Custom '完成' 'Button'
        $null=Need-Custom '番茄钟 桌面贴纸' 'CheckBox|Button'
        $null=Need-Custom '番茄钟 悬浮置顶' 'CheckBox|Button'
        Save-Custom '01-widget-library'
        Press-Custom '完成'
        $null=Wait-Custom { !(Find-Custom '完成' 'Button') -and (Find-Custom '新建待办' 'Button') } 'library closed'
        if((Need-Custom '工作台' 'Button').Current.ItemStatus -ne '已选择'){throw 'Opening widgets changed active page'}
    }
    Run-CustomTest '01a-widget-placements-coexist' {
        Press-Custom '桌面组件'
        $sticker=Need-Custom '番茄钟 桌面贴纸' 'CheckBox|Button'
        $floating=Need-Custom '番茄钟 悬浮置顶' 'CheckBox|Button'
        Use-Custom $sticker 'toggle'
        Use-Custom $floating 'toggle'
        function Find-WidgetWindows {
            @(Get-CustomRoots | Where-Object {$_.Current.Name -like 'Caja * 番茄钟 *'})
        }
        $null=Wait-Custom { @(Find-WidgetWindows).Count -eq 2 } 'two separate timer windows'
        $null=Need-Custom '当前阶段进度' 'ProgressBar'
        Use-Custom $sticker 'toggle'
        $null=Wait-Custom { $remaining=@(Find-WidgetWindows); $remaining.Count -eq 1 -and $remaining[0].Current.Name -like '*悬浮置顶' } 'independent floating timer'
        Use-Custom $floating 'toggle'
        $null=Wait-Custom { @(Find-WidgetWindows).Count -eq 0 } 'both timer windows hidden'
        Press-Custom '完成'
    }
    Run-CustomTest '01b-modal-picker-esc' {
        Press-Custom '桌面组件'
        $null=Need-Custom '完成' 'Button'
        $ink=Need-Custom '组件字色' 'ComboBox'
        $originalInk=(Get-CustomPattern $ink $valuePattern).Current.Value
        if ($originalInk -ne '自动字色'){throw "Unexpected default widget ink: $originalInk"}
        Use-Custom $ink 'expand'
        # The trigger keeps the selected value as its accessible name even
        # when collapsed. Only the flyout contains the unselected options.
        $option=Need-Custom '统一黑字' 'Button'
        Confirm-CustomFocus $option
        Save-Custom '01b-widget-ink-options'
        Escape-Custom {
            (Get-CustomPattern $ink $expand).Current.ExpandCollapseState -eq 'Collapsed' -and
            !(Find-Custom '统一黑字' 'Button') -and (Find-Custom '完成' 'Button')
        } 'nested flyout only'
        $ink=Need-Custom '组件字色' 'ComboBox'
        if((Get-CustomPattern $ink $valuePattern).Current.Value -ne $originalInk){throw 'Esc changed the picker value'}
        Use-Custom $ink 'expand'
        Press-Custom '统一黑字'
        $ink=Need-Custom '组件字色' 'ComboBox'
        if((Get-CustomPattern $ink $valuePattern).Current.Value -ne '统一黑字'){throw 'Widget ink not selected'}
        Press-Custom '完成'
    }
    Run-CustomTest '01bb-live-wallpaper-controls' {
        Press-Custom '桌面组件'
        Press-Custom '玻璃调校'
        $source=Need-Custom '贴纸背景来源' 'ComboBox'
        Use-Custom $source 'expand'
        Press-Custom '实时透底'
        $null=Need-Custom '底色浓度' 'Slider'
        if (Find-Custom '色散' 'Slider'){throw 'Static-only dispersion control is visible in live mode'}
        $source=Need-Custom '贴纸背景来源' 'ComboBox'
        Use-Custom $source 'expand'
        Press-Custom '自动识别'
        Press-Custom '完成'
    }
    Run-CustomTest '01c-create-assign-and-delete-category' {
        Use-Custom (Need-Custom -Role 'Button' -Id 'Navigation-categories')
        Press-Custom '新建分类'
        (Get-CustomPattern (Need-Custom '分类名称' 'Edit') $valuePattern).SetValue('待办分组测试')
        Press-Custom '保存'
        $null=Need-Custom '查看分类 待办分组测试' 'Button'
        Use-Custom (Need-Custom -Role 'Button' -Id 'Navigation-tasks')
        Press-Custom '新建待办'
        (Get-CustomPattern (Assert-NewTaskFocus) $valuePattern).SetValue('有分类的测试待办')
        $category=Need-Custom '待办分类' 'ComboBox'
        Use-Custom $category 'expand'
        $option=Wait-Custom { Find-Custom -Focused -Role 'Button' } 'keyboard focus on category option'
        if($option.Current.Name -ne '待办分组测试'){throw 'Wrong category option focused'}
        Use-Custom $option
        Press-Custom '添加'
        $null=Need-Custom '编辑 有分类的测试待办' 'Button'
        Use-Custom (Need-Custom -Role 'Button' -Id 'Navigation-categories')
        Press-Custom '重命名分类 待办分组测试'
        (Get-CustomPattern (Need-Custom '分类名称' 'Edit') $valuePattern).SetValue('改名后的分类')
        Press-Custom '保存'
        Press-Custom '查看分类 改名后的分类'
        $null=Need-Custom '编辑 有分类的测试待办' 'Button'
        Use-Custom (Need-Custom -Role 'Button' -Id 'Navigation-categories')
        Press-Custom '删除分类 改名后的分类'
        Press-Custom '删除'
        $null=Wait-Custom { !(Find-Custom '查看分类 改名后的分类' 'Button') } 'category removed'
        Use-Custom (Need-Custom -Role 'Button' -Id 'Navigation-tasks')
        $null=Need-Custom '编辑 有分类的测试待办' 'Button'
        # The smoke suite expects home as the starting place for its task dialog.
        Use-Custom (Need-Custom -Role 'Button' -Id 'Navigation-home')
    }
    Run-CustomTest '02-task-esc' {
        Press-Custom '新建待办'
        $title=Assert-NewTaskFocus
        $text=Get-CustomPattern $title $valuePattern
        $text.SetValue('Esc 回归检查')
        Save-Custom '02-task-dialog'
        Escape-Custom {!(Find-Custom '添加' 'Button') -and (Find-Custom '新建待办' 'Button')} 'new task'
        if(Find-Custom -Like 'Esc 回归检查'){throw 'Esc committed a draft task'}
        $focused=Find-Custom -Focused
        if($focused){Write-Host "After Esc: $($focused.Current.Name) $($focused.Current.ClassName)"}
    }
    Run-CustomTest '03-task-save' {
        Press-Custom '新建待办'
        $title=Assert-NewTaskFocus
        $text=Get-CustomPattern $title $valuePattern
        if($text.Current.Value){throw 'Dismissed task title leaked into a new editor'}
        $text.SetValue('整理设计评审记录')
        Press-Custom '添加'
        $null=Need-Custom -Like '整理设计评审记录'
    }
    Run-CustomTest '04-transfer-dropdown' {
        Nav-Custom '临时中转'
        $picker=Need-Custom '新内容保留时长'
        $where=$picker.Current.BoundingRectangle
        $before=Describe-Custom $picker
        Save-Custom '04-retention-before'
        Use-Custom $picker 'expand'
        $option=Need-Custom -Like '^6\s*小时$' -Role 'ListItem|MenuItem|Button|RadioButton'
        Save-Custom '04-retention-expanded'
        Use-Custom $option 'select'
        $chosen=Need-Custom '新内容保留时长' 'ComboBox'
        if((Get-CustomPattern $chosen $valuePattern).Current.Value -ne '6 小时'){throw 'Custom picker value not updated to 6 小时'}
        $after=Describe-Custom $chosen
        Save-Custom '04-retention-selected'
        $change=Compare-CustomArea '04-retention-before' '04-retention-selected' $where
        Write-Host "Duration $before -> $after; mean RGB change $change"
        if($after -notmatch '6\s*小时' -and $change -lt .35){throw 'Retention selection not reflected in the control'}
        Nav-Custom '工作台'
        Nav-Custom '临时中转'
        $return=Describe-Custom (Need-Custom '新内容保留时长')
        if($after -match '6\s*小时' -and $return -notmatch '6\s*小时'){throw 'Retention selection did not persist across navigation'}
    }
    Run-CustomTest '04b-schedule-dropdown-width' {
        Nav-Custom '专注计划'
        Press-Custom '安排时间'
        $picker=Need-Custom '安排模式' 'ComboBox'
        $field=$picker.Current.BoundingRectangle
        Use-Custom $picker 'expand'
        $option=(Need-Custom '全天分段' 'Button').Current.BoundingRectangle
        $inset=($field.Width-$option.Width)/2
        if ($inset -lt 0 -or $inset -gt 18) {
            throw "Schedule dropdown is not aligned with its field ($field vs $option)"
        }
        Save-Custom '04b-schedule-dropdown-expanded'
        Escape-Custom { !(Find-Custom '全天分段' 'Button') -and (Find-Custom '取消' 'Button') } 'schedule dropdown dismissed'
        Press-Custom '取消'
    }
    Run-CustomTest '04c-independent-focus-colors' {
        Nav-Custom '专注计划'
        function PlanColorValue {
            Get-CustomPattern (Need-Custom '十六进制颜色' 'Edit') $valuePattern
        }
        function Set-PlanColorHex([string]$Entry,[string]$Color) {
            Press-Custom $Entry
            (PlanColorValue).SetValue($Color)
            Press-Custom '保存'
        }
        Set-PlanColorHex '自由专注颜色' 'd88943'
        Set-PlanColorHex '休息颜色' '#28A88B'
        Press-Custom '休息颜色'
        if((PlanColorValue).Current.Value -cne '#28A88B'){throw 'Saved hex was not shown after reopening the picker'}
        (PlanColorValue).SetValue('#xyz')
        $null=Need-Custom '请输入 6 位十六进制颜色，例如 #2E929F。' 'Text'
        if(Find-Custom '保存' 'Button'){throw 'Invalid hex did not disable Save'}
        (PlanColorValue).SetValue('#1133AA')
        Press-Custom '取消'
        $free=Need-Custom '自由专注颜色' 'Button'
        $rest=Need-Custom '休息颜色' 'Button'
        if($free.Current.ItemStatus -cne '#D88943' -or $rest.Current.ItemStatus -cne '#28A88B'){
            throw 'Rest and free focus colors did not save independently or cancel preserved an edit'
        }
        Press-Custom '自由专注颜色'
        Press-Custom '自动配色'
        if((Need-Custom '自动配色' 'Button').Current.ItemStatus -ne '已选择'){throw 'Automatic color was not selected'}
        Press-Custom '保存'
        if((Need-Custom '自由专注颜色' 'Button').Current.ItemStatus -ne '鸢尾紫'){
            throw 'Automatic color did not restore the default for free focus'
        }
        $join='加入 '+[DateTime]::Today.ToString('M 月 d 日')+' 的计划'
        Press-Custom $join
        $null=Need-Custom '整理设计评审记录颜色' 'Button'
        Press-Custom $join
        $null=Need-Custom '有分类的测试待办颜色' 'Button'
        $null=Wait-Custom { !(Find-Custom -Like '^已加入.*专注计划$' -Role 'Text') } 'allocation notification dismissed'
        Press-Custom '整理设计评审记录颜色'
        (PlanColorValue).SetValue('#9270D9')
        $hue=Need-Custom -Role 'Slider' -Id 'ThirdDimensionSlider'
        $range=Get-CustomPattern $hue ([System.Windows.Automation.RangeValuePattern]::Pattern)
        $range.SetValue(268)
        $viaHue=Wait-Custom {
            $hex=(PlanColorValue).Current.Value
            if($hex -cmatch '^#[0-9A-F]{6}$' -and $hex -ne '#9270D9'){$hex}
        } 'hex value updated by the hue slider'
        Save-Custom '04c-focus-color-picker'
        Press-Custom '保存'
        Set-PlanColorHex '有分类的测试待办颜色' '#E66A76'
        Nav-Custom '工作台'
        Save-Custom '04c-focus-color-board'
        Nav-Custom '专注计划'
        foreach($entry in @{
            '整理设计评审记录颜色'=$viaHue
            '有分类的测试待办颜色'='#E66A76'
            '休息颜色'='#28A88B'
        }.GetEnumerator()){
            $chip=Need-Custom $entry.Key 'Button'
            if($chip.Current.ItemStatus -ne $entry.Value){throw "Color $($entry.Value) did not persist for $($entry.Key)"}
        }
        Save-Custom '04c-focus-colors'
    }
    Run-CustomTest '05-report-date' {
        Nav-Custom '周报记录'
        $picker=Need-Custom '选择报告所在日期'
        $where=$picker.Current.BoundingRectangle
        $before=Describe-Custom $picker
        Save-Custom '05-date-before'
        Use-Custom $picker 'expand'
        $day=if([DateTime]::Today.Day -eq 12){17}else{12}
        $date=[DateTime]::Today.AddDays($day-[DateTime]::Today.Day)
        $iso=$date.ToString('yyyy-MM-dd')
        $label=$date.ToString('yyyy年M月d日')
        $pattern="^(?:$day|$day"+'日|'+$iso+'|'+$label+'(?:\s+.*)?|'+$date.ToString('M月d日')+'|'+[regex]::Escape($date.ToString('yyyy.MM.dd'))+')$'
        $pick=Need-Custom -Like $pattern -Role 'Button|ListItem|DataItem|Calendar|Custom|RadioButton'
        Save-Custom '05-date-expanded'
        Use-Custom $pick 'select'
        $current=Need-Custom '选择报告所在日期' 'ComboBox'
        $selectedDate=(Get-CustomPattern $current $valuePattern).Current.Value
        if($selectedDate -notin @($label,$iso)){throw "Calendar value '$selectedDate' differs from '$iso'"}
        $after=Describe-Custom $current
        Save-Custom '05-date-selected'
        $change=Compare-CustomArea '05-date-before' '05-date-selected' $where
        Write-Host "Date $before -> $after; mean RGB change $change"
        if($before -eq $after -and $change -lt .35){throw 'Selected day did not update the date control'}
        Press-Custom '今天'
        $current=Need-Custom '选择报告所在日期' 'ComboBox'
        $todayValue=(Get-CustomPattern $current $valuePattern).Current.Value
        if($todayValue -notin @([DateTime]::Today.ToString('yyyy-MM-dd'),[DateTime]::Today.ToString('yyyy年M月d日'))){throw "Today button did not restore date ($todayValue)"}
    }
    Run-CustomTest '06-theme' {
        Nav-Custom '设置'
        if ((Find-Custom '应用图标' 'Button') -or (Find-Custom '更换图标' 'Button')) { throw 'Unexpected icon switcher' }
        $null=Need-Custom '管理组件库' 'Button'
        $theme=Wait-Custom {Read-ThemeSwitch} 'theme toggle'
        Save-Custom '06-settings-light';$light=$script:brightness
        Use-Custom $theme 'toggle'
        $null=Wait-Custom {
            Save-Custom '06-settings-dark'
            $light-$script:brightness -ge 50
        } 'dark theme rendered'
        $dark=$script:brightness
        Press-Custom '管理组件库'
        $null=Need-Custom '完成' 'Button'
        Save-Custom '06-widget-library-dark'
        if([CajaCustomHost]::Focus($handle,$test.Id) -eq [IntPtr]::Zero){
            $done=Need-Custom '完成' 'Button'
            Check-CustomTarget $done
            Write-Host 'Test window lost focus; requesting UIA focus on the isolated modal button.'
            $done.SetFocus()
            Start-Sleep -Milliseconds 220
        }
        Escape-Custom { !(Find-Custom '完成' 'Button') -and (Find-Custom '管理组件库' 'Button') } 'dark widget library'
        Use-Custom (Wait-Custom {Read-ThemeSwitch} 'theme toggle') 'toggle'
        $null=Wait-Custom {
            Save-Custom '06-theme-restored'
            [Math]::Abs($script:brightness-$light) -le 16
        } 'restored light theme rendered'
        Write-Host "Settings mean luminance: light $light, dark $dark, restored $script:brightness"
    }
    if($errorsFound.Count){throw ("UI checks failed: "+($errorsFound -join ' / '))}
    Write-Host "PASS all $($results.Count) custom UI checks. Artifacts: $run"
} finally {
    if($test -and !$test.HasExited -and (Test-Path -LiteralPath (Join-Path $profileDir 'caja.db'))){
        $test.Refresh()
        if($test.MainWindowHandle -ne [IntPtr]::Zero -and $test.Path -eq $binary){
            [void][CajaCustomHost]::Thread($test.MainWindowHandle,$test.Id)
            $null=$test.CloseMainWindow()
            if(!$test.WaitForExit(4500)){ Write-Warning "Isolated process $($test.Id) is still open" }
        }
    }
    if($test -and $test.HasExited -and $test.ExitCode -ne 0){throw "Test process exited $($test.ExitCode)"}
}

