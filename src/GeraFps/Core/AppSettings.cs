using System.Text.Json;
using System.Text.Json.Serialization;

namespace GeraFps.Core;

public enum OverlayPosition { TopLeft, TopRight, BottomLeft, BottomRight }

/// <summary>Cartão em que cada métrica aparece nas configurações.</summary>
public enum MetricGroup { Fps, Cpu, Gpu, Memory, Extras }

public enum Metric
{
    Fps, RealFps, GenFps, Low1, FrameTime,
    CpuName, CpuLoad, CpuTemp, CpuClock, CpuPower,
    GpuName, GpuLoad, GpuTemp, GpuHotSpot, GpuClock, GpuPower,
    Vram, Ram, ProcessName, Clock
}

public sealed class AppSettings : IJsonOnDeserializing
{
    public static readonly IReadOnlyDictionary<Metric, string> MetricNames = new Dictionary<Metric, string>
    {
        [Metric.Fps] = "FPS",
        [Metric.RealFps] = L.T("FPS reais (com geração de quadros)", "Real FPS (with frame generation)"),
        [Metric.GenFps] = L.T("FPS gerados (geração de quadros)", "Generated FPS (frame generation)"),
        [Metric.Low1] = "1% low", [Metric.FrameTime] = "Frametime",
        [Metric.CpuName] = L.T("Nome da CPU", "CPU name"),
        [Metric.CpuLoad] = L.T("Uso da CPU", "CPU usage"), [Metric.CpuTemp] = L.T("Temp. da CPU", "CPU temp"),
        [Metric.CpuClock] = L.T("Clock da CPU", "CPU clock"), [Metric.CpuPower] = L.T("Consumo da CPU", "CPU power"),
        [Metric.GpuName] = L.T("Nome da GPU", "GPU name"),
        [Metric.GpuLoad] = L.T("Uso da GPU", "GPU usage"), [Metric.GpuTemp] = L.T("Temp. da GPU", "GPU temp"),
        [Metric.GpuHotSpot] = L.T("Hot spot da GPU", "GPU hot spot"), [Metric.GpuClock] = L.T("Clock da GPU", "GPU clock"),
        [Metric.GpuPower] = L.T("Consumo da GPU", "GPU power"), [Metric.Vram] = "VRAM", [Metric.Ram] = "RAM",
        [Metric.ProcessName] = L.T("Nome do jogo", "Game name"), [Metric.Clock] = L.T("Relógio", "Clock"),
    };

    /// <summary>
    /// Catálogo das linhas do overlay, na ordem de exibição: grupo nas configurações, rótulo,
    /// nome do hardware mostrado acima (opcional) e métricas numéricas (as únicas que podem virar gráfico).
    /// Métricas fora daqui (nome do jogo, relógio) são "extras".
    /// </summary>
    public static readonly (MetricGroup Group, string Label, Metric? Name, Metric[] Values)[] Rows =
    [
        (MetricGroup.Fps, "FPS", null, [Metric.Fps, Metric.RealFps, Metric.GenFps, Metric.Low1, Metric.FrameTime]),
        (MetricGroup.Cpu, "CPU", Metric.CpuName, [Metric.CpuLoad, Metric.CpuTemp, Metric.CpuClock, Metric.CpuPower]),
        (MetricGroup.Gpu, "GPU", Metric.GpuName, [Metric.GpuLoad, Metric.GpuTemp, Metric.GpuHotSpot, Metric.GpuClock, Metric.GpuPower]),
        (MetricGroup.Memory, "VRAM", null, [Metric.Vram]),
        (MetricGroup.Memory, "RAM", null, [Metric.Ram]),
    ];

    public static MetricGroup GroupOf(Metric m) =>
        Array.Find(Rows, r => r.Name == m || r.Values.Contains(m)) is { Label: not null } row ? row.Group : MetricGroup.Extras;

    public static bool IsGraphable(Metric m) => Array.Exists(Rows, r => r.Values.Contains(m));

    private static Metric[] ValuesOf(MetricGroup g) => Rows.Where(r => r.Group == g).SelectMany(r => r.Values).ToArray();

    public const string DefaultFont = "Consolas";
    public const string DefaultHotkey = "Ctrl+Shift+F12";
    public const int DefaultIntervalMs = 1000, MinIntervalMs = 100;
    public const double MinFontSize = 8, MaxFontSize = 48;
    private static readonly AppSettings Defaults = new();
    private static readonly Metric[] FpsMetrics = ValuesOf(MetricGroup.Fps);
    private static readonly Metric[] CpuMetrics = ValuesOf(MetricGroup.Cpu);
    private static readonly Metric[] GpuMetrics = [.. ValuesOf(MetricGroup.Gpu), Metric.Vram]; // a VRAM vem do sensor da GPU

