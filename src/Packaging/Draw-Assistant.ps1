#Requires -Version 7.2
# SPDX-License-Identifier: GPL-3.0-only
# Regenerate the independent, two-spark assistant mark. Run in pwsh -Sta.
using namespace System.Windows
using namespace System.Windows.Media
using namespace System.Windows.Media.Imaging
param([string]$Destination=(Join-Path $PSScriptRoot '..\Island\Assistant.png'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase
$main=[Geometry]::Parse('M 105,42 C 111,22 121,21 127,42 C 141,99 154,117 211,133 C 229,138 229,149 211,154 C 155,168 141,186 127,234 C 121,254 111,254 105,234 C 90,185 75,170 22,154 C 3,149 3,138 22,133 C 76,118 90,98 105,42 Z M 115,102 Q 106,129 76,144 Q 105,156 115,184 Q 129,155 158,144 Q 129,131 115,102 Z')
$small=[Geometry]::Parse('M 202,12 Q 207,0 212,12 Q 218,41 243,46 Q 256,51 243,56 Q 218,62 212,89 Q 207,102 202,89 Q 196,63 170,56 Q 158,51 170,46 Q 196,39 202,12 Z')
$art = [DrawingVisual]::new()
$draw = $art.RenderOpen()
try {
    $draw.DrawGeometry([Brushes]::White, $null, $main)
    $draw.DrawGeometry([SolidColorBrush]::new([Color]::FromRgb(106,245,219)), $null, $small)
} finally { $draw.Close() }
$image = [RenderTargetBitmap]::new(256,256,96,96,[PixelFormats]::Pbgra32)
$image.Render($art)
$png = [PngBitmapEncoder]::new()
$png.Frames.Add([BitmapFrame]::Create($image))
$stream = [IO.File]::Create($Destination)
try { $png.Save($stream) } finally { $stream.Dispose() }
