using System.Globalization;
using Pixelbadger.Toolkit.Opus;
using Pixelbadger.Toolkit.Services.Audio;
using Pixelbadger.Toolkit.Services.Audio.Spectral;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace Pixelbadger.Toolkit.Components;

public sealed record AudioPaintSpectrumOptions(string Image, string OutFile, string Duration, double LowFreq, double HighFreq, int Bitrate);

/// <summary>Paints an image into the spectrum of a new stereo Ogg Opus file, signed with the band it was painted into and the image's size.</summary>
public sealed class AudioPaintSpectrumComponent
{
    /// <summary>Below about 384 kbps Opus folds bands and smudges the high half of the picture.</summary>
    public const int DefaultBitrate = 384000;

    /// <summary>Oscillators: one per painted row.</summary>
    public const int Rows = 256;

    /// <summary>Image columns per second of audio; the painter interpolates between them.</summary>
    public const int ColumnsPerSecond = 100;

    public static readonly TimeSpan MinDuration = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan MaxDuration = TimeSpan.FromMinutes(5);

    private readonly IOpusCodecFactory _factory;
    private readonly TextWriter _output;

    public AudioPaintSpectrumComponent(IOpusCodecFactory factory, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(output);
        _factory = factory;
        _output = output;
    }

    /// <summary>Throws with the user-facing message on any failure.</summary>
    public async Task RunAsync(AudioPaintSpectrumOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        AudioCommandSupport.ValidateBitrate(options.Bitrate);
        var range = new SpectrumRange(options.LowFreq, options.HighFreq).Validate();
        var duration = AudioTimeParser.Parse(options.Duration);
        if (duration < MinDuration || duration > MaxDuration)
            throw new InvalidOperationException("--duration must be between 1s and 5m");
        if (!File.Exists(options.Image))
            throw new FileNotFoundException($"Image file '{options.Image}' not found");

        AudioCommandSupport.EnsureOpusAvailable();
        var frames = (int)AudioCommandSupport.ToSamples(duration);
        var columns = Math.Max(2, (int)Math.Round(duration.TotalSeconds * ColumnsPerSecond));
        var (image, sourceWidth, sourceHeight) = await LoadAsync(options.Image, columns, cancellationToken);

        var pcm = SpectralPainter.Paint(image, frames, range, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var encoded = new OpusPcmEncoder(_factory).Encode(pcm.ToInterleaved16(), new OpusEncodeSettings(2, options.Bitrate));
        var signature = new SpectralSignature(range, sourceWidth, sourceHeight);
        var file = OpusSpliceEditor.CreateRecording(encoded, 2) with { TagsPacket = signature.ToTags().ToBytes() };
        AtomicFile.Replace(options.OutFile, stream => file.Write(stream, (uint)Random.Shared.NextInt64(1, uint.MaxValue)));

        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Painted '{options.Image}' into '{options.OutFile}': {AudioCommandSupport.Seconds(file.DurationSamples)}s, {range}"));
        _output.WriteLine($"See it with: pbtk audio spectrogram --file {Quote(options.OutFile)}");
    }

    /// <summary>The image resized to <paramref name="columns"/> x <see cref="Rows"/>, and its original size in pixels.</summary>
    internal static async Task<(SpectralImage Image, int Width, int Height)> LoadAsync(string path, int columns, CancellationToken cancellationToken)
    {
        Image<Rgba32> image;
        try
        {
            image = await Image.LoadAsync<Rgba32>(path, cancellationToken);
        }
        catch (Exception ex) when (ex is UnknownImageFormatException or InvalidImageContentException or NotSupportedException)
        {
            throw new InvalidOperationException($"Could not read image '{path}': {ex.Message}", ex);
        }

        using (image)
        {
            var (width, height) = (image.Width, image.Height);
            image.Mutate(x => x.Resize(new ResizeOptions
            {
                Size = new Size(columns, Rows),
                Mode = ResizeMode.Stretch,
                Sampler = KnownResamplers.Bicubic,
            }));
            var rgba = new byte[columns * Rows * 4];
            image.CopyPixelDataTo(rgba);
            return (SpectralImage.FromRgba(columns, Rows, rgba), width, height);
        }
    }

    private static string Quote(string path) => path.Contains(' ') ? $"\"{path}\"" : path;
}
