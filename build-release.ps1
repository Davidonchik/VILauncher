# SPDX-License-Identifier: GPL-3.0-or-later
# Builds the release folder: dist\VI-Launcher.exe (portable) and
# dist\VI-Launcher-Setup.exe (installer of the launcher alone).
#
#   powershell -ExecutionPolicy Bypass -File .\build-release.ps1
#
# Needs the .NET SDK and Inno Setup 6 (winget install JRSoftware.InnoSetup).
# victory.exe is not carried: on its first start the launcher gets VIctory-NVIDIA's source
# and builds it with our interface (Install on Home; needs git and Rust on that PC).

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$portable = Join-Path $dist 'VI-Launcher.exe'
$payload = Join-Path $root 'installer\payload'
$iss = Join-Path $root 'installer\VI-Launcher.iss'

$running = Get-Process VI-Launcher -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $portable }
if ($running) { throw "Close $portable before building the release." }

New-Item -ItemType Directory -Force -Path $dist, $payload | Out-Null

# The launcher, with its icon and embedded images/sounds.
& (Join-Path $root 'build.ps1') -OutFile $portable
if (-not (Test-Path -LiteralPath $portable)) { throw "The launcher was not built: $portable" }

# What the installer carries: the launcher, nothing else (an old victory.exe left there goes).
Remove-Item -LiteralPath (Join-Path $payload 'victory.exe') -ErrorAction SilentlyContinue
Copy-Item -LiteralPath $portable -Destination (Join-Path $payload 'VI-Launcher.exe') -Force

$iscc = @(
    (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
    (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
    (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $iscc) { $iscc = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source }
if (-not $iscc) { throw 'Inno Setup 6 is needed: winget install JRSoftware.InnoSetup' }

& $iscc $iss
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed (exit $LASTEXITCODE)" }

Copy-Item -LiteralPath (Join-Path $root 'installer\README-RU.txt') -Destination (Join-Path $dist 'README-RU.txt') -Force
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $dist 'LICENSE.txt') -Force

Write-Host ''
Write-Host "Portable: $portable"
Write-Host "Setup:    $(Join-Path $dist 'VI-Launcher-Setup.exe')"
