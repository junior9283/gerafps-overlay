using System.Windows;
using System.Windows.Controls;
using Path = System.Windows.Shapes.Path;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using GeraFps.Core;
using WinForms = System.Windows.Forms;

namespace GeraFps.UI;

public partial class OverlayWindow : Window
{
    private readonly Dictionary<Metric, GraphRow> _graphs = [];
    private AppSettings _settings = new();
    private Brush _label = Brushes.White, _value = Brushes.White, _warn = Brushes.Orange, _crit = Brushes.Red;
    private Brush _name = Brushes.White, _nameBg = Brushes.Transparent;
    private IntPtr _hwnd;

    public OverlayWindow()
    {
        InitializeComponent();
        SizeChanged += (_, _) => Reposition();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        // Click-through, fora do Alt+Tab e sem roubar o foco do jogo.
        var ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE,
            ex | Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
    }

    /// <summary>Aplica configurações já normalizadas (cores válidas garantidas por <see cref="AppSettings.Normalize"/>).</summary>
    public void ApplySettings(AppSettings s)
    {
        _settings = s;
        _label = Brush(s.LabelColor);
        _value = Brush(s.ValueColor);
        _warn = Brush(s.WarnColor);
        _crit = Brush(s.CritColor);
        _name = Brush(s.NameColor);
        _nameBg = Brush(s.NameBackgroundColor);
        var bg = (Color)ColorConverter.ConvertFromString(s.BackgroundColor);
        bg.A = (byte)Math.Round(s.BackgroundOpacity * 255);
        Panel.Background = new SolidColorBrush(bg);
        // Na janela, para valer também para os gráficos.
        FontFamily = new FontFamily(s.FontFamily);
        FontSize = s.FontSize;
        _graphs.Clear(); // tamanho e cores dependem da fonte: recria na próxima atualização
        Graphs.Children.Clear();
        Reposition();
    }

    public void Render(IReadOnlyList<OverlayRow> rows, IReadOnlyList<GraphSample> graphs)
    {
        var inlines = Lines.Inlines;
        inlines.Clear();
        for (int i = 0; i < rows.Count; i++)
        {
            if (i > 0) inlines.Add(_settings.Horizontal ? new Run("   ") : new LineBreak());
            var row = rows[i];
            if (row.IsName)
            {
                inlines.Add(NameChip(row.Values[0].Text));
                continue;
            }
            if (row.Label.Length > 0) inlines.Add(new Run(row.Label.PadRight(_settings.Horizontal ? 0 : 5) + " ") { Foreground = _label });
            for (int j = 0; j < row.Values.Count; j++)
            {
                var v = row.Values[j];
                inlines.Add(new Run((j > 0 ? "  " : "") + v.Text) { Foreground = BrushFor(v.Severity) });
            }
        }
        RenderGraphs(graphs);
        Reposition(); // reafirma o "sempre no topo" a cada atualização
    }

    /// <summary>Nome em destaque: bloco arredondado com as cores próprias (o mesmo visual da prévia nas configurações).</summary>
    private InlineUIContainer NameChip(string text) => new(new Border
    {
        Background = _nameBg,
        CornerRadius = new CornerRadius(4),
        Padding = new Thickness(6, 0, 6, 0),
        Margin = new Thickness(0, 1, 0, 1),
        Child = new TextBlock { Text = text, Foreground = _name },
    }) { BaselineAlignment = BaselineAlignment.Center };

    private Brush BrushFor(Severity severity) => severity switch { Severity.Crit => _crit, Severity.Warn => _warn, _ => _value };

    /// <summary>Atualiza os gráficos. As linhas são recriadas só quando o conjunto muda (ApplySettings limpa tudo).</summary>
    private void RenderGraphs(IReadOnlyList<GraphSample> samples)
    {
        if (Graphs.Children.Count != samples.Count)
        {
            Graphs.Children.Clear();
            _graphs.Clear();
            var color = ((SolidColorBrush)_label).Color;
            foreach (var sample in samples)
                Graphs.Children.Add((_graphs[sample.Metric] = new GraphRow(sample.Label, FontSize, _label, color)).Root);
        }
        foreach (var sample in samples)
            if (_graphs.TryGetValue(sample.Metric, out var g)) g.Update(sample, BrushFor(sample.Text.Severity));
    }

