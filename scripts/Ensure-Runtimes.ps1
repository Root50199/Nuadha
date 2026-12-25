$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$dotnet = Join-Path $env:ProgramW6432 'dotnet\dotnet.exe'
function HasRuntime($framework) {
    if (!(Test-Path -LiteralPath $dotnet)) { return $false }
    $list = & $dotnet --list-runtimes
    return [bool]($list -match ('^' + [regex]::Escape($framework) + ' 11\.0\.\d+ '))
}
$feed = $null
foreach ($package in 'windowsdesktop','aspnetcore-runtime') {
    $desktop = $package -eq 'windowsdesktop'
    $framework = if ($desktop) { 'Microsoft.WindowsDesktop.App' } else { 'Microsoft.AspNetCore.App' }
    if ((HasRuntime $framework) -and (HasRuntime 'Microsoft.NETCore.App')) { continue }
    if (!$feed) {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        $feed = Invoke-RestMethod 'https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/11.0/releases.json' -TimeoutSec 60
    }
    $file = if ($desktop) { 'windowsdesktop-runtime-win-x64.exe' } else { 'aspnetcore-runtime-win-x64.exe' }
    $release = $feed.releases | Where-Object { $_.$package.version -match '^11\.0\.\d+$' } | Select-Object -First 1
    $asset = $release.$package.files | Where-Object name -eq $file
    if ($asset.url -notmatch '^https://builds\.dotnet\.microsoft\.com/dotnet/.+\.exe$') { throw 'Unexpected runtime URL' }
    $path = Join-Path $PSScriptRoot $file
    Invoke-WebRequest -UseBasicParsing -Uri $asset.url -OutFile $path -TimeoutSec 600
    if ((Get-FileHash $path -Algorithm SHA512).Hash -ne $asset.hash) { throw 'Runtime checksum mismatch' }
    $sig = Get-AuthenticodeSignature $path
    if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch '(^|, )O=Microsoft Corporation(,|$)') { throw 'Runtime signature mismatch' }
    $proc = Start-Process $path -ArgumentList '/install /quiet /norestart' -Verb RunAs -Wait -PassThru
    if ($proc.ExitCode -eq 3010) { exit 3010 }
    if ($proc.ExitCode -ne 0 -or !(HasRuntime $framework)) { throw "Could not install $framework" }
}
exit 0
