using FluentAssertions;
using Moq;
using Pixelbadger.Toolkit.Components;
using Pixelbadger.Toolkit.Opus;
using Pixelbadger.Toolkit.Opus.Ogg;
using Pixelbadger.Toolkit.Services.Audio;
using Pixelbadger.Toolkit.Services.Audio.Spectral;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Pixelbadger.Toolkit.Tests;

public class AudioSpectrogramComponentTests : IDisposable
{
    private readonly string _dir;
    private readonly StringWriter _output = new();
    private readonly List<string> _calls = new();
    private readonly List<short[]> _written = new();
    private readonly Mock<IAudioPlaybackSinkFactory> _sinkFactory = new();
    private readonly Mock<IAudioPlaybackSinkFactory> _silentFactory = new();
    private readonly Mock<IAudioPlaybackSink> _sink = new();
    private readonly RecordingView _view;
    private AudioPlaybackOptions? _openedWith;

    public AudioSpectrogramComponentTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(_dir);
        _sink.Setup(s => s.WriteAsync(It.IsAny<ReadOnlyMemory<short>>(), It.IsAny<CancellationToken>()))
            .Returns((ReadOnlyMemory<short> m, CancellationToken _) => { _written.Add(m.ToArray()); return ValueTask.CompletedTask; });
        _sink.Setup(s => s.CompleteAsync(It.IsAny<CancellationToken>())).Returns(() => { _calls.Add("sink.Complete"); return Task.CompletedTask; });
        _sink.Setup(s => s.DisposeAsync()).Returns(() => { _calls.Add("sink.Dispose"); return ValueTask.CompletedTask; });
        _sinkFactory.Setup(f => f.Open(It.IsAny<AudioPlaybackOptions>()))
            .Returns((AudioPlaybackOptions o) => { _calls.Add("sink.Open"); _openedWith = o; return _sink.Object; });
        _silentFactory.Setup(f => f.Open(It.IsAny<AudioPlaybackOptions>()))
            .Returns(() => { _calls.Add("silent.Open"); return _sink.Object; });
        _view = new RecordingView(_calls);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private string P(string name) => Path.Combine(_dir, name);

    private AudioSpectrogramComponent Component() =>
        new(new OpusCodecFactory(), _sinkFactory.Object, _silentFactory.Object, () => _view, _output);

    private static AudioSpectrogramOptions Options(string file, string? outImage = null, int? width = 64, int? height = null,
        double? low = null, double? high = null, bool mute = false) =>
        new(file, outImage, width, height, low, high, mute, "fmt", "dev");

    /// <summary>A 1 s stereo tone file, optionally signed like a painted file.</summary>
    private string ToneFile(double hz = 2750, SpectralSignature? signature = null, string name = "tone.opus")
    {
        var encoded = new OpusPcmEncoder(new OpusCodecFactory()).Encode(OpusTestHelpers.Sine(2, 48000, hz), new OpusEncodeSettings(2, 128000));
        var file = OpusSpliceEditor.CreateRecording(encoded, 2);
        if (signature is not null)
            file = file with { TagsPacket = signature.ToTags().ToBytes() };
        var path = P(name);
        using var stream = File.Create(path);
        file.Write(stream, 1);
        return path;
    }

    private sealed class RecordingView(List<string> calls) : ISpectrogramPlaybackView
    {
        public SpectrogramPlaybackInfo? Info { get; private set; }
        public long Frames { get; private set; }
        public TimeSpan Last { get; private set; }

        public void Start(SpectrogramPlaybackInfo info) { Info = info; calls.Add("view.Start"); }
        public void Update(ReadOnlySpan<float> left, ReadOnlySpan<float> right, TimeSpan elapsed) { Frames += left.Length; Last = elapsed; }
        public void Finish(TimeSpan elapsed) => calls.Add($"view.Finish {elapsed.TotalSeconds}");
        public void Stop(TimeSpan elapsed) => calls.Add($"view.Stop {elapsed.TotalSeconds}");
        public void Dispose() => calls.Add("view.Dispose");
    }

