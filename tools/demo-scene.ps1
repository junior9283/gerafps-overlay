# Cena animada em tela cheia sem bordas (simula um jogo) para validar o contador de FPS e gerar prints.
# Uso: powershell -STA -File tools\demo-scene.ps1 [-Seconds 60] [-FrameGen | -ReflexFrameGen]
# Simulam geração de quadros 2x; o overlay deve mostrar metade dos FPS como reais e metade como gerados.
# -FrameGen: marca um frame em cada dois como gerado no provedor ETW Intel-PresentMon (como FSR FG e XeSS-FG).
# -ReflexFrameGen: emite o marcador PresentStart do Reflex (PCL) só em um frame a cada dois, como um jogo
#   com DLSS FG (os gerados não têm marcador); o overlay mostra os valores estimados, com "~".
param([int]$Seconds = 60, [switch]$FrameGen, [switch]$ReflexFrameGen)
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
if ($FrameGen -or $ReflexFrameGen) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class FrameTypeEtw
{
    [StructLayout(LayoutKind.Sequential)]
    struct EventDescriptor { public ushort Id; public byte Version, Channel, Level, Opcode; public ushort Task; public ulong Keyword; }
    [StructLayout(LayoutKind.Sequential)]
    struct EventDataDescriptor { public ulong Ptr; public uint Size, Reserved; }
    [DllImport("advapi32.dll")] static extern uint EventRegister(ref Guid provider, IntPtr callback, IntPtr context, out long handle);
    [DllImport("advapi32.dll")] static extern unsafe uint EventWrite(long handle, ref EventDescriptor descriptor, uint count, EventDataDescriptor* data);

    static long _handle, _pcl;
    static uint _frame;
    static ulong _pclFrame;
    // TraceLogging: metadados do provedor e do evento PCLStatsEvent(Marker uint32, FrameID uint64).
    static readonly byte[] PclProvider = Meta(new byte[0], "GeraFPS-Demo-PCL");
    static readonly byte[] PclEvent = Meta(new byte[] { 0 }, "PCLStatsEvent", "Marker", 8, "FrameID", 10);

    public static void Register()
    {
        var provider = new Guid("ECAA4712-4644-442F-B94C-A32F6CF8A499"); // Intel-PresentMon
        EventRegister(ref provider, IntPtr.Zero, IntPtr.Zero, out _handle);
        var pcl = new Guid("0D216F06-82A6-4D49-BC4F-8F38AE56EFAB"); // Nvidia-PCL (Reflex)
        EventRegister(ref pcl, IntPtr.Zero, IntPtr.Zero, out _pcl);
    }

    /// <summary>Bloco de metadados TraceLogging: UINT16 tamanho, prefixo, nome e campos (nome + InType).</summary>
    static byte[] Meta(byte[] prefix, string name, params object[] fields)
    {
        var bytes = new System.Collections.Generic.List<byte> { 0, 0 };
        bytes.AddRange(prefix);
        bytes.AddRange(System.Text.Encoding.UTF8.GetBytes(name + "\0"));
        for (int i = 0; i < fields.Length; i += 2)
        {
            bytes.AddRange(System.Text.Encoding.UTF8.GetBytes((string)fields[i] + "\0"));
            bytes.Add(Convert.ToByte(fields[i + 1]));
        }
        bytes[0] = (byte)bytes.Count; bytes[1] = (byte)(bytes.Count >> 8);
        return bytes.ToArray();
    }

    /// <summary>Marcador PCL de um frame do jogo (channel 11 = TraceLogging).</summary>
    public static unsafe void WritePcl(uint marker, ulong frameId)
    {
        var descriptor = new EventDescriptor { Channel = 11, Level = 5 };
        fixed (byte* provider = PclProvider, meta = PclEvent)
        {
            var data = stackalloc EventDataDescriptor[4];
            data[0] = new EventDataDescriptor { Ptr = (ulong)provider, Size = (uint)PclProvider.Length, Reserved = 2 };
            data[1] = new EventDataDescriptor { Ptr = (ulong)meta, Size = (uint)PclEvent.Length, Reserved = 1 };
            data[2] = new EventDataDescriptor { Ptr = (ulong)&marker, Size = 4 };
            data[3] = new EventDataDescriptor { Ptr = (ulong)&frameId, Size = 8 };
            EventWrite(_pcl, ref descriptor, 4, data);
        }
    }

    /// <summary>Um frame do jogo a cada dois Presents: SimulationStart (0) e PresentStart (4).</summary>
    public static void ReflexFrame()
    {
        if ((_frame++ % 2) != 0) return;
        _pclFrame++;
        WritePcl(0, _pclFrame);
        WritePcl(4, _pclFrame);
    }

    /// <summary>PresentFrameType_Info (id 1, task 1, keyword FrameTypes): FrameId uint32 + FrameType uint8.</summary>
    public static unsafe void Write(byte frameType)
    {
        var descriptor = new EventDescriptor { Id = 1, Level = 4, Task = 1, Keyword = 1 };
        byte* payload = stackalloc byte[5];
        *(uint*)payload = ++_frame;
        payload[4] = frameType;
        var data = new EventDataDescriptor { Ptr = (ulong)payload, Size = 5 };
        EventWrite(_handle, ref descriptor, 1, &data);
    }
}
'@ -CompilerParameters (New-Object System.CodeDom.Compiler.CompilerParameters -Property @{ CompilerOptions = '/unsafe' })
    [FrameTypeEtw]::Register()
}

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
$script:frame = 0
[System.Windows.Media.CompositionTarget]::add_Rendering({
    # Original = 1, AMD_FSR_FG = 101 (Intel_PresentMon::FrameType)
    if ($FrameGen) { [FrameTypeEtw]::Write($(if (($script:frame++) % 2) { 101 } else { 1 })) }
    if ($ReflexFrameGen) { [FrameTypeEtw]::ReflexFrame() }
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
