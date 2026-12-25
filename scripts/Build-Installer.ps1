$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    dotnet publish Nuadha.csproj -c Release -r win-x64 --self-contained false -o bin/installer-thin
    if ($LASTEXITCODE) { throw 'Nuadha publish failed' }
    $compiler = Get-Item "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe","${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
    if (!$compiler) { throw 'Install Inno Setup 6 first.' }
    & $compiler.FullName /Q Nuadha.iss
    if ($LASTEXITCODE) { throw 'Installer build failed' }
} finally { Pop-Location }
