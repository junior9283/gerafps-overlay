using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;
using System.Windows.Input;
using System.Windows.Interop;
using GeraFps.Core;
using WinForms = System.Windows.Forms;

namespace GeraFps.UI;

public partial class SettingsWindow : Window
{
    private static readonly int[] Intervals = [AppSettings.MinIntervalMs, 250, 500, 750, AppSettings.DefaultIntervalMs, 2000];
    private static readonly string[] Fonts = [AppSettings.DefaultFont, "Cascadia Mono", "Segoe UI", "Bahnschrift", "Arial"];
    private readonly Dictionary<Metric, CheckBox> _metricBoxes = [];
    private readonly Dictionary<Metric, ToggleButton> _graphToggles = [];
    private readonly DispatcherTimer _savedTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly Func<string> _sensorStatus;
    private readonly Func<Task<string?>> _installPawnIo;
    // Base da edição: preserva campos que esta janela não edita (ex.: OverlayVisible, cores de alerta).
    private AppSettings _edited = new();
    private readonly RadioButton[] _corners;
    private readonly Dictionary<RadioButton, (FrameworkElement Page, string Title, string Subtitle)> _pages;

    /// <summary>Disparado ao aplicar/salvar com uma cópia das configurações editadas.</summary>
    public event Action<AppSettings>? Applied;

