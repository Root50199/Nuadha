[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Patcher,
    [string] $DumpLocation = (Join-Path $PSScriptRoot 'GameDump'),
    [string] $GameRoot
)
$ErrorActionPreference = 'Stop'
# Catalog tables, localized XML strings, and item, skill, status and UI sprite assets.
# Match archive paths with either separator. Keep the version file at either supported level.
$assetFilter = '(?i)^(?:data[\\/](?:db[\\/]|local[\\/]xml[\\/]|gfx[\\/](?:image|image2|gui)[\\/]|data\.vf$)|data\.vf$)'
if (!$GameRoot) {
    # Match Findias's default appdata candidates and their order.
    $drive = $env:SystemDrive
    if (!$drive) { $drive = 'C:' }
    $x86 = [Environment]::GetEnvironmentVariable('ProgramFiles(x86)')
    if (!$x86) { $x86 = $env:ProgramFiles }
    if (!$x86) { $x86 = "$drive\Program Files (x86)" }
    $candidates = @("$drive\Nexon\Library\mabinogi\appdata",
        (Join-Path $x86 'Steam\steamapps\common\Mabinogi\appdata'))
    $GameRoot = $candidates | Where-Object {
        Test-Path -LiteralPath (Join-Path $_ 'package') -PathType Container
    } | Select-Object -First 1
}
if (!$GameRoot) { throw 'Mabinogi was not found. Select its appdata folder in Settings.' }
$PackageDirectory = Join-Path $GameRoot 'package'
if (!(Test-Path -LiteralPath $PackageDirectory -PathType Container)) {
    throw 'The selected Mabinogi appdata folder has no package subfolder.'
}
$marker = @(Join-Path $PackageDirectory 'data.vf'; Join-Path $GameRoot 'data.vf') |
    Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
$DumpLocation = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($DumpLocation)
$patcherExe = (Get-Item -LiteralPath $Patcher).FullName
[IO.Directory]::CreateDirectory($DumpLocation) | Out-Null
$lock = [IO.File]::Open((Join-Path $DumpLocation 'update.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
try {
    $manifestPath = Join-Path $DumpLocation 'current.json'
    $versionHash = if ($marker) { (Get-FileHash -LiteralPath $marker).Hash }
    $old = $null
    if (Test-Path -LiteralPath $manifestPath -PathType Leaf) {
        $old = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
        if ($marker -and $old.assetFilter -ceq $assetFilter -and $old.gameRoot -eq $GameRoot -and $old.sourceVersionSha256 -eq $versionHash -and (Test-Path -LiteralPath (Join-Path $old.dumpRoot 'data') -PathType Container)) {
            Write-Output $old.dumpRoot
            return
        }
    }
    $archives = @(Get-ChildItem -LiteralPath $PackageDirectory -File -Filter '*.it' |
        Where-Object { $_.Name -match '^data_\d{5}\.it$' -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) } |
        Sort-Object Name)
    if (!$archives.Count) { throw 'No numbered game archives were found in the package directory.' }
    $generation = Join-Path $DumpLocation ([guid]::NewGuid().ToString('N'))
    $stageManifest = Join-Path $generation 'current.tmp'
    [IO.Directory]::CreateDirectory($generation) | Out-Null
    $hashes = [ordered]@{}
    foreach ($archive in $archives) {
        $hashes[$archive.Name] = (Get-FileHash -LiteralPath $archive.FullName).Hash
    }
    $same = $old -and $old.assetFilter -ceq $assetFilter -and $old.archives -and @($old.archives.PSObject.Properties).Count -eq $hashes.Count
    if ($same) {
        foreach ($name in $hashes.Keys) {
            if ($old.archives.$name -ne $hashes[$name]) { $same = $false; break }
        }
    }
    $root = $generation
    if ($same -and (!$marker -or $old.sourceVersionSha256 -eq $versionHash) -and (Test-Path -LiteralPath (Join-Path $old.dumpRoot 'data') -PathType Container)) {
        $root = $old.dumpRoot
    } else {
        foreach ($archive in $archives) {
            Write-Verbose "Extracting $($archive.Name)"
            $start = New-Object Diagnostics.ProcessStartInfo
            $start.FileName = $patcherExe
            $start.WorkingDirectory = $generation
            $start.Arguments = 'extract -i "' + $archive.FullName + '" -o "' + $generation + '" --filter "' + $assetFilter + '"'
            $start.UseShellExecute = $false
            $start.CreateNoWindow = $true
            $process = [Diagnostics.Process]::Start($start)
            try {
                $process.WaitForExit()
                if ($process.ExitCode -ne 0) { throw "Extraction failed for $($archive.Name) (exit $($process.ExitCode))." }
            } finally { $process.Dispose() }
        }
    }
    if (!(Test-Path -LiteralPath (Join-Path $root 'data') -PathType Container)) { throw 'Extraction did not produce a data folder.' }
    if ($marker -and (Get-FileHash -LiteralPath $marker).Hash -ne $versionHash) { throw 'The game patched during extraction. Run the update again.' }
    $dumpMarker = @((Join-Path $root 'data.vf'), (Join-Path $root 'data\data.vf')) |
        Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
    if (!$dumpMarker -and $marker -and $root -eq $generation) {
        $dumpMarker = Join-Path $root 'data.vf'
        Copy-Item -LiteralPath $marker -Destination $dumpMarker
    }
    $dumpVersionHash = if ($dumpMarker) { (Get-FileHash -LiteralPath $dumpMarker).Hash }
    [ordered]@{ assetFilter = $assetFilter; gameRoot = $GameRoot; sourceVersionSha256 = $versionHash; versionSha256 = $dumpVersionHash;
        dumpRoot = $root; archives = $hashes } |
        ConvertTo-Json | Set-Content -LiteralPath $stageManifest -Encoding UTF8
    if ([IO.File]::Exists($manifestPath)) { [IO.File]::Replace($stageManifest, $manifestPath, "$stageManifest.bak"); [IO.File]::Delete("$stageManifest.bak") }
    else { [IO.File]::Move($stageManifest, $manifestPath) }
    if ($same -and $root -ne $generation) { [IO.Directory]::Delete($generation) }
    Write-Output $root
} finally {
    $lock.Dispose()
}

