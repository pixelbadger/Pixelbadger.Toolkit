using FluentAssertions;
using Pixelbadger.Toolkit.Components;
using Pixelbadger.Toolkit.Services.Audio.Spectral;

namespace Pixelbadger.Toolkit.Tests;

public class SpectralPaletteTests
{
    [Theory]
    [InlineData(-1f)]
    [InlineData(0f)]
    [InlineData(1f)]
    public void Color_ShouldBeBlack_WhenSilent(float warmth)
    {
        SpectralPalette.Color(0f, warmth).Should().Be(PixelColor.Black);
    }

    [Fact]
    public void Color_ShouldRunHeatRamp_WhenCentred()
    {
        SpectralPalette.Color(0.45f, 0f).Should().Be(new PixelColor(96, 28, 128));
        SpectralPalette.Color(0.8f, 0f).Should().Be(new PixelColor(255, 170, 72));
        SpectralPalette.Color(1f, 0f).Should().Be(new PixelColor(255, 248, 230));
    }

    [Fact]
    public void Color_ShouldUseScopeCyanAndPink_WhenPannedHard()
    {
        SpectralPalette.Color(0.8f, -1f).Should().Be(new PixelColor(95, 215, 255));
        SpectralPalette.Color(0.8f, 1f).Should().Be(new PixelColor(255, 95, 165));
    }

    [Fact]
    public void Color_ShouldBlendTowardSide_WhenPartlyPanned()
    {
        // Half-way between amber (255,170,72) and pink (255,95,165).
        SpectralPalette.Color(0.8f, 0.5f).Should().Be(new PixelColor(255, 132, 118)); // 132.5 and 118.5 round to even
    }

    [Fact]
    public void Color_ShouldClampAndTreatNaNAsZero()
    {
        SpectralPalette.Color(5f, 9f).Should().Be(SpectralPalette.Color(1f, 1f));
        SpectralPalette.Color(float.NaN, float.NaN).Should().Be(PixelColor.Black);
    }

    [Theory]
    [InlineData(0, 1f)]
    [InlineData(-30, 0.5f)]
    [InlineData(-60, 0f)]
    [InlineData(-90, 0f)]
    [InlineData(6, 1f)]
    public void LevelForDb_ShouldMapSixtyDecibelsOntoUnitRange(double db, float expected)
    {
        SpectralPalette.LevelForDb(db).Should().BeApproximately(expected, 1e-6f);
    }

    [Fact]
    public void AmplitudeForLevel_ShouldInvertLevelForDb()
    {
        SpectralPalette.AmplitudeForLevel(1f).Should().BeApproximately(1, 1e-12);
        SpectralPalette.AmplitudeForLevel(0.5f).Should().BeApproximately(Math.Pow(10, -1.5), 1e-12);
        SpectralPalette.AmplitudeForLevel(0f).Should().Be(0);
        SpectralPalette.AmplitudeForLevel(1f / 255f).Should().Be(0);
        SpectralPalette.LevelForDb(20 * Math.Log10(SpectralPalette.AmplitudeForLevel(0.3f))).Should().BeApproximately(0.3f, 1e-5f);
    }

    [Fact]
    public void Mix_ShouldInterpolateAndClamp()
    {
        var a = new PixelColor(0, 100, 200);
        var b = new PixelColor(200, 100, 0);

        SpectralPalette.Mix(a, b, 0.5f).Should().Be(new PixelColor(100, 100, 100));
        SpectralPalette.Mix(a, b, -1f).Should().Be(a);
        SpectralPalette.Mix(a, b, 2f).Should().Be(b);
    }

    [Fact]
    public void Scale_ShouldSaturate()
    {
        SpectralPalette.Scale(new PixelColor(100, 200, 10), 1.5f).Should().Be(new PixelColor(150, 255, 15));
    }
}
