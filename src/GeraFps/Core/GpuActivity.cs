using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace GeraFps.Core;

/// <summary>
/// Descobre qual placa de vídeo um processo está usando pelos contadores "GPU Engine" do Windows
/// (os mesmos do Gerenciador de Tarefas). Eles vêm do agendador do kernel gráfico, sem chamar o
/// driver da placa, então consultar não acorda uma GPU dedicada que esteja dormindo.
/// Não é thread-safe: use de uma thread por vez.
/// </summary>
public sealed partial class GpuActivity : IDisposable
{
    private const long UnusedQueryMs = 30_000, AdapterReloadMs = 30_000;

    /// <param name="PciId">"VEN_10DE&amp;DEV_1F9D".</param>
    /// <param name="Name">Nome escrito pelo driver, já encurtado (ex.: "NVIDIA GeForce RTX 4060 Ti"); vale para qualquer placa.</param>
    public readonly record struct Adapter(string PciId, string? Name);

    private sealed class Query(nint handle, nint counter)
    {
        public readonly nint Handle = handle, Counter = counter;
        public long LastUsed = Environment.TickCount64;
    }

    private Dictionary<long, Adapter> _adapters = ReadAdapters();
    private readonly Dictionary<int, Query> _queries = [];
    private readonly int _dwmPid = DwmProcessId();
    private long _nextPrune, _nextAdapterReload;

    public GpuActivity() => Sample(_dwmPid); // a primeira coleta só estabelece a base da taxa

    /// <summary>
    /// Placa (id PCI "VEN_10DE&amp;DEV_1F9D" e nome) que o processo usa; se ele não usa nenhuma,
    /// a do compositor da área de trabalho (DWM). Null se não der para saber.
    /// </summary>
    public Adapter? AdapterFor(int pid) => Sample(pid) ?? Sample(_dwmPid);

    private Adapter? Sample(int pid)
    {
        if (pid <= 0) return null;
        PruneUnused();
        if (!_queries.TryGetValue(pid, out var q))
        {
            if (Open(pid) is { } created) _queries[pid] = created;
            return null;
        }
        q.LastUsed = Environment.TickCount64;
        if (PickAdapter(Collect(q)) is not { } luid) return null;
        // Placa ainda fora do cadastro (ex.: driver terminou de carregar depois do app): relê o registro.
        if (!_adapters.ContainsKey(luid) && Environment.TickCount64 >= _nextAdapterReload)
        {
            _nextAdapterReload = Environment.TickCount64 + AdapterReloadMs;
            _adapters = ReadAdapters();
        }
        return _adapters.TryGetValue(luid, out var adapter) ? adapter : null;
    }

    /// <summary>Soma a utilização por placa (LUID) e devolve a mais usada; null sem amostras.</summary>
    internal static long? PickAdapter(IEnumerable<(string Instance, double Value)> samples) =>
        samples.Select(s => (Luid: ParseLuid(s.Instance), s.Value))
            .Where(s => s.Luid is not null)
            .GroupBy(s => s.Luid!.Value)
            .MaxBy(g => g.Sum(s => Math.Max(0, s.Value)))?.Key;

    /// <summary>"pid_1_luid_0x00000000_0x0000E604_phys_0_eng_0_engtype_3D" → 0x0000E604.</summary>
    internal static long? ParseLuid(string instance)
    {
        var m = LuidRegex().Match(instance);
        if (!m.Success) return null;
        long high = long.Parse(m.Groups[1].Value, NumberStyles.HexNumber);
        long low = long.Parse(m.Groups[2].Value, NumberStyles.HexNumber);
        return (high << 32) | low;
    }

    [GeneratedRegex("luid_0x([0-9a-fA-F]{1,8})_0x([0-9a-fA-F]{1,8})")]
    private static partial Regex LuidRegex();

    internal static string PciId(int vendor, int device) => $"VEN_{vendor:X4}&DEV_{device:X4}";

    /// <summary>LUID → placa (id PCI e nome), a partir do cadastro de adaptadores que o DirectX mantém no registro.</summary>
    internal static Dictionary<long, Adapter> ReadAdapters()
    {
        var map = new Dictionary<long, Adapter>();
        using var root = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\DirectX");
        if (root is null) return map;
        foreach (var name in root.GetSubKeyNames())
        {
            using var key = root.OpenSubKey(name);
            if (key?.GetValue("AdapterLuid") is long luid && key.GetValue("VendorId") is int vendor && key.GetValue("DeviceId") is int device)
                map[luid] = new(PciId(vendor, device),
                    key.GetValue("Description") is string { Length: > 0 } description ? HardwareNames.Shorten(description) : null);
        }
        return map;
    }

    /// <summary>PID do compositor da área de trabalho (dwm.exe) desta sessão; 0 se não encontrado.</summary>
    private static int DwmProcessId()
    {
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        int found = 0;
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("dwm"))
        {
            using (p) if (found == 0 && p.SessionId == self.SessionId) found = p.Id;
        }
        return found;
    }

    private static Query? Open(int pid)
    {
        if (PdhOpenQuery(null, 0, out var handle) != 0) return null;
        if (PdhAddEnglishCounter(handle, $@"\GPU Engine(pid_{pid}_*)\Utilization Percentage", 0, out var counter) != 0
            || PdhCollectQueryData(handle) != 0)
        {
            PdhCloseQuery(handle);
            return null;
        }
        return new Query(handle, counter);
    }

    private static readonly int ItemSize = Marshal.SizeOf<PdhFmtCounterValueItem>();

    private static List<(string, double)> Collect(Query q)
    {
        var result = new List<(string, double)>();
        if (PdhCollectQueryData(q.Handle) != 0) return result;
        uint size = 0;
        if (PdhGetFormattedCounterArray(q.Counter, PdhFmtDouble, ref size, out _, 0) != PdhMoreData || size == 0) return result;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(q.Counter, PdhFmtDouble, ref size, out uint count, buffer) != 0) return result;
            for (int i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<PdhFmtCounterValueItem>(buffer + i * ItemSize);
                if (item.CStatus == 0) result.Add((Marshal.PtrToStringUni(item.Name) ?? "", item.Value));
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
        return result;
    }

    /// <summary>Fecha, a cada 30 s, as consultas de processos que deixaram de ser medidos.</summary>
    private void PruneUnused()
    {
        long now = Environment.TickCount64;
        if (now < _nextPrune) return;
        _nextPrune = now + UnusedQueryMs;
        foreach (var (pid, q) in _queries.Where(kv => kv.Key != _dwmPid && now - kv.Value.LastUsed > UnusedQueryMs).ToList())
        {
            PdhCloseQuery(q.Handle);
            _queries.Remove(pid);
        }
    }

    public void Dispose()
    {
        foreach (var q in _queries.Values) PdhCloseQuery(q.Handle);
        _queries.Clear();
    }

    private const uint PdhFmtDouble = 0x200, PdhMoreData = 0x800007D2;

    [StructLayout(LayoutKind.Sequential)]
    private struct PdhFmtCounterValueItem
    {
        public nint Name;
        public uint CStatus;
        public double Value;
    }

    [LibraryImport("pdh.dll", EntryPoint = "PdhOpenQueryW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhOpenQuery(string? dataSource, nint userData, out nint query);

    [LibraryImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhAddEnglishCounter(nint query, string path, nint userData, out nint counter);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhCollectQueryData(nint query);

    [LibraryImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")]
    private static partial uint PdhGetFormattedCounterArray(nint counter, uint format, ref uint bufferSize, out uint itemCount, nint buffer);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhCloseQuery(nint query);
}