    public SettingsWindow(AppSettings current, Func<string> sensorStatus, Func<Task<string?>> installPawnIo)
    {
        InitializeComponent();
        _sensorStatus = sensorStatus;
        _installPawnIo = installPawnIo;

        _corners = [CornerTL, CornerTR, CornerBL, CornerBR]; // cada um com o OverlayPosition no Tag
        var groups = new Dictionary<MetricGroup, Panel>
        {
            [MetricGroup.Fps] = FpsGroup, [MetricGroup.Cpu] = CpuGroup, [MetricGroup.Gpu] = GpuGroup,
            [MetricGroup.Memory] = MemGroup, [MetricGroup.Extras] = ExtraGroup,
        };
        foreach (var (metric, name) in AppSettings.MetricNames)
            groups[AppSettings.GroupOf(metric)].Children.Add(MetricRow(metric, name));
        _savedTimer.Tick += (_, _) => { _savedTimer.Stop(); SavedText.Visibility = Visibility.Collapsed; };

        _pages = new()
        {
            [NavMetrics] = (PageMetrics, L.T("Métricas", "Metrics"), L.T("Escolha o que aparece no overlay. O ícone de gráfico mostra a métrica como linha do tempo.", "Choose what the overlay shows. The graph icon shows a metric as a timeline.")),
            [NavPosition] = (PagePosition, L.T("Posição", "Position"), L.T("Onde o overlay aparece na tela.", "Where the overlay appears on screen.")),
            [NavLook] = (PageLook, L.T("Aparência", "Appearance"), L.T("Fonte, cores e formato do overlay.", "Overlay font, colors and shape.")),
            [NavGeneral] = (PageGeneral, L.T("Geral", "General"), L.T("Atualização, alertas, atalho e inicialização.", "Refresh, alerts, hotkey and startup.")),
            [NavSensors] = (PageSensors, L.T("Sensores", "Sensors"), L.T("O que foi detectado neste PC.", "What was detected on this PC.")),
        };
        foreach (var nav in _pages.Keys) nav.Checked += (_, _) => ShowPage(nav);

        VersionText.Text = L.T("Versão ", "Version ") + typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3);
        SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
        MonitorBox.ItemsSource = WinForms.Screen.AllScreens
            .Select((s, i) => $"{i + 1}: {s.Bounds.Width}x{s.Bounds.Height}{(s.Primary ? L.T(" (principal)", " (primary)") : "")}").ToList();
        IntervalBox.ItemsSource = Intervals.Select(ms => ms >= 1000 ? $"{ms / 1000} s" : $"{ms} ms").ToList();
        FontBox.ItemsSource = Fonts;
        Load(current);
        ShowPage(NavMetrics);
    }

    private void Load(AppSettings s)
    {
        foreach (var (metric, box) in _metricBoxes) box.IsChecked = s.Has(metric);
        (_corners.FirstOrDefault(c => (OverlayPosition)c.Tag == s.Position) ?? CornerTL).IsChecked = true;
        MonitorBox.SelectedIndex = Math.Min(s.Monitor, MonitorBox.Items.Count - 1);
        OffsetXBox.Text = s.OffsetX.ToString();
        OffsetYBox.Text = s.OffsetY.ToString();
        FontSizeSlider.Value = s.FontSize;
        OpacitySlider.Value = s.BackgroundOpacity;
        FontBox.Text = s.FontFamily;
        LabelColorBox.Text = s.LabelColor;
        ValueColorBox.Text = s.ValueColor;
        NameColorBox.Text = s.NameColor;
        NameBackgroundColorBox.Text = s.NameBackgroundColor;
        BackgroundColorBox.Text = s.BackgroundColor;
        HorizontalBox.IsChecked = s.Horizontal;
        foreach (var (metric, toggle) in _graphToggles) toggle.IsChecked = s.GraphMetrics.Contains(metric);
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
        s.Position = (OverlayPosition)(_corners.FirstOrDefault(c => c.IsChecked == true) ?? CornerTL).Tag;
        s.Monitor = Math.Max(0, MonitorBox.SelectedIndex);
        s.OffsetX = ParseInt(OffsetXBox.Text, s.OffsetX);
        s.OffsetY = ParseInt(OffsetYBox.Text, s.OffsetY);
        s.FontSize = FontSizeSlider.Value;
        s.BackgroundOpacity = Math.Round(OpacitySlider.Value, 2);
        s.FontFamily = FontBox.Text.Trim();
        s.LabelColor = LabelColorBox.Text;
        s.ValueColor = ValueColorBox.Text;
        s.NameColor = NameColorBox.Text;
        s.NameBackgroundColor = NameBackgroundColorBox.Text;
        s.BackgroundColor = BackgroundColorBox.Text;
        s.Horizontal = HorizontalBox.IsChecked == true;
        s.GraphMetrics = _graphToggles.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToHashSet();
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

    /// <summary>Linha da métrica: chave liga/desliga e, nas numéricas, o botão "mostrar como gráfico".</summary>
    private UIElement MetricRow(Metric metric, string name)
    {
        var box = _metricBoxes[metric] = new CheckBox { Content = name };
        if (!AppSettings.IsGraphable(metric)) return box;
        var toggle = _graphToggles[metric] = new ToggleButton
        {
            Style = (Style)FindResource("GraphToggle"),
            ToolTip = L.T("Mostrar como gráfico de linha do tempo", "Show as a timeline graph"),
        };
        toggle.SetBinding(IsEnabledProperty, new Binding(nameof(CheckBox.IsChecked)) { Source = box });
        return new Grid { Children = { box, toggle } };
    }

    /// <summary>Aplica e salva, sem fechar a janela.</summary>
    private void OnSave(object sender, RoutedEventArgs e)
    {
        var s = Collect();
        Load(s);
        Applied?.Invoke(s.Clone());
        SavedText.Visibility = Visibility.Visible;
        _savedTimer.Stop();
        _savedTimer.Start();
    }

    /// <summary>Fecha só a janela; o app continua na bandeja.</summary>
    private void OnClose(object sender, RoutedEventArgs e) => Close();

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

    private void ShowPage(RadioButton nav)
    {
        nav.IsChecked = true;
        var (page, title, subtitle) = _pages[nav];
        foreach (var (p, _, _) in _pages.Values) p.Visibility = p == page ? Visibility.Visible : Visibility.Collapsed;
        PageTitle.Text = title;
        PageSubtitle.Text = subtitle;
        if (page == PageSensors) RefreshSensors(); // consulta só quando a página é aberta
    }
}
