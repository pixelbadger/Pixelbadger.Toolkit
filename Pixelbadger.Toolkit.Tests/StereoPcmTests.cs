using FluentAssertions;
using Pixelbadger.Toolkit.Services.Audio.Spectral;

namespace Pixelbadger.Toolkit.Tests;

public class StereoPcmTests
{
    [Fact]
    public void Constructor_ShouldThrow_WhenChannelLengthsDiffer()
    {
        var act = () => new StereoPcm(new float[3], new float[4]);

        act.Should().Throw<ArgumentException>().WithMessage("*same length*");
    }

    [Fact]
    public void Constructor_ShouldThrow_WhenChannelIsNull()
    {
        ((Action)(() => new StereoPcm(null!, new float[1]))).Should().Throw<ArgumentNullException>();
        ((Action)(() => new StereoPcm(new float[1], null!))).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Duration_ShouldBeFramesOver48k()
    {
        new StereoPcm(new float[72000], new float[72000]).Duration.Should().Be(TimeSpan.FromSeconds(1.5));
        new StereoPcm(new float[72000], new float[72000]).Frames.Should().Be(72000);
    }

    [Fact]
    public void ToInterleaved16_ShouldInterleaveClampAndRound()
    {
        var pcm = new StereoPcm([0.5f, 2f, float.NaN], [-0.5f, -2f, 0f]);

        pcm.ToInterleaved16().Should().Equal(16384, -16384, 32767, -32767, 0, 0);
    }
}
