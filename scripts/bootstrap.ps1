$ErrorActionPreference = 'Stop'
$ribbonRoot = Split-Path $PSScriptRoot -Parent
$ribbonTools = Join-Path $ribbonRoot '.tools'
New-Item -ItemType Directory -Force $ribbonTools | Out-Null
$ribbonInstaller = Join-Path $ribbonTools 'dotnet-install.ps1'
Invoke-WebRequest 'https://dot.net/v1/dotnet-install.ps1' -OutFile $ribbonInstaller
& $ribbonInstaller -Channel 10.0 -InstallDir (Join-Path $ribbonTools 'dotnet') -NoPath
if ($LASTEXITCODE -ne 0) { throw 'SDK installation failed.' }
Write-Host 'SDK ready. Run .\scripts\build.ps1.'
