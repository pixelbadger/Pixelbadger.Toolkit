using System.Globalization;

namespace Pixelbadger.Toolkit.Services.Audio.Spectral;

/// <summary>
/// The band of frequencies an image is painted into, top row = <see cref="HighHz"/>. Row r of n is centred on
/// HighHz - (r + 0.5) * (HighHz - LowHz) / n, so a painter and an analyser that share a range share a pixel grid.
/// </summary>
public sealed record SpectrumRange(double LowHz, double HighHz)
{
    public const double MinHz = 20;
    public const double MaxHz = 20000;

    public static SpectrumRange Default { get; } = new(500, 16000);

    public double Span => HighHz - LowHz;

    /// <summary>Centre frequency of row <paramref name="row"/> of <paramref name="rows"/>.</summary>
    public double RowCentre(int row, int rows) => HighHz - (row + 0.5) * Span / rows;

    /// <summary>Throws with a user-facing message naming the options when the range is out of bounds.</summary>
    public SpectrumRange Validate()
    {
        if (double.IsNaN(LowHz) || double.IsNaN(HighHz) || LowHz < MinHz || HighHz > MaxHz)
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"--low-freq and --high-freq must be between {MinHz} and {MaxHz} Hz"));
        if (HighHz - LowHz < 500)
            throw new InvalidOperationException("--high-freq must be at least 500 Hz above --low-freq");
        return this;
    }

    public override string ToString() => $"{Hz(LowHz)} – {Hz(HighHz)}";

    /// <summary>500 Hz, 1.5 kHz, 16 kHz.</summary>
    public static string Hz(double hz) => hz >= 1000
        ? (hz / 1000).ToString("0.#", CultureInfo.InvariantCulture) + " kHz"
        : hz.ToString("0", CultureInfo.InvariantCulture) + " Hz";
}
