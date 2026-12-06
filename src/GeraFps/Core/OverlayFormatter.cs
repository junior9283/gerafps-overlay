using System.Globalization;

namespace GeraFps.Core;

public enum Severity { Normal, Warn, Crit }

public sealed record OverlayValue(string Text, Severity Severity = Severity.Normal);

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
        double? fpsValue = fps.HasData ? fps.Fps : null, low1 = fps.HasData ? fps.Low1Fps : null, ft = fps.HasData ? fps.FrameTimeMs : null;

        AddName(rows, s.Has(Metric.ProcessName), processName);

        var v = new List<OverlayValue>(5);
        if (s.Has(Metric.Fps)) v.Add(new(F(fpsValue, "0", "", c)));
        if (s.Has(Metric.Low1)) v.Add(new("1% " + F(low1, "0", "", c)));
        if (s.Has(Metric.FrameTime)) v.Add(new(F(ft, "0.0", " ms", c)));
        v = AddRow(rows, "FPS", v);

        AddName(rows, s.Has(Metric.CpuName), hw.CpuName);
        if (s.Has(Metric.CpuLoad)) v.Add(new(F(hw.CpuLoad, "0", "%", c)));
        if (s.Has(Metric.CpuTemp)) v.Add(Temp(s, hw.CpuTemp, "", c));
        if (s.Has(Metric.CpuClock)) v.Add(new(F(hw.CpuClockMhz / 1000, "0.0", " GHz", c)));
        if (s.Has(Metric.CpuPower)) v.Add(new(F(hw.CpuPower, "0", " W", c)));
        v = AddRow(rows, "CPU", v);

        AddName(rows, s.Has(Metric.GpuName), hw.GpuName);
        if (s.Has(Metric.GpuLoad)) v.Add(new(F(hw.GpuLoad, "0", "%", c)));
        if (s.Has(Metric.GpuTemp)) v.Add(Temp(s, hw.GpuTemp, "", c));
        if (s.Has(Metric.GpuHotSpot)) v.Add(Temp(s, hw.GpuHotSpot, "HS ", c));
        if (s.Has(Metric.GpuClock)) v.Add(new(F(hw.GpuClockMhz, "0", " MHz", c)));
        if (s.Has(Metric.GpuPower)) v.Add(new(F(hw.GpuPower, "0", " W", c)));
        v = AddRow(rows, "GPU", v);

        if (s.Has(Metric.Vram)) v.Add(new(Ratio(hw.VramUsedMb / 1024, hw.VramTotalMb / 1024, c)));
        v = AddRow(rows, "VRAM", v);
        if (s.Has(Metric.Ram)) v.Add(new(Ratio(hw.RamUsedGb, hw.RamTotalGb, c)));
        v = AddRow(rows, "RAM", v);

        if (s.Has(Metric.Clock)) rows.Add(new("", [new(now.ToString("HH:mm", c))]));
        return rows;
    }

    /// <summary>Linha só com um nome (jogo/hardware), sem rótulo.</summary>
    private static void AddName(List<OverlayRow> rows, bool show, string? text)
    {
        if (show) rows.Add(new("", [new(string.IsNullOrEmpty(text) ? NoData : text)], IsName: true));
    }

    /// <summary>Adiciona a linha se houver valores e devolve uma lista vazia para a próxima.</summary>
    private static List<OverlayValue> AddRow(List<OverlayRow> rows, string label, List<OverlayValue> values)
    {
        if (values.Count == 0) return values;
        rows.Add(new OverlayRow(label, values));
        return new List<OverlayValue>(5);
    }

    private static string F(double? value, string format, string unit, IFormatProvider c) =>
        value is { } x && double.IsFinite(x) ? x.ToString(format, c) + unit : NoData;

    private static OverlayValue Temp(AppSettings s, float? value, string prefix, IFormatProvider c) =>
        new(prefix + F(value, "0", "°C", c),
            value >= s.TempCrit ? Severity.Crit : value >= s.TempWarn ? Severity.Warn : Severity.Normal);

    private static string Ratio(float? used, float? total, IFormatProvider c) =>
        total is > 0 ? $"{F(used, "0.0", "", c)}/{F(total, "0.0", " GB", c)}" : F(used, "0.0", " GB", c);
}
