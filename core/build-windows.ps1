[CmdletBinding()]
param([switch]$Offline)

$ErrorActionPreference = 'Stop'
$oldPath = $env:Path
$oldHome = $env:CARGO_HOME
$oldEncoded = $env:CARGO_ENCODED_RUSTFLAGS
Push-Location -LiteralPath $PSScriptRoot
try {
    $null = Get-Command cargo.exe,rustc.exe -CommandType Application -ErrorAction Stop
    $hostTriple = rustc.exe -vV | Where-Object { $_ -match '^host: x86_64-pc-windows-(gnu|msvc)$' }
    if ($LASTEXITCODE -ne 0 -or -not $hostTriple) { throw 'Expected a Windows x64 Rust host.' }
    $target = $hostTriple.Substring(6)
    # Panic metadata in dependencies must not expose absolute workstation paths.
    $cache = if ($env:CARGO_HOME) { $env:CARGO_HOME } else { Join-Path $HOME '.cargo' }
    $flags = @()
    if ($oldEncoded) { $flags += $oldEncoded }
    elseif ($env:RUSTFLAGS) { $flags += $env:RUSTFLAGS.Trim() -split '\s+' }
    $flags += @("--remap-path-prefix=$HOME=/builder", "--remap-path-prefix=$PSScriptRoot=/caja/core", "--remap-path-prefix=$cache=/cargo")
    $env:CARGO_ENCODED_RUSTFLAGS = $flags -join [char]31
    $options = @('--locked', '--target', $target, '--target-dir', 'target')
    if ($Offline) { $options += '--offline' }
    cargo.exe test @options
    if ($LASTEXITCODE -ne 0) { throw 'Rust tests failed.' }
    cargo.exe build --release @options
    if ($LASTEXITCODE -ne 0) { throw 'Rust build failed.' }
    $source = Join-Path $PSScriptRoot "target\$target\release\caja_core.dll"
    $dest = Join-Path $PSScriptRoot 'artifacts\win-x64'
    $null = New-Item -ItemType Directory -Force -Path $dest
    $dll = Join-Path $dest 'caja_core.dll'
    if (-not (Test-Path -LiteralPath $dll) -or
        (Get-FileHash -LiteralPath $source).Hash -ne (Get-FileHash -LiteralPath $dll).Hash) {
        Copy-Item -LiteralPath $source -Destination $dll -Force
    }
    # Load the DLL in a separate shell so the calling process holds no file lock.
    $shell = if ($PSVersionTable.PSEdition -eq 'Core') { 'pwsh.exe' } else { 'powershell.exe' }
    & (Join-Path $PSHOME $shell) -NoProfile -NonInteractive -File "$PSScriptRoot\tests\verify-windows.ps1"
    if ($LASTEXITCODE -ne 0) { throw 'ABI check failed.' }
    Write-Host "Built $dll"
}
finally {
    Pop-Location
    $env:Path = $oldPath
    $env:CARGO_HOME = $oldHome
    $env:CARGO_ENCODED_RUSTFLAGS = $oldEncoded
}
