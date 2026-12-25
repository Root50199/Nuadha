[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Patcher,
    [string] $DumpLocation,
    [Alias('GameRoot')][string] $PackageDirectory,
    [switch] $ReportProgress
)
$ErrorActionPreference = 'Stop'
function Send-DumpProgress([string]$Stage, [int]$Done, [int]$Total, [string]$Name = '') {
    if ($ReportProgress) { Write-Output "NUADHA|$Stage|$Done|$Total|$Name" }
}
Send-DumpProgress 'Finding game archives' 0 0
# Catalog tables, localized XML strings, and item, skill, status and UI sprite assets.
# Match archive paths with either separator. Keep the version file at either supported level.
$assetFilter = '(?i)^(?:data[\\/](?:world[\\/].*\.(?:rgn|area|set|xml)$|db[\\/]|local[\\/]xml[\\/]|gfx[\\/](?:image|image2|gui)[\\/]|data\.vf$)|data\.vf$)'
if ([string]::IsNullOrWhiteSpace($DumpLocation)) {
    $DumpLocation = Join-Path $PSScriptRoot 'GameDump'
}
if ([string]::IsNullOrWhiteSpace($PackageDirectory)) {
    $drive = $env:SystemDrive
    if (!$drive) { $drive = 'C:' }
    $x86 = [Environment]::GetEnvironmentVariable('ProgramFiles(x86)')
    if (!$x86) { $x86 = $env:ProgramFiles }
    if (!$x86) { $x86 = "$drive\Program Files (x86)" }
    $candidates = @("$drive\Nexon\Library\mabinogi\appdata\package",
        (Join-Path $x86 'Steam\steamapps\common\Mabinogi\package'))
    $PackageDirectory = $candidates | Where-Object {
        Test-Path -LiteralPath $_ -PathType Container
    } | Select-Object -First 1
}
if (!$PackageDirectory) { throw 'Select the Mabinogi package folder containing the .it archives in Settings.' }
# Older settings passed the package parent.
$child = Join-Path $PackageDirectory 'package'
if (Test-Path -LiteralPath $child -PathType Container) { $PackageDirectory = $child }
if (!(Test-Path -LiteralPath $PackageDirectory -PathType Container)) {
    throw 'The selected Mabinogi package folder does not exist.'
}
$PackageDirectory = (Get-Item -LiteralPath $PackageDirectory).FullName
$GameRoot = Split-Path -Parent $PackageDirectory
$marker = @(Join-Path $PackageDirectory 'data.vf'; Join-Path $GameRoot 'data.vf') |
    Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
