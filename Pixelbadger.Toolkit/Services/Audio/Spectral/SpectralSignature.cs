using System.Globalization;
using Pixelbadger.Toolkit.Opus.Ogg;

namespace Pixelbadger.Toolkit.Services.Audio.Spectral;

/// <summary>
/// What a painted file says about the image inside it, kept as OpusTags comments: the band it was painted into and the
/// source image's size in pixels, so <c>audio spectrogram</c> can reproduce the picture at its true shape and size.
/// </summary>
public sealed record SpectralSignature(SpectrumRange Range, int Width, int Height)
{
    public const string LowKey = "PBTK_SPECTRUM_LOW";
    public const string HighKey = "PBTK_SPECTRUM_HIGH";
    public const string WidthKey = "PBTK_SPECTRUM_WIDTH";
    public const string HeightKey = "PBTK_SPECTRUM_HEIGHT";
    public const string Vendor = "Pixelbadger.Toolkit";
    public const int MaxDimension = 65535;

    /// <summary>Width over height of the source image.</summary>
    public double Aspect => (double)Width / Height;

    public OpusTags ToTags() => new(Vendor,
    [
        new(LowKey, Format(Range.LowHz)),
        new(HighKey, Format(Range.HighHz)),
        new(WidthKey, Width.ToString(CultureInfo.InvariantCulture)),
        new(HeightKey, Height.ToString(CultureInfo.InvariantCulture)),
    ]);

    /// <summary>The signature in <paramref name="tags"/>, or null when it has none or it is malformed.</summary>
    public static SpectralSignature? From(OpusTags tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        if (!TryParse(tags[LowKey], out var low) || !TryParse(tags[HighKey], out var high)
            || !TryParseSize(tags[WidthKey], out var width) || !TryParseSize(tags[HeightKey], out var height))
            return null;
        if (low < SpectrumRange.MinHz || high > SpectrumRange.MaxHz || high <= low)
            return null;
        return new SpectralSignature(new SpectrumRange(low, high), width, height);
    }

    /// <summary>The signature in a file's tags header, or null when the header cannot be read or carries none.</summary>
    public static SpectralSignature? From(OggOpusFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        try
        {
            return From(OpusTags.Parse(file.TagsPacket));
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private static string Format(double hz) => hz.ToString("0.##", CultureInfo.InvariantCulture);

    private static bool TryParseSize(string? text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value is >= 1 and <= MaxDimension;

    private static bool TryParse(string? text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
}
