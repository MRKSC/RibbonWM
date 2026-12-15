$ErrorActionPreference = 'Stop'
$ribbonRoot = Split-Path $PSScriptRoot -Parent
$ribbonProject = [xml](Get-Content (Join-Path $ribbonRoot 'src/RibbonWM.App/RibbonWM.App.csproj') -Raw)
$ribbonVersion = [string]$ribbonProject.Project.PropertyGroup.Version
$ribbonExe = Join-Path $ribbonRoot "artifacts/RibbonWM-v$ribbonVersion-win-x64/RibbonWM.exe"
if (-not (Test-Path -LiteralPath $ribbonExe)) { throw 'Run scripts/build.ps1 first.' }
$ribbonResults = Join-Path $ribbonRoot "artifacts/smoke-v$ribbonVersion"
New-Item -ItemType Directory -Force $ribbonResults | Out-Null
$ribbonProcess = Start-Process -FilePath $ribbonExe -ArgumentList @('--smoke', '--data-dir', ('"' + $ribbonResults + '"')) -WindowStyle Hidden -PassThru -Wait
$ribbonReport = Join-Path $ribbonResults 'smoke-result.json'
if (Test-Path -LiteralPath $ribbonReport) { Get-Content -LiteralPath $ribbonReport }
if ($ribbonProcess.ExitCode -ne 0) { throw 'Desktop smoke test failed.' }
if (-not (Test-Path -LiteralPath $ribbonReport)) { throw 'Desktop smoke test did not produce a report.' }
if (-not (Get-Content -LiteralPath $ribbonReport -Raw | ConvertFrom-Json).success) { throw 'Desktop smoke report indicates failure.' }
