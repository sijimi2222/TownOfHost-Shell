param(
    [string]$Source = (Join-Path $env:USERPROFILE 'AppData/LocalLow/Innersloth/Among Us/TownOfHost-Shell/SeasonData'),
    [string]$Website = (Join-Path $PSScriptRoot '../../../../toh-shell-website'),
    [Parameter(Mandatory=$true)][string]$PrivateStore,
    [string]$Python = 'python',
    [switch]$Demo
)
$ErrorActionPreference = 'Stop'
# Stop the preview before updating; restart it afterwards to load the new route list.
# This performs no network upload and never builds/copies the game DLL.
$sitePath = (Resolve-Path -LiteralPath $Website).Path
$exporter = Join-Path $PSScriptRoot 'season_points.py'
$publicPath = Join-Path $sitePath 'content/season-points'
$arguments = @($exporter, '--source', $Source, '--private-store', $PrivateStore, '--public-output', $publicPath)
if ($Demo) { $arguments += '--demo' }
& $Python @arguments
if ($LASTEXITCODE -ne 0) { throw 'SEASON_IMPORT_FAILED_SITE_NOT_BUILT' }
Push-Location -LiteralPath $sitePath
try {
    & node 'scripts/build.mjs'
    if ($LASTEXITCODE -ne 0) { throw 'SEASON_WIKI_BUILD_FAILED' }
} finally {
    Pop-Location
}
Write-Host 'SEASON_WIKI_READY_LOCAL_ONLY'
