using System.Buffers;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;

namespace GeraFps.Core;

/// <summary>
/// Conta frames apresentados por processo via ETW (mesma técnica do PresentMon), sem injetar nada no jogo.
/// Usa os eventos de API (DXGI/D3D9) quando existem e, na falta deles, o Present do kernel gráfico
/// (cobre Vulkan e OpenGL).
/// </summary>
public sealed class PresentMonitor : IDisposable
{
    private const string SessionName = "GeraFPS-Presents";
    private const double BufferMs = 10_000;
    private const long StaleMs = 2500, PruneEveryMs = 30_000;
    private static readonly Guid Dxgi = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    private static readonly Guid D3D9 = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");
    private static readonly Guid DxgKrnl = new("802EC45A-1E99-4B83-9920-87C98277BA9D");
    private const int DxgiPresentStart = 42, D3D9PresentStart = 1, DxgKrnlPresent = 184;
    private const ulong DxgKrnlPresentKeyword = 0x8000000;

    private sealed class Track
    {
        public readonly List<double> Api = [];
        public readonly List<double> Kernel = [];
        public long LastSeenTicks;
    }

    private readonly ConcurrentDictionary<int, Track> _tracks = new();
    private TraceEventSession? _session;
    private long _lastPrune = Environment.TickCount64;

    public string? Error { get; private set; }
    public bool IsRunning => _session is not null;

    /// <summary>Liga ou desliga a captura (desligada quando o overlay está oculto ou sem métricas de FPS).</summary>
    public void SetEnabled(bool enabled)
    {
        if (enabled == IsRunning) return;
        if (enabled) Start(); else Stop();
    }

    private void Start()
    {
        try
        {
            Error = null;
            _session = new TraceEventSession(SessionName) { StopOnDispose = true };
            // Filtra os IDs na própria sessão ETW: só os eventos de Present chegam ao processo.
            Enable(_session, Dxgi, ulong.MaxValue, DxgiPresentStart);
            Enable(_session, D3D9, ulong.MaxValue, D3D9PresentStart);
            Enable(_session, DxgKrnl, DxgKrnlPresentKeyword, DxgKrnlPresent);
            var session = _session;
            session.Source.AllEvents += OnEvent;
            new Thread(() =>
            {
                try { session.Source.Process(); }
                catch (Exception ex) { Error = ex.Message; }
            }) { IsBackground = true, Name = "GeraFPS ETW" }.Start();
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            Stop();
        }
    }

    private static void Enable(TraceEventSession session, Guid provider, ulong keywords, int eventId) =>
        session.EnableProvider(provider, TraceEventLevel.Informational, keywords,
            new TraceEventProviderOptions { EventIDsToEnable = [eventId] });

    private void Stop()
    {
        _session?.Dispose();
        _session = null;
        _tracks.Clear();
    }

    private void OnEvent(TraceEvent e)
    {
        int id = (int)e.ID;
        bool api = (id == DxgiPresentStart && e.ProviderGuid == Dxgi) || (id == D3D9PresentStart && e.ProviderGuid == D3D9);
        if (!api && !(id == DxgKrnlPresent && e.ProviderGuid == DxgKrnl)) return;

        var track = _tracks.GetOrAdd(e.ProcessID, _ => new Track());
        double ts = e.TimeStampRelativeMSec;
        lock (track)
        {
            var list = api ? track.Api : track.Kernel;
            list.Add(ts);
            // Poda em lote (a cada ~1 s de excesso) para não deslocar a lista a cada frame.
            if (ts - list[0] > BufferMs + 1000)
                list.RemoveRange(0, CountOlderThan(list, ts - BufferMs));
            track.LastSeenTicks = Environment.TickCount64;
        }
    }

    private static int CountOlderThan(List<double> list, double min)
    {
        int i = list.BinarySearch(min);
        return i < 0 ? ~i : i;
    }

    public FrameStats GetStats(int pid)
    {
        PruneIfDue();
        if (!_tracks.TryGetValue(pid, out var track)) return FrameStats.Empty;

        double[] buffer;
        int count;
        lock (track)
        {
            if (Environment.TickCount64 - track.LastSeenTicks > StaleMs) return FrameStats.Empty;
            double kernelLast = track.Kernel.Count > 0 ? track.Kernel[^1] : double.MinValue;
            var list = track.Api.Count >= 2 && track.Api[^1] >= kernelLast - 2000 ? track.Api : track.Kernel;
            // Copia para um buffer emprestado e calcula fora do lock, sem travar o thread do ETW.
            count = list.Count;
            buffer = ArrayPool<double>.Shared.Rent(Math.Max(count, 1));
            CollectionsMarshal.AsSpan(list).CopyTo(buffer);
        }
        try { return FrameStats.Compute(buffer.AsSpan(0, count), lowWindowMs: BufferMs); }
        finally { ArrayPool<double>.Shared.Return(buffer); }
    }

    /// <summary>Descarta processos que pararam de apresentar frames.</summary>
    private void PruneIfDue()
    {
        long now = Environment.TickCount64;
        if (now - _lastPrune < PruneEveryMs) return;
        _lastPrune = now;
        foreach (var (pid, track) in _tracks)
            if (now - Volatile.Read(ref track.LastSeenTicks) > PruneEveryMs) _tracks.TryRemove(pid, out _);
    }

    public void Dispose() => Stop();
}
