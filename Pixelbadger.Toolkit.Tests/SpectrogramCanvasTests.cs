using FluentAssertions;
using Pixelbadger.Toolkit.Components;
using Pixelbadger.Toolkit.Services.Audio.Spectral;

namespace Pixelbadger.Toolkit.Tests;

public class SpectrogramCanvasTests
{
    private static readonly TimeSpan Length = TimeSpan.FromSeconds(10);
    private static readonly PixelColor Mid = SpectralPalette.Color(0.5f, 0f);

    private static SpectrogramCanvas Canvas(int width = 10, int height = 4) =>
        new(SpectralTestSupport.Uniform(width, height, 0.5f), Length);

    [Fact]
    public void Constructor_ShouldColourEveryPixelWithThePalette()
    {
        var canvas = Canvas();

        canvas.Width.Should().Be(10);
        canvas.Height.Should().Be(4);
        canvas.Length.Should().Be(Length);
        canvas.ColorAt(3, 2).Should().Be(Mid);
    }

    [Fact]
    public void Frame_ShouldBeDark_BeforePlaybackReachesAColumn()
    {
        var frame = Canvas().Frame(TimeSpan.Zero);

        // Column 0 is the scanline at the start, everything after waits.
        frame.Skip(1).Take(9).Should().OnlyContain(c => c == SpectrogramCanvas.Unrevealed);
    }

    [Fact]
    public void Frame_ShouldGlowNewColumns_AndSettleOlderOnes()
    {
        // At 5 s columns 0-4 are revealed; column 4 ended just now and glows; column 0 ended 4 s ago and has settled.
        var frame = Canvas().Frame(TimeSpan.FromSeconds(5));

        frame[4].Should().Be(SpectralPalette.Scale(Mid, 1 + SpectrogramCanvas.GlowBoost));
        frame[0].Should().Be(Mid);
        frame[6].Should().Be(SpectrogramCanvas.Unrevealed);
    }

    [Fact]
    public void Frame_ShouldDrawABrightScanlineAtThePlayhead()
    {
        var frame = Canvas().Frame(TimeSpan.FromSeconds(5.5));

        frame[5].Should().Be(SpectralPalette.Mix(Mid, SpectrogramCanvas.Scanline, SpectrogramCanvas.ScanlineMix));
    }

    [Fact]
    public void Frame_ShouldKeepScanlineVisible_OverSilence()
    {
        var frame = new SpectrogramCanvas(SpectralTestSupport.Uniform(4, 2, 0f), Length).Frame(TimeSpan.FromSeconds(1));

        frame[0].Should().Be(new PixelColor(140, 139, 132));
    }

    [Fact]
    public void Frame_ShouldShowTheWholePictureAtRest_WhenSettledAtTheEnd()
    {
        Canvas().Frame(Length, settled: true).Should().OnlyContain(c => c == Mid);
    }

    [Fact]
    public void Frame_ShouldLeaveUnplayedColumnsDark_WhenSettledPartWay()
    {
        var frame = Canvas().Frame(TimeSpan.FromSeconds(3), settled: true);

        frame[0].Should().Be(Mid);
        frame[2].Should().Be(Mid);
        frame[3].Should().Be(SpectrogramCanvas.Unrevealed);
    }

    [Fact]
    public void Frame_ShouldRevealEverything_WhenLengthIsZero()
    {
        var canvas = new SpectrogramCanvas(SpectralTestSupport.Uniform(3, 2, 0.5f), TimeSpan.Zero);

        canvas.Frame(TimeSpan.Zero, settled: true).Should().OnlyContain(c => c == Mid);
    }

    [Fact]
    public void RowSegments_ShouldMergeRunsOfOneStyle()
    {
        var frame = new PixelColor[4 * 2];
        Array.Fill(frame, PixelColor.White);
        frame[3] = PixelColor.Red;

        var segments = SpectrogramCanvas.RowSegments(frame, 4, 2, 0).ToList();

        segments.Select(s => s.Text).Should().Equal("▀▀▀", "▀");
        segments[0].Style.Foreground.Should().Be(new Spectre.Console.Color(255, 255, 255));
        segments[1].Style.Foreground.Should().Be(new Spectre.Console.Color(255, 0, 0));
        segments[1].Style.Background.Should().Be(new Spectre.Console.Color(255, 255, 255));
    }

    [Fact]
    public void RowSegments_ShouldUseUnrevealedBelow_WhenHeightIsOdd()
    {
        var frame = Enumerable.Repeat(PixelColor.White, 3).ToArray();

        var segment = SpectrogramCanvas.RowSegments(frame, 1, 3, 1).Single();

        segment.Style.Background.Should().Be(new Spectre.Console.Color(10, 10, 16));
    }
}
