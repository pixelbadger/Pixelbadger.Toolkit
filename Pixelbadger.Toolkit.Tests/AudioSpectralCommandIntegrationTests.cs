using FluentAssertions;
using Pixelbadger.Toolkit.Opus.Ogg;
using Pixelbadger.Toolkit.Services.Audio.Spectral;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Pixelbadger.Toolkit.Tests;

/// <summary>End-to-end tests of audio paint-spectrum and audio spectrogram against the built tool; ffprobe checks the files independently.</summary>
public class AudioSpectralCommandIntegrationTests : IDisposable
{
    private readonly string _dir;

    public AudioSpectralCommandIntegrationTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private string P(string name) => Path.Combine(_dir, name);

    private static Task<(int ExitCode, string Out, string Err)> Pbtk(params string[] args) => ToolkitProcess.RunAsync(null, args);

    private string Picture()
    {
        var path = P("pic.png");
        // Warm top-left quadrant, cool bottom-right, black elsewhere.
        using var image = new Image<Rgba32>(40, 20);
        for (var y = 0; y < 20; y++)
            for (var x = 0; x < 40; x++)
                image[x, y] = x < 20 && y < 10 ? new Rgba32(255, 255, 0) : x >= 20 && y >= 10 ? new Rgba32(0, 255, 255) : new Rgba32(0, 0, 0);
        image.SaveAsPng(path);
        return path;
    }

    [Fact]
    public async Task PaintSpectrum_ThenSpectrogram_ShouldRoundTripThePicture()
    {
        var opus = P("pic.opus");
        var png = P("spec.png");

        var paint = await Pbtk("audio", "paint-spectrum", "--image", Picture(), "--out-file", opus, "--duration", "2s");
        var show = await Pbtk("audio", "spectrogram", "--file", opus, "--out-image", png, "--width", "80");

        paint.ExitCode.Should().Be(0, paint.Out + paint.Err);
        paint.Out.Should().Contain($"into '{opus}': 2.000s, 500 Hz – 16 kHz");
        var probe = AudioTestSupport.Probe(opus);
        probe.Codec.Should().Be("opus");
        probe.Channels.Should().Be(2);
        probe.Duration.Should().BeApproximately(2 + 312 / 48000.0, 0.002);

        show.ExitCode.Should().Be(0, show.Out + show.Err);
        show.Out.Should().Contain("80x40, 500 Hz – 16 kHz", "the painted 40x20 image's shape sets the height");
        using var spectrum = Image.Load<Rgb24>(png);
        static int Brightness(Rgb24 c) => c.R + c.G + c.B;
        Brightness(spectrum[10, 10]).Should().BeGreaterThan(400, "the lit top-left quadrant");
        Brightness(spectrum[70, 30]).Should().BeGreaterThan(400, "the lit bottom-right quadrant");
        Brightness(spectrum[70, 10]).Should().BeLessThan(150, "the dark top-right quadrant");
        Brightness(spectrum[10, 30]).Should().BeLessThan(150, "the dark bottom-left quadrant");
        // Yellow is warm (red over blue) and cyan cool: the stereo position carries the colour.
        (spectrum[10, 10].R - spectrum[10, 10].B).Should().BeGreaterThan(spectrum[70, 30].R - spectrum[70, 30].B + 60);
    }

    [Fact]
    public async Task Spectrogram_ShouldReproduceThePaintedImageSize_WhenNoSizeGiven()
    {
        var opus = P("size.opus");
        var png = P("size.png");
        (await Pbtk("audio", "paint-spectrum", "--image", Picture(), "--out-file", opus, "--duration", "1s")).ExitCode.Should().Be(0);

        var r = await Pbtk("audio", "spectrogram", "--file", opus, "--out-image", png);

        r.ExitCode.Should().Be(0, r.Out + r.Err);
        using var image = Image.Load<Rgb24>(png);
        (image.Width, image.Height).Should().Be((40, 20));
    }

    [Fact]
    public async Task Spectrogram_ShouldDrawALogAxis_WhenAsked()
    {
        var opus = P("log.opus");
        (await Pbtk("audio", "paint-spectrum", "--image", Picture(), "--out-file", opus, "--duration", "1s")).ExitCode.Should().Be(0);

        var r = await Pbtk("audio", "spectrogram", "--file", opus, "--out-image", P("log.png"), "--scale", "log");

        r.ExitCode.Should().Be(0, r.Out + r.Err);
        r.Out.Should().Contain("40x20, 500 Hz – 16 kHz (log)");
    }

    [Fact]
    public async Task Spectrogram_ShouldPlayMutedWithPlainOutput_WhenOutputIsRedirected()
    {
        var opus = P("short.opus");
        (await Pbtk("audio", "paint-spectrum", "--image", Picture(), "--out-file", opus, "--duration", "1s")).ExitCode.Should().Be(0);

        var r = await Pbtk("audio", "spectrogram", "--file", opus, "--mute");

        r.ExitCode.Should().Be(0, r.Out + r.Err);
        r.Out.Should().Contain($"Playing '{opus}' (0:01)").And.Contain($"Played '{opus}' (0:01)");
    }

    [Fact]
    public async Task PaintSpectrum_ShouldFailWithMessage_WhenImageIsMissing()
    {
        var r = await Pbtk("audio", "paint-spectrum", "--image", P("none.png"), "--out-file", P("o.opus"));

        r.ExitCode.Should().Be(1);
        r.Out.Should().Contain($"Error: Image file '{P("none.png")}' not found");
        File.Exists(P("o.opus")).Should().BeFalse();
    }

    [Fact]
    public async Task Spectrogram_ShouldFailWithMessage_WhenFileIsMissing()
    {
        var r = await Pbtk("audio", "spectrogram", "--file", P("none.opus"), "--out-image", P("o.png"));

        r.ExitCode.Should().Be(1);
        r.Out.Should().Contain($"Error: File '{P("none.opus")}' not found");
    }

    [Fact]
    public async Task PaintSpectrum_ShouldWriteReadableSignature()
    {
        var opus = P("sig.opus");

        await Pbtk("audio", "paint-spectrum", "--image", Picture(), "--out-file", opus, "--duration", "1s", "--low-freq", "1000", "--high-freq", "12000");

        using var stream = File.OpenRead(opus);
        SpectralSignature.From(OggOpusFile.Read(stream)).Should().Be(new SpectralSignature(new SpectrumRange(1000, 12000), 40, 20));
    }
}
