<#
.SYNOPSIS
  Draws the SeamlessAirPods app icon and writes a multi-size .ico.

.DESCRIPTION
  Two white earbuds on a blue-violet rounded square. Sizes 16-64 are stored as 32-bit
  DIBs (best compatibility, incl. System.Drawing.Icon), 128 and 256 as PNG.
  Tiny sizes use thicker stems so the shape still reads at 16 px.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
#>
param(
    [string]$OutFile = (Join-Path $PSScriptRoot '..\AirPodsTray\Assets\app.ico'),
    [string]$PreviewFile
)

Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'

$Sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256

function New-RoundedRectPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    $p
}

function Add-Bud($g, [bool]$isLeft, [int]$size) {
    # Everything is in a 256x256 design space; the right bud mirrors the left around x = 128.
    $small = $size -le 24
    $stemW = if ($small) { 40 } else { 26 }
    $headX = 40; $headY = 50; $headW = 76; $headH = 86
    $stemRight = 116; $stemTop = 100; $stemBottom = 206

    $hx = if ($isLeft) { $headX } else { 256 - $headX - $headW }
    $sx = if ($isLeft) { $stemRight - $stemW } else { 256 - $stemRight }

    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
    $stem = New-RoundedRectPath $sx $stemTop $stemW ($stemBottom - $stemTop) ($stemW / 2)
    $g.FillPath($white, $stem)
    $g.FillEllipse($white, [float]$hx, [float]$headY, [float]$headW, [float]$headH)

    if ($size -ge 48) {
        # Mic tip at the bottom of the stem.
        $tip = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0xC9, 0xCF, 0xDB))
        $g.FillEllipse($tip, [float]($sx + 5), [float]($stemBottom - 16), [float]($stemW - 10), [float]10)
    }
}

function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.ScaleTransform($size / 256.0, $size / 256.0)

    # Background: rounded square, full-bleed at tiny sizes so it isn't lost.
    $inset = if ($size -le 24) { 0 } else { 8 }
    $bgPath = New-RoundedRectPath $inset $inset (256 - 2 * $inset) (256 - 2 * $inset) 56
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF 0, 0),
        (New-Object System.Drawing.PointF 256, 256),
        [System.Drawing.Color]::FromArgb(255, 0x3D, 0x8B, 0xFF),
        [System.Drawing.Color]::FromArgb(255, 0x5E, 0x4B, 0xE8))
    $g.FillPath($bg, $bgPath)

    Add-Bud $g $true $size
    Add-Bud $g $false $size

    $g.Dispose()
    $bmp
}

function Get-DibBytes([System.Drawing.Bitmap]$bmp) {
    $w = $bmp.Width; $h = $bmp.Height
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter $ms
    # BITMAPINFOHEADER; height is doubled because the AND mask follows the color data.
    $bw.Write([int]40); $bw.Write([int]$w); $bw.Write([int]($h * 2))
    $bw.Write([int16]1); $bw.Write([int16]32)
    $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0)

    $rect = New-Object System.Drawing.Rectangle 0, 0, $w, $h
    $data = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $buf = New-Object byte[] ($data.Stride * $h)
    [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $buf, 0, $buf.Length)
    $stride = $data.Stride
    $bmp.UnlockBits($data)

    for ($y = $h - 1; $y -ge 0; $y--) { $bw.Write($buf, $y * $stride, $w * 4) }   # bottom-up BGRA
    $maskStride = [int][Math]::Ceiling($w / 32.0) * 4
    $bw.Write((New-Object byte[] ($maskStride * $h)))                                # AND mask unused (alpha wins)
    $bw.Flush()
    , $ms.ToArray()   # leading comma: return the byte[] itself, not its unrolled elements
}

function Get-PngBytes([System.Drawing.Bitmap]$bmp) {
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    , $ms.ToArray()
}

# Render every size.
$images = foreach ($s in $Sizes) {
    $bmp = New-IconBitmap $s
    [byte[]]$bytes = if ($s -ge 128) { Get-PngBytes $bmp } else { Get-DibBytes $bmp }
    [pscustomobject]@{ Size = $s; Bitmap = $bmp; Bytes = $bytes }
}

# Write the .ico: ICONDIR, ICONDIRENTRY[], image data.
$OutFile = [System.IO.Path]::GetFullPath($OutFile)
New-Item -ItemType Directory -Force -Path (Split-Path $OutFile) | Out-Null
$fs = [System.IO.File]::Create($OutFile)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([int16]0); $bw.Write([int16]1); $bw.Write([int16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($img in $images) {
    $dim = if ($img.Size -ge 256) { 0 } else { $img.Size }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([int16]1); $bw.Write([int16]32)
    $bw.Write([int]$img.Bytes.Length); $bw.Write([int]$offset)
    $offset += $img.Bytes.Length
}
foreach ($img in $images) { $bw.Write([byte[]]$img.Bytes) }
$bw.Dispose()
Write-Output "Wrote $OutFile ($($images.Count) sizes)"

# Optional preview sheet: every size on a light and a dark strip.
if ($PreviewFile) {
    $pad = 16
    [int]$width = $pad + ($Sizes | ForEach-Object { $_ + $pad } | Measure-Object -Sum).Sum
    [int]$rowH = 256 + 2 * $pad
    $sheet = New-Object System.Drawing.Bitmap ([int]$width), ([int]($rowH * 2))
    $g = [System.Drawing.Graphics]::FromImage($sheet)
    $g.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(0xF3, 0xF3, 0xF3))), 0, 0, $width, $rowH)
    $g.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(0x20, 0x20, 0x20))), 0, $rowH, $width, $rowH)
    foreach ($row in 0, 1) {
        $x = $pad
        foreach ($img in $images) {
            $g.DrawImageUnscaled($img.Bitmap, $x, $row * $rowH + $pad + (256 - $img.Size))
            $x += $img.Size + $pad
        }
    }
    $g.Dispose()
    $sheet.Save($PreviewFile, [System.Drawing.Imaging.ImageFormat]::Png)
    Write-Output "Wrote preview $PreviewFile"
}
