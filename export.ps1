[CmdletBinding()]
param(
    [Alias('OutputDir', 'Output')]
    [string]$Destination = (Join-Path $PSScriptRoot '..\artifacts\Caja-offline-source')
)

# This manifest is intentionally per-file. Never mirror the private repository.
$ErrorActionPreference = 'Stop'
$manifest = @(
    '.gitignore', 'README.md', 'LICENSE.md', 'THIRD-PARTY.md',
    'docs/guide.md', 'docs/workbench.png',
    'docs/previews/widgets.png', 'docs/previews/widgets-light.png', 'docs/previews/widgets-dark.png',
    'docs/previews/tasks.png', 'docs/previews/focus.png', 'docs/previews/schedule.png',
    'docs/previews/widget-library.png', 'docs/previews/daily.png', 'docs/previews/weekly.png',
    'docs/previews/favorites.png', 'docs/previews/transfer.png', 'docs/previews/activity.png', 'docs/previews/focus-dark.png', 'docs/previews/workbench-dark.png',
    'Directory.Build.props', 'build.ps1', 'export.ps1',
    'core/.gitignore', 'core/README.md', 'core/Cargo.toml', 'core/Cargo.lock',
    'core/build-windows.ps1', 'core/include/caja_core.h',
    'core/src/json.rs', 'core/src/lib.rs', 'core/src/schedule.rs',
    'core/tests/schedule.rs', 'core/tests/verify-windows.ps1',
    'src/Caja.Local.csproj', 'src/packages.lock.json', 'src/Focus.cs',
    'src/DailyRecord.cs', 'src/TaskCategories.cs', 'src/ReportPeriods.cs',
    'src/Agenda.cs', 'src/Countdown.cs', 'src/Library.cs', 'src/ModelClient.cs', 'src/Workspace.cs',
    'tests/Smoke-Windows.ps1', 'tests/Navigation-Windows.ps1', 'tests/Caja.Tests.csproj', 'tests/packages.lock.json', 'tests/Program.cs',
    'platforms/windows/Caja.csproj', 'platforms/windows/packages.lock.json',
    'platforms/windows/app.manifest', 'platforms/windows/App.xaml', 'platforms/windows/Program.cs',
    'platforms/windows/AppServices.cs', 'platforms/windows/UI.cs',
    'platforms/windows/MainWindow.cs', 'platforms/windows/Tray.cs', 'platforms/windows/ProfileFolder.cs',
    'platforms/windows/WindowCorners.cs', 'platforms/windows/IconKit.cs',
    'platforms/windows/Kit/CardSurface.cs', 'platforms/windows/Kit/ControlGlass.cs',
    'platforms/windows/Kit/FocusDial.cs', 'platforms/windows/Kit/GlassThumb.cs',
    'platforms/windows/Kit/GlassLens.cs', 'platforms/windows/Kit/GlassPressSurface.cs',
    'platforms/windows/Kit/LocalGlassWarp.cs', 'platforms/windows/Kit/TimelineGlass.cs',
    'platforms/windows/Kit/HexColorEditor.cs',
    'platforms/windows/Kit/CajaDialog.cs', 'platforms/windows/Kit/ChoiceKit.cs',
    'platforms/windows/Kit/DateKit.cs', 'platforms/windows/Kit/EditKit.cs',
    'platforms/windows/Kit/PictureSheet.cs', 'platforms/windows/Kit/WidgetMenu.cs',
    'platforms/windows/Kit/WorkspacePalette.cs', 'platforms/windows/Kit/WindowFrame.cs', 'platforms/windows/Kit/WindowShadow.cs', 'tests/Controls-Windows.ps1', 'tests/Corners-Windows.ps1',
    'platforms/windows/Assets/Navigation/home.svg',
    'platforms/windows/Assets/Navigation/calendar.svg', 'platforms/windows/Assets/Navigation/countdowns.svg', 'platforms/windows/Assets/Navigation/focus.svg',
    'platforms/windows/Assets/Navigation/star.svg',
    'platforms/windows/Assets/Navigation/tasks.svg',
    'platforms/windows/Assets/Navigation/favorites.svg',
    'platforms/windows/Assets/Navigation/reports.svg',
    'platforms/windows/Assets/Navigation/transfer.svg',
    'platforms/windows/Assets/Navigation/widgets.svg',
    'platforms/windows/Assets/Navigation/settings.svg', 'platforms/windows/Assets/Navigation/folder.svg',
    'platforms/windows/Assets/Symbols/plus.svg',
    'platforms/windows/Assets/Symbols/close.svg',
    'platforms/windows/Assets/Symbols/check.svg',
    'platforms/windows/Assets/Symbols/star.svg',
    'platforms/windows/Assets/Symbols/clock.svg',
    'platforms/windows/Assets/Symbols/up.svg',
    'platforms/windows/Assets/Symbols/down.svg',
    'platforms/windows/Assets/Symbols/left.svg',
    'platforms/windows/Assets/Symbols/right.svg',
    'platforms/windows/Assets/Symbols/expand.svg',
    'platforms/windows/Assets/Symbols/play.svg',
    'platforms/windows/Assets/Symbols/pause.svg',
    'platforms/windows/Assets/Symbols/stop.svg',
    'platforms/windows/Assets/Symbols/skip.svg',
    'platforms/windows/Assets/Symbols/tune.svg',
    'platforms/windows/Assets/Symbols/copy.svg',
    'platforms/windows/Assets/Symbols/pencil.svg',
    'platforms/windows/Assets/Symbols/trash.svg',
    'platforms/windows/Assets/Symbols/folder.svg',
    'platforms/windows/Assets/Symbols/download.svg',
    'platforms/windows/Assets/Symbols/spark.svg',
    'platforms/windows/Assets/Symbols/image.svg',
    'platforms/windows/Assets/Symbols/clipboard.svg',
    'platforms/windows/Assets/Symbols/search.svg',
    'platforms/windows/Assets/Symbols/laptop.svg',
    'platforms/windows/Assets/Symbols/list.svg',
    'platforms/windows/Assets/Marks/Caja.ico', 'platforms/windows/Assets/Marks/Caja.png',
    'platforms/windows/Assets/Details/transfer.png',
    'platforms/windows/Assets/Details/reports.png',
    'platforms/windows/Assets/Details/favorites.png',
    'platforms/windows/Assets/Details/important.png',
    'platforms/windows/Assets/Details/done.png',
    'platforms/windows/Assets/Details/pending.png',
    'platforms/windows/Views/Board.cs', 'platforms/windows/Views/Tasks.cs', 'platforms/windows/Views/Categories.cs',
    'platforms/windows/Views/Calendar.cs', 'platforms/windows/Views/Countdowns.cs', 'platforms/windows/Views/Plans.cs', 'platforms/windows/Views/PlanColors.cs', 'platforms/windows/Views/Settings.cs',
    'platforms/windows/Views/LibraryViews.cs', 'platforms/windows/Views/LibraryTransfer.cs',
    'platforms/windows/Views/LibraryReports.cs',
    'platforms/windows/Kit/TileDesktop.cs', 'platforms/windows/Kit/TileWallpaper.cs',
    'platforms/windows/Kit/WidgetKit.cs', 'platforms/windows/Kit/WidgetWindow.cs',
    'platforms/windows/Kit/WidgetFace.cs'
)

