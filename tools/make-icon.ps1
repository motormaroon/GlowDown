# Draws GlowDown.ico: a white crescent on a dark rounded square, at the sizes Windows
# uses (16 to 256 px), each stored as PNG inside the .ico. Run it after changing the design.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$pngs = foreach ($size in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $u = $size / 32.0
    # Background: near-black, rounded, with a faint edge so it shows on a dark taskbar.
    $r = 7 * $u; $d = 2 * $r; $w = $size - 1
    $bg = New-Object System.Drawing.Drawing2D.GraphicsPath
    $bg.AddArc(0, 0, $d, $d, 180, 90); $bg.AddArc($w - $d, 0, $d, $d, 270, 90)
    $bg.AddArc($w - $d, $w - $d, $d, $d, 0, 90); $bg.AddArc(0, $w - $d, $d, $d, 90, 90); $bg.CloseFigure()
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0x16, 0x16, 0x18))), $bg)
    if ($size -ge 24) { $pen = New-Object System.Drawing.Pen -ArgumentList ([System.Drawing.Color]::FromArgb(255, 0x4A, 0x4A, 0x50)), ([float][Math]::Max(1, $u * 0.4)); $g.DrawPath($pen, $bg) }
    # The crescent: the same shape as the tray icon, a little smaller.
    $moon = New-Object System.Drawing.Drawing2D.GraphicsPath; $moon.AddEllipse(5 * $u, 5 * $u, 22 * $u, 22 * $u)
    $bite = New-Object System.Drawing.Drawing2D.GraphicsPath; $bite.AddEllipse(12.5 * $u, 0.5 * $u, 20 * $u, 20 * $u)
    $region = New-Object System.Drawing.Region $moon; $region.Exclude($bite)
    $g.FillRegion((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0xF2, 0xF2, 0xF2))), $region)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream; $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    , $ms.ToArray()
}
$out = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter $out
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $b = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([byte]$b); $bw.Write([byte]$b); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32); $bw.Write([UInt32]$pngs[$i].Length); $bw.Write([UInt32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
[System.IO.File]::WriteAllBytes((Join-Path (Split-Path $PSScriptRoot -Parent) 'GlowDown.ico'), $out.ToArray())
'Wrote GlowDown.ico'
