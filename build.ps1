# SPDX-License-Identifier: GPL-3.0-or-later
# Builds VI-Launcher.exe from src\VI-Launcher.ps1.
#
#   powershell -ExecutionPolicy Bypass -File .\build.ps1
#
# The first build installs ps2exe for the current user. The output exe and the
# generated icon are git-ignored; nothing else is written into this folder.

param(
    [string]$OutFile = ''
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if (-not $OutFile) { $OutFile = Join-Path $root 'VI-Launcher.exe' }
$src = Join-Path $root 'src\VI-Launcher.ps1'
if (-not (Test-Path -LiteralPath $src)) { throw "no launcher source at $src" }

if (-not (Get-Module -ListAvailable ps2exe)) {
    Write-Host 'Installing ps2exe for this user (first build only)...'
    if (-not (Get-PackageProvider -ListAvailable -Name NuGet -ErrorAction SilentlyContinue)) {
        Install-PackageProvider -Name NuGet -MinimumVersion 2.8.5.201 -Scope CurrentUser -Force | Out-Null
    }
    Install-Module ps2exe -Scope CurrentUser -Force
}
Import-Module ps2exe

# A small gradient icon with "VI", generated at build time (no binary in the repo).
$work = Join-Path ([System.IO.Path]::GetTempPath()) ('vi-launcher-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$ico = Join-Path $work 'vi-launcher.ico'
try {
    Add-Type -AssemblyName System.Drawing
    $bmp = New-Object System.Drawing.Bitmap(256, 256)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.Clear([System.Drawing.Color]::Transparent)
    $m = 10; $r = 58; $w = 236
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($m, $m, $r, $r, 180, 90)
    $path.AddArc($m + $w - $r, $m, $r, $r, 270, 90)
    $path.AddArc($m + $w - $r, $m + $w - $r, $r, $r, 0, 90)
    $path.AddArc($m, $m + $w - $r, $r, $r, 90, 90)
    $path.CloseFigure()
    $rect = New-Object System.Drawing.RectangleF($m, $m, $w, $w)
    $br = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.ColorTranslator]::FromHtml('#8b5cf6'),
        [System.Drawing.ColorTranslator]::FromHtml('#ff8a3d'),
        [single]90)
    $blend = New-Object System.Drawing.Drawing2D.ColorBlend(3)
    $blend.Colors = [System.Drawing.Color[]]@(
        [System.Drawing.ColorTranslator]::FromHtml('#8b5cf6'),
        [System.Drawing.ColorTranslator]::FromHtml('#ff3d9a'),
        [System.Drawing.ColorTranslator]::FromHtml('#ff8a3d'))
    $blend.Positions = [single[]]@(0, 0.55, 1)
    $br.InterpolationColors = $blend
    $g.FillPath($br, $path)
    $f = New-Object System.Drawing.Font('Segoe UI', [single]118, [System.Drawing.FontStyle]'Bold, Italic', [System.Drawing.GraphicsUnit]::Pixel)
    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = 'Center'
    $sf.LineAlignment = 'Center'
    $g.DrawString('VI', $f, [System.Drawing.Brushes]::White, $rect, $sf)
    $icon = [System.Drawing.Icon]::FromHandle($bmp.GetHicon())
    $fs = [System.IO.File]::Create($ico)
    $icon.Save($fs)
    $fs.Close()
    $fs.Dispose()
    $icon.Dispose()
    $br.Dispose(); $f.Dispose(); $path.Dispose(); $g.Dispose(); $bmp.Dispose()
} catch {
    Write-Warning "No icon: $($_.Exception.Message)"
}

try {
    $ps2exeArgs = @{
        inputFile  = $src
        outputFile = $OutFile
        noConsole  = $true
        STA        = $true
        title      = 'VI-Launcher'
    }
    if (Test-Path -LiteralPath $ico) { $ps2exeArgs.iconFile = $ico }
    Invoke-ps2exe @ps2exeArgs
    if (-not (Test-Path -LiteralPath $OutFile)) { throw 'ps2exe did not produce the exe' }
    Write-Host ''
    Write-Host "Built $OutFile"
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
