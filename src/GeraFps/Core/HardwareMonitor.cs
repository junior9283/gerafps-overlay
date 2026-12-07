using LibreHardwareMonitor.Hardware;

namespace GeraFps.Core;

/// <summary>
/// Lê CPU, GPU e memória pelo LibreHardwareMonitor. A cada leitura só o hardware necessário é
/// atualizado; das GPUs, só a que o jogo está usando (uma GPU dedicada ociosa não é acordada).
/// </summary>
public sealed class HardwareMonitor : IDisposable
{
    private sealed record CpuSensors(IHardware Hw, ISensor? Load, ISensor? Temp, ISensor? Power, ISensor[] Clocks);
    private sealed record GpuSensors(ISensor? Load, ISensor? Temp, ISensor? HotSpot, ISensor? Clock,
        ISensor? Power, ISensor? VramUsed, ISensor? VramTotal);
    private sealed record MemSensors(IHardware Hw, ISensor? Used, ISensor? Available);

    /// <summary>GPU com sensores localizados sob demanda: só na primeira vez que for escolhida.</summary>
    private sealed class GpuEntry(IHardware hw)
    {
        public readonly IHardware Hw = hw;
        /// <summary>Caminho do dispositivo, que contém "VEN_xxxx&amp;DEV_xxxx" (casa com <see cref="GpuActivity.AdapterFor"/>).</summary>
        public readonly string DeviceId = ((hw as LibreHardwareMonitor.Hardware.Gpu.GenericGpu)?.DeviceId ?? "").ToUpperInvariant();
        public readonly bool Dedicated = hw.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd;
        public readonly string ShortName = HardwareNames.Shorten(hw.Name);
        public GpuSensors? Sensors;
        public int ResolveTries;
        public long NextResolve;
    }

    private readonly object _lock = new();
    private Computer? _computer;
    private CpuSensors? _cpu;
    private MemSensors? _memory;
    private GpuEntry[] _gpus = [];
    private GpuEntry? _lastGpu;

    /// <summary>
    /// Nomes já encurtados (<see cref="HardwareNames.Shorten"/>). O da GPU é o da placa que o jogo usa,
    /// como o driver a registrou no Windows quando o LibreHardwareMonitor não a reconhece; senão, o da última escolhida.
    /// </summary>
    public string? CpuName { get; private set; }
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
    /// <summary>Fabricante da GPU em uso ausente da lista: refaz a busca a cada 30 s, até 10 vezes (driver que carrega depois do app).</summary>
    private const long GpuReloadMs = 30_000;
    private const int MaxGpuReloads = 10;
    private long _nextGpuReload;
    private int _gpuReloads;
    private long _nextResolve, _resolveUntil;
    private bool _incomplete;

    /// <summary>
    /// Localiza os sensores de CPU e memória. Alguns drivers só ativam sensores depois do primeiro
    /// Update(), por isso o hardware é atualizado antes. Se faltar algum sensor principal, tenta de novo
    /// a cada 10 s, só no primeiro minuto (um sensor que não existe não vira custo permanente).
    /// As GPUs não são tocadas aqui: veja <see cref="RefreshGpu"/>.
    /// </summary>
    private void ResolveSensors(bool updateAll)
    {
        var all = _computer!.Hardware;
        var cpu = all.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu);
        var mem = all.FirstOrDefault(h => h.HardwareType == HardwareType.Memory && h.Name.Contains("Total"))
                  ?? all.FirstOrDefault(h => h.HardwareType == HardwareType.Memory);
        if (updateAll)
        {
            cpu?.Update();
            mem?.Update();
        }
        _nextResolve = Environment.TickCount64 + ResolveRetryMs;

