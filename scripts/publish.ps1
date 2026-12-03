# Full packaging pipeline: publish a self-contained build and bundle the tools.
# The result in dist\Portal runs on a clean PC with no .NET, no scrcpy, no SDK.
#
# Usage:  powershell -ExecutionPolicy Bypass -File scripts\publish.ps1

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$toolsDir = Join-Path $repoRoot "tools"
$distDir = Join-Path $repoRoot "dist\Portal"

if (-not (Test-Path (Join-Path $toolsDir "scrcpy.exe"))) {
    Write-Host "tools\ not found — fetching scrcpy first."
    & (Join-Path $PSScriptRoot "fetch_tools.ps1")
}

if (-not (Test-Path (Join-Path $toolsDir "uxplay\bin\uxplay.exe"))) {
    Write-Warning "tools\uxplay not found: this build will mirror Android only. Run scripts\build_uxplay.ps1 first to include iOS (AirPlay) mirroring."
}

dotnet publish (Join-Path $repoRoot "Portal\Portal.csproj") `
    -c Release -r win-x64 --self-contained true -o $distDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

# Bundle adb/scrcpy/scrcpy-server next to the exe; the app prefers tools\.
Copy-Item $toolsDir (Join-Path $distDir "tools") -Recurse -Force

# The end-user instructions that travel with the folder.
Copy-Item (Join-Path $repoRoot "packaging\README.txt") $distDir -Force

Write-Host "Done: $distDir\Portal.exe"
