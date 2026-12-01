using System.Globalization;
using Pixelbadger.Toolkit.Opus.Ogg;

namespace Pixelbadger.Toolkit.Services.Audio.Spectral;

/// <summary>
/// What a painted file says about the image inside it, kept as OpusTags comments: the band it was painted into and the
/// image's aspect ratio, so <c>audio spectrogram</c> can frame the picture without being told.
/// </summary>
public sealed record SpectralSignature(SpectrumRange Range, double Aspect)
{
    public const string LowKey = "PBTK_SPECTRUM_LOW";
    public const string HighKey = "PBTK_SPECTRUM_HIGH";
    public const string AspectKey = "PBTK_SPECTRUM_ASPECT";
    public const string Vendor = "Pixelbadger.Toolkit";

    public OpusTags ToTags() => new(Vendor,
    [
        new(LowKey, Format(Range.LowHz)),
        new(HighKey, Format(Range.HighHz)),
        new(AspectKey, Aspect.ToString("0.####", CultureInfo.InvariantCulture)),
    ]);

    /// <summary>The signature in <paramref name="tags"/>, or null when it has none or it is malformed.</summary>
    public static SpectralSignature? From(OpusTags tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        if (!TryParse(tags[LowKey], out var low) || !TryParse(tags[HighKey], out var high) || !TryParse(tags[AspectKey], out var aspect))
            return null;
        if (aspect is <= 0 or > 100 || low < SpectrumRange.MinHz || high > SpectrumRange.MaxHz || high <= low)
            return null;
        return new SpectralSignature(new SpectrumRange(low, high), aspect);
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

    private static bool TryParse(string? text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
}
