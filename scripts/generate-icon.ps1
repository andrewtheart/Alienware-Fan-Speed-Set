param(
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $PSScriptRoot '..\src\FanSpeedSet\Assets'
}
Add-Type -AssemblyName System.Drawing

function New-FanSpeedBitmap {
    param([int]$Size)

    $bitmap = [System.Drawing.Bitmap]::new(
        $Size,
        $Size,
        [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.Clear([System.Drawing.Color]::Transparent)
    $graphics.ScaleTransform($Size / 256.0, $Size / 256.0)

    $dark = [System.Drawing.Color]::FromArgb(255, 14, 18, 16)
    $badgeDark = [System.Drawing.Color]::FromArgb(255, 8, 11, 10)
    $accent = [System.Drawing.Color]::FromArgb(255, 69, 214, 181)
    $highlight = [System.Drawing.Color]::FromArgb(255, 173, 244, 226)

    $darkBrush = [System.Drawing.SolidBrush]::new($dark)
    $badgeBrush = [System.Drawing.SolidBrush]::new($badgeDark)
    $accentBrush = [System.Drawing.SolidBrush]::new($accent)
    $highlightBrush = [System.Drawing.SolidBrush]::new($highlight)
    $eyeBrush = [System.Drawing.SolidBrush]::new($dark)
    $shadowBrush = [System.Drawing.SolidBrush]::new(
        [System.Drawing.Color]::FromArgb(150, 0, 0, 0))
    $fanBorder = [System.Drawing.Pen]::new($accent, 8)
    $badgeBorder = [System.Drawing.Pen]::new($accent, 6)

    try {
        # Leave the lower-right corner available for the overlapping badge.
        $graphics.FillEllipse($darkBrush, 9, 9, 210, 210)
        $graphics.DrawEllipse($fanBorder, 13, 13, 202, 202)

        $fanCenterX = 114.0
        $fanCenterY = 114.0
        for ($index = 0; $index -lt 4; $index++) {
            $graphics.ResetTransform()
            $graphics.ScaleTransform($Size / 256.0, $Size / 256.0)
            $graphics.TranslateTransform($fanCenterX, $fanCenterY)
            $graphics.RotateTransform($index * 90)

            $blade = [System.Drawing.Drawing2D.GraphicsPath]::new()
            try {
                $blade.AddBezier(8, -12, 11, -67, 60, -74, 65, -38)
                $blade.AddBezier(65, -38, 61, -14, 31, 9, 8, -12)
                $blade.CloseFigure()
                $graphics.FillPath($accentBrush, $blade)
            }
            finally {
                $blade.Dispose()
            }
        }

        $graphics.ResetTransform()
        $graphics.ScaleTransform($Size / 256.0, $Size / 256.0)
        $graphics.FillEllipse($highlightBrush, 88, 88, 52, 52)

        # Offset alien badge overlapping the fan at the lower-right.
        $graphics.FillEllipse($shadowBrush, 137, 141, 111, 111)
        $graphics.FillEllipse($badgeBrush, 133, 133, 111, 111)
        $graphics.DrawEllipse($badgeBorder, 136, 136, 105, 105)

        $alienHead = [System.Drawing.Drawing2D.GraphicsPath]::new()
        try {
            $alienHead.StartFigure()
            $alienHead.AddBezier(188, 151, 166, 152, 153, 166, 157, 187)
            $alienHead.AddBezier(157, 187, 160, 207, 176, 224, 188, 231)
            $alienHead.AddBezier(188, 231, 201, 224, 216, 207, 220, 187)
            $alienHead.AddBezier(220, 187, 223, 166, 210, 152, 188, 151)
            $alienHead.CloseFigure()
            $graphics.FillPath($highlightBrush, $alienHead)
        }
        finally {
            $alienHead.Dispose()
        }

        $leftEye = [System.Drawing.PointF[]]@(
            [System.Drawing.PointF]::new(166, 183),
            [System.Drawing.PointF]::new(182, 188),
            [System.Drawing.PointF]::new(176, 198),
            [System.Drawing.PointF]::new(165, 191))
        $rightEye = [System.Drawing.PointF[]]@(
            [System.Drawing.PointF]::new(210, 183),
            [System.Drawing.PointF]::new(194, 188),
            [System.Drawing.PointF]::new(200, 198),
            [System.Drawing.PointF]::new(211, 191))
        $graphics.FillPolygon($eyeBrush, $leftEye)
        $graphics.FillPolygon($eyeBrush, $rightEye)
    }
    finally {
        $graphics.Dispose()
        $darkBrush.Dispose()
        $badgeBrush.Dispose()
        $accentBrush.Dispose()
        $highlightBrush.Dispose()
        $eyeBrush.Dispose()
        $shadowBrush.Dispose()
        $fanBorder.Dispose()
        $badgeBorder.Dispose()
    }

    return $bitmap
}

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$frames = [System.Collections.Generic.List[byte[]]]::new()
foreach ($size in $sizes) {
    $bitmap = New-FanSpeedBitmap -Size $size
    try {
        $stream = [System.IO.MemoryStream]::new()
        try {
            $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
            $frames.Add($stream.ToArray())
        }
        finally {
            $stream.Dispose()
        }

        if ($size -eq 256) {
            $bitmap.Save(
                (Join-Path $OutputDirectory 'FanSpeedSet.png'),
                [System.Drawing.Imaging.ImageFormat]::Png)
        }
    }
    finally {
        $bitmap.Dispose()
    }
}

$iconPath = Join-Path $OutputDirectory 'FanSpeedSet.ico'
$file = [System.IO.File]::Open($iconPath, [System.IO.FileMode]::Create)
$writer = [System.IO.BinaryWriter]::new($file)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$frames.Count)

    $offset = 6 + (16 * $frames.Count)
    for ($index = 0; $index -lt $frames.Count; $index++) {
        if ($sizes[$index] -eq 256) {
            $sizeByte = [byte]0
        }
        else {
            $sizeByte = [byte]$sizes[$index]
        }

        $writer.Write($sizeByte)
        $writer.Write($sizeByte)
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$frames[$index].Length)
        $writer.Write([uint32]$offset)
        $offset += $frames[$index].Length
    }

    foreach ($frame in $frames) {
        $writer.Write($frame)
    }
}
finally {
    $writer.Dispose()
    $file.Dispose()
}

Get-Item (
    Join-Path $OutputDirectory 'FanSpeedSet.png'),
    $iconPath |
    Select-Object Name, Length, LastWriteTime