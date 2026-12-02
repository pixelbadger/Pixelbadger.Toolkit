using FluentAssertions;
using Pixelbadger.Toolkit.Components;
using Pixelbadger.Toolkit.Services.Audio.Spectral;

namespace Pixelbadger.Toolkit.Tests;

public class PlainSpectrogramViewTests
{
    private static readonly SpectrogramPlaybackInfo Info =
        new("song.opus", new StereoPcm(new float[48000 * 75], new float[48000 * 75]), SpectrumRange.Default, null);

    [Fact]
    public void Lifecycle_ShouldPrintOneLineAtStartAndOneAtEnd()
    {
        var output = new StringWriter();
        using var view = new PlainSpectrogramView(output);

        view.Start(Info);
        view.Update(new float[10], new float[10], TimeSpan.FromSeconds(1));
        view.Finish(TimeSpan.FromSeconds(75));

        output.ToString().Should().Be(
            $"Playing 'song.opus' (1:15); the live spectrogram needs an interactive terminal, or use --out-image{Environment.NewLine}" +
            $"Played 'song.opus' (1:15){Environment.NewLine}");
    }

    [Fact]
    public void Stop_ShouldPrintWherePlaybackStopped()
    {
        var output = new StringWriter();
        var view = new PlainSpectrogramView(output);
        view.Start(Info);

        view.Stop(TimeSpan.FromSeconds(12.9));

        output.ToString().Should().EndWith($"Stopped at 0:12{Environment.NewLine}");
    }

    [Fact]
    public void Constructor_And_Start_ShouldThrow_WhenArgumentIsNull()
    {
        ((Action)(() => new PlainSpectrogramView(null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => new PlainSpectrogramView(new StringWriter()).Start(null!))).Should().Throw<ArgumentNullException>();
    }
}
