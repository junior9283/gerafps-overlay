# Cena animada em tela cheia sem bordas (simula um jogo) para validar o contador de FPS e gerar prints.
# Uso: powershell -STA -File tools\demo-scene.ps1 [-Seconds 60]
param([int]$Seconds = 60)
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase

$w = New-Object System.Windows.Window
$w.WindowStyle = 'None'; $w.ResizeMode = 'NoResize'; $w.WindowState = 'Maximized'; $w.Topmost = $false
$w.Title = 'GeraFPS Demo Scene'
$canvas = New-Object System.Windows.Controls.Canvas
$bg = New-Object System.Windows.Media.LinearGradientBrush
$bg.StartPoint = '0,0'; $bg.EndPoint = '1,1'
$bg.GradientStops.Add((New-Object System.Windows.Media.GradientStop ([System.Windows.Media.Color]::FromRgb(10, 14, 32)), 0))
$bg.GradientStops.Add((New-Object System.Windows.Media.GradientStop ([System.Windows.Media.Color]::FromRgb(36, 18, 60)), 0.55))
$bg.GradientStops.Add((New-Object System.Windows.Media.GradientStop ([System.Windows.Media.Color]::FromRgb(6, 48, 72)), 1))
$canvas.Background = $bg
$w.Content = $canvas

# Horizonte em perspectiva (linhas de grade)
$gridPen = [System.Windows.Media.Color]::FromArgb(70, 127, 212, 255)
for ($i = -20; $i -le 20; $i++) {
    $l = New-Object System.Windows.Shapes.Line
    $l.X1 = 960; $l.Y1 = 620; $l.X2 = 960 + $i * 160; $l.Y2 = 1100
    $l.Stroke = New-Object System.Windows.Media.SolidColorBrush $gridPen; $l.StrokeThickness = 1
    [void]$canvas.Children.Add($l)
}
$hLines = @()
for ($i = 0; $i -lt 10; $i++) {
    $l = New-Object System.Windows.Shapes.Line
    $l.X1 = 0; $l.X2 = 1920; $l.Stroke = New-Object System.Windows.Media.SolidColorBrush $gridPen; $l.StrokeThickness = 1
    [void]$canvas.Children.Add($l); $hLines += $l
}
# Sol
$sun = New-Object System.Windows.Shapes.Ellipse
$sun.Width = 340; $sun.Height = 340
$sunBrush = New-Object System.Windows.Media.RadialGradientBrush
$sunBrush.GradientStops.Add((New-Object System.Windows.Media.GradientStop ([System.Windows.Media.Color]::FromRgb(255, 200, 90)), 0))
$sunBrush.GradientStops.Add((New-Object System.Windows.Media.GradientStop ([System.Windows.Media.Color]::FromArgb(0, 255, 80, 140)), 1))
$sun.Fill = $sunBrush
[System.Windows.Controls.Canvas]::SetLeft($sun, 790); [System.Windows.Controls.Canvas]::SetTop($sun, 330)
[void]$canvas.Children.Add($sun)
# Orbes animados
$rand = New-Object System.Random 7
$orbs = @()
for ($i = 0; $i -lt 40; $i++) {
    $e = New-Object System.Windows.Shapes.Ellipse
    $size = 6 + $rand.Next(26); $e.Width = $size; $e.Height = $size
    $c = if ($i % 2) { [System.Windows.Media.Color]::FromArgb(200, 127, 212, 255) } else { [System.Windows.Media.Color]::FromArgb(200, 255, 120, 200) }
    $e.Fill = New-Object System.Windows.Media.SolidColorBrush $c
    [void]$canvas.Children.Add($e)
    $orbs += [pscustomobject]@{ E = $e; X = $rand.NextDouble() * 1920; Y = $rand.NextDouble() * 600; S = 1 + $rand.NextDouble() * 4; P = $rand.NextDouble() * 6.28 }
}
$label = New-Object System.Windows.Controls.TextBlock
$label.Text = 'Cena de demonstração / Demo scene'; $label.FontSize = 18
$label.Foreground = New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.Color]::FromArgb(150, 255, 255, 255))
[System.Windows.Controls.Canvas]::SetRight($label, 30); [System.Windows.Controls.Canvas]::SetBottom($label, 24)
[void]$canvas.Children.Add($label)

$sw = [System.Diagnostics.Stopwatch]::StartNew()
[System.Windows.Media.CompositionTarget]::add_Rendering({
    $t = $sw.Elapsed.TotalSeconds
    foreach ($o in $orbs) {
        $x = ($o.X + $t * 60 * $o.S) % 1960 - 20
        [System.Windows.Controls.Canvas]::SetLeft($o.E, $x)
        [System.Windows.Controls.Canvas]::SetTop($o.E, $o.Y + [Math]::Sin($t * 2 + $o.P) * 30)
    }
    for ($i = 0; $i -lt $hLines.Count; $i++) {
        $f = (($i + ($t * 0.8) % 1) / $hLines.Count)
        $y = 620 + 480 * $f * $f
        $hLines[$i].Y1 = $y; $hLines[$i].Y2 = $y
    }
    if ($t -gt $Seconds) { $w.Close() }
})
$w.Add_Loaded({ $w.Activate() })
[void]$w.ShowDialog()
