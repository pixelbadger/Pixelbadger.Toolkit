namespace Pixelbadger.Toolkit.Services.Audio.Spectral;

/// <summary>
/// Paints an image into sound. Every image row becomes one sine oscillator at its row's centre frequency (top row highest);
/// across time each oscillator's loudness follows its row's pixels, so a spectrogram of the result draws the image. Pixel level
/// maps to decibels (<see cref="SpectralPalette.DynamicRangeDb"/>) and warmth to an equal-power stereo position.
/// </summary>
/// <remarks>
/// Oscillators start at fixed pseudo-random phases so hundreds of them sum to noise rather than a click; the output is
/// deterministic. Work is split into independent time chunks, each seeding its oscillators analytically, so threads never
/// share state.
/// </remarks>
public static class SpectralPainter
{
    public const double PeakLevel = 0.891; // -1 dBFS
    private const int ChunkFrames = 16384;
    private const int RenormaliseEvery = 512;
    private const int FadeFrames = StereoPcm.SampleRate / 100; // 10 ms
    private const int PhaseSeed = 0x5bec7;

    public static StereoPcm Paint(SpectralImage image, int frames, SpectrumRange range, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(range);
        ArgumentOutOfRangeException.ThrowIfLessThan(frames, 1);

        var rows = image.Height;
        var cols = image.Width;
        var gainL = new float[rows * cols];
        var gainR = new float[rows * cols];
        for (var i = 0; i < gainL.Length; i++)
        {
            var amplitude = SpectralPalette.AmplitudeForLevel(image.Level[i]);
            var theta = (image.Warmth[i] + 1) * Math.PI / 4;
            gainL[i] = (float)(amplitude * Math.Cos(theta));
            gainR[i] = (float)(amplitude * Math.Sin(theta));
        }

        var omega = new double[rows];
        var phase = new double[rows];
        var random = new Random(PhaseSeed);
        for (var r = 0; r < rows; r++)
        {
            omega[r] = 2 * Math.PI * range.RowCentre(r, rows) / StereoPcm.SampleRate;
            phase[r] = random.NextDouble() * 2 * Math.PI;
        }

        var left = new float[frames];
        var right = new float[frames];
        var chunks = (frames + ChunkFrames - 1) / ChunkFrames;
        Parallel.For(0, chunks, new ParallelOptions { CancellationToken = cancellationToken }, chunk =>
            PaintChunk(chunk * ChunkFrames, Math.Min(frames, (chunk + 1) * ChunkFrames), frames, cols, rows, gainL, gainR, omega, phase, left, right));

        Finish(left, right);
        return new StereoPcm(left, right);
    }

    private static void PaintChunk(int from, int to, int frames, int cols, int rows, float[] gainL, float[] gainR,
        double[] omega, double[] phase, float[] left, float[] right)
    {
        var length = to - from;
        // Column interpolation is the same for every row: pixel centres sit at (c + 0.5) / cols of the duration.
        var index = new int[length];
        var frac = new float[length];
        for (var i = 0; i < length; i++)
        {
            var u = (from + i + 0.5) / frames * cols - 0.5;
            var j = (int)Math.Floor(u);
            if (j < 0) { index[i] = 0; frac[i] = 0; }
            else if (j >= cols - 1) { index[i] = cols - 1; frac[i] = 0; }
            else { index[i] = j; frac[i] = (float)(u - j); }
        }

        var l = new double[length];
        var r2 = new double[length];
        for (var row = 0; row < rows; row++)
        {
            var rowOffset = row * cols;
            var start = phase[row] + omega[row] * from;
            var c = Math.Cos(start);
            var s = Math.Sin(start);
            var wc = Math.Cos(omega[row]);
            var ws = Math.Sin(omega[row]);
            for (var i = 0; i < length; i++)
            {
                var k = rowOffset + index[i];
                var t = frac[i];
                var next = index[i] + 1 < cols ? k + 1 : k;
                var aL = gainL[k] + (gainL[next] - gainL[k]) * t;
                var aR = gainR[k] + (gainR[next] - gainR[k]) * t;
                l[i] += aL * s;
                r2[i] += aR * s;

                var nc = c * wc - s * ws;
                s = s * wc + c * ws;
                c = nc;
                if ((i + 1) % RenormaliseEvery == 0)
                {
                    var norm = 1 / Math.Sqrt(c * c + s * s);
                    c *= norm;
                    s *= norm;
                }
            }
        }

        for (var i = 0; i < length; i++)
        {
            left[from + i] = (float)l[i];
            right[from + i] = (float)r2[i];
        }
    }

    // Fades the ends against clicks, then scales the loudest sample to -1 dBFS.
    private static void Finish(float[] left, float[] right)
    {
        var n = left.Length;
        var fade = Math.Min(FadeFrames, n / 2);
        for (var i = 0; i < fade; i++)
        {
            var g = (float)i / fade;
            left[i] *= g;
            right[i] *= g;
            left[n - 1 - i] *= g;
            right[n - 1 - i] *= g;
        }

        var peak = 0f;
        for (var i = 0; i < n; i++)
            peak = Math.Max(peak, Math.Max(Math.Abs(left[i]), Math.Abs(right[i])));
        if (peak <= 0) return;
        var scale = (float)(PeakLevel / peak);
        for (var i = 0; i < n; i++)
        {
            left[i] *= scale;
            right[i] *= scale;
        }
    }
}