    public OverlayPosition Position { get; set; } = OverlayPosition.TopLeft;
    public int Monitor { get; set; }
    public int OffsetX { get; set; } = 12;
    public int OffsetY { get; set; } = 12;
    public double FontSize { get; set; } = 14;
    public string FontFamily { get; set; } = DefaultFont;
    public double BackgroundOpacity { get; set; } = 0.55;
    public string BackgroundColor { get; set; } = "#000000";
    public string LabelColor { get; set; } = "#7FD4FF";
    public string ValueColor { get; set; } = "#FFFFFF";
    /// <summary>Texto e fundo dos nomes (CPU, GPU, jogo); o fundo aceita #AARRGGBB para transparência.</summary>
    public string NameColor { get; set; } = "#FFE082";
    public string NameBackgroundColor { get; set; } = "#B31E3A5F";
    public string WarnColor { get; set; } = "#FFC107";
    public string CritColor { get; set; } = "#FF5252";
    public bool Horizontal { get; set; }
    /// <summary>Legado (até 1.4): "Gráfico de FPS". Migrado para <see cref="GraphMetrics"/> no Normalize.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ShowFpsGraph { get; set; }
    /// <summary>
    /// Migrações já aplicadas. Configurações novas nascem na versão atual; um arquivo sem o campo
    /// (antes da 1.6) é lido como 0: quem mostrava FPS ganha uma vez as métricas de FPS reais/gerados
    /// (depois, desmarcá-las é respeitado).
    /// </summary>
    public int SettingsVersion { get; set; } = CurrentSettingsVersion;
    public const int CurrentSettingsVersion = 1;
    void IJsonOnDeserializing.OnDeserializing() => SettingsVersion = 0;
    public int UpdateIntervalMs { get; set; } = DefaultIntervalMs;
    public int TempWarn { get; set; } = 75;
    public int TempCrit { get; set; } = 90;
    public string Hotkey { get; set; } = DefaultHotkey;
    public bool StartWithWindows { get; set; }
    public bool OverlayVisible { get; set; } = true;

    public HashSet<Metric> Metrics { get; set; } =
    [
        Metric.Fps, Metric.RealFps, Metric.GenFps, Metric.Low1, Metric.FrameTime,
        Metric.CpuLoad, Metric.CpuTemp,
        Metric.GpuLoad, Metric.GpuTemp, Metric.Vram, Metric.Ram,
    ];

    /// <summary>Métricas mostradas como gráfico de linha do tempo em vez de número.</summary>
    public HashSet<Metric> GraphMetrics { get; set; } = [];

    public bool Has(Metric m) => Metrics.Contains(m);
    public bool ShowsGraph(Metric m) => Metrics.Contains(m) && GraphMetrics.Contains(m);
    public bool ShowsNumber(Metric m) => Metrics.Contains(m) && !GraphMetrics.Contains(m);

    [JsonIgnore] public bool NeedsFps => FpsMetrics.Any(Metrics.Contains);
    [JsonIgnore] public bool NeedsCpu => CpuMetrics.Any(Metrics.Contains);
    [JsonIgnore] public bool NeedsGpu => GpuMetrics.Any(Metrics.Contains);

    /// <summary>Corrige valores inválidos ou fora do intervalo (ex.: JSON editado à mão).</summary>
    public AppSettings Normalize()
    {
        Metrics ??= [];
        GraphMetrics ??= [];
        if (ShowFpsGraph)
        {
            GraphMetrics.Add(Metric.Fps);
            ShowFpsGraph = false;
        }
        if (SettingsVersion < 1 && Metrics.Contains(Metric.Fps))
        {
            Metrics.Add(Metric.RealFps);
            Metrics.Add(Metric.GenFps);
        }
        SettingsVersion = CurrentSettingsVersion;
        Monitor = Math.Max(0, Monitor);
        OffsetX = Math.Clamp(OffsetX, 0, 4000);
        OffsetY = Math.Clamp(OffsetY, 0, 4000);
        FontSize = Math.Clamp(FontSize, MinFontSize, MaxFontSize);
        BackgroundOpacity = Math.Clamp(BackgroundOpacity, 0, 1);
        UpdateIntervalMs = Math.Clamp(UpdateIntervalMs, MinIntervalMs, 5000);
        TempWarn = Math.Clamp(TempWarn, 30, 120);
        TempCrit = Math.Clamp(TempCrit, TempWarn, 130);
        if (string.IsNullOrWhiteSpace(FontFamily)) FontFamily = DefaultFont;
        if (string.IsNullOrWhiteSpace(Hotkey)) Hotkey = DefaultHotkey;
        BackgroundColor = ValidColor(BackgroundColor, Defaults.BackgroundColor);
        LabelColor = ValidColor(LabelColor, Defaults.LabelColor);
        ValueColor = ValidColor(ValueColor, Defaults.ValueColor);
        NameColor = ValidColor(NameColor, Defaults.NameColor);
        NameBackgroundColor = ValidColor(NameBackgroundColor, Defaults.NameBackgroundColor);
        WarnColor = ValidColor(WarnColor, Defaults.WarnColor);
        CritColor = ValidColor(CritColor, Defaults.CritColor);
        return this;
    }

    /// <summary>Aceita #RRGGBB ou #AARRGGBB.</summary>
    public static bool IsValidColor(string? hex) =>
        hex is { Length: 7 or 9 } && hex[0] == '#' && !hex.AsSpan(1).ContainsAnyExcept("0123456789abcdefABCDEF");

    private static string ValidColor(string? hex, string fallback) => IsValidColor(hex?.Trim()) ? hex!.Trim() : fallback;

    public AppSettings Clone() => SettingsStore.Deserialize(SettingsStore.Serialize(this));
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GeraFPS", "settings.json");

    public static string Serialize(AppSettings s) => JsonSerializer.Serialize(s, Options);

    public static AppSettings Deserialize(string json) =>
        (JsonSerializer.Deserialize<AppSettings>(json, Options) ?? new AppSettings()).Normalize();

    /// <summary>Carrega as configurações; arquivo ausente ou corrompido volta ao padrão.</summary>
    public static AppSettings Load(string? path = null)
    {
        try { return Deserialize(File.ReadAllText(path ?? DefaultPath)); }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return new AppSettings(); }
    }

    public static void Save(AppSettings s, string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, Serialize(s));
        File.Move(tmp, path, overwrite: true);
    }
}
