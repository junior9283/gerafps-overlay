using System.Globalization;

namespace GeraFps.Core;

public enum Severity { Normal, Warn, Crit }

public sealed record OverlayValue(string Text, Severity Severity = Severity.Normal);

/// <summary>Amostra de uma métrica em modo gráfico. <paramref name="Ceiling"/>: topo fixo da escala, se houver.</summary>
public sealed record GraphSample(Metric Metric, string Label, double? Value, double? Ceiling, OverlayValue Text);

/// <param name="IsName">Linha de nome (CPU, GPU, jogo), desenhada com as cores de destaque.</param>
public sealed record OverlayRow(string Label, IReadOnlyList<OverlayValue> Values, bool IsName = false);

public sealed record HardwareSnapshot
{
    /// <summary>Nomes já encurtados (<see cref="HardwareNames.Shorten"/>).</summary>
    public string? CpuName { get; init; }
    public string? GpuName { get; init; }
    public float? CpuLoad { get; init; }
    public float? CpuTemp { get; init; }
    public float? CpuClockMhz { get; init; }
    public float? CpuPower { get; init; }
    public float? GpuLoad { get; init; }
    public float? GpuTemp { get; init; }
    public float? GpuHotSpot { get; init; }
    public float? GpuClockMhz { get; init; }
    public float? GpuPower { get; init; }
    public float? VramUsedMb { get; init; }
    public float? VramTotalMb { get; init; }
    public float? RamUsedGb { get; init; }
    public float? RamTotalGb { get; init; }

    public static readonly HardwareSnapshot Empty = new();
}

/// <summary>Transforma as leituras em linhas de texto do overlay (sem dependência de WPF).</summary>
public static class OverlayFormatter
{
    private const string NoData = "--";

    public static IReadOnlyList<OverlayRow> Build(AppSettings s, HardwareSnapshot hw, FrameStats fps,
        string? processName, DateTime now, IFormatProvider? culture = null)
    {
        var c = culture ?? CultureInfo.CurrentCulture;
        var rows = new List<OverlayRow>(9);
        AddName(rows, s.Has(Metric.ProcessName), processName);
        foreach (var (_, label, name, metrics) in AppSettings.Rows)
        {
            if (name is { } n) AddName(rows, s.Has(n), HardwareName(n, hw));
            List<OverlayValue>? values = null;
            foreach (var m in metrics)
            {
                if (!s.ShowsNumber(m)) continue;
                double? v = Raw(m, hw, fps);
                // Sem geração de quadros, reais/gerados não se aplicam: some em vez de mostrar "--".
                if (v is null && IsFrameGen(m)) continue;
                (values ??= new(5)).Add(Text(s, m, v, hw, fps, c));
            }
            if (values is not null) rows.Add(new OverlayRow(label, values));
        }
        if (s.Has(Metric.Clock)) rows.Add(new("", [new(now.ToString("HH:mm", c))]));
        return rows;
    }

    /// <summary>Uma amostra por métrica em modo gráfico, na ordem do overlay.</summary>
    public static IReadOnlyList<GraphSample> Graphs(AppSettings s, HardwareSnapshot hw, FrameStats fps, IFormatProvider? culture = null)
    {
        if (s.GraphMetrics.Count == 0) return []; // caso comum: nenhum gráfico, nenhum trabalho
        var c = culture ?? CultureInfo.CurrentCulture;
        var samples = new List<GraphSample>(s.GraphMetrics.Count);
        foreach (var (_, label, _, metrics) in AppSettings.Rows)
            foreach (var m in metrics)
                if (s.ShowsGraph(m))
                {
                    double? v = Raw(m, hw, fps);
                    samples.Add(new(m, label, v, Ceiling(m, hw), Text(s, m, v, hw, fps, c)));
                }
        return samples;
    }

