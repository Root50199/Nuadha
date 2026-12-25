param([Parameter(Mandatory)][string]$InstallDir)
# Only remove individual runtime files after the new installation succeeds.
$ErrorActionPreference = 'Stop'
function PlainDirectory($path) {
    $dir = Get-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
    return $dir -and $dir.PSIsContainer -and !($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)
}
function Clear-NuadhaRuntime($root, $manifest, $cache) {
    if (!(PlainDirectory $root) -or !(Test-Path -LiteralPath $manifest -PathType Leaf)) { return }
    $deps = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
    $libraries = $deps.targets.($deps.runtimeTarget.name).PSObject.Properties
    if (!($libraries.Name -match '^Nuadha/1\.0\.[0-4]$')) { return }
    $packs = $libraries | Where-Object Name -Match '^runtimepack\.Microsoft\.(NETCore|WindowsDesktop|AspNetCore)\.App\.Runtime\.win-x64/'
    if (!$packs) { return }
    foreach ($pack in $packs) {
        foreach ($type in 'native','runtime','resources') {
            foreach ($file in $pack.Value.$type.PSObject.Properties.Name) {
                if ($file -notmatch '^([a-z]{2}(-[a-z]{2,4})?/)?[a-z0-9_.-]+\.dll$' -or $file -match '^(Nuadha|Sentry)\.') { continue }
                $path = Join-Path $root $file
                if (PlainDirectory (Split-Path $path)) { [IO.File]::Delete($path) }
            }
        }
    }
    if ($cache) {
        foreach ($file in 'Nuadha.dll','Nuadha.runtimeconfig.json','Update-GameData.ps1','Update-GameDump.ps1','Nuadha.deps.json') {
            [IO.File]::Delete((Join-Path $root $file))
        }
        foreach ($dir in Get-ChildItem -LiteralPath $root -Directory) {
            if ($dir.Name -match '^[a-z]{2}(-[a-z]{2,4})?$' -and (PlainDirectory $dir.FullName)) {
                try { [IO.Directory]::Delete($dir.FullName, $false) } catch {}
            }
        }
        [IO.Directory]::Delete($root, $false)
    }
}
try { Clear-NuadhaRuntime $InstallDir (Join-Path $PSScriptRoot 'previous.json') $false } catch { Write-Warning $_ }
$base = Join-Path $env:TEMP '.net'
if (!(PlainDirectory $base)) { return }
$folder = Join-Path $base 'Nuadha'
if (!(PlainDirectory $folder)) { return }
foreach ($dir in Get-ChildItem -LiteralPath $folder -Directory) {
    if ($dir.Name -notmatch '^[a-z0-9_-]{12}$') { continue }
    try { Clear-NuadhaRuntime $dir.FullName (Join-Path $dir.FullName 'Nuadha.deps.json') $true } catch { Write-Warning $_ }
}
