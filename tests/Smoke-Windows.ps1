[CmdletBinding()]
param([Parameter(Mandatory)] [string]$Exe)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$path = (Resolve-Path -LiteralPath $Exe).Path
$folder = Join-Path ([IO.Path]::GetTempPath()) ('Caja-Smoke-' + [Guid]::NewGuid().ToString('N'))
$null = [IO.Directory]::CreateDirectory($folder)
$oldProfile = $env:CAJA_TEST_PROFILE
try {
    $env:CAJA_TEST_PROFILE = $folder
    $app = Start-Process -FilePath $path -WorkingDirectory (Split-Path -Parent $path) -PassThru -WindowStyle Hidden
}
finally { $env:CAJA_TEST_PROFILE = $oldProfile }

function Wait-CajaTestElement([scriptblock]$query, [string]$label) {
    $deadline = [DateTime]::UtcNow.AddSeconds(12)
    do {
        if ($app.HasExited) { throw "Exited unexpectedly while waiting for $label. See $folder" }
        try {
            $result = & $query
            if ($result) { return $result }
        }
        catch [System.Windows.Automation.ElementNotAvailableException] {}
        Start-Sleep -Milliseconds 100
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Timeout waiting for $label"
}

function Invoke-CajaTestButton([string]$name) {
    $button = Wait-CajaTestElement {
        $condition = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty,$name)
        foreach ($control in $root.FindAll([System.Windows.Automation.TreeScope]::Descendants,$condition)) {
            if ($control.Current.ProcessId -eq $app.Id -and $control.Current.IsEnabled -and
                $control.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button) { return $control }
        }
    } $name
    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 350
}

try {
    $root = Wait-CajaTestElement {
        $app.Refresh()
        if ($app.MainWindowHandle -ne 0 -and (Test-Path -LiteralPath (Join-Path $folder 'caja.db'))) {
            [System.Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
        }
    } 'isolated window'
    Invoke-CajaTestButton '新建待办'
    Invoke-CajaTestButton '取消'
    Invoke-CajaTestButton '专注计划'
    Invoke-CajaTestButton '安排时间'
    Invoke-CajaTestButton '保存'
    Invoke-CajaTestButton '文本收藏'
    Invoke-CajaTestButton '新建收藏'
    Invoke-CajaTestButton '取消'
    Invoke-CajaTestButton '周报记录'
    Invoke-CajaTestButton '临时中转'
    Invoke-CajaTestButton '设置'
    Invoke-CajaTestButton '立即备份'
    Invoke-CajaTestButton '还原'
    Invoke-CajaTestButton '备份并还原'
    if (@(Get-ChildItem (Join-Path $folder 'Backups') -Filter '*.db').Count -lt 2) { throw 'Safety backup missing' }
    Invoke-CajaTestButton '工作台'
    Write-Host 'PASS  Windows dialogs, navigation and backup workflow'
}
finally {
    if (!$app.HasExited) {
        $null = $app.CloseMainWindow()
        $null = $app.WaitForExit(5000)
    }
    Write-Host "Isolated data folder: $folder"
}
