# Downloads the latest scrcpy Windows release (which includes adb.exe and
# scrcpy-server) into tools/ so dev runs and packaged builds are self-contained.
#
# Usage:  powershell -ExecutionPolicy Bypass -File scripts\fetch_tools.ps1

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$toolsDir = Join-Path $repoRoot "tools"

Write-Host "Looking up the latest scrcpy release..."
$release = Invoke-RestMethod "https://api.github.com/repos/Genymobile/scrcpy/releases/latest"
$asset = $release.assets | Where-Object { $_.name -match "^scrcpy-win64-.*\.zip$" } | Select-Object -First 1
if (-not $asset) { throw "No win64 asset found in release $($release.tag_name)" }

$zipPath = Join-Path $env:TEMP $asset.name
Write-Host "Downloading $($asset.name)..."
Invoke-WebRequest $asset.browser_download_url -OutFile $zipPath

$extractDir = Join-Path $env:TEMP "scrcpy-extract"
if (Test-Path $extractDir) { Remove-Item $extractDir -Recurse -Force }
Expand-Archive $zipPath -DestinationPath $extractDir

# The zip contains a single scrcpy-win64-vX.Y folder; flatten it into tools/.
$inner = Get-ChildItem $extractDir -Directory | Select-Object -First 1
if (Test-Path $toolsDir) { Remove-Item $toolsDir -Recurse -Force }
Move-Item $inner.FullName $toolsDir

Remove-Item $zipPath, $extractDir -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "Tools installed to $toolsDir ($($release.tag_name))"
