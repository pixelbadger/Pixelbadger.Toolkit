namespace Pixelbadger.Toolkit.Services.Audio.Spectral;

/// <summary>In-place iterative radix-2 complex FFT.</summary>
public static class Fft
{
    public static void Forward(Span<double> re, Span<double> im)
    {
        var n = re.Length;
        if (n != im.Length)
            throw new ArgumentException("Real and imaginary parts must have the same length");
        if (n == 0 || (n & (n - 1)) != 0)
            throw new ArgumentException("Length must be a power of two");

        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }

        for (var len = 2; len <= n; len <<= 1)
        {
            var angle = -2 * Math.PI / len;
            var wr = Math.Cos(angle);
            var wi = Math.Sin(angle);
            var half = len >> 1;
            for (var start = 0; start < n; start += len)
            {
                double cr = 1, ci = 0;
                for (var k = 0; k < half; k++)
                {
                    var a = start + k;
                    var b = a + half;
                    var tr = re[b] * cr - im[b] * ci;
                    var ti = re[b] * ci + im[b] * cr;
                    re[b] = re[a] - tr;
                    im[b] = im[a] - ti;
                    re[a] += tr;
                    im[a] += ti;
                    var next = cr * wr - ci * wi;
                    ci = cr * wi + ci * wr;
                    cr = next;
                }
            }
        }
    }
}
