using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using GeraFps.Core;
using WinForms = System.Windows.Forms;

namespace GeraFps.UI;

public partial class OverlayWindow : Window
{
    private const int GraphPoints = 60;
    private readonly double[] _fpsHistory = new double[GraphPoints];
    private int _historyCount;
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
        Lines.FontFamily = new FontFamily(s.FontFamily);
        Lines.FontSize = s.FontSize;
        Graph.Stroke = _label;
        Graph.Visibility = s.ShowFpsGraph ? Visibility.Visible : Visibility.Collapsed;
        Reposition();
    }

    public void Render(IReadOnlyList<OverlayRow> rows, FrameStats fps)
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
                var brush = v.Severity switch { Severity.Crit => _crit, Severity.Warn => _warn, _ => _value };
                inlines.Add(new Run((j > 0 ? "  " : "") + v.Text) { Foreground = brush });
            }
        }
        if (_settings.ShowFpsGraph) UpdateGraph(fps.Fps);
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

    private void UpdateGraph(double fps)
    {
        if (_historyCount == GraphPoints) Array.Copy(_fpsHistory, 1, _fpsHistory, 0, GraphPoints - 1);
        else _historyCount++;
        _fpsHistory[_historyCount - 1] = fps;

        double max = 30;
        for (int i = 0; i < _historyCount; i++) max = Math.Max(max, _fpsHistory[i]);
        var points = new PointCollection(_historyCount);
        for (int i = 0; i < _historyCount; i++)
            points.Add(new Point(i * Graph.Width / (GraphPoints - 1), Graph.Height - _fpsHistory[i] / max * Graph.Height));
        points.Freeze();
        Graph.Points = points;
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
