using System.CommandLine;
using System.Text.Json;
using FluentAssertions;
using Pixelbadger.Toolkit.CommandLine;
using Pixelbadger.Toolkit.Commands;
using Pixelbadger.Toolkit.Opus;
using Pixelbadger.Toolkit.Opus.Ogg;
using Pixelbadger.Toolkit.Services;
using Pixelbadger.Toolkit.Services.Audio;
using Pixelbadger.Toolkit.Services.Audio.Spectral;
using Spectre.Console;

namespace Pixelbadger.Toolkit.Tests;

[Collection("AnsiConsole")]
public class AudioCommandTests : IDisposable
{
    private readonly string _dir;
    private readonly IAnsiConsole _originalConsole = AnsiConsole.Console;
    private readonly InMemoryConfigStore _store = new();

    public AudioCommandTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(_dir);
        ToolkitConsole.InstallRouting();
    }

    public void Dispose()
    {
        AnsiConsole.Console = _originalConsole;
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private async Task<(int Code, string Out)> RunAsync(params string[] args)
    {
        var root = ToolkitCommandTree.Create(_store);
        var output = new StringWriter();
        using (ToolkitConsole.Capture(ToolkitConsole.CreateCaptureConsole(output), output, new StringWriter()))
        {
            var code = await ConfigBootstrap.InvokeAsync(root, args, _store);
            return (code, output.ToString());
        }
    }

    private string Wav(string name, int frames, double frequency = 440, int rate = 48000)
    {
        var path = Path.Combine(_dir, name);
        AudioTestSupport.WriteWav(path, rate, 1, AudioTestSupport.Tone(frequency, frames));
        return path;
    }

    private static OggOpusFile Load(string path)
    {
        using var stream = File.OpenRead(path);
        return OggOpusFile.Read(stream);
    }

    [Fact]
    public void Create_ShouldDefineEveryAudioAction_WhenBuilt()
    {
        var audio = AudioCommand.Create();

        audio.Name.Should().Be("audio");
        audio.Subcommands.Select(c => c.Name).Should().Equal("record", "insert", "overwrite", "play-midi", "paint-spectrum", "spectrogram");
    }

    [Fact]
    public void Create_ShouldDeclareSpectralOptions_WhenBuilt()
    {
        var audio = AudioCommand.Create();
        var paint = audio.Subcommands.Single(c => c.Name == "paint-spectrum");
        var spectrogram = audio.Subcommands.Single(c => c.Name == "spectrogram");

        paint.Options.Where(o => o.Required).Select(o => o.Name).Should().Equal("--image", "--out-file");
        paint.Options.Select(o => o.Name).Should().Equal("--image", "--out-file", "--duration", "--low-freq", "--high-freq", "--bitrate");
        spectrogram.Options.Where(o => o.Required).Select(o => o.Name).Should().Equal("--file");
        spectrogram.Options.Select(o => o.Name).Should().Equal(
            "--file", "--out-image", "--width", "--height", "--low-freq", "--high-freq", "--mute", "--scale", "--output-format", "--device");
        spectrogram.Options.Where(o => o.HasImmutableDefault()).Select(o => o.Name).Should().Equal("--out-image");
        paint.Options.Should().NotContain(o => o.HasImmutableDefault());
    }

    [Fact]
    public void Create_ShouldDefaultSpectralOptions_WhenOmitted()
    {
        var audio = AudioCommand.Create();
        var parse = audio.Parse("paint-spectrum --image a.png --out-file b.opus");
        var paint = audio.Subcommands.Single(c => c.Name == "paint-spectrum");

        parse.Errors.Should().BeEmpty();
        parse.GetValue<string>("--duration").Should().Be("10s");
        parse.GetValue<double>("--low-freq").Should().Be(500);
        parse.GetValue<double>("--high-freq").Should().Be(16000);
        parse.GetValue<int>("--bitrate").Should().Be(384000);

        var show = audio.Parse("spectrogram --file a.opus");
        show.Errors.Should().BeEmpty();
        show.GetValue<int?>("--width").Should().BeNull();
        show.GetValue<int?>("--height").Should().BeNull();
        show.GetValue<double?>("--low-freq").Should().BeNull();
        show.GetValue<bool>("--mute").Should().BeFalse();
        show.GetValue<SpectrumScale>("--scale").Should().Be(SpectrumScale.Linear);
        audio.Parse("spectrogram --file a.opus --scale log").GetValue<SpectrumScale>("--scale").Should().Be(SpectrumScale.Log);
        audio.Parse("spectrogram --file a.opus --scale bark").Errors.Should().NotBeEmpty();
        paint.Should().NotBeNull();
    }

    [Fact]
    public void Create_ShouldDeclareContractOptions_WhenBuilt()
    {
        var audio = AudioCommand.Create();
        var record = audio.Subcommands.Single(c => c.Name == "record");
        var insert = audio.Subcommands.Single(c => c.Name == "insert");
        var overwrite = audio.Subcommands.Single(c => c.Name == "overwrite");

        record.Options.Where(o => o.Required).Select(o => o.Name).Should().Equal("--out-file");
        record.Options.Select(o => o.Name).Should().Contain(
            ["--out-file", "--duration", "--from-wav", "--channels", "--bitrate", "--device", "--capture-format"]);
        foreach (var edit in new[] { insert, overwrite })
        {
            edit.Options.Where(o => o.Required).Select(o => o.Name).Should().BeEquivalentTo("--file", "--at");
            edit.Options.Select(o => o.Name).Should().Contain(["--file", "--at", "--duration", "--from-wav", "--bitrate", "--device", "--capture-format"]);
            edit.Options.Select(o => o.Name).Should().NotContain("--channels");
        }

        ((Option<int>)record.Options.Single(o => o.Name == "--channels")).GetDefaultValue().Should().Be(1);
        ((Option<int>)record.Options.Single(o => o.Name == "--bitrate")).GetDefaultValue().Should().Be(64000);
    }

    [Fact]
    public void Build_ShouldMakeEveryNonRequiredOptionConfigurable_WhenTreeBuilt()
    {
        var tree = ConfigTree.Build(ToolkitCommandTree.Create(_store));

        tree.Find("audio", "record")!.Options.Keys.Should().BeEquivalentTo("duration", "from-wav", "channels", "bitrate", "device", "capture-format");
        tree.Find("audio", "insert")!.Options.Keys.Should().BeEquivalentTo("duration", "from-wav", "bitrate", "device", "capture-format");
        tree.Find("audio", "overwrite")!.Options.Keys.Should().BeEquivalentTo("duration", "from-wav", "bitrate", "device", "capture-format");
    }

    [Fact]
    public async Task Invoke_ShouldRecordWavAndPrintExactLine_WhenFromWav()
    {
        var wav = Wav("in.wav", 24000, rate: 24000);
        var path = Path.Combine(_dir, "out.opus");

        var (code, output) = await RunAsync("audio", "record", "--out-file", path, "--from-wav", wav);

        code.Should().Be(0);
        output.Should().Be($"Recorded '{path}': 1.000s{Environment.NewLine}");
        Load(path).DurationSamples.Should().Be(48000);
    }

    [Fact]
    public async Task Invoke_ShouldTruncateWavToDuration_WhenFromWavAndDurationGiven()
    {
        var wav = Wav("in.wav", 96000);
        var path = Path.Combine(_dir, "out.opus");

        var (code, output) = await RunAsync("audio", "record", "--out-file", path, "--from-wav", wav, "--duration", "500ms");

        code.Should().Be(0);
        output.Should().Be($"Recorded '{path}': 0.500s{Environment.NewLine}");
    }

    [Fact]
    public async Task Invoke_ShouldRecordStereoAtBitrate_WhenChannelsAndBitrateGiven()
    {
        var wav = Wav("in.wav", 48000);
        var low = Path.Combine(_dir, "low.opus");
        var high = Path.Combine(_dir, "high.opus");

        (await RunAsync("audio", "record", "--out-file", low, "--from-wav", wav, "--channels", "2", "--bitrate", "8000")).Code.Should().Be(0);
        (await RunAsync("audio", "record", "--out-file", high, "--from-wav", wav, "--channels", "2", "--bitrate", "128000")).Code.Should().Be(0);

        Load(low).Head.ChannelCount.Should().Be(2);
        new FileInfo(high).Length.Should().BeGreaterThan(new FileInfo(low).Length);
    }

    [Fact]
    public async Task Invoke_ShouldInsertThenOverwriteAndChangeTheFile_WhenEditingRecordedFile()
    {
        var path = Path.Combine(_dir, "memo.opus");
        await RunAsync("audio", "record", "--out-file", path, "--from-wav", Wav("a.wav", 96000));
        var recorded = Load(path);

        var insert = await RunAsync("audio", "insert", "--file", path, "--at", "1", "--from-wav", Wav("b.wav", 48000, 880));
        var inserted = Load(path);
        var overwrite = await RunAsync("audio", "overwrite", "--file", path, "--at", "1.0", "--from-wav", Wav("c.wav", 24000, 660));
        var overwritten = Load(path);

        insert.Code.Should().Be(0);
        insert.Out.Should().Be($"Inserted 1.000s at 0.994s (requested 1.000s) into '{path}': 3.020s{Environment.NewLine}");
        inserted.DurationSamples.Should().Be(96000 + 48960);
        inserted.AudioPackets.Should().HaveCount(recorded.AudioPackets.Count + 51);
        inserted.AudioPackets.Take(50).Should().BeEquivalentTo(recorded.AudioPackets.Take(50), o => o.WithStrictOrdering());
        overwrite.Code.Should().Be(0);
        overwrite.Out.Should().Be($"Overwrote 0.500s at 0.994s (requested 1.000s) in '{path}': 3.020s{Environment.NewLine}");
        overwritten.DurationSamples.Should().Be(inserted.DurationSamples, "an overwrite inside the file keeps its length");
        overwritten.AudioPackets.Should().HaveCount(inserted.AudioPackets.Count);
        overwritten.AudioPackets.Take(50).Should().BeEquivalentTo(inserted.AudioPackets.Take(50), o => o.WithStrictOrdering());
        overwritten.AudioPackets.Skip(50).Take(25).Zip(inserted.AudioPackets.Skip(50).Take(25)).Should().OnlyContain(p => !p.First.SequenceEqual(p.Second));
        overwritten.AudioPackets.Skip(75).Should().BeEquivalentTo(inserted.AudioPackets.Skip(75), o => o.WithStrictOrdering());
    }

    [Fact]
    public async Task Invoke_ShouldPrintErrorAndWriteNothing_WhenWavRateUnsupported()
    {
        var wav = Wav("odd.wav", 2205, rate: 22050);
        var path = Path.Combine(_dir, "out.opus");

        var (code, output) = await RunAsync("audio", "record", "--out-file", path, "--from-wav", wav);

        code.Should().Be(1);
        output.Trim().Should().Be("Error: Unsupported WAV sample rate 22050 Hz. Supported rates: 8000, 12000, 16000, 24000, 48000 Hz. Resample first, e.g. ffmpeg -i in.wav -ar 48000 out.wav");
        File.Exists(path).Should().BeFalse();
    }

    [Fact]
    public async Task Invoke_ShouldReportMissingFfmpeg_WhenFfmpegCannotBeLocated()
    {
        using var seam = AudioSeams.Override(ffmpegLocator: () => null);

        var (code, output) = await RunAsync("audio", "record", "--out-file", Path.Combine(_dir, "o.opus"), "--duration", "1s");

        code.Should().Be(1);
        output.Trim().Should().Be("Error: ffmpeg was not found on PATH. Install ffmpeg (e.g. 'apt install ffmpeg' or 'brew install ffmpeg') or use --from-wav.");
        File.Exists(Path.Combine(_dir, "o.opus")).Should().BeFalse();
    }

    [Theory]
    [InlineData("record")]
    [InlineData("insert")]
    [InlineData("overwrite")]
    public async Task Invoke_ShouldPrintInstallGuidanceAndExitOne_WhenLibopusIsMissing(string action)
    {
        var target = Path.Combine(_dir, "t.opus");
        if (action != "record")
            await RunAsync("audio", "record", "--out-file", target, "--from-wav", Wav("seed.wav", 48000));
        var before = File.Exists(target) ? await File.ReadAllBytesAsync(target) : null;
        using var seam = AudioSeams.Override(ensureOpus: () => OpusLibrary.EnsureAvailable(["libopus-that-does-not-exist"]));
        string[] args = action == "record"
            ? ["audio", "record", "--out-file", target, "--from-wav", Wav("w.wav", 4800)]
            : ["audio", action, "--file", target, "--at", "0", "--from-wav", Wav("w.wav", 4800)];

        var (code, output) = await RunAsync(args);

        code.Should().Be(1);
        output.Trim().Should().Be("Error: The native Opus library (libopus) was not found. Install it: Debian/Ubuntu 'apt install libopus0', macOS 'brew install opus', Windows: put opus.dll on PATH.");
        if (before is null)
            File.Exists(target).Should().BeFalse();
        else
            (await File.ReadAllBytesAsync(target)).Should().Equal(before);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRefuseCaptureWithoutDuration_WhenCalledOverMcp()
    {
        var root = ToolkitCommandTree.Create(_store);
        var tool = McpToolCatalogue.Build(root, McpEntryResolver.Resolve(root, "audio/record")!).Single();
        var args = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
            $$"""{"out-file":{{JsonSerializer.Serialize(Path.Combine(_dir, "mcp.opus"))}}}""");

        var result = await new McpToolExecutor(_store).ExecuteAsync(tool, args);

        result.IsError.Should().BeTrue();
        result.ExitCode.Should().Be(1);
        result.Text.Should().Contain("Error: --duration or --from-wav is required when no interactive console is available");
        File.Exists(Path.Combine(_dir, "mcp.opus")).Should().BeFalse();
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRecordWav_WhenCalledOverMcpWithFromWav()
    {
        var root = ToolkitCommandTree.Create(_store);
        var tool = McpToolCatalogue.Build(root, McpEntryResolver.Resolve(root, "audio/record")!).Single();
        var path = Path.Combine(_dir, "mcp.opus");
        var args = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
            $$"""{"out-file":{{JsonSerializer.Serialize(path)}},"from-wav":{{JsonSerializer.Serialize(Wav("m.wav", 48000))}}}""");

        var result = await new McpToolExecutor(_store).ExecuteAsync(tool, args);

        result.IsError.Should().BeFalse(result.Text);
        result.Text.Should().Contain($"Recorded '{path}': 1.000s");
        Load(path).DurationSamples.Should().Be(48000);
    }

    [Fact]
    public async Task Invoke_ShouldLeaveProcessExitCodeUnchanged_WhenCapturedActionFailsWithCancelledToken()
    {
        var wav = Wav("in.wav", 4800);
        var path = Path.Combine(_dir, "out.opus");
        var root = ToolkitCommandTree.Create(_store);
        var output = new StringWriter();
        var saved = Environment.ExitCode;
        try
        {
            Environment.ExitCode = 0;
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            int code;
            using (ToolkitConsole.Capture(ToolkitConsole.CreateCaptureConsole(output), output, new StringWriter()))
                code = await ConfigBootstrap.InvokeAsync(root, ["audio", "record", "--out-file", path, "--from-wav", wav, "--bitrate", "1"], _store, cancellationToken: cts.Token);

            code.Should().Be(1);
            Environment.ExitCode.Should().Be(0);
        }
        finally
        {
            Environment.ExitCode = saved;
        }
    }

    [Fact]
    public async Task Invoke_ShouldReportCancelledWithExit130AndWriteNothing_WhenCapturedActionCancelledWithWav()
    {
        var wav = Wav("in.wav", 4800);
        var path = Path.Combine(_dir, "out.opus");
        var root = ToolkitCommandTree.Create(_store);
        var output = new StringWriter();
        var saved = Environment.ExitCode;
        try
        {
            Environment.ExitCode = 0;
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            int code;
            using (ToolkitConsole.Capture(ToolkitConsole.CreateCaptureConsole(output), output, new StringWriter()))
                code = await ConfigBootstrap.InvokeAsync(root, ["audio", "record", "--out-file", path, "--from-wav", wav], _store, cancellationToken: cts.Token);

            code.Should().Be(130);
            output.ToString().Should().Be("Cancelled; no changes were written" + Environment.NewLine);
            File.Exists(path).Should().BeFalse();
            Environment.ExitCode.Should().Be(0, "an in-process host keeps its own exit code");
        }
        finally
        {
            Environment.ExitCode = saved;
        }
    }

    [Theory]
    [InlineData("--bitrate", "1", 1)]
    [InlineData("--duration", "1s", 130)]
    public async Task Invoke_ShouldSetProcessExitCodeToActionResult_WhenUncapturedActionRunsWithCancelledToken(string option, string value, int expected)
    {
        var wav = Wav("in.wav", 4800);
        var path = Path.Combine(_dir, "out.opus");
        var root = ToolkitCommandTree.Create(_store);
        var saved = Environment.ExitCode;
        try
        {
            Environment.ExitCode = 0;
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            var code = await ConfigBootstrap.InvokeAsync(root, ["audio", "record", "--out-file", path, "--from-wav", wav, option, value], _store, cancellationToken: cts.Token);

            code.Should().Be(expected);
            Environment.ExitCode.Should().Be(expected, "after a cancellation the real exit code is carried by the process exit code");
            File.Exists(path).Should().BeFalse();
        }
        finally
        {
            Environment.ExitCode = saved;
        }
    }

    [Fact]
    public async Task Invoke_ShouldUseConfiguredBitrate_WhenConfigDefaultIsSet()
    {
        var wav = Wav("in.wav", 48000);
        var low = Path.Combine(_dir, "default.opus");
        var configured = Path.Combine(_dir, "configured.opus");
        await RunAsync("audio", "record", "--out-file", low, "--from-wav", wav);
        _store.Seed("audio", "record", "bitrate", "8000");

        (await RunAsync("audio", "record", "--out-file", configured, "--from-wav", wav)).Code.Should().Be(0);

        new FileInfo(configured).Length.Should().BeLessThan(new FileInfo(low).Length);
    }
}