        if (cpu is not null)
        {
            _cpu = new CpuSensors(cpu,
                Find(cpu, SensorType.Load, "CPU Total"),
                Find(cpu, SensorType.Temperature, "CPU Package", "Core (Tctl/Tdie)", "Core Max", "Core (Tdie)", "Core (Tctl)", "Core Average")
                    ?? cpu.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature && s.Value > 0),
                Find(cpu, SensorType.Power, "CPU Package", "Package"),
                cpu.Sensors.Where(s => s.SensorType == SensorType.Clock && s.Name.StartsWith("CPU Core")).ToArray());
            CpuTempMissing = _cpu.Temp?.Value is null;
            CpuName = HardwareNames.Shorten(cpu.Name);
        }

        if (mem is not null)
            _memory = new MemSensors(mem, Find(mem, SensorType.Data, "Memory Used"), Find(mem, SensorType.Data, "Memory Available"));

        if (_gpus.Length == 0) _gpus = GpusOf(all);

        _incomplete = _cpu is { Load: null } or { Temp: null } || _memory is { Used: null };
    }

    /// <summary>
    /// Lê CPU/GPU/memória pedidas. <paramref name="gpuAdapter"/>: GPU que o jogo usa, se conhecida;
    /// com ela e <paramref name="gpu"/> false, só escolhe a GPU (para o nome), sem ler sensores.
    /// </summary>
    public HardwareSnapshot Read(bool cpu, bool gpu, bool memory, GpuActivity.Adapter? gpuAdapter = null)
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
            var chosen = gpu || gpuAdapter is not null ? PickGpu(gpuAdapter, refresh: gpu) : null;
            if (gpu && chosen is { Sensors: { } g })
            {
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
            return snap with { CpuName = CpuName, GpuName = GpuName };
        }
    }

    /// <summary>
    /// Usa a GPU que o jogo está usando (<paramref name="adapter"/>) e só atualiza essa. Sem essa
    /// informação, mantém a última escolhida; sem nenhuma ainda, dedicadas primeiro. Entre várias
    /// candidatas (ex.: duas placas iguais), a de maior carga. Sem <paramref name="refresh"/>, não toca o hardware.
    /// </summary>
    private GpuEntry? PickGpu(GpuActivity.Adapter? adapter, bool refresh)
    {
        string? pci = adapter?.PciId;
        var candidates = Matching(pci);
        // Recarregar só ajuda se faltar o fabricante inteiro (driver ainda não pronto). Com a placa listada sem
        // DeviceId (ex.: NVIDIA sem NVML), não casa nunca, mas a reserva abaixo já é ela.
        if (pci is not null && candidates.Length == 0 && !HasVendor(pci) && ReloadGpusIfDue()) candidates = Matching(pci);
        bool unmatched = pci is not null && candidates.Length == 0;
        if (candidates.Length == 0)
            candidates = _lastGpu is not null ? [_lastGpu]
                : Array.FindAll(_gpus, g => g.Dedicated) is { Length: > 0 } dedicated ? dedicated : _gpus;
        if (refresh) foreach (var g in candidates) RefreshGpu(g);
        var chosen = candidates.MaxBy(g => g.Sensors?.Load?.Value ?? 0);
        // Sem casar a GPU do jogo, o nome que o Windows dá a ela é o confiável (a reserva pode ser outra placa).
        GpuName = (unmatched ? adapter?.Name : null) ?? chosen?.ShortName;
        return _lastGpu = chosen;
    }

    private GpuEntry[] Matching(string? pci) =>
        pci is null ? [] : Array.FindAll(_gpus, g => g.DeviceId.Contains(pci, StringComparison.Ordinal));

    private bool HasVendor(string pci) => Array.Exists(_gpus, g => g.Hw.HardwareType == (pci[..8] switch
    {
        "VEN_10DE" => HardwareType.GpuNvidia,
        "VEN_1002" => HardwareType.GpuAmd,
        "VEN_8086" => HardwareType.GpuIntel,
        _ => g.Hw.HardwareType, // fabricante que o LibreHardwareMonitor não lê: recarregar não adianta
    }));

    /// <summary>
    /// Recria as GPUs no LibreHardwareMonitor. Uma placa cujo driver (ex.: NVAPI) ainda não estava pronto
    /// quando o app abriu, como ao iniciar com o Windows, só aparece assim, sem reiniciar o app.
    /// </summary>
    private bool ReloadGpusIfDue()
    {
        long now = Environment.TickCount64;
        if (_computer is null || _gpuReloads >= MaxGpuReloads || now < _nextGpuReload) return false;
        _nextGpuReload = now + GpuReloadMs;
        _gpuReloads++;
        try
        {
            _computer.IsGpuEnabled = false;
            _computer.IsGpuEnabled = true;
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            return false;
        }
        _gpus = GpusOf(_computer.Hardware);
        _lastGpu = null;
        return true;
    }

    private static GpuEntry[] GpusOf(IEnumerable<IHardware> all) =>
        all.Where(h => h.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
            .Select(h => new GpuEntry(h)).ToArray();

    private const int MaxResolveTries = 6;

    private static void RefreshGpu(GpuEntry g)
    {
        g.Hw.Update();
        long now = Environment.TickCount64;
        if (g.Sensors is { Load: not null, Temp: not null } || now < g.NextResolve || g.ResolveTries >= MaxResolveTries) return;
        // Localizar sensores não toca o hardware; refeito a cada 10 s (até 6 vezes) enquanto faltar algum principal.
        g.NextResolve = now + ResolveRetryMs;
        g.ResolveTries++;
        var h = g.Hw;
        g.Sensors = new GpuSensors(
            Find(h, SensorType.Load, "GPU Core", "D3D 3D"),
            Find(h, SensorType.Temperature, "GPU Core"),
            Find(h, SensorType.Temperature, "GPU Hot Spot"),
            Find(h, SensorType.Clock, "GPU Core"),
            Find(h, SensorType.Power, "GPU Package", "GPU Power", "GPU Core"),
            Find(h, SensorType.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used", "D3D Shared Memory Used"),
            Find(h, SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total", "D3D Shared Memory Total"));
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
        _lastGpu = null;
        _gpuReloads = 0;
    }

    public void Dispose()
    {
        lock (_lock) Close();
    }
}
