param([string]$Name = 'RibbonWM', [ValidateSet('private','public')][string]$Visibility = 'private')
$ErrorActionPreference = 'Stop'
$ribbonRoot = Split-Path $PSScriptRoot -Parent
Push-Location $ribbonRoot
try {
    $ribbonGh = Join-Path $ribbonRoot '.tools/gh/bin/gh.exe'
    if (-not (Test-Path -LiteralPath $ribbonGh)) { $ribbonGh = (Get-Command gh -ErrorAction Stop).Source }
    & $ribbonGh auth status
    if ($LASTEXITCODE -ne 0) { throw 'Sign in first: gh auth login --hostname github.com --git-protocol https --web' }
    $ribbonRemotes = git remote
    if ($ribbonRemotes -contains 'origin') { throw 'This checkout already has an origin remote; no repository was created.' }
    & $ribbonGh repo create $Name "--$Visibility" --description 'A small, animated scrolling window manager for Windows.' --source . --remote origin --push
    if ($LASTEXITCODE -ne 0) { throw 'GitHub repository creation/push failed. Local history is intact.' }
} finally { Pop-Location }
