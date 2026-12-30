# Local Windows x64 builds. Release CI packages its own artifacts.
[CmdletBinding()]
param(
    [switch]$Offline,
    # Retry a failed junction switch without rebuilding a verified local package.
    [ValidatePattern('^[A-Za-z0-9_.-]+-[0-9]{8}-[0-9]{6}-[a-f0-9]{8}$')]
    [string]$ActivateRelease
)
$ErrorActionPreference = 'Stop'
$root = (Get-Item -LiteralPath $PSScriptRoot).Parent.FullName
$dist = Join-Path $root 'dist'
$releases = Join-Path $dist 'releases'
$current = Join-Path $dist 'current'
foreach ($dir in @($dist, $releases)) {
    [void][IO.Directory]::CreateDirectory($dir)
    if ((Get-Item -Force -LiteralPath $dir).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Expected an ordinary directory at $dir"
    }
}
$lock = [IO.File]::Open((Join-Path $dist '.publish.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
try {
    $branch = git -C $root branch --show-current
    if ($LASTEXITCODE -ne 0 -or !$branch) { throw 'Choose a branch before publishing.' }
    $slug = $branch -replace '[^A-Za-z0-9_.-]', '-'
    $stamp = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0,8)
    $out = Join-Path $releases "$slug-$stamp"
    $previous = Join-Path $dist "previous-$stamp"
    $next = Join-Path $dist "next-$stamp"
    $old = Get-Item -Force -LiteralPath $current -ErrorAction SilentlyContinue
    $oldTarget = [string]$old.Target
    if ($old -and ($old.LinkType -ne 'Junction' -or
        [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath([string]$old.Target)) -ne $releases)) {
        throw "Refusing to replace an unmanaged path at $current"
    }
    if ($ActivateRelease) {
        if (!$ActivateRelease.StartsWith("$slug-")) { throw 'Choose a release from the current branch.' }
        $out = Join-Path $releases $ActivateRelease
        $package = Get-Item -Force -LiteralPath $out -ErrorAction Stop
        if (!$package.PSIsContainer -or ($package.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Expected a release directory at $out"
        }
        if ($oldTarget -eq $out) { Write-Output "Already active: $out"; return }
    } else {
        if (Test-Path -LiteralPath $out) { throw "Build already exists at $out" }
        $cargoOptions = @()
        $dotnetOptions = @()
        if ($Offline) { $cargoOptions += '--offline'; $dotnetOptions += '--no-restore' }
        Push-Location -LiteralPath (Join-Path $root 'core')
        try {
            cargo build --release --locked --lib --bin openboard @cargoOptions
            if ($LASTEXITCODE) { throw 'Rust build failed.' }
        } finally { Pop-Location }
        Push-Location -LiteralPath $PSScriptRoot
        try {
            dotnet publish src/OpenBoard.App -c Release -r win-x64 -p:Platform=x64 -o $out @dotnetOptions
            if ($LASTEXITCODE) { throw 'Windows publish failed.' }
        } finally { Pop-Location }
    }
    foreach ($name in @('OpenBoard.exe','OpenBoard.dll','OpenBoard.Core.dll','resources.pri','openboard_core.dll','bin\openboard.exe')) {
        if ((Get-Item -LiteralPath (Join-Path $out $name)).Length -eq 0) { throw "Empty file $name" }
    }
    foreach ($name in @('openboard_core.dll','openboard.exe')) {
        $copy = if ($name -eq 'openboard.exe') { "bin\$name" } else { $name }
        if ((Get-FileHash -LiteralPath (Join-Path $out $copy)).Hash -ne
            (Get-FileHash -LiteralPath (Join-Path $root "core\target\release\$name")).Hash) { throw "Stale $name" }
    }
    if ((git -C $root branch --show-current) -ne $branch) { throw 'Branch changed during publish.' }
    # Rename junctions only. Never move, overwrite or delete a published package.
    New-Item -ItemType Junction -Path $next -Target $out | Out-Null
    if ($old) { Rename-Item -LiteralPath $current -NewName (Split-Path $previous -Leaf) }
    try {
        Rename-Item -LiteralPath $next -NewName 'current'
    } catch {
        if ($old) { Rename-Item -LiteralPath $previous -NewName 'current' }
        throw
    }
    if ($old) {
        $retired = Get-Item -LiteralPath $previous -Force
        if ($retired.LinkType -eq 'Junction' -and [string]$retired.Target -eq $oldTarget) {
            [IO.Directory]::Delete($previous, $false)
        }
    }
    Write-Output "Published $out"
    Write-Output "Launch $current\OpenBoard.exe"
} finally { $lock.Dispose() }