    /// <summary>Uma métrica como gráfico de linha do tempo: rótulo, área com a curva e valor atual.</summary>
    private sealed class GraphRow
    {
        private const int Points = 60;
        private static readonly Brush PlotBackground = Frozen(new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)));
        private readonly double[] _history = new double[Points];
        private int _count;
        private readonly double _width, _height;
        private readonly Path _plot;
        private readonly TextBlock _value = new() { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        public readonly StackPanel Root = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0) };

        public GraphRow(string label, double fontSize, Brush labelBrush, Color color)
        {
            _width = fontSize * 9;
            _height = fontSize * 1.6;
            // Uma só forma: a curva (traço) e a área abaixo dela (preenchimento translúcido).
            _plot = new Path
            {
                Stroke = labelBrush, StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round,
                Fill = Frozen(new SolidColorBrush(Color.FromArgb(0x40, color.R, color.G, color.B))),
            };
            Root.Children.Add(new TextBlock { Text = label.PadRight(5), Foreground = labelBrush, VerticalAlignment = VerticalAlignment.Center });
            Root.Children.Add(new Border
            {
                Width = _width, Height = _height, CornerRadius = new CornerRadius(3), ClipToBounds = true,
                Background = PlotBackground, Child = _plot,
            });
            Root.Children.Add(_value);
        }

        public void Update(GraphSample sample, Brush valueBrush)
        {
            _value.Text = sample.Text.Text;
            _value.Foreground = valueBrush;
            if (sample.Value is not { } v || !double.IsFinite(v)) return; // sem leitura: mantém a curva
            if (_count == Points) Array.Copy(_history, 1, _history, 0, Points - 1);
            else _count++;
            _history[_count - 1] = v;

            double max = sample.Ceiling is > 0 and var top ? top : AutoScale();
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                // Aberta: a base é preenchida, mas não recebe traço.
                ctx.BeginFigure(new Point(0, _height), isFilled: true, isClosed: false);
                for (int i = 0; i < _count; i++)
                    ctx.LineTo(new Point(i * _width / (Points - 1), _height - Math.Clamp(_history[i] / max, 0, 1) * (_height - 2) - 1),
                        isStroked: i > 0, isSmoothJoin: true);
                ctx.LineTo(new Point((_count - 1) * _width / (Points - 1), _height), isStroked: false, isSmoothJoin: false);
            }
            geometry.Freeze();
            _plot.Data = geometry;
        }

        /// <summary>Topo da escala automática: o pico do histórico com folga.</summary>
        private double AutoScale()
        {
            double peak = 0;
            for (int i = 0; i < _count; i++) peak = Math.Max(peak, _history[i]);
            return Math.Max(peak * 1.15, 1);
        }
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    /// <summary>Posiciona no canto escolhido (em pixels físicos) e reafirma o "sempre no topo".</summary>
    public void Reposition()
    {
        if (_hwnd == IntPtr.Zero) return;
        var screens = WinForms.Screen.AllScreens;
        var b = screens[Math.Min(_settings.Monitor, screens.Length - 1)].Bounds;
        var dpi = VisualTreeHelper.GetDpi(this);
        int w = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX), h = (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY);
        int ox = (int)(_settings.OffsetX * dpi.DpiScaleX), oy = (int)(_settings.OffsetY * dpi.DpiScaleY);
        int x = _settings.Position is OverlayPosition.TopLeft or OverlayPosition.BottomLeft ? b.Left + ox : b.Right - w - ox;
        int y = _settings.Position is OverlayPosition.TopLeft or OverlayPosition.TopRight ? b.Top + oy : b.Bottom - h - oy;
        Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    private static SolidColorBrush Brush(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}