    [Fact]
    public async Task RunAsync_ShouldWriteAPngOfTheSpectrum_WhenOutImageGiven()
    {
        var file = ToneFile(2875);
        var png = P("spec.png");

        var code = await Component().RunAsync(Options(file, png, width: 32, height: 20, low: 500, high: 5500), CancellationToken.None);

        code.Should().Be(0);
        using var image = Image.Load<Rgb24>(png);
        image.Width.Should().Be(32);
        image.Height.Should().Be(20);
        // 2875 Hz is the centre of row 10 of 250 Hz rows from 5500 Hz: the brightest row in the middle of the file.
        Enumerable.Range(0, 20).MaxBy(y => image[16, y].R + image[16, y].G + image[16, y].B).Should().Be(10);
        image[16, 0].Should().Be(new Rgb24(0, 0, 0));
        _output.ToString().Should().Be($"Wrote the spectrogram of '{file}' to '{png}': 32x20, 500 Hz – 5.5 kHz{Environment.NewLine}");
        _calls.Should().BeEmpty("writing a PNG plays nothing");
    }

    [Fact]
    public async Task RunAsync_ShouldUseThePaintedBandAndShape_WhenFileIsSigned()
    {
        var file = ToneFile(signature: new SpectralSignature(new SpectrumRange(1000, 9000), 400, 100));
        var png = P("spec.png");

        await Component().RunAsync(Options(file, png, width: 100), CancellationToken.None);

        using var image = Image.Load<Rgb24>(png);
        image.Height.Should().Be(25);
        _output.ToString().Should().Contain("100x25, 1 kHz – 9 kHz");
    }

    [Fact]
    public async Task RunAsync_ShouldReproduceThePaintedImagesSize_WhenNoSizeGiven()
    {
        var file = ToneFile(signature: new SpectralSignature(SpectrumRange.Default, 300, 120));
        var png = P("spec.png");

        await Component().RunAsync(Options(file, png, width: null), CancellationToken.None);

        using var image = Image.Load<Rgb24>(png);
        (image.Width, image.Height).Should().Be((300, 120));
    }

    [Fact]
    public void ResolveRange_ShouldPreferOptionsThenSignatureThenDefault()
    {
        var signature = new SpectralSignature(new SpectrumRange(1000, 9000), 10, 10);

        AudioSpectrogramComponent.ResolveRange(Options("f"), null).Should().Be(SpectrumRange.Default);
        AudioSpectrogramComponent.ResolveRange(Options("f"), signature).Should().Be(new SpectrumRange(1000, 9000));
        AudioSpectrogramComponent.ResolveRange(Options("f", high: 12000), signature).Should().Be(new SpectrumRange(1000, 12000));
        AudioSpectrogramComponent.ResolveRange(Options("f", low: 200, high: 4000), signature).Should().Be(new SpectrumRange(200, 4000));
        AudioSpectrogramComponent.ResolveRange(Options("f") with { Scale = SpectrumScale.Log }, signature)
            .Should().Be(new SpectrumRange(1000, 9000, SpectrumScale.Log));
    }

    [Fact]
    public void ResolveSize_ShouldPreferOptionsThenPaintedSizeThenDefault()
    {
        SpectralSignature Signed(int w, int h) => new(SpectrumRange.Default, w, h);

        AudioSpectrogramComponent.ResolveSize(1000, 77, Signed(1, 1)).Should().Be((1000, 77));
        AudioSpectrogramComponent.ResolveSize(null, null, null).Should().Be((1024, 384));
        AudioSpectrogramComponent.ResolveSize(500, null, null).Should().Be((500, 384));
        AudioSpectrogramComponent.ResolveSize(null, null, Signed(512, 512)).Should().Be((512, 512));
        AudioSpectrogramComponent.ResolveSize(1000, null, Signed(200, 100)).Should().Be((1000, 500));
        AudioSpectrogramComponent.ResolveSize(null, 300, Signed(200, 100)).Should().Be((600, 300));
        AudioSpectrogramComponent.ResolveSize(1000, null, Signed(10000, 100)).Should().Be((1000, 16));
        AudioSpectrogramComponent.ResolveSize(null, null, Signed(16384, 1024)).Should().Be((8192, 512), "scaled down uniformly to fit");
        AudioSpectrogramComponent.ResolveSize(null, null, Signed(4, 4)).Should().Be((16, 16));
    }

