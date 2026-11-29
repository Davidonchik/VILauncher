# SPDX-License-Identifier: GPL-3.0-or-later
# Builds VI-Launcher.exe from src\ (WPF on .NET Framework 4.8: one exe, nothing to install).
#
#   powershell -ExecutionPolicy Bypass -File .\build.ps1
#
# For the portable release and the installer (dist\), use build-release.ps1.
#
# Needs the .NET SDK (any version from 6 on) for the build only; the exe itself runs on the
# .NET Framework 4.8 every Windows 10/11 has. The icon is drawn by the launcher's own code
# (src\Core\Icon.cs); the pictures and sounds it ships are embedded in the assembly.
# Output: VI-Launcher.exe in this folder (git-ignored).

param(
    [string]$OutFile = ''
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if (-not $OutFile) { $OutFile = Join-Path $root 'VI-Launcher.exe' }
$project = Join-Path $root 'src\VILauncher.csproj'
$work = Join-Path $root '.build'
$out = Join-Path $work 'out'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'The .NET SDK is needed to build: winget install Microsoft.DotNet.SDK.8  (or https://dot.net)'
}
New-Item -ItemType Directory -Force -Path $work | Out-Null

# Twice: the first exe draws the icon (VI-Launcher.exe --make-icon, the same drawing as the
# windows' and the game's), the second build puts it into the exe.
function Build([string]$icon) {
    $buildArgs = @('build', $project, '-c', 'Release', '-o', $out, '-nologo', '-v', 'minimal')
    if ($icon) { $buildArgs += "-p:IconFile=$icon" }
    & dotnet @buildArgs
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed (exit $LASTEXITCODE)" }
}

$exe = Join-Path $out 'VI-Launcher.exe'
$ico = Join-Path $work 'vi-launcher.ico'
Build ''
Remove-Item -LiteralPath $ico -Force -ErrorAction SilentlyContinue
$p = Start-Process -FilePath $exe -ArgumentList @('--make-icon', "`"$ico`"") -Wait -PassThru
if ($p.ExitCode -eq 0 -and (Test-Path -LiteralPath $ico)) { Build $ico }
else { Write-Warning "No icon (exit $($p.ExitCode)): the exe keeps the default one." }

Copy-Item -LiteralPath $exe -Destination $OutFile -Force
Write-Host ''
Write-Host "Built $OutFile"
