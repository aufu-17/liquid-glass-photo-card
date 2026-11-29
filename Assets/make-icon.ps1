Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$outIco = Join-Path $PSScriptRoot 'app.ico'
$sizes = @(16, 24, 32, 48, 64, 128, 256)
$master = 512

function New-MasterBitmap {
    $bmp = New-Object System.Drawing.Bitmap($master, $master, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    # Rounded-square background gradient
    $rect = New-Object System.Drawing.RectangleF(18, 18, ($master - 36), ($master - 36))
    $radius = 112.0
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $radius * 2
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
    $path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
    $path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
    $path.CloseFigure()

    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(255, 18, 28, 51), [System.Drawing.Color]::FromArgb(255, 8, 12, 23), 55.0)
    $blend = New-Object System.Drawing.Drawing2D.ColorBlend
    $blend.Colors = @(
        [System.Drawing.Color]::FromArgb(255, 41, 86, 122),
        [System.Drawing.Color]::FromArgb(255, 21, 31, 58),
        [System.Drawing.Color]::FromArgb(255, 9, 13, 26)
    )
    $blend.Positions = @(0.0, 0.55, 1.0)
    $bg.InterpolationColors = $blend
    $g.FillPath($bg, $path)

    # Glass frame
    $inner = New-Object System.Drawing.RectangleF(46, 46, ($master - 92), ($master - 92))
    $innerRadius = 88.0
    $glassPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $id = $innerRadius * 2
    $glassPath.AddArc($inner.X, $inner.Y, $id, $id, 180, 90)
    $glassPath.AddArc($inner.Right - $id, $inner.Y, $id, $id, 270, 90)
    $glassPath.AddArc($inner.Right - $id, $inner.Bottom - $id, $id, $id, 0, 90)
    $glassPath.AddArc($inner.X, $inner.Bottom - $id, $id, $id, 90, 90)
    $glassPath.CloseFigure()

    $glassBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($inner, [System.Drawing.Color]::FromArgb(72, 255, 255, 255), [System.Drawing.Color]::FromArgb(15, 255, 255, 255), 40.0)
    $g.FillPath($glassBrush, $glassPath)

    # Sun
    $sunBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.RectangleF(300, 118, 124, 124)), [System.Drawing.Color]::FromArgb(255, 255, 246, 205), [System.Drawing.Color]::FromArgb(255, 255, 197, 120), 90.0)
    $g.FillEllipse($sunBrush, 318, 132, 92, 92)

    # Mountain layers
    $mountainBack = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(150, 202, 240, 255))
    $mountainFront = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(242, 247, 250, 255))
    $g.FillPolygon($mountainBack, [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF(90, 388)),
        (New-Object System.Drawing.PointF(205, 238)),
        (New-Object System.Drawing.PointF(300, 346)),
        (New-Object System.Drawing.PointF(364, 278)),
        (New-Object System.Drawing.PointF(436, 384))
    ))
    $g.FillPolygon($mountainFront, [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF(78, 408)),
        (New-Object System.Drawing.PointF(185, 302)),
        (New-Object System.Drawing.PointF(268, 384)),
        (New-Object System.Drawing.PointF(324, 330)),
        (New-Object System.Drawing.PointF(440, 408))
    ))

    # Snow caps
    $snow = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(235, 255, 255, 255))
    $g.FillPolygon($snow, [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF(168, 287)),
        (New-Object System.Drawing.PointF(205, 238)),
        (New-Object System.Drawing.PointF(243, 290)),
        (New-Object System.Drawing.PointF(215, 275)),
        (New-Object System.Drawing.PointF(198, 292))
    ))

    # Glass highlight and border
    $highlight = New-Object System.Drawing.Pen((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(150, 255, 255, 255))), 3.0)
    $g.DrawPath($highlight, $glassPath)
    $outerPen = New-Object System.Drawing.Pen((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(95, 255, 255, 255))), 2.0)
    $g.DrawPath($outerPen, $path)

    # Caption bar
    $captionBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(115, 255, 255, 255))
    $g.FillRectangle($captionBrush, 134, 438, 244, 6)

    $g.Dispose()
    return $bmp
}

$masterBmp = New-MasterBitmap
$pngBytes = @{}
foreach ($size in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.DrawImage($masterBmp, 0, 0, $size, $size)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBytes[$size] = $ms.ToArray()
    $ms.Dispose()
    $bmp.Dispose()
}
$masterBmp.Dispose()

# Build a PNG-based ICO (supported by Windows Vista+ and the .NET SDK)
$fs = [System.IO.File]::Create($outIco)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0)      # reserved
$bw.Write([UInt16]1)      # type icon
$bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
foreach ($size in $sizes) {
    $data = $pngBytes[$size]
    $bw.Write([byte]($(if ($size -ge 256) { 0 } else { $size })))
    $bw.Write([byte]($(if ($size -ge 256) { 0 } else { $size })))
    $bw.Write([byte]0)    # palette
    $bw.Write([byte]0)    # reserved
    $bw.Write([UInt16]1)  # planes
    $bw.Write([UInt16]32) # bpp
    $bw.Write([UInt32]$data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($size in $sizes) { $bw.Write($pngBytes[$size]) }
$bw.Flush()
$bw.Close()
$fs.Close()

Write-Host "Icon written: $outIco ($([Math]::Round((Get-Item $outIco).Length/1KB)) KB)"
