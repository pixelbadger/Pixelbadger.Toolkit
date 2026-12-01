using FluentAssertions;
using Pixelbadger.Toolkit.Services.Audio.Spectral;

namespace Pixelbadger.Toolkit.Tests;

public class SpectralImageTests
{
    [Fact]
    public void FromRgba_ShouldMapGreyToCentredLevel()
    {
        var image = SpectralImage.FromRgba(1, 1, [255, 255, 255, 255]);

        image.Level[0].Should().BeApproximately(1f, 1e-5f);
        image.Warmth[0].Should().Be(0f);
    }

    [Fact]
    public void FromRgba_ShouldMakeRedWarmAndBlueCool()
    {
        var image = SpectralImage.FromRgba(2, 1, [255, 0, 0, 255, 0, 0, 255, 255]);

        image.Warmth[0].Should().Be(1f);
        image.Warmth[1].Should().Be(-1f);
        image.Level[0].Should().BeApproximately(0.2126f, 1e-5f);
        image.Level[1].Should().BeApproximately(0.0722f, 1e-5f);
    }

    [Fact]
    public void FromRgba_ShouldCompositeOverBlack_WhenTransparent()
    {
        var image = SpectralImage.FromRgba(1, 1, [255, 255, 255, 0]);

        image.Level[0].Should().Be(0f);
        image.Warmth[0].Should().Be(0f);
    }

    [Fact]
    public void FromRgba_ShouldThrow_WhenDataLengthIsWrong()
    {
        var act = () => SpectralImage.FromRgba(2, 2, new byte[15]);

        act.Should().Throw<ArgumentException>().WithMessage("*width * height * 4*");
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public void Constructor_ShouldThrow_WhenDimensionIsNotPositive(int width, int height)
    {
        var act = () => new SpectralImage(width, height, [], []);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Constructor_ShouldThrow_WhenArraysDoNotMatchSize()
    {
        var act = () => new SpectralImage(2, 2, new float[4], new float[3]);

        act.Should().Throw<ArgumentException>().WithMessage("*width * height*");
    }
}
