using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GeraFps.Core;
using WinForms = System.Windows.Forms;

namespace GeraFps.UI;

public partial class SettingsWindow : Window
{
    private static readonly int[] Intervals = [250, 500, AppSettings.DefaultIntervalMs, 2000];
    private static readonly string[] Fonts = [AppSettings.DefaultFont, "Cascadia Mono", "Segoe UI", "Bahnschrift", "Arial"];
    private readonly Dictionary<Metric, CheckBox> _metricBoxes = [];
    private readonly Func<string> _sensorStatus;
    private readonly Func<Task<string?>> _installPawnIo;
    // Base da edição: preserva campos que esta janela não edita (ex.: OverlayVisible, cores de alerta).
    private AppSettings _edited = new();

    /// <summary>Disparado ao aplicar/salvar com uma cópia das configurações editadas.</summary>
    public event Action<AppSettings>? Applied;

    public SettingsWindow(AppSettings current, Func<string> sensorStatus, Func<Task<string?>> installPawnIo)
    {
        InitializeComponent();
        _sensorStatus = sensorStatus;
        _installPawnIo = installPawnIo;

        foreach (var (metric, name) in AppSettings.MetricNames)
        {
            var box = new CheckBox { Content = name, Width = 150 };
            _metricBoxes[metric] = box;
            MetricsPanel.Children.Add(box);
        }
        PositionBox.ItemsSource = new[]
        {
            L.T("Superior esquerdo", "Top left"), L.T("Superior direito", "Top right"),
            L.T("Inferior esquerdo", "Bottom left"), L.T("Inferior direito", "Bottom right"),
        };
        MonitorBox.ItemsSource = WinForms.Screen.AllScreens
            .Select((s, i) => $"{i + 1}: {s.Bounds.Width}x{s.Bounds.Height}{(s.Primary ? L.T(" (principal)", " (primary)") : "")}").ToList();
        IntervalBox.ItemsSource = Intervals.Select(ms => ms >= 1000 ? $"{ms / 1000} s" : $"{ms} ms").ToList();
        FontBox.ItemsSource = Fonts;
        Load(current);
        RefreshSensors();
    }

    private void Load(AppSettings s)
    {
        foreach (var (metric, box) in _metricBoxes) box.IsChecked = s.Has(metric);
        PositionBox.SelectedIndex = (int)s.Position;
        MonitorBox.SelectedIndex = Math.Min(s.Monitor, MonitorBox.Items.Count - 1);
        OffsetXBox.Text = s.OffsetX.ToString();
        OffsetYBox.Text = s.OffsetY.ToString();
        FontSizeSlider.Value = s.FontSize;
        OpacitySlider.Value = s.BackgroundOpacity;
        FontBox.Text = s.FontFamily;
        LabelColorBox.Text = s.LabelColor;
        ValueColorBox.Text = s.ValueColor;
        BackgroundColorBox.Text = s.BackgroundColor;
        HorizontalBox.IsChecked = s.Horizontal;
        GraphBox.IsChecked = s.ShowFpsGraph;
        int interval = Array.IndexOf(Intervals, s.UpdateIntervalMs);
        IntervalBox.SelectedIndex = interval >= 0 ? interval : Array.IndexOf(Intervals, AppSettings.DefaultIntervalMs);
        TempWarnBox.Text = s.TempWarn.ToString();
        TempCritBox.Text = s.TempCrit.ToString();
        HotkeyBox.Text = s.Hotkey;
        StartupBox.IsChecked = s.StartWithWindows;
        _edited = s.Clone();
    }

    private AppSettings Collect()
    {
        var s = _edited.Clone();
        s.Metrics = _metricBoxes.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToHashSet();
        s.Position = (OverlayPosition)Math.Max(0, PositionBox.SelectedIndex);
        s.Monitor = Math.Max(0, MonitorBox.SelectedIndex);
        s.OffsetX = ParseInt(OffsetXBox.Text, s.OffsetX);
        s.OffsetY = ParseInt(OffsetYBox.Text, s.OffsetY);
        s.FontSize = FontSizeSlider.Value;
        s.BackgroundOpacity = Math.Round(OpacitySlider.Value, 2);
        s.FontFamily = FontBox.Text.Trim();
        s.LabelColor = LabelColorBox.Text;
        s.ValueColor = ValueColorBox.Text;
        s.BackgroundColor = BackgroundColorBox.Text;
        s.Horizontal = HorizontalBox.IsChecked == true;
        s.ShowFpsGraph = GraphBox.IsChecked == true;
        s.UpdateIntervalMs = Intervals[Math.Max(0, IntervalBox.SelectedIndex)];
        s.TempWarn = ParseInt(TempWarnBox.Text, s.TempWarn);
        s.TempCrit = ParseInt(TempCritBox.Text, s.TempCrit);
        s.Hotkey = HotkeyBox.Text;
        s.StartWithWindows = StartupBox.IsChecked == true;
        return s.Normalize(); // cores inválidas voltam ao padrão aqui
    }

    private static int ParseInt(string text, int fallback) => int.TryParse(text.Trim(), out var v) ? v : fallback;

    private void OnHotkeyKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;
        HotkeyBox.Text = Hotkey.Format(Keyboard.Modifiers, key);
    }

    private void OnApply(object sender, RoutedEventArgs e)
    {
        var s = Collect();
        Load(s);
        Applied?.Invoke(s.Clone());
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        OnApply(sender, e);
        Close();
    }

    private void OnReset(object sender, RoutedEventArgs e) =>
        Load(new AppSettings { OverlayVisible = _edited.OverlayVisible, StartWithWindows = _edited.StartWithWindows });

    private async void OnInstallPawnIo(object sender, RoutedEventArgs e)
    {
        PawnIoButton.IsEnabled = false;
        SensorStatus.Text = L.T("Baixando e instalando o PawnIO…", "Downloading and installing PawnIO…");
        var error = await _installPawnIo();
        if (error is not null)
            MessageBox.Show(this, error, "PawnIO", MessageBoxButton.OK, MessageBoxImage.Warning);
        RefreshSensors();
    }

    private void RefreshSensors()
    {
        SensorStatus.Text = _sensorStatus();
        bool installed = PawnIoInstaller.IsInstalled();
        PawnIoButton.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
        PawnIoButton.IsEnabled = true;
    }
}