function Assert-CajaLocalPath([string]$Path) {
    if ($Path -notmatch '^[a-zA-Z]:\\' -or
        [IO.DriveInfo]::new($Path.Substring(0, 3)).DriveType -eq [IO.DriveType]::Network) {
        throw 'The source export requires local file-system paths.'
    }
    for ($parent = [IO.DirectoryInfo]::new($Path); $parent; $parent = $parent.Parent) {
        if ($parent.Exists -and ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Refusing to traverse a reparse point: $($parent.FullName)"
        }
    }
}

$dest = [IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination))
Assert-CajaLocalPath $PSScriptRoot
Assert-CajaLocalPath $dest
if ($dest.StartsWith($PSScriptRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $dest)) {
    throw 'Select a new destination outside the offline source directory. Existing paths are never overwritten.'
}

# Validate everything before creating the output. Only the verified bytes below can be written.
$utf8 = [Text.UTF8Encoding]::new($false, $true)
$checked = @{}
foreach ($relative in $manifest) {
    if ($relative -match '^[\\/]|:|(^|/)(\.{1,2}|\.git|bin|obj|artifacts|target)(/|$)|\.(dll|exe|pfx|pem|key|p12|db|sqlite|zip)$') {
        throw "Invalid export entry: $relative"
    }
    $source = Join-Path $PSScriptRoot $relative
    Assert-CajaLocalPath ([IO.Path]::GetDirectoryName($source))
    $file = Get-Item -LiteralPath $source -Force
    if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $file.LinkType) {
        throw "Expected a regular file: $relative"
    }
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    if ($relative -notmatch '\.(png|ico)$') {
        $text = $utf8.GetString($bytes)
        if ($text -match '(?i)(?:[a-z]:[\\/](?:users|documents and settings)[\\/]|(?:\.\.[\\/])+(?:private|online|commercial|server|backend|proprietary)[\\/]|[\\/]Caja[\\/](?:private|online|commercial|server|backend|proprietary)[\\/])') {
            throw "Private path in $relative"
        }
        if ($text -match '(?i)-----BEGIN [A-Z ]*PRIVATE KEY-----|(?:sk-|gh[pousr]_|github_pat_)[a-z0-9_-]{18,}|(?:password|secret|apikey|api_key|token)\s*["'']?\s*[:=]\s*["''][^"'']{8,}["'']') {
            throw "Possible credential in $relative"
        }
        if ($relative -match '\.(csproj|props)$') {
            foreach ($reference in [regex]::Matches($text, '(?i)<ProjectReference\s+Include="([^"]+)"')) {
                $ref = [IO.Path]::GetFullPath((Join-Path $file.DirectoryName $reference.Groups[1].Value))
                if (-not $ref.StartsWith($PSScriptRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or
                    $manifest -notcontains $ref.Substring($PSScriptRoot.Length + 1).Replace('\', '/')) {
                    throw "External or unlisted project reference in $relative"
                }
            }
        }
    }
    $checked.Add($relative, $bytes)
}

$null = New-Item -ItemType Directory -Path $dest -ErrorAction Stop
foreach ($relative in $manifest) {
    $target = Join-Path $dest $relative
    $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
    $stream = [IO.File]::Open($target, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
    try { $stream.Write($checked[$relative], 0, $checked[$relative].Length) }
    finally { $stream.Dispose() }
}
Write-Host "Exported $($checked.Count) offline source files to $dest"
