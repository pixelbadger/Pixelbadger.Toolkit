using System.Globalization;
using Pixelbadger.Toolkit.Opus;
using Pixelbadger.Toolkit.Services.Audio;
using Pixelbadger.Toolkit.Services.Audio.Spectral;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Pixelbadger.Toolkit.Components;

public sealed record AudioSpectrogramOptions(
    string File, string? OutImage, int? Width, int? Height, double? LowFreq, double? HighFreq, bool Mute, string? OutputFormat, string? Device,
    SpectrumScale Scale = SpectrumScale.Linear);

/// <summary>
/// Shows the spectrogram of an Ogg Opus file: as a PNG, or live while it plays, the picture painting itself in time with the
/// sound. A file made by <c>audio paint-spectrum</c> carries its band and its image's pixel size, which are used unless overridden, so the picture comes back at its true shape.
/// </summary>
public sealed class AudioSpectrogramComponent
{
    public const int DefaultWidth = 1024;
    public const int DefaultHeight = 384;
    public const int MinImageSize = 16;
    public const int MaxImageWidth = 8192;
    public const int MaxImageHeight = 4096;
    /// <summary>The whole file is decoded into memory (8 bytes a frame), so length is capped: 10 minutes is about 230 MB.</summary>
    public static readonly TimeSpan MaxLength = TimeSpan.FromMinutes(10);
    private const int BlockFrames = 1024;
    private const int CancelledExitCode = 130;

    private readonly IOpusCodecFactory _codecs;
    private readonly IAudioPlaybackSinkFactory _sinkFactory;
    private readonly IAudioPlaybackSinkFactory _silentSinkFactory;
    private readonly Func<ISpectrogramPlaybackView> _viewFactory;
    private readonly TextWriter _output;

    public AudioSpectrogramComponent(IOpusCodecFactory codecs, IAudioPlaybackSinkFactory sinkFactory, IAudioPlaybackSinkFactory silentSinkFactory,
        Func<ISpectrogramPlaybackView> viewFactory, TextWriter output)
    {
        _codecs = codecs ?? throw new ArgumentNullException(nameof(codecs));
        _sinkFactory = sinkFactory ?? throw new ArgumentNullException(nameof(sinkFactory));
        _silentSinkFactory = silentSinkFactory ?? throw new ArgumentNullException(nameof(silentSinkFactory));
        _viewFactory = viewFactory ?? throw new ArgumentNullException(nameof(viewFactory));
        _output = output ?? throw new ArgumentNullException(nameof(output));
    }

    /// <summary>Returns 0, or 130 when playback is cancelled. Throws with the user-facing message on any failure.</summary>
    public async Task<int> RunAsync(AudioSpectrogramOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateImageSize(options.Width, options.Height);

        var (file, _) = AudioCommandSupport.ReadOpusFile(options.File);
        if (file.DurationSamples == 0)
            throw new InvalidOperationException($"File '{options.File}' contains no audio");
        if (file.DurationSamples > AudioCommandSupport.ToSamples(MaxLength))
            throw new InvalidOperationException($"File '{options.File}' is longer than 10 minutes, the most the spectrogram can show");
        var signature = SpectralSignature.From(file);
        var range = ResolveRange(options, signature);

        AudioCommandSupport.EnsureOpusAvailable();
        var audio = new OpusPcmDecoder(_codecs).Decode(file, cancellationToken);

        if (options.OutImage is not null)
        {
            WriteImage(options, audio, range, signature, cancellationToken);
            return 0;
        }

        return await PlayAsync(options, new SpectrogramPlaybackInfo(options.File, audio, range, ResolveAspect(options, signature)), cancellationToken);
    }

    /// <summary>
    /// The live view's shape: --width and --height together set it for any file; otherwise a painted file keeps its image's
    /// shape; otherwise none, and the view fills the terminal.
    /// </summary>
    internal static double? ResolveAspect(AudioSpectrogramOptions options, SpectralSignature? signature) =>
        options.Width is { } w && options.Height is { } h ? (double)w / h : signature?.Aspect;

    internal static SpectrumRange ResolveRange(AudioSpectrogramOptions options, SpectralSignature? signature)
    {
        var fallback = signature?.Range ?? SpectrumRange.Default;
        return new SpectrumRange(options.LowFreq ?? fallback.LowHz, options.HighFreq ?? fallback.HighHz, options.Scale).Validate();
    }

