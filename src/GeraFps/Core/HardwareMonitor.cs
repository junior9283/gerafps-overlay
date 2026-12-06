using LibreHardwareMonitor.Hardware;

namespace GeraFps.Core;

/// <summary>
/// Lê CPU, GPU e memória pelo LibreHardwareMonitor. Os sensores são localizados uma vez no Open();
/// a cada leitura só o hardware necessário é atualizado.
/// </summary>
public sealed class HardwareMonitor : IDisposable
{
    private sealed record CpuSensors(IHardware Hw, ISensor? Load, ISensor? Temp, ISensor? Power, ISensor[] Clocks);
    private sealed record GpuSensors(IHardware Hw, ISensor? Load, ISensor? Temp, ISensor? HotSpot, ISensor? Clock,
        ISensor? Power, ISensor? VramUsed, ISensor? VramTotal);
    private sealed record MemSensors(IHardware Hw, ISensor? Used, ISensor? Available);

    private readonly object _lock = new();
    private Computer? _computer;
    private CpuSensors? _cpu;
    private MemSensors? _memory;
    private GpuSensors[] _gpus = [];

    public string? GpuName { get; private set; }
    public string? Error { get; private set; }

    /// <summary>Há CPU, mas nenhum sensor de temperatura com leitura (normalmente falta o driver PawnIO).</summary>
    public bool CpuTempMissing { get; private set; }

    public void Open()
    {
        lock (_lock)
        {
            Close();
            try
            {
                _computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = true };
                _computer.Open();
                _resolveUntil = Environment.TickCount64 + ResolveWindowMs;
                ResolveSensors(updateAll: true);
                Error = null;
            }
            catch (Exception ex)
            {
                Error = ex.Message;
            }
        }
    }

    private const long ResolveRetryMs = 10_000, ResolveWindowMs = 60_000;
    private long _nextResolve, _resolveUntil;
    private bool _incomplete;

    /// <summary>
    /// Localiza os sensores. Alguns drivers só ativam sensores depois do primeiro Update(), por isso
    /// todo hardware é atualizado antes. Se faltar algum sensor principal, tenta de novo a cada 10 s,
    /// só no primeiro minuto (um sensor que não existe na máquina não vira custo permanente).
    /// </summary>
    private void ResolveSensors(bool updateAll)
    {
        var all = _computer!.Hardware;
        if (updateAll) foreach (var h in all) h.Update();
        _nextResolve = Environment.TickCount64 + ResolveRetryMs;

        if (all.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu) is { } cpu)
        {
            _cpu = new CpuSensors(cpu,
                Find(cpu, SensorType.Load, "CPU Total"),
                Find(cpu, SensorType.Temperature, "CPU Package", "Core (Tctl/Tdie)", "Core Max", "Core (Tdie)", "Core (Tctl)", "Core Average")
                    ?? cpu.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature && s.Value > 0),
                Find(cpu, SensorType.Power, "CPU Package", "Package"),
                cpu.Sensors.Where(s => s.SensorType == SensorType.Clock && s.Name.StartsWith("CPU Core")).ToArray());
            CpuTempMissing = _cpu.Temp?.Value is null;
        }

        var mem = all.FirstOrDefault(h => h.HardwareType == HardwareType.Memory && h.Name.Contains("Total"))
                  ?? all.FirstOrDefault(h => h.HardwareType == HardwareType.Memory);
        if (mem is not null)
            _memory = new MemSensors(mem, Find(mem, SensorType.Data, "Memory Used"), Find(mem, SensorType.Data, "Memory Available"));

        // Prioriza GPUs dedicadas; a integrada só entra se for a única.
        var dedicated = all.Where(h => h.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd).ToArray();
        var gpus = dedicated.Length > 0 ? dedicated : all.Where(h => h.HardwareType == HardwareType.GpuIntel).ToArray();
        _gpus = gpus.Select(g => new GpuSensors(g,
            Find(g, SensorType.Load, "GPU Core", "D3D 3D"),
            Find(g, SensorType.Temperature, "GPU Core"),
            Find(g, SensorType.Temperature, "GPU Hot Spot"),
            Find(g, SensorType.Clock, "GPU Core"),
            Find(g, SensorType.Power, "GPU Package", "GPU Power", "GPU Core"),
            Find(g, SensorType.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used", "D3D Shared Memory Used"),
            Find(g, SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total", "D3D Shared Memory Total"))).ToArray();
        GpuName = _gpus.FirstOrDefault()?.Hw.Name;

        _incomplete = _cpu is { Load: null } or { Temp: null } || _memory is { Used: null }
                      || _gpus.Any(g => g.Load is null || g.Temp is null);
    }

    public HardwareSnapshot Read(bool cpu, bool gpu, bool memory)
    {
        lock (_lock)
        {
            long now = Environment.TickCount64;
            // Os Update() das leituras anteriores já ativaram os sensores; aqui basta procurá-los de novo.
            if (_incomplete && now >= _nextResolve && now <= _resolveUntil) ResolveSensors(updateAll: false);
            var snap = HardwareSnapshot.Empty;
            if (cpu && _cpu is { } c)
            {
                c.Hw.Update();
                float sum = 0;
                int count = 0;
                foreach (var s in c.Clocks)
                    if (s.Value is > 0 and var v) { sum += v; count++; }
                snap = snap with
                {
                    CpuLoad = c.Load?.Value, CpuTemp = c.Temp?.Value, CpuPower = c.Power?.Value,
                    CpuClockMhz = count > 0 ? sum / count : null,
                };
            }
            if (gpu && PickGpu() is { } g)
            {
                GpuName = g.Hw.Name;
                snap = snap with
                {
                    GpuLoad = g.Load?.Value, GpuTemp = g.Temp?.Value, GpuHotSpot = g.HotSpot?.Value,
                    GpuClockMhz = g.Clock?.Value, GpuPower = g.Power?.Value,
                    VramUsedMb = g.VramUsed?.Value, VramTotalMb = g.VramTotal?.Value,
                };
            }
            if (memory && _memory is { } m)
            {
                m.Hw.Update();
                var used = m.Used?.Value;
                snap = snap with { RamUsedGb = used, RamTotalGb = used + m.Available?.Value };
            }
            return snap;
        }
    }

    /// <summary>Com mais de uma GPU dedicada, usa a de maior carga no momento.</summary>
    private GpuSensors? PickGpu()
    {
        foreach (var g in _gpus) g.Hw.Update();
        return _gpus.Length <= 1 ? _gpus.FirstOrDefault() : _gpus.MaxBy(g => g.Load?.Value ?? 0);
    }

    private static ISensor? Find(IHardware h, SensorType type, params string[] names)
    {
        var sensors = h.Sensors;
        foreach (var name in names)
            foreach (var s in sensors)
                if (s.SensorType == type && s.Name == name)
                    return s;
        return null;
    }

    private void Close()
    {
        try { _computer?.Close(); } catch { /* fechar o driver pode falhar no encerramento */ }
        _computer = null;
        _cpu = null;
        _memory = null;
        _gpus = [];
    }

    public void Dispose()
    {
        lock (_lock) Close();
    }
}
