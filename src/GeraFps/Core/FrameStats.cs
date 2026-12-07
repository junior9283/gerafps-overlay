namespace GeraFps.Core;

/// <param name="Fps">Quadros exibidos por segundo (reais + gerados).</param>
/// <param name="GeneratedFps">Quadros por segundo criados por geração de quadros (DLSS/FSR/XeSS FG); 0 sem geração.</param>
/// <param name="GeneratedEstimated">O valor gerado foi estimado pelos marcadores de frame do jogo (Reflex/PCL), não informado quadro a quadro.</param>
public readonly record struct FrameStats(double Fps, double FrameTimeMs, double Low1Fps,
    double GeneratedFps = 0, bool GeneratedEstimated = false)
{
    public static readonly FrameStats Empty = new(0, 0, 0);

    /// <summary>Razão mínima presents/frames do jogo para considerar que há geração de quadros (2x, 3x, 4x).</summary>
    private const double MinFrameGenRatio = 1.5;

    public bool HasData => Fps > 0;
    public bool HasFrameGen => GeneratedFps > 0;
    /// <summary>Quadros renderizados pelo jogo (os que respondem ao comando).</summary>
    public double RealFps => Fps - GeneratedFps;

    /// <summary>
    /// Calcula FPS médio e frametime na janela final de <paramref name="windowMs"/> e o 1% low
    /// (média dos 1% piores frametimes) na janela final de <paramref name="lowWindowMs"/>.
    /// </summary>
    /// <param name="timestampsMs">Timestamps de Present em ms, em ordem crescente.</param>
    /// <param name="generatedMs">Timestamps dos Presents marcados como gerados (exato, quando o gerador informa).</param>
    /// <param name="appFramesMs">Timestamps dos frames do próprio jogo (marcadores PCL), para estimar os gerados.</param>
    public static FrameStats Compute(ReadOnlySpan<double> timestampsMs, double windowMs = 1000, double lowWindowMs = double.PositiveInfinity,
        ReadOnlySpan<double> generatedMs = default, ReadOnlySpan<double> appFramesMs = default)
    {
        int n = timestampsMs.Length;
        if (n < 2) return Empty;

        double end = timestampsMs[n - 1];
        int start = n - 2;
        while (start > 0 && timestampsMs[start - 1] >= end - windowMs) start--;

        int frames = n - 1 - start;
        double windowStart = timestampsMs[start];
        double span = end - windowStart;
        if (span <= 0) return Empty;
        double frameTime = span / frames;

        int lowStart = 0;
        while (lowStart < n - 2 && timestampsMs[lowStart] < end - lowWindowMs) lowStart++;

        // Seleciona os k maiores intervalos com um min-heap (sem ordenar todos).
        int intervals = n - 1 - lowStart;
        int k = Math.Max(1, intervals / 100);
        var worst = new PriorityQueue<double, double>(k + 1);
        for (int i = lowStart + 1; i < n; i++)
        {
            double dt = timestampsMs[i] - timestampsMs[i - 1];
            if (worst.Count < k) worst.Enqueue(dt, dt);
            else if (dt > worst.Peek()) worst.EnqueueDequeue(dt, dt);
        }
        double sum = 0;
        while (worst.TryDequeue(out var dt, out _)) sum += dt;
        double worstAvg = sum / k;

        // Frames gerados na mesma janela do FPS: marcação exata tem prioridade sobre a estimativa.
        int generated = Math.Min(CountInWindow(generatedMs, windowStart, end), frames);
        bool estimated = false;
        if (generated == 0 && CountInWindow(appFramesMs, windowStart, end) is > 0 and var appFrames
            && frames >= appFrames * MinFrameGenRatio)
        {
            generated = frames - appFrames;
            estimated = true;
        }

        return new FrameStats(1000 / frameTime, frameTime, worstAvg > 0 ? 1000 / worstAvg : 0,
            generated * 1000 / span, estimated);
    }

    /// <summary>Quantos timestamps (em ordem crescente) caem em (<paramref name="from"/>, <paramref name="to"/>].</summary>
    private static int CountInWindow(ReadOnlySpan<double> sorted, double from, double to)
    {
        int count = 0;
        for (int i = sorted.Length - 1; i >= 0 && sorted[i] > from; i--)
            if (sorted[i] <= to) count++;
        return count;
    }
}