    [Fact]
    public async Task RunAsync_ShouldPlayEverySampleThroughTheSinkAndView_WhenNoOutImage()
    {
        var file = ToneFile();

        var code = await Component().RunAsync(Options(file, low: 500, high: 5500), CancellationToken.None);

        code.Should().Be(0);
        _written.Sum(b => b.Length).Should().Be(48000 * 2);
        _written.Should().OnlyContain(b => b.Length <= 2048);
        _view.Frames.Should().Be(48000);
        _view.Info!.Path.Should().Be(file);
        _view.Info.Range.Should().Be(new SpectrumRange(500, 5500));
        _view.Info.Aspect.Should().BeNull();
        _openedWith.Should().Be(new AudioPlaybackOptions("fmt", "dev"));
        _calls.Should().Equal("sink.Open", "view.Start", "sink.Complete", "view.Finish 1", "sink.Dispose", "view.Dispose");
    }

    [Fact]
    public void ResolveAspect_ShouldPreferWidthAndHeightThenSignature()
    {
        var signed = new SpectralSignature(SpectrumRange.Default, 300, 200);

        AudioSpectrogramComponent.ResolveAspect(Options("f", width: 463, height: 433), signed).Should().BeApproximately(463.0 / 433, 1e-12);
        AudioSpectrogramComponent.ResolveAspect(Options("f", width: 463), signed).Should().Be(1.5);
        AudioSpectrogramComponent.ResolveAspect(Options("f", width: null), null).Should().BeNull();
        AudioSpectrogramComponent.ResolveAspect(Options("f", width: 463), null).Should().BeNull();
    }

    [Fact]
    public async Task RunAsync_ShouldShapeTheLiveView_WhenWidthAndHeightGivenForUnsignedFile()
    {
        await Component().RunAsync(Options(ToneFile(), width: 400, height: 100), CancellationToken.None);

        _view.Info!.Aspect.Should().Be(4);
    }

    [Fact]
    public async Task RunAsync_ShouldPassAspectToView_WhenFileIsSigned()
    {
        var file = ToneFile(signature: new SpectralSignature(SpectrumRange.Default, 300, 200));

        await Component().RunAsync(Options(file), CancellationToken.None);

        _view.Info!.Aspect.Should().Be(1.5);
    }

    [Fact]
    public async Task RunAsync_ShouldUseTheSilentSink_WhenMuted()
    {
        await Component().RunAsync(Options(ToneFile(), mute: true), CancellationToken.None);

        _calls.Should().StartWith("silent.Open");
        _calls.Should().NotContain("sink.Open");
    }

    [Fact]
    public async Task RunAsync_ShouldStopAndReturn130_WhenCancelledDuringPlayback()
    {
        var file = ToneFile();
        using var cts = new CancellationTokenSource();
        var writes = 0;
        _sink.Setup(s => s.WriteAsync(It.IsAny<ReadOnlyMemory<short>>(), It.IsAny<CancellationToken>()))
            .Returns(() => { if (++writes == 3) cts.Cancel(); return ValueTask.CompletedTask; });

        var code = await Component().RunAsync(Options(file), cts.Token);

        code.Should().Be(130);
        _calls.Should().Equal("sink.Open", "view.Start", "sink.Dispose", $"view.Stop {3 * 1024 / 48000.0}", "view.Dispose");
    }

