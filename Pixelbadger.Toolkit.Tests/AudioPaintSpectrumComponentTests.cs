using FluentAssertions;
using Pixelbadger.Toolkit.Components;
using Pixelbadger.Toolkit.Opus;
using Pixelbadger.Toolkit.Opus.Ogg;
using Pixelbadger.Toolkit.Services.Audio.Spectral;
using SixLabors.ImageSharp.PixelFormats;

namespace Pixelbadger.Toolkit.Tests;

public class AudioPaintSpectrumComponentTests : IDisposable
{
    private readonly string _dir;
    private readonly StringWriter _output = new();

    public AudioPaintSpectrumComponentTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private string P(string name) => Path.Combine(_dir, name);

    private AudioPaintSpectrumComponent Component() => new(new OpusCodecFactory(), _output);

    private static AudioPaintSpectrumOptions Options(string image, string outFile, string duration = "2s", double low = 500, double high = 16000, int bitrate = 384000) =>
        new(image, outFile, duration, low, high, bitrate);

    private static OggOpusFile Load(string path)
    {
        using var stream = File.OpenRead(path);
        return OggOpusFile.Read(stream);
    }

    private string SplitImage(int width = 64, int height = 32)
    {
        var path = P("split.png");
        // Left half white, right half black: the first second sounds, the second is silent.
        SpectralTestSupport.WriteSplitPng(path, width, height, new Rgba32(255, 255, 255), new Rgba32(0, 0, 0));
        return path;
    }

    [Fact]
    public async Task RunAsync_ShouldWriteSignedStereoOpusOfTheRequestedLength()
    {
        var outFile = P("out.opus");

        await Component().RunAsync(Options(SplitImage(64, 32), outFile), CancellationToken.None);

        var file = Load(outFile);
        file.Head.ChannelCount.Should().Be(2);
        file.DurationSamples.Should().Be(96000);
        SpectralSignature.From(file).Should().Be(new SpectralSignature(new SpectrumRange(500, 16000), 64, 32));
        _output.ToString().Should().Be(
            $"Painted '{P("split.png")}' into '{outFile}': 2.000s, 500 Hz – 16 kHz{Environment.NewLine}" +
            $"See it with: pbtk audio spectrogram --file {outFile}{Environment.NewLine}");
    }

    [Fact]
    public async Task RunAsync_ShouldPaintThePictureIntoTheSpectrum()
    {
        var outFile = P("out.opus");
        await Component().RunAsync(Options(SplitImage(), outFile), CancellationToken.None);

        var pcm = new OpusPcmDecoder(new OpusCodecFactory()).Decode(Load(outFile));
        var spectrum = SpectrogramAnalyzer.Analyze(pcm, 40, 20, SpectrumRange.Default);

        SpectralTestSupport.MeanLevel(spectrum, 2, 0, 18, 20).Should().BeGreaterThan(0.85);
        SpectralTestSupport.MeanLevel(spectrum, 22, 0, 38, 20).Should().BeLessThan(0.15);
    }

    [Fact]
    public async Task RunAsync_ShouldQuotePathInHint_WhenItContainsSpaces()
    {
        var outFile = P("my song.opus");

        await Component().RunAsync(Options(SplitImage(), outFile), CancellationToken.None);

        _output.ToString().Should().Contain($"--file \"{outFile}\"");
    }

    [Fact]
    public async Task LoadAsync_ShouldResizeToRowsAndReportOriginalSize()
    {
        var (image, width, height) = await AudioPaintSpectrumComponent.LoadAsync(SplitImage(30, 10), 50, CancellationToken.None);

        image.Width.Should().Be(50);
        image.Height.Should().Be(AudioPaintSpectrumComponent.Rows);
        (width, height).Should().Be((30, 10));
        image.Level[0].Should().BeApproximately(1f, 0.01f);
        image.Level[49].Should().BeApproximately(0f, 0.01f);
    }

    [Fact]
    public async Task RunAsync_ShouldThrow_WhenImageIsMissing()
    {
        var act = () => Component().RunAsync(Options(P("nope.png"), P("o.opus")), CancellationToken.None);

        await act.Should().ThrowAsync<FileNotFoundException>().WithMessage($"Image file '{P("nope.png")}' not found");
    }

    [Fact]
    public async Task RunAsync_ShouldThrow_WhenImageIsNotAnImage()
    {
        File.WriteAllText(P("fake.png"), "not an image");

        var act = () => Component().RunAsync(Options(P("fake.png"), P("o.opus")), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage($"Could not read image '{P("fake.png")}'*");
        File.Exists(P("o.opus")).Should().BeFalse();
    }

    [Theory]
    [InlineData("0.5s")]
    [InlineData("6m")]
    public async Task RunAsync_ShouldThrow_WhenDurationIsOutOfRange(string duration)
    {
        var act = () => Component().RunAsync(Options(SplitImage(), P("o.opus"), duration), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("--duration must be between 1s and 5m");
    }

    [Fact]
    public async Task RunAsync_ShouldThrow_WhenDurationIsMalformed()
    {
        var act = () => Component().RunAsync(Options(SplitImage(), P("o.opus"), "soon"), CancellationToken.None);

        await act.Should().ThrowAsync<FormatException>().WithMessage("Invalid time 'soon'*");
    }

    [Fact]
    public async Task RunAsync_ShouldThrow_WhenBandIsInvalid()
    {
        var act = () => Component().RunAsync(Options(SplitImage(), P("o.opus"), low: 8000, high: 8100), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("--high-freq must be at least 500 Hz above --low-freq");
    }

    [Fact]
    public async Task RunAsync_ShouldThrow_WhenBitrateIsInvalid()
    {
        var act = () => Component().RunAsync(Options(SplitImage(), P("o.opus"), bitrate: 1000), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("--bitrate must be between 6000 and 510000");
    }

    [Fact]
    public async Task RunAsync_ShouldWriteNothing_WhenCancelled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = () => Component().RunAsync(Options(SplitImage(), P("o.opus")), cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        File.Exists(P("o.opus")).Should().BeFalse();
    }

    [Fact]
    public void Constructor_ShouldThrow_WhenDependencyIsNull()
    {
        ((Action)(() => new AudioPaintSpectrumComponent(null!, _output))).Should().Throw<ArgumentNullException>();
        ((Action)(() => new AudioPaintSpectrumComponent(new OpusCodecFactory(), null!))).Should().Throw<ArgumentNullException>();
    }
}