    /// <summary>
    /// The PNG size. Both given: as given. One given: the other follows the painted image's aspect ratio. Neither: the painted
    /// image's own size, shrunk to fit the limits if needed. Unsigned audio falls back to <see cref="DefaultWidth"/> x
    /// <see cref="DefaultHeight"/>.
    /// </summary>
    internal static (int Width, int Height) ResolveSize(int? width, int? height, SpectralSignature? signature)
    {
        if (width is { } w && height is { } h) return (w, h);
        if (signature is null) return (width ?? DefaultWidth, height ?? DefaultHeight);
        var aspect = signature.Aspect;
        if (width is { } given) return (given, ClampHeight(given / aspect));
        if (height is { } tall) return (ClampWidth(tall * aspect), tall);

        // The painted size, scaled down uniformly when it is beyond the limits.
        var scale = Math.Min(1.0, Math.Min((double)MaxImageWidth / signature.Width, (double)MaxImageHeight / signature.Height));
        return (ClampWidth(signature.Width * scale), ClampHeight(signature.Height * scale));
    }

    private static int ClampWidth(double w) => Math.Clamp((int)Math.Round(w), MinImageSize, MaxImageWidth);

    private static int ClampHeight(double h) => Math.Clamp((int)Math.Round(h), MinImageSize, MaxImageHeight);

    private static void ValidateImageSize(int? width, int? height)
    {
        if (width is < MinImageSize or > MaxImageWidth)
            throw new InvalidOperationException($"--width must be between {MinImageSize} and {MaxImageWidth}");
        if (height is < MinImageSize or > MaxImageHeight)
            throw new InvalidOperationException($"--height must be between {MinImageSize} and {MaxImageHeight}");
    }

    private void WriteImage(AudioSpectrogramOptions options, StereoPcm audio, SpectrumRange range, SpectralSignature? signature, CancellationToken cancellationToken)
    {
        var (width, height) = ResolveSize(options.Width, options.Height, signature);
        var spectrum = SpectrogramAnalyzer.Analyze(audio, width, height, range, cancellationToken);

        using var image = new Image<Rgb24>(width, height);
        image.ProcessPixelRows(rows =>
        {
            for (var y = 0; y < height; y++)
            {
                var row = rows.GetRowSpan(y);
                for (var x = 0; x < width; x++)
                {
                    var c = SpectralPalette.Color(spectrum.Level[y * width + x], spectrum.Warmth[y * width + x]);
                    row[x] = new Rgb24(c.R, c.G, c.B);
                }
            }
        });
        AtomicFile.Replace(options.OutImage!, stream => image.SaveAsPng(stream));

        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Wrote the spectrogram of '{options.File}' to '{options.OutImage}': {width}x{height}, {range}"));
    }

    private async Task<int> PlayAsync(AudioSpectrogramOptions options, SpectrogramPlaybackInfo info, CancellationToken cancellationToken)
    {
        var defaults = AudioPlaybackDefaults.ForCurrentPlatform();
        var playbackOptions = new AudioPlaybackOptions(options.OutputFormat ?? defaults.Format, options.Device ?? defaults.Device);
        using var view = _viewFactory();
        IAudioPlaybackSink? sink = null;
        long frames = 0;
        try
        {
            sink = (options.Mute ? _silentSinkFactory : _sinkFactory).Open(playbackOptions);
            view.Start(info);

            var left = info.Audio.Left;
            var right = info.Audio.Right;
            var pcm = new short[BlockFrames * 2];
            while (frames < info.Audio.Frames)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var count = (int)Math.Min(BlockFrames, info.Audio.Frames - frames);
                for (var i = 0; i < count; i++)
                {
                    pcm[i * 2] = MidiPlayComponent.ToSample(left[frames + i]);
                    pcm[i * 2 + 1] = MidiPlayComponent.ToSample(right[frames + i]);
                }

                await sink.WriteAsync(pcm.AsMemory(0, count * 2), cancellationToken).AsTask()
                    .WaitAsync(cancellationToken).ConfigureAwait(false);
                frames += count;
                view.Update(left.AsSpan((int)(frames - count), count), right.AsSpan((int)(frames - count), count), ElapsedFor(frames));
            }

            await sink.CompleteAsync(cancellationToken).ConfigureAwait(false);
            view.Finish(ElapsedFor(frames));
            return 0;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Killing ffmpeg first unblocks any pipe write still in flight.
            var toDispose = sink;
            sink = null;
            if (toDispose is not null)
                await toDispose.DisposeAsync().ConfigureAwait(false);
            view.Stop(ElapsedFor(frames));
            return CancelledExitCode;
        }
        finally
        {
            if (sink is not null)
                await sink.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static TimeSpan ElapsedFor(long frames) =>
        TimeSpan.FromTicks(frames * TimeSpan.TicksPerSecond / StereoPcm.SampleRate);
}
