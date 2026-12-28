# Run from the project root. Preview by default, then repeat with -Apply.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z][A-Za-z0-9]{0,4}$')][string]$Key,
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$Name,
    [string]$Folder = (Get-Location).Path,
    [switch]$Apply
)
$ErrorActionPreference = 'Stop'
$exe = Join-Path (Split-Path $PSScriptRoot -Parent) 'dist\current\bin\openboard.exe'
$item = Get-Item -LiteralPath $Folder
if (!$item.PSIsContainer -or !$item.Parent -or $item.FullName.StartsWith('\\')) {
    throw 'Choose an existing local project folder below the drive root.'
}
for ($parent = $item; $parent; $parent = $parent.Parent) {
    if ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw 'Use the real project folder, avoiding junctions and symlinks.'
    }
}
$path = $item.FullName.TrimEnd('\')
$Name = $Name.Trim()
$Key = $Key.ToUpperInvariant()
if (!$Name -or $Name.StartsWith('-')) { throw 'Choose a project name.' }
$projects = @(& $exe projects | ConvertFrom-Json)
if ($LASTEXITCODE) { throw 'Could not read the board.' }
$found = @($projects | Where-Object { $_.key -eq $Key -or $_.name -eq $Name -or $_.repository -eq $path })
if ($found.Count -gt 1 -or ($found.Count -eq 1 -and
    ($found[0].key -ne $Key -or $found[0].name -ne $Name -or ($found[0].repository -and $found[0].repository -ne $path)))) {
    $found | Select-Object key,name,repository | Format-Table | Out-Host
    throw 'Conflicting project match. Check the name, key and folder in OpenBoard.'
}
$action = if (!$found.Count) { 'Create and link' } elseif (!$found[0].repository) { 'Link' } else { 'Refresh' }
if (!$Apply) {
    [pscustomobject]@{ Action=$action; Key=$Key; Name=$Name; Folder=$path; Clients='Codex and Claude Code' }
    return
}
if (!$found.Count) {
    $created = & $exe project-add $Name --key $Key | ConvertFrom-Json
    if ($LASTEXITCODE -or $created.key -ne $Key) { throw 'Could not create the requested project.' }
}
$result = & $exe folder $Key $path --agents both | ConvertFrom-Json
if ($LASTEXITCODE -or !$result.codex -or !$result.claude) {
    throw "Project $Key exists. Resolve the folder setup error and repeat with the same key."
}
[pscustomobject]@{ Key=$Key; Name=$Name; Folder=$result.path; Codex=$result.codex; Claude=$result.claude }
