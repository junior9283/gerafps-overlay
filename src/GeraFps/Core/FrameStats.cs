namespace GeraFps.Core;

public readonly record struct FrameStats(double Fps, double FrameTimeMs, double Low1Fps)
{
    public static readonly FrameStats Empty = new(0, 0, 0);

    public bool HasData => Fps > 0;

    /// <summary>
    /// Calcula FPS médio e frametime na janela final de <paramref name="windowMs"/> e o 1% low
    /// (média dos 1% piores frametimes) na janela final de <paramref name="lowWindowMs"/>.
    /// </summary>
    /// <param name="timestampsMs">Timestamps de Present em ms, em ordem crescente.</param>
    public static FrameStats Compute(ReadOnlySpan<double> timestampsMs, double windowMs = 1000, double lowWindowMs = double.PositiveInfinity)
    {
        int n = timestampsMs.Length;
        if (n < 2) return Empty;

        double end = timestampsMs[n - 1];
        int start = n - 2;
        while (start > 0 && timestampsMs[start - 1] >= end - windowMs) start--;

        int frames = n - 1 - start;
        double span = end - timestampsMs[start];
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

        return new FrameStats(1000 / frameTime, frameTime, worstAvg > 0 ? 1000 / worstAvg : 0);
    }
}
