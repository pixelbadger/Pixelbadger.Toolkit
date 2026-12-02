using Pixelbadger.Toolkit.Services.Audio.Spectral;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Pixelbadger.Toolkit.Tests;

/// <summary>Shared fixtures for the spectral painting tests: tiny synthetic images and pure tones.</summary>
internal static class SpectralTestSupport
{
    /// <summary>A uniform image of one level and warmth.</summary>
    internal static SpectralImage Uniform(int width, int height, float level, float warmth = 0f) =>
        new(width, height, Enumerable.Repeat(level, width * height).ToArray(), Enumerable.Repeat(warmth, width * height).ToArray());

    /// <summary>Lit (level 1) where <paramref name="lit"/> is true, silent elsewhere.</summary>
    internal static SpectralImage Mask(int width, int height, Func<int, int, bool> lit, float warmth = 0f)
    {
        var level = new float[width * height];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                level[y * width + x] = lit(x, y) ? 1f : 0f;
        return new SpectralImage(width, height, level, Enumerable.Repeat(warmth, width * height).ToArray());
    }

    internal static StereoPcm Tone(double hz, int frames, float leftGain = 0.5f, float rightGain = 0.5f)
    {
        var l = new float[frames];
        var r = new float[frames];
        for (var i = 0; i < frames; i++)
        {
            var s = (float)Math.Sin(2 * Math.PI * hz * i / StereoPcm.SampleRate);
            l[i] = s * leftGain;
            r[i] = s * rightGain;
        }

        return new StereoPcm(l, r);
    }

    /// <summary>Writes a PNG: the left half <paramref name="left"/>, the right half <paramref name="right"/>.</summary>
    internal static void WriteSplitPng(string path, int width, int height, Rgba32 left, Rgba32 right)
    {
        using var image = new Image<Rgba32>(width, height);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                image[x, y] = x < width / 2 ? left : right;
        image.SaveAsPng(path);
    }

    /// <summary>Mean level of the cells inside a rectangle.</summary>
    internal static double MeanLevel(SpectralImage image, int x0, int y0, int x1, int y1)
    {
        double sum = 0;
        var n = 0;
        for (var y = y0; y < y1; y++)
            for (var x = x0; x < x1; x++)
            {
                sum += image.Level[y * image.Width + x];
                n++;
            }

        return sum / n;
    }
}
