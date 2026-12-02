using Pixelbadger.Toolkit.Components;

namespace Pixelbadger.Toolkit.Services.Audio.Spectral;

/// <summary>
/// The colour of a spectrogram cell from its level (0..1, i.e. dB above the floor) and stereo position. Centred sound runs the
/// classic black → violet → amber → white heat ramp; sound panned left cools toward indigo and cyan, panned right warms toward
/// crimson and pink, the same cyan/pink the braille oscilloscope gives the left and right channels.
/// </summary>
public static class SpectralPalette
{
    /// <summary>Loudness range a level of 0..1 spans; the painter and analyser share it so an image survives the round trip.</summary>
    public const double DynamicRangeDb = 60;

    // Stops at level 0, 0.45, 0.8 and 1 for each of the three ramps.
    private static readonly (float R, float G, float B)[] Neutral = [(0, 0, 0), (96, 28, 128), (255, 170, 72), (255, 248, 230)];
    private static readonly (float R, float G, float B)[] Cool = [(0, 0, 0), (28, 44, 150), (95, 215, 255), (235, 250, 255)];
    private static readonly (float R, float G, float B)[] Warm = [(0, 0, 0), (150, 24, 70), (255, 95, 165), (255, 236, 246)];
    private static readonly float[] Stops = [0f, 0.45f, 0.8f, 1f];

    public static PixelColor Color(float level, float warmth)
    {
        if (float.IsNaN(level)) level = 0;
        if (float.IsNaN(warmth)) warmth = 0;
        level = Math.Clamp(level, 0f, 1f);
        warmth = Math.Clamp(warmth, -1f, 1f);

        var n = Ramp(Neutral, level);
        var side = Ramp(warmth < 0 ? Cool : Warm, level);
        var w = Math.Abs(warmth);
        return new PixelColor(
            ToByte(n.R + (side.R - n.R) * w),
            ToByte(n.G + (side.G - n.G) * w),
            ToByte(n.B + (side.B - n.B) * w));
    }

    /// <summary>Level 0..1 for a magnitude <paramref name="db"/> decibels relative to the loudest cell.</summary>
    public static float LevelForDb(double db) => (float)Math.Clamp(1 + db / DynamicRangeDb, 0, 1);

    /// <summary>Linear amplitude (1 = loudest) for a level; 0 for levels at or below the floor.</summary>
    public static double AmplitudeForLevel(float level) =>
        level <= 1f / 255f ? 0 : Math.Pow(10, (Math.Min(level, 1f) - 1) * DynamicRangeDb / 20);

    /// <summary>Linear blend of two colours, t = 0 → a, t = 1 → b.</summary>
    public static PixelColor Mix(PixelColor a, PixelColor b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return new PixelColor(ToByte(a.R + (b.R - a.R) * t), ToByte(a.G + (b.G - a.G) * t), ToByte(a.B + (b.B - a.B) * t));
    }

    /// <summary>Each channel multiplied by <paramref name="gain"/>, saturating.</summary>
    public static PixelColor Scale(PixelColor c, float gain) => new(ToByte(c.R * gain), ToByte(c.G * gain), ToByte(c.B * gain));

    private static (float R, float G, float B) Ramp((float R, float G, float B)[] ramp, float level)
    {
        var i = 1;
        while (i < Stops.Length - 1 && level > Stops[i]) i++;
        var t = (level - Stops[i - 1]) / (Stops[i] - Stops[i - 1]);
        var a = ramp[i - 1];
        var b = ramp[i];
        return (a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
    }

    private static byte ToByte(float v) => (byte)Math.Clamp(MathF.Round(v), 0, 255);
}
