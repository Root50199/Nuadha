# Run on the Nuadha host with a build of Airgetlam that supports compile-data.
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $VersionFile,
    [Parameter(Mandatory)] [string[]] $DumpRoot,
    [Parameter(Mandatory)] [string] $Generator,
    [string] $RemoteCatalog
)
$ErrorActionPreference = 'Stop'
$marker = Get-Item -LiteralPath $VersionFile
if ($marker.PSIsContainer -or $marker.Extension -ne '.vf') {
    throw 'Select the game data .vf file.'
}
$generatorPath = (Get-Item -LiteralPath $Generator).FullName
$roots = @($DumpRoot | ForEach-Object { (Get-Item -LiteralPath $_).FullName })
$markerHash = (Get-FileHash -LiteralPath $marker.FullName).Hash
$generatorHash = (Get-FileHash -LiteralPath $generatorPath).Hash
$cache = Join-Path $env:LOCALAPPDATA 'Nuadha\GameData'
$generation = Join-Path $cache "$markerHash-$generatorHash"
$catalog = Join-Path $generation 'airgetlam.json'
$manifestPath = Join-Path $generation 'manifest.json'
$catalogHash = $null
if ((Test-Path -LiteralPath $catalog -PathType Leaf) -and (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
    try {
        $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
        $actualHash = (Get-FileHash -LiteralPath $catalog).Hash
        if ($manifest.catalogSha256 -eq $actualHash -and $manifest.versionSha256 -eq $markerHash -and
            $manifest.generatorSha256 -eq $generatorHash -and ($manifest.dumpRoots -join ';') -eq ($roots -join ';')) {
            $catalogHash = $actualHash
        }
    } catch {
        Write-Verbose "Regenerating catalog after verification failed: $_"
    }
}

function Publish-File($Source, $Destination) {
    if ([IO.File]::Exists($Destination)) {
        [IO.File]::Replace($Source, $Destination, "$Source.bak")
        [IO.File]::Delete("$Source.bak")
    } else {
        [IO.File]::Move($Source, $Destination)
    }
}

if (!$catalogHash) {
    [IO.Directory]::CreateDirectory($generation) | Out-Null
    $nonce = [guid]::NewGuid().ToString('N')
    $stagedCatalog = Join-Path $generation "$nonce.catalog.tmp"
    $stagedManifest = Join-Path $generation "$nonce.manifest.tmp"
    try {
        $start = New-Object Diagnostics.ProcessStartInfo
        $start.FileName = $generatorPath
        if (($roots -join '') -match '[;"]') { throw 'Dump paths must not contain semicolons or quotes.' }
        $start.Arguments = 'compile-data -data "' + (($roots | ForEach-Object { $_.TrimEnd('\') }) -join ';') + '"'
        $start.UseShellExecute = $false
        $start.CreateNoWindow = $true
        $start.RedirectStandardOutput = $true
        $process = [Diagnostics.Process]::Start($start)
        try {
            $file = [IO.File]::Create($stagedCatalog)
            try { $process.StandardOutput.BaseStream.CopyTo($file) } finally { $file.Dispose() }
            $process.WaitForExit()
            if ($process.ExitCode -ne 0) { throw "Catalog generation failed with exit code $($process.ExitCode)." }
        } finally {
            $process.Dispose()
        }
        if ((Get-FileHash -LiteralPath $marker.FullName).Hash -ne $markerHash) {
            throw 'The game data version changed during generation. Run the update again.'
        }
        $catalogHash = (Get-FileHash -LiteralPath $stagedCatalog).Hash
        [ordered]@{
            versionSha256 = $markerHash
            generatorSha256 = $generatorHash
            catalogSha256 = $catalogHash
            dumpRoots = $roots
        } | ConvertTo-Json | Set-Content -LiteralPath $stagedManifest -Encoding UTF8
        Publish-File $stagedCatalog $catalog
        Publish-File $stagedManifest $manifestPath
    } finally {
        Remove-Item -LiteralPath $stagedCatalog, $stagedManifest -ErrorAction SilentlyContinue
    }
}

if ($RemoteCatalog) {
    $destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($RemoteCatalog)
    if (!(Test-Path -LiteralPath $destination -PathType Leaf) -or
        (Get-FileHash -LiteralPath $destination).Hash -ne $catalogHash) {
        $stagedRemote = "$destination.$([guid]::NewGuid().ToString('N')).tmp"
        try {
            Copy-Item -LiteralPath $catalog -Destination $stagedRemote
            if ((Get-FileHash -LiteralPath $stagedRemote).Hash -ne $catalogHash) {
                throw 'The remote catalog did not match the generated catalog.'
            }
            Publish-File $stagedRemote $destination
        } finally {
            Remove-Item -LiteralPath $stagedRemote -ErrorAction SilentlyContinue
        }
    }
}
Get-Item -LiteralPath $catalog

