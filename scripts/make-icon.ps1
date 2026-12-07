# Draws the ScreenOff logo (laptop with a dark screen and a moon) and saves it as a multi-size icon.ico
Add-Type -AssemblyName System.Drawing

function New-LogoPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = $size / 256.0

    # Rounded-square background, blue -> purple gradient
    $r = 56 * $s; $bg = New-Object System.Drawing.Drawing2D.GraphicsPath
    $w = $size - 1
    $bg.AddArc(0, 0, $r, $r, 180, 90); $bg.AddArc($w - $r, 0, $r, $r, 270, 90)
    $bg.AddArc($w - $r, $w - $r, $r, $r, 0, 90); $bg.AddArc(0, $w - $r, $r, $r, 90, 90); $bg.CloseFigure()
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Point 0,0), (New-Object System.Drawing.Point $size,$size), ([System.Drawing.Color]::FromArgb(255,30,90,200)), ([System.Drawing.Color]::FromArgb(255,90,40,160))
    $g.FillPath($grad, $bg)

    $white = [System.Drawing.Color]::White
    # Laptop screen (bezel + black panel)
    $g.FillRectangle((New-Object System.Drawing.SolidBrush $white), [float](48*$s), [float](56*$s), [float](160*$s), [float](110*$s))
    $g.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255,12,14,24))), [float](58*$s), [float](66*$s), [float](140*$s), [float](90*$s))
    # Laptop base
    $g.FillRectangle((New-Object System.Drawing.SolidBrush $white), [float](30*$s), [float](172*$s), [float](196*$s), [float](18*$s))

    # Crescent moon on the black panel
    $moon = [System.Drawing.Color]::FromArgb(255,255,214,90)
    $g.FillEllipse((New-Object System.Drawing.SolidBrush $moon), [float](100*$s), [float](80*$s), [float](60*$s), [float](60*$s))
    $g.FillEllipse((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255,12,14,24))), [float](118*$s), [float](72*$s), [float](56*$s), [float](56*$s))

    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    return ,$ms.ToArray()
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = foreach ($sz in $sizes) { ,(New-LogoPng $sz) }

$out = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter $out
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]; $dim = if ($sz -ge 256) { 0 } else { $sz }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Flush()
[System.IO.File]::WriteAllBytes("$PSScriptRoot\..\assets\icon.ico", $out.ToArray())
[System.IO.File]::WriteAllBytes("$PSScriptRoot\..\assets\icon-preview.png", $pngs[-1])
Write-Host "Wrote assets\icon.ico"
