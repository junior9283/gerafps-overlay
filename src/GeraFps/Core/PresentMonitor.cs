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
/// Geração de quadros: o FSR FG e o XeSS-FG marcam cada Present gerado no provedor Intel-PresentMon
/// (exato); com DLSS FG, os gerados são estimados pelos marcadores de frame do Reflex (PCL), que só
/// existem para os frames renderizados pelo jogo.
/// </summary>
public sealed class PresentMonitor : IDisposable
{
    private const string SessionName = "GeraFPS-Presents";
    private const double BufferMs = 10_000;
    /// <summary>Marcadores (gerados/frames do jogo) só entram na janela do FPS, não no 1% low: guardam bem menos.</summary>
    private const double MarkerBufferMs = 2000;
    private const long StaleMs = 2500, PruneEveryMs = 30_000;
    private static readonly Guid Dxgi = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    private static readonly Guid D3D9 = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");
    private static readonly Guid DxgKrnl = new("802EC45A-1E99-4B83-9920-87C98277BA9D");
    private static readonly Guid IntelPresentMon = new("ECAA4712-4644-442F-B94C-A32F6CF8A499");
    private static readonly Guid NvidiaPcl = new("0D216F06-82A6-4D49-BC4F-8F38AE56EFAB");
    private const int DxgiPresentStart = 42, D3D9PresentStart = 1, DxgKrnlPresent = 184, PresentFrameType = 1;
    private const ulong DxgKrnlPresentKeyword = 0x8000000, FrameTypesKeyword = 0x1;
    /// <summary>Tipos de quadro gerado (Intel_PresentMon::FrameType): XeSS-FG, AFMF e FSR FG.</summary>
    private const byte IntelXefg = 50, AmdAfmf = 100, AmdFsrFg = 101;
    private const int PclPresentStart = 4;

    private enum Series { Api, Kernel, Generated, AppFrames }

    private sealed class Track
    {
        public readonly List<double> Api = [];
        public readonly List<double> Kernel = [];
        public readonly List<double> Generated = [];
        public readonly List<double> AppFrames = [];
        public long LastSeenTicks;

        public List<double> this[Series series] => series switch
        {
            Series.Api => Api,
            Series.Kernel => Kernel,
            Series.Generated => Generated,
            _ => AppFrames,
        };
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
            Enable(_session, IntelPresentMon, FrameTypesKeyword, PresentFrameType);
            // TraceLogging (sem IDs fixos): decodificado pelo parser dinâmico, que dá nome e campos do evento.
            _session.EnableProvider(NvidiaPcl, TraceEventLevel.Verbose);
            var session = _session;
            session.Source.AllEvents += OnEvent;
            session.Source.Dynamic.All += OnPclEvent;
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
        var provider = e.ProviderGuid;
        if (id == PresentFrameType && provider == IntelPresentMon)
        {
            // Payload empacotado: FrameId (uint32) seguido de FrameType (uint8).
            if (e.EventDataLength >= 5 && Marshal.ReadByte(e.DataStart, 4) is IntelXefg or AmdAfmf or AmdFsrFg)
                Append(e, Series.Generated);
            return;
        }
        bool api = (id == DxgiPresentStart && provider == Dxgi) || (id == D3D9PresentStart && provider == D3D9);
        if (api || (id == DxgKrnlPresent && provider == DxgKrnl))
            Append(e, api ? Series.Api : Series.Kernel);
    }

    private void OnPclEvent(TraceEvent e)
    {
        if (e.ProviderGuid == NvidiaPcl && e.EventName is "PCLStatsEvent" or "ReflexStatsEvent"
            && e.PayloadByName("Marker") is IConvertible marker && marker.ToInt32(null) == PclPresentStart)
            Append(e, Series.AppFrames);
    }

    private void Append(TraceEvent e, Series series)
    {
        var track = _tracks.GetOrAdd(e.ProcessID, _ => new Track());
        double ts = e.TimeStampRelativeMSec;
        bool present = series is Series.Api or Series.Kernel;
        double keepMs = present ? BufferMs : MarkerBufferMs;
        lock (track)
        {
            var list = track[series];
            list.Add(ts);
            // Poda em lote (a cada ~1 s de excesso) para não deslocar a lista a cada frame.
            if (ts - list[0] > keepMs + 1000)
                list.RemoveRange(0, CountOlderThan(list, ts - keepMs));
            // Só Presents mantêm o processo vivo; marcadores sozinhos não contam como atividade.
            if (present) track.LastSeenTicks = Environment.TickCount64;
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

        double[] presents, generated, appFrames;
        int count, generatedCount, appCount;
        lock (track)
        {
            if (Environment.TickCount64 - track.LastSeenTicks > StaleMs) return FrameStats.Empty;
            double kernelLast = track.Kernel.Count > 0 ? track.Kernel[^1] : double.MinValue;
            var list = track.Api.Count >= 2 && track.Api[^1] >= kernelLast - 2000 ? track.Api : track.Kernel;
            // Copia para buffers emprestados e calcula fora do lock, sem travar o thread do ETW.
            presents = Rent(list, out count);
            generated = Rent(track.Generated, out generatedCount);
            appFrames = Rent(track.AppFrames, out appCount);
        }
        try
        {
            return FrameStats.Compute(presents.AsSpan(0, count), lowWindowMs: BufferMs,
                generatedMs: generated.AsSpan(0, generatedCount), appFramesMs: appFrames.AsSpan(0, appCount));
        }
        finally
        {
            ArrayPool<double>.Shared.Return(presents);
            ArrayPool<double>.Shared.Return(generated);
            ArrayPool<double>.Shared.Return(appFrames);
        }
    }

    private static double[] Rent(List<double> list, out int count)
    {
        count = list.Count;
        var buffer = ArrayPool<double>.Shared.Rent(Math.Max(count, 1));
        CollectionsMarshal.AsSpan(list).CopyTo(buffer);
        return buffer;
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
