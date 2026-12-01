namespace Pixelbadger.Toolkit.Services.Audio.Spectral;

/// <summary>48 kHz stereo audio as two equal-length float channels, nominally -1..1.</summary>
public sealed class StereoPcm
{
    public const int SampleRate = 48000;

    public StereoPcm(float[] left, float[] right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        if (left.Length != right.Length)
            throw new ArgumentException("Left and right channels must have the same length", nameof(right));
        Left = left;
        Right = right;
    }

    public float[] Left { get; }

    public float[] Right { get; }

    public int Frames => Left.Length;

    public TimeSpan Duration => TimeSpan.FromTicks(Frames * TimeSpan.TicksPerSecond / SampleRate);

    /// <summary>Interleaved 16-bit stereo, clamped and rounded to nearest.</summary>
    public short[] ToInterleaved16()
    {
        var pcm = new short[Frames * 2];
        for (var i = 0; i < Frames; i++)
        {
            pcm[i * 2] = ToSample(Left[i]);
            pcm[i * 2 + 1] = ToSample(Right[i]);
        }

        return pcm;
    }

    private static short ToSample(float value)
    {
        if (float.IsNaN(value)) return 0;
        return (short)Math.Round(Math.Clamp(value, -1f, 1f) * 32767.0, MidpointRounding.AwayFromZero);
    }
}
