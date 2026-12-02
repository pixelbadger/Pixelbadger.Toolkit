namespace Pixelbadger.Toolkit.Services.Audio.Spectral;

/// <summary>
/// An image reduced to what sound can carry: per pixel a level (0..1, how loud) and a warmth (-1 cool .. +1 warm, where in the
/// stereo field). Row 0 is the top of the image, painted at the highest frequency.
/// </summary>
public sealed class SpectralImage
{
    public SpectralImage(int width, int height, float[] level, float[] warmth)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(warmth);
        if (level.Length != width * height || warmth.Length != width * height)
            throw new ArgumentException("Level and warmth must hold width * height values");
        Width = width;
        Height = height;
        Level = level;
        Warmth = warmth;
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Row-major, 0 (silent) .. 1 (loudest).</summary>
    public float[] Level { get; }

    /// <summary>Row-major, -1 (blue: hard left) .. 0 (neutral: centre) .. +1 (red: hard right).</summary>
    public float[] Warmth { get; }

    /// <summary>
    /// Builds from 8-bit RGBA, row-major. Alpha composites over black; level is Rec. 709 luma of the sRGB values and warmth is
    /// red minus blue, so greys sit in the centre and a sunset leans right.
    /// </summary>
    public static SpectralImage FromRgba(int width, int height, ReadOnlySpan<byte> rgba)
    {
        if (rgba.Length != width * height * 4)
            throw new ArgumentException("RGBA data must hold width * height * 4 bytes", nameof(rgba));
        var level = new float[width * height];
        var warmth = new float[width * height];
        for (var i = 0; i < level.Length; i++)
        {
            var a = rgba[i * 4 + 3] / 255f;
            var r = rgba[i * 4] / 255f * a;
            var g = rgba[i * 4 + 1] / 255f * a;
            var b = rgba[i * 4 + 2] / 255f * a;
            level[i] = Math.Clamp(0.2126f * r + 0.7152f * g + 0.0722f * b, 0f, 1f);
            warmth[i] = Math.Clamp(r - b, -1f, 1f);
        }

        return new SpectralImage(width, height, level, warmth);
    }
}
