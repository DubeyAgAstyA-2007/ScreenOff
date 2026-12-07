# Generates 24bpp wizard artwork next to this script: banner.bmp (493x58) and dialog.bmp (493x312).
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Drawing

$accent = [System.Drawing.Color]::FromArgb(255, 0xFF, 0xD6, 0x5A)
$bannerPath = Join-Path $PSScriptRoot 'banner.bmp'
$dialogPath = Join-Path $PSScriptRoot 'dialog.bmp'
$iconPath = Join-Path $PSScriptRoot '..\assets\icon.ico'
$exePath = Join-Path $PSScriptRoot '..\ScreenOff.exe'

function New-BannerBitmap {
    $bmp = $null
    $g = $null
    $icon = $null
    $diagBrush = $null
    $glowPath = $null
    $glowBrush = $null
    try {
        $bmp = New-Object System.Drawing.Bitmap(493, 58, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.Clear([System.Drawing.Color]::White)

        # Keep the left ~400px pure white for dark wizard title text; place a soft diagonal glow on the right.
        $diagRect = New-Object System.Drawing.Rectangle(360, 0, 133, 58)
        $diagBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            (New-Object System.Drawing.Point(360, 0)),
            (New-Object System.Drawing.Point(493, 58)),
            [System.Drawing.Color]::FromArgb(0, $accent),
            [System.Drawing.Color]::FromArgb(75, $accent)
        )
        $blend = New-Object System.Drawing.Drawing2D.ColorBlend(3)
        $blend.Colors = @(
            [System.Drawing.Color]::FromArgb(0, $accent),
            [System.Drawing.Color]::FromArgb(55, $accent),
            [System.Drawing.Color]::FromArgb(85, $accent)
        )
        $blend.Positions = @([float]0.0, [float]0.6, [float]1.0)
        $diagBrush.InterpolationColors = $blend
        $g.FillRectangle($diagBrush, $diagRect)

        $glowPath = New-Object System.Drawing.Drawing2D.GraphicsPath
        $glowPath.AddEllipse(405, -14, 116, 86)
        $glowBrush = New-Object System.Drawing.Drawing2D.PathGradientBrush($glowPath)
        $glowBrush.CenterColor = [System.Drawing.Color]::FromArgb(95, $accent)
        $glowBrush.SurroundColors = @([System.Drawing.Color]::FromArgb(0, $accent))
        $g.FillEllipse($glowBrush, 405, -14, 116, 86)

        # icon.ico holds PNG frames, which System.Drawing.Icon draws as noise: decode the largest (last) frame as a PNG.
        $ico = [IO.File]::ReadAllBytes($iconPath); $last = 6 + 16 * ([BitConverter]::ToUInt16($ico, 4) - 1)
        $len = [BitConverter]::ToInt32($ico, $last + 8); $off = [BitConverter]::ToInt32($ico, $last + 12)
        $icon = [System.Drawing.Image]::FromStream((New-Object IO.MemoryStream($ico, $off, $len)))
        $iconRect = New-Object System.Drawing.Rectangle(439, 5, 48, 48)
        $g.DrawImage($icon, $iconRect)

        $bmp.Save($bannerPath, [System.Drawing.Imaging.ImageFormat]::Bmp)
    } finally {
        if ($icon) { $icon.Dispose() }
        if ($glowBrush) { $glowBrush.Dispose() }
        if ($glowPath) { $glowPath.Dispose() }
        if ($diagBrush) { $diagBrush.Dispose() }
        if ($g) { $g.Dispose() }
        if ($bmp) { $bmp.Dispose() }
    }
}

function New-DialogBitmap {
    $cover = $null
    $bmp = $null
    $g = $null
    try {
        $asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exePath))
        $steamArtType = $asm.GetType('SteamArt')
        if (-not $steamArtType) {
            $steamArtType = $asm.GetTypes() | Where-Object { $_.Name -eq 'SteamArt' } | Select-Object -First 1
        }
        if (-not $steamArtType) { throw 'SteamArt class not found in ScreenOff.exe' }

        $flags = [Reflection.BindingFlags]'Static,Public,NonPublic'
        $drawMethod = $steamArtType.GetMethod('Draw', $flags, $null, @([int], [System.Drawing.Color]), $null)
        if (-not $drawMethod) { throw 'SteamArt.Draw(int, Color) method not found' }

        $cover = $drawMethod.Invoke($null, @([int]0, $accent))
        if (-not $cover) { throw 'SteamArt.Draw returned null' }

        $panelW = 164.0
        $panelH = 312.0
        $srcW = [double]$cover.Width
        $srcH = [double]$cover.Height
        $scale = [Math]::Max($panelW / $srcW, $panelH / $srcH)
        $cropW = $panelW / $scale
        $cropH = $panelH / $scale
        $srcX = ($srcW - $cropW) / 2.0
        $srcY = ($srcH - $cropH) / 2.0

        $bmp = New-Object System.Drawing.Bitmap(493, 312, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $g.Clear([System.Drawing.Color]::White)

        $panelRect = New-Object System.Drawing.Rectangle(0, 0, 164, 312)
        $g.SetClip($panelRect)
        $destRect = New-Object System.Drawing.RectangleF([float]0, [float]0, [float]$panelW, [float]$panelH)
        $srcRect = New-Object System.Drawing.RectangleF([float]$srcX, [float]$srcY, [float]$cropW, [float]$cropH)
        $g.DrawImage($cover, $destRect, $srcRect, [System.Drawing.GraphicsUnit]::Pixel)
        $g.ResetClip()

        $bmp.Save($dialogPath, [System.Drawing.Imaging.ImageFormat]::Bmp)
    } finally {
        if ($cover) { $cover.Dispose() }
        if ($g) { $g.Dispose() }
        if ($bmp) { $bmp.Dispose() }
    }
}

try {
    New-BannerBitmap
    New-DialogBitmap
} catch {
    Write-Error $_
    exit 1
}