$DumpLocation = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($DumpLocation)
$patcherExe = (Get-Item -LiteralPath $Patcher).FullName
[IO.Directory]::CreateDirectory($DumpLocation) | Out-Null
$lock = [IO.File]::Open((Join-Path $DumpLocation 'update.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
$published = $false
$generation = $null
try {
    $manifestPath = Join-Path $DumpLocation 'current.json'
    $versionHash = if ($marker) { (Get-FileHash -LiteralPath $marker).Hash } else { $null }
    $old = $null
    if (Test-Path -LiteralPath $manifestPath -PathType Leaf) {
        $old = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    }
    Send-DumpProgress 'Scanning package folder' 0 0
    $archives = @(Get-ChildItem -LiteralPath $PackageDirectory -File -Filter '*.it' |
        Where-Object { $_.Name -match '^data_\d{5}\.it$' -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) } |
        Sort-Object Name)
    if (!$archives.Count) { throw 'No numbered game archives were found in the package directory.' }
    $generation = Join-Path $DumpLocation ([guid]::NewGuid().ToString('N'))
    $stageManifest = Join-Path $generation 'current.tmp'

    $hashes = [ordered]@{}
    Send-DumpProgress 'Checking archives' 0 $archives.Count
    foreach ($archive in $archives) {
        $hashes[$archive.Name] = (Get-FileHash -LiteralPath $archive.FullName).Hash
        if (($hashes.Count % 8) -eq 0 -or $hashes.Count -eq $archives.Count) {
            Send-DumpProgress "Checking archives" $hashes.Count $archives.Count $archive.Name
        }
    }
    $same = $old -and $old.assetFilter -ceq $assetFilter -and $old.archives -and @($old.archives.PSObject.Properties).Count -eq $hashes.Count
    if ($same) {
        foreach ($name in $hashes.Keys) {
            if ($old.archives.$name -ne $hashes[$name]) { $same = $false; break }
        }
    }
    $cache = Join-Path $DumpLocation 'archive-cache-v1'
    $base = Join-Path $cache 'sources'
    $cacheManifest = Join-Path $cache 'index.json'
    $index = $null
    if ([IO.File]::Exists($cacheManifest)) {
        try { $index = Get-Content -LiteralPath $cacheManifest -Raw | ConvertFrom-Json } catch { $index = $null }
    }
    $live = @($archives | Where-Object { $_.Length -ne 1024 })
    if (!$live.Count) { throw 'Only placeholder archives were found.' }
    # Keep each filtered archive separate. Rebuild the winning path list in
    # numeric order, so deletion can reveal an older copy without re-extraction.
    $archives = @($live | Where-Object {
        !$index -or $index.assetFilter -cne $assetFilter -or
        $index.archives.($_.Name) -ne $hashes[$_.Name] -or
        ![IO.Directory]::Exists((Join-Path $base $_.BaseName))
    })
    $reuse = $same -and (($marker -and $old.sourceVersionSha256 -eq $versionHash) -or (!$marker -and $old.sourceVersionSha256 -isnot [string])) -and
        [IO.Directory]::Exists((Join-Path $old.dumpRoot 'data'))
    if ($reuse -and !$archives.Count) {
        Write-Output $old.dumpRoot
        return
    }
    [IO.Directory]::CreateDirectory($generation) | Out-Null
    [IO.Directory]::CreateDirectory($base) | Out-Null
    $work = Join-Path $generation 'parts'
    if ($archives.Count) {
        Send-DumpProgress 'Changed or uncached archives' 0 $archives.Count
        $batch = Join-Path $generation 'input'
        [IO.Directory]::CreateDirectory($batch) | Out-Null
        $offset = 0
        while ($offset -lt $archives.Count) {
            $end = $offset
            $bytes = 0L
            Send-DumpProgress 'Preparing extraction' $offset $archives.Count $archives[$offset].Name
            while ($end -lt $archives.Count -and ($end - $offset) -lt 128 -and $bytes -lt 512MB) {
                $file = $archives[$end]
                [IO.File]::Copy($file.FullName, (Join-Path $batch $file.Name))
                if ((Get-FileHash -LiteralPath (Join-Path $batch $file.Name)).Hash -ne $hashes[$file.Name]) {
                    throw "Archive changed during update: $($file.Name)"
                }
                $bytes += $file.Length
                $end++
            }
            $start = New-Object Diagnostics.ProcessStartInfo
            $start.FileName = $patcherExe
            $start.WorkingDirectory = $generation
            $start.Arguments = 'batch -i "' + $batch + '" -o "' + $work + '" --no-merge --jobs 1 --filter "' + $assetFilter + '"'
            $start.UseShellExecute = $false
            $start.CreateNoWindow = $true
            $start.RedirectStandardOutput = $true
            $start.RedirectStandardError = $true
            $process = [Diagnostics.Process]::Start($start)
            try {
                $errors = $process.StandardError.ReadToEndAsync()
                $done = 0
                $failed = ''
                while ($null -ne ($line = $process.StandardOutput.ReadLine())) {
                    # The patcher reports some failures with a successful exit code.
                    if ($line -match '\[BATCH\] Failed (data_\d{5}\.it)') { $failed = $Matches[1] }
                    if ($line -match '^\[(\d+)/(\d+)\] (data_\d{5}\.it)') {
                        if ([int]$Matches[1] -eq ($done + 1) -and [int]$Matches[2] -eq ($end - $offset) -and
                            $Matches[3] -eq $archives[$offset + $done].Name) {
                            $done++
                            Send-DumpProgress 'Extracting' ($offset + $done) $archives.Count $Matches[3]
                        }
                    }
                }
                $process.WaitForExit()
                if ($errors.Result -match '\[BATCH\] Failed (data_\d{5}\.it)') { $failed = $Matches[1] }
                if ($failed) { throw "Extraction failed for $failed. The previous dump is unchanged." }
                if ($process.ExitCode -ne 0 -or $done -ne ($end - $offset)) {
                    throw "MabiPatcher did not complete the batch beginning with $($archives[$offset].Name). Check for a patcher update."
                }
            } finally { $process.Dispose() }
            while ($offset -lt $end) {
                [IO.File]::Delete((Join-Path $batch $archives[$offset].Name))
                $offset++
            }
        }
        [IO.Directory]::Delete($batch)
        # Validate the patcher's per-archive output before changing the cache.
        foreach ($file in $archives) {
            if (![IO.Directory]::Exists((Join-Path $work $file.BaseName))) {
                throw "Missing output for $($file.Name). Update MabiPatcher to a version supporting --no-merge."
            }
        }
        # An interrupted cache replacement must never reuse a stale hash.
        [IO.File]::Delete($cacheManifest)
        foreach ($file in $archives) {
            $destination = Join-Path $base $file.BaseName
            if ([IO.Directory]::Exists($destination)) { [IO.Directory]::Delete($destination, $true) }
            [IO.Directory]::Move((Join-Path $work $file.BaseName), $destination)
        }
        [IO.Directory]::Delete($work)
    }
    $root = $generation
    if ($reuse) {
        $root = $old.dumpRoot
    } else {
        Send-DumpProgress 'Indexing cached assets' 0 0
        if (!('NuadhaDumpMerge' -as [type])) {
            Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Collections.Generic;
public static class NuadhaDumpMerge {
    public static IEnumerable<int> Merge(string cache, string[] names, string output) {
        var files = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names) {
            string folder = Path.Combine(cache, name);
            foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                files[file.Substring(folder.Length+1)] = file;
        }
        var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        yield return files.Count;
        int done = 0;
        foreach (var pair in files) {
            string dest = Path.Combine(output, pair.Key);
            string dir = Path.GetDirectoryName(dest);
            if (dirs.Add(dir)) Directory.CreateDirectory(dir);
            File.Copy(pair.Value, dest);
            if (++done % 500 == 0 || done == files.Count) yield return done;
        }
    }
}
'@
        }
        $totalFiles = $null
        foreach ($step in [NuadhaDumpMerge]::Merge($base, [string[]]$live.BaseName, $root)) {
            if ($null -eq $totalFiles) { $totalFiles = $step; continue }
            Send-DumpProgress 'Merging cached assets' $step $totalFiles
        }
    }
    Send-DumpProgress 'Verifying game dump' 0 0
    if (!(Test-Path -LiteralPath (Join-Path $root 'data') -PathType Container)) { throw 'Extraction did not produce a data folder.' }
    if ($marker -and (Get-FileHash -LiteralPath $marker).Hash -ne $versionHash) { throw 'The game patched during extraction. Run the update again.' }
    $dumpMarker = @((Join-Path $root 'data.vf'), (Join-Path $root 'data\data.vf')) |
        Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
    if (!$dumpMarker -and $marker -and $root -eq $generation) {
        $dumpMarker = Join-Path $root 'data.vf'
        Copy-Item -LiteralPath $marker -Destination $dumpMarker
    }
    $dumpVersionHash = if ($dumpMarker) { (Get-FileHash -LiteralPath $dumpMarker).Hash } else { $null }
    [ordered]@{ assetFilter = $assetFilter; archives = $hashes } |
        ConvertTo-Json | Set-Content -LiteralPath $cacheManifest -Encoding UTF8
    if ($reuse) {
        Write-Output $root
        return
    }
    [ordered]@{ assetFilter = $assetFilter; gameRoot = $GameRoot; packageDirectory = $PackageDirectory; sourceVersionSha256 = $versionHash; versionSha256 = $dumpVersionHash;
        dumpRoot = $root; archives = $hashes } |
        ConvertTo-Json | Set-Content -LiteralPath $stageManifest -Encoding UTF8
    if ([IO.File]::Exists($manifestPath)) { [IO.File]::Replace($stageManifest, $manifestPath, "$stageManifest.bak"); [IO.File]::Delete("$stageManifest.bak") }
    else { [IO.File]::Move($stageManifest, $manifestPath) }
    $published = $true
    Write-Output $root
} finally {
    $lock.Dispose()
    if (!$published -and $generation -and [IO.Directory]::Exists($generation)) {
        [IO.Directory]::Delete($generation, $true)
    }
}

