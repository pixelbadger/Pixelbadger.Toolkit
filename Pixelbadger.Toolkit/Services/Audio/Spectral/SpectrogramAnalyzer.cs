namespace Pixelbadger.Toolkit.Services.Audio.Spectral;

/// <summary>
/// Reads an image back out of sound: the inverse of <see cref="SpectralPainter"/>. Each output column is a Hann-windowed FFT
/// centred on that column's moment; each output row takes the strongest bin in its frequency band, its level in decibels below
/// the loudest cell and its warmth from the left/right balance.
/// </summary>
public static class SpectrogramAnalyzer
{
    public const int WindowSize = 2048;
    private const double BinHz = (double)StereoPcm.SampleRate / WindowSize;
    private static readonly double[] Hann = BuildHann();

    public static SpectralImage Analyze(StereoPcm pcm, int width, int height, SpectrumRange range, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pcm);
        ArgumentNullException.ThrowIfNull(range);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);

        var (firstBin, lastBin) = BandBins(height, range);
        var magnitude = new double[width * height];
        var warmth = new float[width * height];

        Parallel.For(0, width, new ParallelOptions { CancellationToken = cancellationToken },
            () => (new double[WindowSize], new double[WindowSize], new double[WindowSize], new double[WindowSize]),
            (x, _, buffers) =>
            {
                var (lr, li, rr, ri) = buffers;
                var centre = (long)Math.Floor((x + 0.5) / width * pcm.Frames);
                Window(pcm.Left, centre, lr, li);
                Window(pcm.Right, centre, rr, ri);
                Fft.Forward(lr, li);
                Fft.Forward(rr, ri);

                for (var y = 0; y < height; y++)
                {
                    double bestPower = -1, bestL = 0, bestR = 0;
                    for (var k = firstBin[y]; k <= lastBin[y]; k++)
                    {
                        var pl = lr[k] * lr[k] + li[k] * li[k];
                        var pr = rr[k] * rr[k] + ri[k] * ri[k];
                        if (pl + pr <= bestPower) continue;
                        bestPower = pl + pr;
                        bestL = pl;
                        bestR = pr;
                    }

                    var cell = y * width + x;
                    magnitude[cell] = Math.Sqrt(bestPower);
                    warmth[cell] = bestPower <= 0
                        ? 0f
                        : (float)(Math.Atan2(Math.Sqrt(bestR), Math.Sqrt(bestL)) / (Math.PI / 4) - 1);
                }

                return buffers;
            },
            _ => { });

        var peak = 0.0;
        foreach (var m in magnitude) peak = Math.Max(peak, m);
        var level = new float[magnitude.Length];
        if (peak > 0)
        {
            for (var i = 0; i < level.Length; i++)
                level[i] = magnitude[i] <= 0 ? 0f : SpectralPalette.LevelForDb(20 * Math.Log10(magnitude[i] / peak));
        }

        return new SpectralImage(width, height, level, warmth);
    }

    /// <summary>
    /// The FFT bins each display row reads: those whose centres fall inside its band widened by one bin either side, so rows finer
    /// than the painted oscillators still see one and the picture shows no stripes.
    /// </summary>
    internal static (int[] First, int[] Last) BandBins(int height, SpectrumRange range)
    {
        var first = new int[height];
        var last = new int[height];
        var rowHz = range.Span / height;
        var maxBin = WindowSize / 2;
        for (var y = 0; y < height; y++)
        {
            var top = range.HighHz - y * rowHz;
            var bottom = top - rowHz;
            var a = (int)Math.Ceiling(bottom / BinHz) - 1;
            var b = (int)Math.Floor(top / BinHz) + 1;
            first[y] = Math.Clamp(a, 0, maxBin);
            last[y] = Math.Clamp(b, 0, maxBin);
        }

        return (first, last);
    }

    private static void Window(float[] samples, long centre, double[] re, double[] im)
    {
        var start = centre - WindowSize / 2;
        for (var i = 0; i < WindowSize; i++)
        {
            var at = start + i;
            re[i] = at >= 0 && at < samples.Length ? samples[at] * Hann[i] : 0;
            im[i] = 0;
        }
    }

    private static double[] BuildHann()
    {
        var w = new double[WindowSize];
        for (var i = 0; i < WindowSize; i++)
            w[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / WindowSize);
        return w;
    }
}
