[CmdletBinding()]
param(
    [switch]$Offline,
    [switch]$SkipRust,
    [Alias('Output', 'Destination')]
    [string]$OutputDir = (Join-Path $PSScriptRoot '..\artifacts\windows-x64')
)

$ErrorActionPreference = 'Stop'
$outputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDir)
$saved = @{}
foreach ($name in @('PATH','DOTNET_ROOT','NUGET_PACKAGES','DOTNET_CLI_TELEMETRY_OPTOUT','DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE')) {
    $saved[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
}

function Invoke-CajaDotNet {
    & $dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) failed with exit code $LASTEXITCODE." }
}

function Copy-CajaNotices([string]$Destination) {
    $assets = Get-Content -LiteralPath "$PSScriptRoot\platforms\windows\obj\project.assets.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $packages = @($assets.libraries.PSObject.Properties | Where-Object { $_.Value.type -eq 'package' } |
        ForEach-Object { $_.Value.path })
    foreach ($dependency in $assets.project.frameworks.PSObject.Properties.Value.downloadDependencies) {
        if ($dependency.version -match '^\[([^,\]]+)') {
            $packages += "$($dependency.name)/$($Matches[1])"
        }
    }
    foreach ($package in ($packages | Sort-Object -Unique)) {
        if ($package -notmatch '^[a-z0-9._-]+/[0-9][a-z0-9._+-]*$' -or $package.StartsWith('.')) {
            throw "Unexpected NuGet path: $package"
        }
        foreach ($cache in $assets.packageFolders.PSObject.Properties.Name) {
            $source = Join-Path $cache $package
            if (-not (Test-Path -LiteralPath $source -PathType Container)) { continue }
            foreach ($file in (Get-ChildItem -File -LiteralPath $source)) {
                if ($file.Name -notmatch '^(sdk_license|license|third[-_]?party[-_]?notices?|notices?)(\.txt)?$') { continue }
                $folder = Join-Path $Destination ('ThirdParty\' + $package.Replace('/', '-'))
                $null = [IO.Directory]::CreateDirectory($folder)
                Copy-Item -LiteralPath $file.FullName -Destination $folder -Force
            }
            break
        }
    }
    foreach ($file in @('THIRD-PARTY.md', 'LICENSE.md', 'README.md')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $Destination -Force
    }
    $docs = Join-Path $Destination 'docs'
    $null = [IO.Directory]::CreateDirectory($docs)
    foreach ($file in @('guide.md', 'workbench.png')) {
        Copy-Item -LiteralPath (Join-Path "$PSScriptRoot/docs" $file) -Destination $docs -Force
    }
    $previews = Join-Path $docs 'previews'
    $null = [IO.Directory]::CreateDirectory($previews)
    foreach ($name in @('widgets', 'widgets-light', 'widgets-dark', 'tasks', 'focus', 'schedule',
                        'widget-library', 'daily', 'weekly', 'favorites', 'transfer', 'activity', 'focus-dark', 'workbench-dark')) {
        Copy-Item -LiteralPath "$PSScriptRoot/docs/previews/$name.png" -Destination $previews -Force
    }
}

Push-Location -LiteralPath $PSScriptRoot
try {
    if (-not $SkipRust) {
        & "$PSScriptRoot\core\build-windows.ps1" -Offline:$Offline
    }
    if (-not (Test-Path -LiteralPath 'core\artifacts\win-x64\caja_core.dll' -PathType Leaf)) {
        throw 'Missing caja_core.dll. Run build.ps1 without -SkipRust first.'
    }

    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
    $dotnet = Get-Command dotnet.exe -CommandType Application -ErrorAction Stop |
        Select-Object -First 1 -ExpandProperty Source
    $version = Invoke-CajaDotNet --version
    if ($version -notmatch '^10\.0\.') { throw "A .NET 10 SDK is required, got $version." }
    $restore = @('--locked-mode')
    if ($Offline) {
        $packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget\packages' }
        if (-not (Test-Path -LiteralPath $packages -PathType Container)) {
            throw 'Local NuGet cache missing. Build once without -Offline.'
        }
        $restore += @('--source', $packages, '-p:NuGetAudit=false')
    }

    $tests = 'tests\Caja.Tests.csproj'
    $app = 'platforms\windows\Caja.csproj'
    Invoke-CajaDotNet restore $tests @restore
    Invoke-CajaDotNet run --project $tests -c Release --no-restore
    Invoke-CajaDotNet restore $app @restore
    Invoke-CajaDotNet publish $app -c Release --no-restore -o $outputPath
    foreach ($file in @('Caja.exe', 'Caja.pri', 'App.xbf', 'Assets/Marks/Caja.ico', 'Assets/Marks/Caja.png',
        'Assets/Details/transfer.png', 'Assets/Details/reports.png', 'Assets/Details/favorites.png', 'Assets/Details/important.png', 'Assets/Details/done.png', 'Assets/Details/pending.png',
        'caja_core.dll', 'e_sqlite3.dll')) {
        if (-not (Test-Path -LiteralPath (Join-Path $outputPath $file) -PathType Leaf)) {
            throw "Publish did not produce $file."
        }
    }
    Copy-CajaNotices -Destination $outputPath
    Write-Host "Published Caja to $outputPath"
}
finally {
    Pop-Location
    foreach ($name in $saved.Keys) {
        [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process')
    }
}
