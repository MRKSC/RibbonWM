param([switch]$FrameworkDependent)
$ErrorActionPreference = 'Stop'
$ribbonRoot = Split-Path $PSScriptRoot -Parent
Push-Location $ribbonRoot
try {
    $ribbonDotnet = Join-Path $ribbonRoot '.tools/dotnet/dotnet.exe'
    if (-not (Test-Path -LiteralPath $ribbonDotnet)) { $ribbonDotnet = (Get-Command dotnet -ErrorAction Stop).Source }
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $ribbonSelfContained = if ($FrameworkDependent) { 'false' } else { 'true' }
    $ribbonSuffix = if ($FrameworkDependent) { '-framework-dependent' } else { '' }
    $ribbonVersion = & $ribbonDotnet msbuild src/RibbonWM.App -getProperty:Version -nologo
    if ($LASTEXITCODE -ne 0) { throw 'Could not read the project version.' }
    $ribbonOutput = "artifacts/RibbonWM-v$ribbonVersion-win-x64$ribbonSuffix"
    $ribbonZip = "artifacts/RibbonWM-v$ribbonVersion-win-x64$ribbonSuffix.zip"
    & $ribbonDotnet build src/RibbonWM.App -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    & $ribbonDotnet run --project tests/RibbonWM.Tests -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Core tests failed.' }
    & $ribbonDotnet publish src/RibbonWM.App -c Release -r win-x64 --self-contained $ribbonSelfContained -o $ribbonOutput --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Publishing failed.' }
    Copy-Item README.md,LICENSE,CHANGELOG.md -Destination $ribbonOutput -Force
    Compress-Archive -Path "$ribbonOutput/*" -DestinationPath $ribbonZip -Force
    Write-Host "Ready: $ribbonOutput/RibbonWM.exe"
    Write-Host "ZIP:   $ribbonZip"
} finally { Pop-Location }