    [Fact]
    public async Task RunAsync_ShouldThrow_WhenFileIsMissing()
    {
        var act = () => Component().RunAsync(Options(P("missing.opus")), CancellationToken.None);

        await act.Should().ThrowAsync<FileNotFoundException>().WithMessage($"File '{P("missing.opus")}' not found");
    }

    [Fact]
    public async Task RunAsync_ShouldThrow_WhenFileIsNotOpus()
    {
        File.WriteAllText(P("x.opus"), "hello");

        var act = () => Component().RunAsync(Options(P("x.opus")), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("Not an Ogg Opus file");
    }

    [Fact]
    public async Task RunAsync_ShouldThrow_WhenFileHasNoAudio()
    {
        var empty = OggOpusFile.Create(new OpusHead(1, 2, 312, 48000, 0, 0), [], 0);
        using (var stream = File.Create(P("empty.opus")))
            empty.Write(stream, 1);

        var act = () => Component().RunAsync(Options(P("empty.opus")), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage($"File '{P("empty.opus")}' contains no audio");
    }

    [Fact]
    public async Task RunAsync_ShouldThrow_WhenFileIsLongerThanTenMinutes()
    {
        // 601 one-second packets of digital silence: long, but tiny on disk. The header alone decides; nothing is decoded.
        var encoded = new OpusPcmEncoder(new OpusCodecFactory()).Encode(new short[960 * 2], new OpusEncodeSettings(2));
        var packet = encoded.Packets[0];
        var packets = Enumerable.Repeat(packet, 601 * 50).ToList();
        var file = OggOpusFile.Create(new OpusHead(1, 2, 312, 48000, 0, 0), packets, 0);
        using (var stream = File.Create(P("long.opus")))
            file.Write(stream, 1);

        var act = () => Component().RunAsync(Options(P("long.opus")), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage($"File '{P("long.opus")}' is longer than 10 minutes, the most the spectrogram can show");
    }

    [Theory]
    [InlineData(8, null, "--width must be between 16 and 8192")]
    [InlineData(9000, null, "--width must be between 16 and 8192")]
    [InlineData(64, 4, "--height must be between 16 and 4096")]
    [InlineData(64, 5000, "--height must be between 16 and 4096")]
    public async Task RunAsync_ShouldThrow_WhenImageSizeIsInvalid(int width, int? height, string message)
    {
        var withImage = () => Component().RunAsync(Options(P("unread.opus"), P("o.png"), width, height), CancellationToken.None);
        var live = () => Component().RunAsync(Options(P("unread.opus"), null, width, height), CancellationToken.None);

        await live.Should().ThrowAsync<InvalidOperationException>().WithMessage(message);
        var act = withImage;

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(message);
    }

    [Fact]
    public async Task RunAsync_ShouldThrow_WhenBandIsInvalid()
    {
        var act = () => Component().RunAsync(Options(ToneFile(), low: 10), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("--low-freq and --high-freq must be between 20 and 20000 Hz");
    }

    [Fact]
    public void Constructor_ShouldThrow_WhenDependencyIsNull()
    {
        var codecs = new OpusCodecFactory();
        Func<ISpectrogramPlaybackView> views = () => _view;
        ((Action)(() => new AudioSpectrogramComponent(null!, _sinkFactory.Object, _silentFactory.Object, views, _output))).Should().Throw<ArgumentNullException>();
        ((Action)(() => new AudioSpectrogramComponent(codecs, null!, _silentFactory.Object, views, _output))).Should().Throw<ArgumentNullException>();
        ((Action)(() => new AudioSpectrogramComponent(codecs, _sinkFactory.Object, null!, views, _output))).Should().Throw<ArgumentNullException>();
        ((Action)(() => new AudioSpectrogramComponent(codecs, _sinkFactory.Object, _silentFactory.Object, null!, _output))).Should().Throw<ArgumentNullException>();
        ((Action)(() => new AudioSpectrogramComponent(codecs, _sinkFactory.Object, _silentFactory.Object, views, null!))).Should().Throw<ArgumentNullException>();
    }
}
