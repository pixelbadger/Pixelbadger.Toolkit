using FluentAssertions;
using Pixelbadger.Toolkit.Services.Audio.Spectral;

namespace Pixelbadger.Toolkit.Tests;

public class SpectralPainterTests
{
    private static readonly SpectrumRange Range = new(1000, 5000);

    /// <summary>Goertzel power of one frequency over a span of samples.</summary>
    private static double Power(float[] s, double hz, int from = 0, int? to = null)
    {
        var end = to ?? s.Length;
        var coeff = 2 * Math.Cos(2 * Math.PI * hz / StereoPcm.SampleRate);
        double q1 = 0, q2 = 0;
        for (var i = from; i < end; i++)
        {
            var q0 = coeff * q1 - q2 + s[i];
            q2 = q1;
            q1 = q0;
        }

        return q1 * q1 + q2 * q2 - coeff * q1 * q2;
    }

    [Fact]
    public void Paint_ShouldProduceToneAtRowCentre_WhenOneRowIsLit()
    {
        var image = SpectralTestSupport.Mask(4, 8, (_, y) => y == 2);

        var pcm = SpectralPainter.Paint(image, 24000, Range);

        var expected = Range.RowCentre(2, 8); // 3750 Hz
        expected.Should().Be(3750);
        var at = Power(pcm.Left, expected);
        at.Should().BeGreaterThan(1000 * Power(pcm.Left, Range.RowCentre(1, 8)));
        at.Should().BeGreaterThan(1000 * Power(pcm.Left, Range.RowCentre(3, 8)));
    }

    [Fact]
    public void Paint_ShouldNormalisePeakToMinusOneDbfs()
    {
        var pcm = SpectralPainter.Paint(SpectralTestSupport.Uniform(10, 16, 1f), 48000, Range);

        var peak = pcm.Left.Concat(pcm.Right).Max(Math.Abs);
        peak.Should().BeApproximately((float)SpectralPainter.PeakLevel, 1e-6f);
    }

    [Fact]
    public void Paint_ShouldBeSilent_WhenImageIsBlack()
    {
        var pcm = SpectralPainter.Paint(SpectralTestSupport.Uniform(3, 3, 0f), 4800, Range);

        pcm.Frames.Should().Be(4800);
        pcm.Left.Should().OnlyContain(v => v == 0f);
        pcm.Right.Should().OnlyContain(v => v == 0f);
    }

    [Theory]
    [InlineData(-1f, true, false)]
    [InlineData(1f, false, true)]
    public void Paint_ShouldPanHard_WhenWarmthIsExtreme(float warmth, bool leftSounds, bool rightSounds)
    {
        var pcm = SpectralPainter.Paint(SpectralTestSupport.Uniform(4, 4, 1f, warmth), 9600, Range);

        var left = pcm.Left.Max(Math.Abs);
        var right = pcm.Right.Max(Math.Abs);
        (left > 0.5f).Should().Be(leftSounds);
        (right > 0.5f).Should().Be(rightSounds);
        Math.Min(left, right).Should().BeLessThan(1e-6f);
    }

    [Fact]
    public void Paint_ShouldBalanceChannels_WhenWarmthIsNeutral()
    {
        var pcm = SpectralPainter.Paint(SpectralTestSupport.Uniform(4, 4, 1f), 9600, Range);

        for (var i = 0; i < pcm.Frames; i++)
            pcm.Left[i].Should().BeApproximately(pcm.Right[i], 1e-6f);
    }

    [Fact]
    public void Paint_ShouldFollowColumnsInTime_WhenOnlyLeftHalfIsLit()
    {
        var image = SpectralTestSupport.Mask(10, 4, (x, _) => x < 5);

        var pcm = SpectralPainter.Paint(image, 48000, Range);

        double Energy(int from, int to) => pcm.Left.Skip(from).Take(to - from).Sum(v => (double)v * v);
        Energy(0, 20000).Should().BeGreaterThan(1e6 * Energy(28000, 48000));
    }

    [Fact]
    public void Paint_ShouldFadeIn_SoFirstSampleIsSilent()
    {
        var pcm = SpectralPainter.Paint(SpectralTestSupport.Uniform(4, 4, 1f), 9600, Range);

        pcm.Left[0].Should().Be(0f);
        pcm.Right[^1].Should().Be(0f);
    }

    [Fact]
    public void Paint_ShouldBeDeterministic_AcrossRunsAndChunks()
    {
        var image = SpectralTestSupport.Mask(7, 5, (x, y) => (x + y) % 2 == 0, 0.3f);

        var a = SpectralPainter.Paint(image, 50000, Range);
        var b = SpectralPainter.Paint(image, 50000, Range);

        a.Left.Should().Equal(b.Left);
        a.Right.Should().Equal(b.Right);
    }

    [Fact]
    public void Paint_ShouldThrow_WhenFramesIsNotPositive()
    {
        var act = () => SpectralPainter.Paint(SpectralTestSupport.Uniform(1, 1, 1f), 0, Range);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Paint_ShouldThrow_WhenCancelled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = () => SpectralPainter.Paint(SpectralTestSupport.Uniform(2, 2, 1f), 100000, Range, cts.Token);

        act.Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void Paint_ShouldThrow_WhenArgumentIsNull()
    {
        ((Action)(() => SpectralPainter.Paint(null!, 10, Range))).Should().Throw<ArgumentNullException>();
        ((Action)(() => SpectralPainter.Paint(SpectralTestSupport.Uniform(1, 1, 1f), 10, null!))).Should().Throw<ArgumentNullException>();
    }
}
