# Gera src/GeraFps/Assets/app.ico (PNG embutido em 16, 32, 48 e 256 px).
param([string]$Out = "$PSScriptRoot\..\src\GeraFps\Assets\app.ico")
Add-Type -AssemblyName System.Drawing

function New-IconPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
    $r = [int]($size * 0.18); $d = $r * 2; $s = $size - 1
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, $d, $d, 180, 90); $path.AddArc($s - $d, 0, $d, $d, 270, 90)
    $path.AddArc($s - $d, $s - $d, $d, $d, 0, 90); $path.AddArc(0, $s - $d, $d, $d, 90, 90); $path.CloseFigure()
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Point 0, 0), (New-Object System.Drawing.Point $size, $size), ([System.Drawing.Color]::FromArgb(255, 20, 24, 34)), ([System.Drawing.Color]::FromArgb(255, 12, 70, 110))
    $g.FillPath($bg, $path)
    # Linha de "frametime"
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 127, 212, 255)), ([Math]::Max(1, $size / 16))
    $pts = @(0.12, 0.70), (0.30, 0.62), (0.42, 0.78), (0.58, 0.55), (0.72, 0.66), (0.88, 0.48) | ForEach-Object { New-Object System.Drawing.PointF ($_[0] * $size), ($_[1] * $size) }
    $g.DrawLines($pen, [System.Drawing.PointF[]]$pts)
    $font = New-Object System.Drawing.Font 'Segoe UI', ([float]($size * 0.30)), ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
    $fmt = New-Object System.Drawing.StringFormat; $fmt.Alignment = 'Center'
    $g.DrawString('FPS', $font, [System.Drawing.Brushes]::White, (New-Object System.Drawing.RectangleF 0, ($size * 0.08), $size, ($size * 0.45)), $fmt)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream; $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    return , $ms.ToArray()
}

$sizes = 16, 32, 48, 256
$images = $sizes | ForEach-Object { , (New-IconPng $_) }
$fs = [System.IO.File]::Create($Out); $w = New-Object System.IO.BinaryWriter $fs
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32); $w.Write([UInt32]$images[$i].Length); $w.Write([UInt32]$offset)
    $offset += $images[$i].Length
}
$images | ForEach-Object { $w.Write($_) }
$w.Dispose()
Write-Host "Ícone gerado: $Out"
