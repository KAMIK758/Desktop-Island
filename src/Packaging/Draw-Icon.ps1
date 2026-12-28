#Requires -Version 7.2
# Generate application assets from the same vector master. No image downloads required.
using namespace System.Drawing
using namespace System.Drawing.Drawing2D
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-AppGlyph([int]$Size) {
    $bmp = [Bitmap]::new($Size, $Size, [Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [Graphics]::FromImage($bmp)
    $graphics.SmoothingMode = [SmoothingMode]::AntiAlias
    $graphics.PixelOffsetMode = [PixelOffsetMode]::Half
    $graphics.ScaleTransform($Size/256, $Size/256)
    $bg = [GraphicsPath]::new()
    $bg.AddArc(6,6,112,112,180,90)
    $bg.AddArc(138,6,112,112,270,90)
    $bg.AddArc(138,138,112,112,0,90)
    $bg.AddArc(6,138,112,112,90,90)
    $bg.CloseFigure()
    $bgFill = [LinearGradientBrush]::new([Rectangle]::new(0,0,256,256),[Color]::FromArgb(40,43,49),[Color]::FromArgb(5,6,8),78.0)
    $graphics.FillPath($bgFill,$bg)
    $edge = [Pen]::new([Color]::FromArgb(80,160,160,170),3)
    $graphics.DrawPath($edge,$bg)
    $foreground = [SolidBrush]::new([Color]::FromArgb(246,247,249))
    $mint = [SolidBrush]::new([Color]::FromArgb(106,244,197))
    $graphics.FillEllipse($mint,166,54,42,42)
    $wave = [GraphicsPath]::new()
    $wave.AddBezier(53,150,78,150,80,87,106,87)
    $wave.AddBezier(106,87,133,87,129,172,156,172)
    $wave.AddBezier(156,172,177,172,176,137,203,137)
    $line = [Pen]::new($foreground,24)
    $line.StartCap = $line.EndCap = [LineCap]::Round
    $graphics.DrawPath($line,$wave)
    foreach($obj in $bg,$bgFill,$edge,$wave,$line,$foreground,$mint,$graphics){$obj.Dispose()}
    return $bmp
}
$dir = Join-Path $PSScriptRoot Assets
[IO.Directory]::CreateDirectory($dir) | Out-Null
$bytes = @{}
foreach ($size in 16,20,24,32,40,44,48,50,64,128,150,256) {
    $bmp = New-AppGlyph $size
    $stream = [IO.MemoryStream]::new()
    $bmp.Save($stream,[Imaging.ImageFormat]::Png)
    $bytes[$size] = $stream.ToArray()
    if ($size -in 44,50,150) {
        [IO.File]::WriteAllBytes("$dir\Logo$size.png",$bytes[$size])
    }
    $stream.Dispose()
    $bmp.Dispose()
}
$icoSizes = @(16,20,24,32,40,48,64,128,256)
$file = [IO.File]::Create("$PSScriptRoot\Island.ico")
$bin = [IO.BinaryWriter]::new($file)
$bin.Write([uint16]0)
$bin.Write([uint16]1)
$bin.Write([uint16]$icoSizes.Length)
$offset = 6 + $icoSizes.Length * 16
foreach ($size in $icoSizes) {
    $bin.Write([byte]($size % 256))
    $bin.Write([byte]($size % 256))
    $bin.Write([uint16]0)
    $bin.Write([uint16]1)
    $bin.Write([uint16]32)
    $bin.Write([uint32]$bytes[$size].Length)
    $bin.Write([uint32]$offset)
    $offset += $bytes[$size].Length
}
foreach ($size in $icoSizes) { $bin.Write([byte[]]$bytes[$size]) }
$bin.Dispose()
$file.Dispose()