    /// <summary>Valor numérico da métrica (o que o gráfico desenha); null sem leitura.</summary>
    public static double? Raw(Metric m, HardwareSnapshot hw, FrameStats fps) => m switch
    {
        Metric.Fps => fps.HasData ? fps.Fps : null,
        Metric.RealFps => fps.HasFrameGen ? fps.RealFps : null,
        Metric.GenFps => fps.HasFrameGen ? fps.GeneratedFps : null,
        Metric.Low1 => fps.HasData ? fps.Low1Fps : null,
        Metric.FrameTime => fps.HasData ? fps.FrameTimeMs : null,
        Metric.CpuLoad => hw.CpuLoad,
        Metric.CpuTemp => hw.CpuTemp,
        Metric.CpuClock => hw.CpuClockMhz / 1000,
        Metric.CpuPower => hw.CpuPower,
        Metric.GpuLoad => hw.GpuLoad,
        Metric.GpuTemp => hw.GpuTemp,
        Metric.GpuHotSpot => hw.GpuHotSpot,
        Metric.GpuClock => hw.GpuClockMhz,
        Metric.GpuPower => hw.GpuPower,
        Metric.Vram => hw.VramUsedMb / 1024,
        Metric.Ram => hw.RamUsedGb,
        _ => null,
    };

    /// <summary>Topo fixo da escala do gráfico quando existe (100% ou o total de memória); senão, escala automática.</summary>
    private static double? Ceiling(Metric m, HardwareSnapshot hw) => m switch
    {
        Metric.CpuLoad or Metric.GpuLoad => 100,
        Metric.Vram => hw.VramTotalMb / 1024,
        Metric.Ram => hw.RamTotalGb,
        _ => null,
    };

    /// <summary>Reais/gerados só existem com geração de quadros (sem ela, real = FPS).</summary>
    private static bool IsFrameGen(Metric m) => m is Metric.RealFps or Metric.GenFps;

    private static string? HardwareName(Metric m, HardwareSnapshot hw) => m switch
    {
        Metric.CpuName => hw.CpuName,
        Metric.GpuName => hw.GpuName,
        _ => null,
    };

    /// <summary>Texto da métrica a partir do valor já lido (<paramref name="v"/>), com unidade e severidade.</summary>
    private static OverlayValue Text(AppSettings s, Metric m, double? v, HardwareSnapshot hw, FrameStats fps, IFormatProvider c) =>
        m switch
        {
            Metric.Fps => new(F(v, "0", "", c)),
            // "~": gerados estimados pelos marcadores de frame do jogo (Reflex), não informados quadro a quadro.
            Metric.RealFps or Metric.GenFps => new((m == Metric.RealFps ? "Real " : L.T("Ger ", "Gen "))
                + (fps.GeneratedEstimated ? "~" : "") + F(v, "0", "", c)),
            Metric.Low1 => new("1% " + F(v, "0", "", c)),
            Metric.FrameTime => new(F(v, "0.0", " ms", c)),
            Metric.CpuLoad or Metric.GpuLoad => new(F(v, "0", "%", c)),
            Metric.CpuTemp or Metric.GpuTemp => Temp(s, v, "", c),
            Metric.GpuHotSpot => Temp(s, v, "HS ", c),
            Metric.CpuClock => new(F(v, "0.0", " GHz", c)),
            Metric.GpuClock => new(F(v, "0", " MHz", c)),
            Metric.CpuPower or Metric.GpuPower => new(F(v, "0", " W", c)),
            Metric.Vram => new(Ratio(v, hw.VramTotalMb / 1024, c)),
            Metric.Ram => new(Ratio(v, hw.RamTotalGb, c)),
            _ => new(NoData),
        };

    /// <summary>Linha só com um nome (jogo/hardware), sem rótulo.</summary>
    private static void AddName(List<OverlayRow> rows, bool show, string? text)
    {
        if (show) rows.Add(new("", [new(string.IsNullOrEmpty(text) ? NoData : text)], IsName: true));
    }

    private static string F(double? value, string format, string unit, IFormatProvider c) =>
        value is { } x && double.IsFinite(x) ? x.ToString(format, c) + unit : NoData;

    private static OverlayValue Temp(AppSettings s, double? value, string prefix, IFormatProvider c) =>
        new(prefix + F(value, "0", "°C", c),
            value >= s.TempCrit ? Severity.Crit : value >= s.TempWarn ? Severity.Warn : Severity.Normal);

    private static string Ratio(double? used, double? total, IFormatProvider c) =>
        total is > 0 ? $"{F(used, "0.0", "", c)}/{F(total, "0.0", " GB", c)}" : F(used, "0.0", " GB", c);
}
