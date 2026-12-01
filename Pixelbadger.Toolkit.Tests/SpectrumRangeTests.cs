using FluentAssertions;
using Pixelbadger.Toolkit.Services.Audio.Spectral;

namespace Pixelbadger.Toolkit.Tests;

public class SpectrumRangeTests
{
    [Fact]
    public void Default_ShouldSpan500HzTo16kHz()
    {
        SpectrumRange.Default.Should().Be(new SpectrumRange(500, 16000));
        SpectrumRange.Default.Span.Should().Be(15500);
    }

    [Fact]
    public void RowCentre_ShouldPutTopRowHighest_AndSpaceRowsEvenly()
    {
        var range = new SpectrumRange(1000, 2000);

        range.RowCentre(0, 10).Should().Be(1950);
        range.RowCentre(9, 10).Should().Be(1050);
        range.RowCentre(4, 10).Should().Be(1550);
    }

    [Theory]
    [InlineData(19, 16000)]
    [InlineData(500, 20001)]
    [InlineData(double.NaN, 16000)]
    public void Validate_ShouldThrow_WhenOutsideAudibleBounds(double low, double high)
    {
        var act = () => new SpectrumRange(low, high).Validate();

        act.Should().Throw<InvalidOperationException>().WithMessage("--low-freq and --high-freq must be between 20 and 20000 Hz");
    }

    [Theory]
    [InlineData(1000, 1499)]
    [InlineData(5000, 4000)]
    public void Validate_ShouldThrow_WhenBandIsNarrowerThan500Hz(double low, double high)
    {
        var act = () => new SpectrumRange(low, high).Validate();

        act.Should().Throw<InvalidOperationException>().WithMessage("--high-freq must be at least 500 Hz above --low-freq");
    }

    [Fact]
    public void Validate_ShouldReturnSameRange_WhenValid()
    {
        var range = new SpectrumRange(20, 20000);

        range.Validate().Should().BeSameAs(range);
    }

    [Theory]
    [InlineData(500, "500 Hz")]
    [InlineData(999.6, "1000 Hz")]
    [InlineData(1000, "1 kHz")]
    [InlineData(8250, "8.3 kHz")]
    [InlineData(16000, "16 kHz")]
    public void Hz_ShouldFormatCompactly(double hz, string expected)
    {
        SpectrumRange.Hz(hz).Should().Be(expected);
    }

    [Fact]
    public void ToString_ShouldShowBothEdges()
    {
        SpectrumRange.Default.ToString().Should().Be("500 Hz – 16 kHz");
    }
}
