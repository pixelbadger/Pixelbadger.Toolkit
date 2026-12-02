using FluentAssertions;
using Pixelbadger.Toolkit.Components;
using Pixelbadger.Toolkit.Services.Audio.Spectral;
using Spectre.Console;

namespace Pixelbadger.Toolkit.Tests;

public class LiveSpectrogramViewTests
{
    private static SpectrogramPlaybackInfo Info(double? aspect = null) =>
        new("pic[1].opus", SpectralTestSupport.Tone(3000, 48000 * 4), SpectrumRange.Default, aspect);

    private sealed class LockedWriter : StringWriter
    {
        private readonly object _lock = new();
        public override void Write(char value) { lock (_lock) base.Write(value); }
        public override void Write(char[] buffer, int index, int count) { lock (_lock) base.Write(buffer, index, count); }
        public override void Write(string? value) { lock (_lock) base.Write(value); }
        public override void Write(ReadOnlySpan<char> buffer) { lock (_lock) base.Write(buffer); }
        public override void WriteLine(string? value) { lock (_lock) base.WriteLine(value); }
        public override void Flush() { lock (_lock) base.Flush(); }
        public override string ToString() { lock (_lock) return base.ToString(); }
    }

    private static (IAnsiConsole Console, StringWriter Out) NewConsole(int width = 100, int height = 40)
    {
        var writer = new LockedWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.Yes,
            ColorSystem = ColorSystemSupport.TrueColor,
            Interactive = InteractionSupport.Yes,
            Out = new AnsiConsoleOutput(writer),
        });
        console.Profile.Width = width;
        console.Profile.Height = height;
        return (console, writer);
    }

    private static string Plain(string s) => System.Text.RegularExpressions.Regex.Replace(s, "\u001b\\[[0-9;?]*[A-Za-z]", "");

    [Theory]
    [InlineData(100, 40, null, 89, 64)]
    [InlineData(100, 40, 1.0, 64, 64)]
    [InlineData(100, 40, 4.0, 89, 22)]
    [InlineData(100, 40, 0.5, 32, 64)]
    [InlineData(10, 5, null, 8, 4)]
    public void Layout_ShouldFitTheConsoleAndKeepAspect(int width, int height, double? aspect, int cols, int rows)
    {
        LiveSpectrogramView.Layout(width, height, 8, aspect).Should().Be((cols, rows));
    }

    [Fact]
    public void Gutter_ShouldFitTheLongestLabel()
    {
        // "16 kHz", "8.3 kHz" (the middle of 500 Hz - 16 kHz) and "500 Hz": seven characters plus a space.
        LiveSpectrogramView.Gutter(SpectrumRange.Default).Should().Be(8);
    }

    [Fact]
    public void Labels_ShouldMarkTopMiddleAndBottom()
    {
        var labels = LiveSpectrogramView.Labels(SpectrumRange.Default, 7, 9);

        labels.Should().Equal("  16 kHz ", "         ", "         ", " 8.3 kHz ", "         ", "         ", "  500 Hz ");
    }

    [Fact]
    public void Labels_ShouldPutTheGeometricMiddleInTheMiddle_WhenLog()
    {
        var range = new SpectrumRange(500, 16000, SpectrumScale.Log);

        LiveSpectrogramView.Labels(range, 5, 8)[2].Should().Be("2.8 kHz ", "the geometric middle of 500 Hz - 16 kHz is 2.83 kHz");
        LiveSpectrogramView.Gutter(range).Should().Be(8);
    }

    [Fact]
    public void Labels_ShouldSkipMiddle_WhenFewRows()
    {
        LiveSpectrogramView.Labels(SpectrumRange.Default, 2, 8).Should().Equal(" 16 kHz ", " 500 Hz ");
        LiveSpectrogramView.Labels(SpectrumRange.Default, 1, 8).Should().Equal(" 16 kHz ");
        LiveSpectrogramView.Labels(SpectrumRange.Default, 0, 8).Should().BeEmpty();
    }

    [Fact]
    public void Start_ShouldSizeTheCanvasFromTheConsoleAndAspect()
    {
        var (console, _) = NewConsole();
        using var view = new LiveSpectrogramView(console, TimeSpan.FromMilliseconds(5));

        view.Start(Info(aspect: 2));

        view.Canvas!.Width.Should().Be(89);
        view.Canvas.Height.Should().Be(44);
        view.Canvas.Length.Should().Be(TimeSpan.FromSeconds(4));
    }

    [Fact]
    public void Build_ShouldDrawLabelsScopeProgressAndTitle()
    {
        var (console, _) = NewConsole();
        using var view = new LiveSpectrogramView(console, TimeSpan.FromHours(1));
        view.Start(Info());
        view.Update(Enumerable.Repeat(0.5f, 960).ToArray(), Enumerable.Repeat(-0.5f, 960).ToArray(), TimeSpan.FromSeconds(2));

        var rendered = Plain(console.ToAnsi(view.Build()));

        rendered.Should().Contain("16 kHz").And.Contain("500 Hz").And.Contain("▀");
        rendered.Should().Contain("0:02 / 0:04");
        rendered.Should().Contain("Spectrogram of 'pic[1].opus' · 500 Hz – 16 kHz");
        rendered.Should().MatchRegex("[⠁-⣿]", "the scope draws braille dots");
    }

    [Fact]
    public void Finish_ShouldLeaveThePictureAndPrintSummary()
    {
        var (console, output) = NewConsole();
        var view = new LiveSpectrogramView(console, TimeSpan.FromMilliseconds(5));
        view.Start(Info());

        view.Finish(TimeSpan.FromSeconds(4));

        var text = Plain(output.ToString());
        text.Should().EndWith($"Revealed 'pic[1].opus' (0:04){Environment.NewLine}");
        text.Should().Contain("▀");
        view.Dispose();
        Plain(output.ToString()).Should().EndWith($"(0:04){Environment.NewLine}", "teardown happens once");
    }

    [Fact]
    public void Stop_ShouldPrintWherePlaybackStopped()
    {
        var (console, output) = NewConsole();
        var view = new LiveSpectrogramView(console, TimeSpan.FromMilliseconds(5));
        view.Start(Info());

        view.Stop(TimeSpan.FromSeconds(1.5));

        Plain(output.ToString()).Should().EndWith($"Stopped at 0:01{Environment.NewLine}");
    }

    [Fact]
    public void Dispose_ShouldPrintNothing_WhenNeverStarted()
    {
        var (console, output) = NewConsole();
        var view = new LiveSpectrogramView(console);

        view.Finish(TimeSpan.Zero);
        view.Dispose();

        output.ToString().Should().BeEmpty();
    }

    [Fact]
    public void Constructor_And_Start_ShouldThrow_WhenArgumentIsNull()
    {
        ((Action)(() => new LiveSpectrogramView(null!))).Should().Throw<ArgumentNullException>();
        var (console, _) = NewConsole();
        ((Action)(() => new LiveSpectrogramView(console).Start(null!))).Should().Throw<ArgumentNullException>();
    }
}
