# SPDX-License-Identifier: GPL-3.0-or-later
# Builds the release folder: dist\VI-Launcher.exe (portable) and
# dist\VI-Launcher-Setup.exe (installer with a built victory.exe inside).
#
#   powershell -ExecutionPolicy Bypass -File .\build-release.ps1
#
# Needs the .NET SDK and Inno Setup 6 (winget install JRSoftware.InnoSetup).
# The installer puts victory.exe where the launcher looks for it by default:
# %LOCALAPPDATA%\VI-Launcher\victory\victory.exe.

param(
    [string]$VictoryExe = 'D:\gta6-ports\victory-nvidia\victory.exe'
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$portable = Join-Path $dist 'VI-Launcher.exe'
$payload = Join-Path $root 'installer\payload'
$iss = Join-Path $root 'installer\VI-Launcher.iss'

if (-not (Test-Path -LiteralPath $VictoryExe)) {
    throw "victory.exe not found: $VictoryExe (pass -VictoryExe <path>)"
}

$running = Get-Process VI-Launcher -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $portable }
if ($running) { throw "Close $portable before building the release." }

New-Item -ItemType Directory -Force -Path $dist, $payload | Out-Null

# The launcher, with its icon and embedded images/sounds.
& (Join-Path $root 'build.ps1') -OutFile $portable
if (-not (Test-Path -LiteralPath $portable)) { throw "The launcher was not built: $portable" }

# What the installer carries: the launcher and a ready victory.exe.
Copy-Item -LiteralPath $portable -Destination (Join-Path $payload 'VI-Launcher.exe') -Force
Copy-Item -LiteralPath $VictoryExe -Destination (Join-Path $payload 'victory.exe') -Force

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
