Add-Type -AssemblyName System.Drawing

$assets = Join-Path $PSScriptRoot "..\Assets"
New-Item -ItemType Directory -Force -Path $assets | Out-Null

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$pngFiles = New-Object System.Collections.Generic.List[string]

function Add-RoundedRectangle {
    param(
        [System.Drawing.Drawing2D.GraphicsPath]$Path,
        [float]$X,
        [float]$Y,
        [float]$Width,
        [float]$Height,
        [float]$Radius
    )

    $Path.AddArc($X, $Y, $Radius, $Radius, 180, 90)
    $Path.AddArc($X + $Width - $Radius, $Y, $Radius, $Radius, 270, 90)
    $Path.AddArc($X + $Width - $Radius, $Y + $Height - $Radius, $Radius, $Radius, 0, 90)
    $Path.AddArc($X, $Y + $Height - $Radius, $Radius, $Radius, 90, 90)
    $Path.CloseFigure()
}

function New-IconBitmap {
    param([int]$Size, [string]$Path)

    $bitmap = New-Object System.Drawing.Bitmap $Size, $Size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $graphics.Clear([System.Drawing.Color]::Transparent)
    $graphics.ScaleTransform(($Size / 256.0), ($Size / 256.0))

    $card = New-Object System.Drawing.Drawing2D.GraphicsPath
    Add-RoundedRectangle -Path $card -X 16 -Y 16 -Width 224 -Height 224 -Radius 56
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.Rectangle 0, 0, 256, 256),
        [System.Drawing.Color]::FromArgb(255, 17, 109, 110),
        [System.Drawing.Color]::FromArgb(255, 41, 156, 137),
        45
    )
    $graphics.FillPath($bg, $card)

    $highlight = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(42, 255, 255, 255))
    $graphics.FillEllipse($highlight, 36, 28, 112, 76)

    $trackPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(86, 255, 255, 255)), 24
    $trackPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $trackPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $graphics.DrawArc($trackPen, 58, 60, 140, 140, 42, 252)

    $arrowPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), 28
    $arrowPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $arrowPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $graphics.DrawArc($arrowPen, 58, 60, 140, 140, 210, 224)

    $arrowBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
    $arrowHead = New-Object System.Drawing.Drawing2D.GraphicsPath
    $arrowHead.AddPolygon(@(
        (New-Object System.Drawing.PointF 184, 56),
        (New-Object System.Drawing.PointF 218, 54),
        (New-Object System.Drawing.PointF 204, 88)
    ))
    $graphics.FillPath($arrowBrush, $arrowHead)

    $trayBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(245, 248, 252, 252))
    $tray = New-Object System.Drawing.Drawing2D.GraphicsPath
    $tray.AddArc(76, 164, 104, 104, 0, 180)
    $tray.AddLine(76, 216, 180, 216)
    $tray.CloseFigure()
    $graphics.FillPath($trayBrush, $tray)

    $checkPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 17, 109, 110)), 20
    $checkPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $checkPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $graphics.DrawLines($checkPen, @(
        (New-Object System.Drawing.PointF 96, 194),
        (New-Object System.Drawing.PointF 120, 216),
        (New-Object System.Drawing.PointF 164, 172)
    ))

    $bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose()
    $bitmap.Dispose()
}

foreach ($size in $sizes) {
    $path = Join-Path $assets "update-my-apps-$size.png"
    New-IconBitmap -Size $size -Path $path
    $pngFiles.Add($path)
}

$icoPath = Join-Path $assets "update-my-apps.ico"
$stream = [System.IO.File]::Create($icoPath)
$writer = New-Object System.IO.BinaryWriter $stream
$writer.Write([UInt16]0)
$writer.Write([UInt16]1)
$writer.Write([UInt16]$pngFiles.Count)

$imageBytes = @()
$offset = 6 + (16 * $pngFiles.Count)
foreach ($file in $pngFiles) {
    $bytes = [System.IO.File]::ReadAllBytes($file)
    $size = [int][System.IO.Path]::GetFileNameWithoutExtension($file).Split("-")[-1]
    $imageBytes += ,$bytes
    if ($size -eq 256) {
        $writer.Write([byte]0)
        $writer.Write([byte]0)
    }
    else {
        $writer.Write([byte]$size)
        $writer.Write([byte]$size)
    }
    $writer.Write([byte]0)
    $writer.Write([byte]0)
    $writer.Write([UInt16]1)
    $writer.Write([UInt16]32)
    $writer.Write([UInt32]$bytes.Length)
    $writer.Write([UInt32]$offset)
    $offset += $bytes.Length
}

foreach ($bytes in $imageBytes) {
    $writer.Write($bytes)
}

$writer.Dispose()
$stream.Dispose()
Write-Host "Created $icoPath"
