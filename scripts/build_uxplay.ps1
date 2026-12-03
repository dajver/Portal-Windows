# Builds UxPlay - the open-source AirPlay receiver Portal runs to mirror
# iPhones/iPads - from source with MSYS2, and stages it with its GStreamer
# runtime into tools\uxplay. There is no official Windows binary of UxPlay,
# so this is how the tool is obtained. Takes a while on the first run and
# produces a few hundred MB.
#
# Prerequisite: MSYS2 (winget install MSYS2.MSYS2, or https://www.msys2.org).
#
# Usage:  powershell -ExecutionPolicy Bypass -File scripts\build_uxplay.ps1
#   -Ref       UxPlay branch or tag. Default "master" (1.74+), which has its own
#              mDNS responder. Tags up to v1.73.x need Apple's Bonjour SDK to
#              build and the Bonjour service on every PC that runs it.
#   -Msystem   UCRT64 (default, x64), CLANGARM64 (Windows on ARM) or MINGW64.
#   -MsysRoot  MSYS2 install location. Default C:\msys64.

param(
    [string]$Ref = "master",
    [string]$Msystem = "UCRT64",
    [string]$MsysRoot = "C:\msys64"
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $repoRoot "tools\uxplay"
$bash = Join-Path $MsysRoot "usr\bin\bash.exe"

if (-not (Test-Path $bash)) {
    throw "MSYS2 not found at $MsysRoot. Install it (winget install MSYS2.MSYS2) or pass -MsysRoot, then re-run."
}

# A login shell picks its toolchain from MSYSTEM; CHERE_INVOKING keeps the cwd.
$env:MSYSTEM = $Msystem
$env:CHERE_INVOKING = "1"
$script = (Join-Path $PSScriptRoot "build_uxplay.sh") -replace "\\", "/"
& $bash -l $script $Ref ($outDir -replace "\\", "/")
if ($LASTEXITCODE -ne 0) { throw "UxPlay build failed (exit code $LASTEXITCODE)" }

Write-Host "UxPlay installed to $outDir"
