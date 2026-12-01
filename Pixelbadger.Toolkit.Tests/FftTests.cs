using FluentAssertions;
using Pixelbadger.Toolkit.Services.Audio.Spectral;

namespace Pixelbadger.Toolkit.Tests;

public class FftTests
{
    [Fact]
    public void Forward_ShouldMatchNaiveDft_WhenGivenArbitrarySignal()
    {
        const int n = 64;
        var random = new Random(7);
        var re = Enumerable.Range(0, n).Select(_ => random.NextDouble() - 0.5).ToArray();
        var im = Enumerable.Range(0, n).Select(_ => random.NextDouble() - 0.5).ToArray();
        var expectedRe = new double[n];
        var expectedIm = new double[n];
        for (var k = 0; k < n; k++)
            for (var t = 0; t < n; t++)
            {
                var a = -2 * Math.PI * k * t / n;
                expectedRe[k] += re[t] * Math.Cos(a) - im[t] * Math.Sin(a);
                expectedIm[k] += re[t] * Math.Sin(a) + im[t] * Math.Cos(a);
            }

        Fft.Forward(re, im);

        for (var k = 0; k < n; k++)
        {
            re[k].Should().BeApproximately(expectedRe[k], 1e-9);
            im[k].Should().BeApproximately(expectedIm[k], 1e-9);
        }
    }

    [Fact]
    public void Forward_ShouldPutAllEnergyInOneBin_WhenInputIsBinCentredCosine()
    {
        const int n = 256;
        var re = Enumerable.Range(0, n).Select(t => Math.Cos(2 * Math.PI * 10 * t / n)).ToArray();
        var im = new double[n];

        Fft.Forward(re, im);

        re[10].Should().BeApproximately(n / 2.0, 1e-9);
        re[n - 10].Should().BeApproximately(n / 2.0, 1e-9);
        Enumerable.Range(0, n).Where(k => k is not (10 or n - 10))
            .Should().OnlyContain(k => Math.Abs(re[k]) < 1e-9 && Math.Abs(im[k]) < 1e-9);
    }

    [Fact]
    public void Forward_ShouldLeaveSingleValueUnchanged_WhenLengthIsOne()
    {
        var re = new[] { 3.0 };
        var im = new[] { -1.0 };

        Fft.Forward(re, im);

        re[0].Should().Be(3.0);
        im[0].Should().Be(-1.0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(100)]
    public void Forward_ShouldThrow_WhenLengthIsNotPowerOfTwo(int n)
    {
        var act = () => Fft.Forward(new double[n], new double[n]);

        act.Should().Throw<ArgumentException>().WithMessage("*power of two*");
    }

    [Fact]
    public void Forward_ShouldThrow_WhenPartsDifferInLength()
    {
        var act = () => Fft.Forward(new double[8], new double[4]);

        act.Should().Throw<ArgumentException>().WithMessage("*same length*");
    }
}
