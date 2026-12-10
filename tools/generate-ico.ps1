$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$outPath = Join-Path $PSScriptRoot '..\src\SoGs\Assets\app.ico'
$sizes = @(16, 24, 32, 48, 64, 256)
$pngBlobs = New-Object System.Collections.ArrayList

foreach ($size in $sizes) {
    $bmp = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    [float]$s = $size / 32.0
    [float]$bgMargin = 1.5 * $s
    [float]$bgSpan = $size - (2.0 * $bgMargin)
    $bgRect = [System.Drawing.RectangleF]::new($bgMargin, $bgMargin, $bgSpan, $bgSpan)

    $bgBrush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        [System.Drawing.PointF]::new(0, 0),
        [System.Drawing.PointF]::new([float]$size, [float]$size),
        [System.Drawing.Color]::FromArgb(245, 34, 27, 21),
        [System.Drawing.Color]::FromArgb(245, 16, 13, 11)
    )
    $g.FillEllipse($bgBrush, $bgRect)

    [float]$ringW = [Math]::Max(1.0, 1.15 * $s)
    $ringPen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(160, 245, 190, 65), $ringW)
    $g.DrawEllipse($ringPen, $bgRect)

    [System.Drawing.PointF[]]$pts = @(
        [System.Drawing.PointF]::new([float](21.5 * $s), [float](4.0 * $s)),
        [System.Drawing.PointF]::new([float](7.8 * $s),  [float](16.6 * $s)),
        [System.Drawing.PointF]::new([float](15.2 * $s), [float](16.6 * $s)),
        [System.Drawing.PointF]::new([float](10.6 * $s), [float](28.0 * $s)),
        [System.Drawing.PointF]::new([float](24.4 * $s), [float](15.2 * $s)),
        [System.Drawing.PointF]::new([float](17.0 * $s), [float](15.2 * $s))
    )
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddPolygon($pts)

    $boltBrush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        [System.Drawing.PointF]::new([float](21 * $s), [float](4 * $s)),
        [System.Drawing.PointF]::new([float](11 * $s), [float](28 * $s)),
        [System.Drawing.Color]::FromArgb(255, 255, 245, 214),
        [System.Drawing.Color]::FromArgb(255, 190, 126, 24)
    )
    $blend = [System.Drawing.Drawing2D.ColorBlend]::new(3)
    $blend.Colors = [System.Drawing.Color[]]@(
        [System.Drawing.Color]::FromArgb(255, 255, 245, 214),
        [System.Drawing.Color]::FromArgb(255, 245, 190, 65),
        [System.Drawing.Color]::FromArgb(255, 184, 118, 22)
    )
    $blend.Positions = [float[]]@(0.0, 0.42, 1.0)
    $boltBrush.InterpolationColors = $blend

    $g.FillPath($boltBrush, $path)

    [float]$strokeW = [Math]::Max(0.6, 0.75 * $s)
    $strokePen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(190, 255, 248, 224), $strokeW)
    $strokePen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $g.DrawPath($strokePen, $path)

    $ms = [System.IO.MemoryStream]::new()
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    [void]$pngBlobs.Add(@($size, $ms.ToArray()))

    $ms.Dispose(); $strokePen.Dispose(); $boltBrush.Dispose(); $path.Dispose()
    $ringPen.Dispose(); $bgBrush.Dispose(); $g.Dispose(); $bmp.Dispose()
}

$fs = [System.IO.File]::Create($outPath)
$bw = [System.IO.BinaryWriter]::new($fs)
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$pngBlobs.Count)

[UInt32]$offset = 6 + (16 * $pngBlobs.Count)
foreach ($entry in $pngBlobs) {
    $sz = [int]$entry[0]
    $bytes = [byte[]]$entry[1]
    $dim = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
    $bw.Write($dim)
    $bw.Write($dim)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$bytes.Length)
    $bw.Write([UInt32]$offset)
    $offset += [UInt32]$bytes.Length
}
foreach ($entry in $pngBlobs) {
    $bw.Write([byte[]]$entry[1])
}
$bw.Flush(); $bw.Dispose(); $fs.Dispose()
Write-Output "Generated $outPath ($((Get-Item $outPath).Length) bytes)"
