param([string]$ExecutablePath, [string]$ResultsDirectory)
$ErrorActionPreference = 'Stop'
$ribbonRoot = Split-Path $PSScriptRoot -Parent
$ribbonProject = [xml](Get-Content (Join-Path $ribbonRoot 'src/RibbonWM.App/RibbonWM.App.csproj') -Raw)
$ribbonVersion = [string]$ribbonProject.Project.PropertyGroup.Version
if (-not $ExecutablePath) { $ExecutablePath = Join-Path $ribbonRoot "artifacts/RibbonWM-v$ribbonVersion-win-x64/RibbonWM.exe" }
if (-not $ResultsDirectory) { $ResultsDirectory = Join-Path $ribbonRoot "artifacts/benchmark-v$ribbonVersion" }
$ribbonExe = (Resolve-Path -LiteralPath $ExecutablePath).Path
New-Item -ItemType Directory -Force $ResultsDirectory | Out-Null
$ribbonResults = (Resolve-Path -LiteralPath $ResultsDirectory).Path
$ribbonReport = Join-Path $ribbonResults 'benchmark.json'
if (Test-Path -LiteralPath $ribbonReport) { Remove-Item -LiteralPath $ribbonReport }
$ribbonProcess = Start-Process -FilePath $ribbonExe -ArgumentList @('--benchmark', '--data-dir', ('"' + $ribbonResults + '"')) -WindowStyle Hidden -PassThru -Wait
if (-not (Test-Path -LiteralPath $ribbonReport)) { throw 'Benchmark did not produce a report. Run in an interactive Windows session.' }
Get-Content -LiteralPath $ribbonReport
if ($ribbonProcess.ExitCode -ne 0 -or -not (Get-Content -LiteralPath $ribbonReport -Raw | ConvertFrom-Json).success) { throw 'Benchmark failed.' }
