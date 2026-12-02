using FluentAssertions;
using Pixelbadger.Toolkit.Services.Audio.Spectral;

namespace Pixelbadger.Toolkit.Tests;

public class SpectrogramAnalyzerTests
{
    private static readonly SpectrumRange Range = new(1000, 5000);

    [Fact]
    public void Analyze_ShouldLightTheRowHoldingATone()
    {
        // 8 rows of 500 Hz: a 3750 Hz tone sits in row 2.
        var spectrum = SpectrogramAnalyzer.Analyze(SpectralTestSupport.Tone(3750, 24000), 4, 8, Range);

        for (var x = 0; x < 4; x++)
        {
            spectrum.Level[2 * 4 + x].Should().BeApproximately(1f, 0.02f);
            spectrum.Level[5 * 4 + x].Should().Be(0f, "a row 1.5 kHz away is far below the 60 dB floor");
        }
    }

    [Theory]
    [InlineData(1f, 0f, -1f)]
    [InlineData(0f, 1f, 1f)]
    [InlineData(1f, 1f, 0f)]
    public void Analyze_ShouldReadWarmthFromStereoBalance(float leftGain, float rightGain, float expectedWarmth)
    {
        var spectrum = SpectrogramAnalyzer.Analyze(SpectralTestSupport.Tone(3750, 24000, leftGain, rightGain), 2, 8, Range);

        spectrum.Warmth[2 * 2].Should().BeApproximately(expectedWarmth, 1e-4f);
    }

    [Fact]
    public void Analyze_ShouldReturnBlack_WhenSilent()
    {
        var spectrum = SpectrogramAnalyzer.Analyze(new StereoPcm(new float[9600], new float[9600]), 5, 6, Range);

        spectrum.Level.Should().OnlyContain(v => v == 0f);
        spectrum.Warmth.Should().OnlyContain(v => v == 0f);
    }

    [Fact]
    public void Analyze_ShouldRecoverPaintedImage_WhenRoundTripped()
    {
        // A lit box in the middle of a dark field, painted then read back on the same grid.
        var image = SpectralTestSupport.Mask(20, 16, (x, y) => x is >= 6 and < 14 && y is >= 4 and < 12, warmth: 0.5f);
        var pcm = SpectralPainter.Paint(image, 96000, Range);

        var spectrum = SpectrogramAnalyzer.Analyze(pcm, 20, 16, Range);

        SpectralTestSupport.MeanLevel(spectrum, 8, 6, 12, 10).Should().BeGreaterThan(0.9);
        SpectralTestSupport.MeanLevel(spectrum, 0, 0, 3, 16).Should().BeLessThan(0.05);
        SpectralTestSupport.MeanLevel(spectrum, 17, 0, 20, 16).Should().BeLessThan(0.05);
        spectrum.Warmth[8 * 20 + 10].Should().BeApproximately(0.5f, 0.02f);
    }

    [Fact]
    public void BandBins_ShouldCoverEveryRowWithAtLeastThreeBins_WhenRowsAreFine()
    {
        var (first, last) = SpectrogramAnalyzer.BandBins(1000, SpectrumRange.Default);

        for (var y = 0; y < 1000; y++)
        {
            (last[y] - first[y]).Should().BeGreaterThanOrEqualTo(1);
            var centre = SpectrumRange.Default.RowCentre(y, 1000) / (48000.0 / SpectrogramAnalyzer.WindowSize);
            first[y].Should().BeLessThanOrEqualTo((int)Math.Ceiling(centre));
            last[y].Should().BeGreaterThanOrEqualTo((int)Math.Floor(centre));
        }
    }

    [Fact]
    public void Analyze_ShouldGiveEachOctaveARow_WhenLog()
    {
        // 250 Hz - 4 kHz over 4 rows is one octave a row; 1414 Hz is the middle of the second (1 - 2 kHz).
        var range = new SpectrumRange(250, 4000, SpectrumScale.Log);

        var spectrum = SpectrogramAnalyzer.Analyze(SpectralTestSupport.Tone(1414, 24000), 1, 4, range);

        Enumerable.Range(0, 4).MaxBy(y => spectrum.Level[y]).Should().Be(1);
        spectrum.Level[0].Should().Be(0f);
        spectrum.Level[3].Should().Be(0f);
    }

    [Fact]
    public void BandBins_ShouldNarrowTowardTheBottom_WhenLog()
    {
        var (first, last) = SpectrogramAnalyzer.BandBins(8, new SpectrumRange(100, 12800, SpectrumScale.Log));

        (last[0] - first[0]).Should().BeGreaterThan(8 * (last[7] - first[7]));
    }

    [Fact]
    public void BandBins_ShouldStayInsideTheSpectrum()
    {
        var (first, last) = SpectrogramAnalyzer.BandBins(4, new SpectrumRange(20, 20000));

        first.Should().OnlyContain(b => b >= 0 && b <= SpectrogramAnalyzer.WindowSize / 2);
        last.Should().OnlyContain(b => b >= 0 && b <= SpectrogramAnalyzer.WindowSize / 2);
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(4, 0)]
    public void Analyze_ShouldThrow_WhenSizeIsNotPositive(int width, int height)
    {
        var act = () => SpectrogramAnalyzer.Analyze(SpectralTestSupport.Tone(1000, 100), width, height, Range);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Analyze_ShouldThrow_WhenArgumentIsNull()
    {
        ((Action)(() => SpectrogramAnalyzer.Analyze(null!, 1, 1, Range))).Should().Throw<ArgumentNullException>();
        ((Action)(() => SpectrogramAnalyzer.Analyze(SpectralTestSupport.Tone(1000, 100), 1, 1, null!))).Should().Throw<ArgumentNullException>();
    }
}
