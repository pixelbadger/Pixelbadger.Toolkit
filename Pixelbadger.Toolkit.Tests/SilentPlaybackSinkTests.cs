using System.Diagnostics;
using FluentAssertions;
using Pixelbadger.Toolkit.Services.Audio;
using Pixelbadger.Toolkit.Services.Audio.Spectral;

namespace Pixelbadger.Toolkit.Tests;

public class SilentPlaybackSinkTests
{
    [Fact]
    public async Task WriteAsync_ShouldPaceInRealTime()
    {
        await using var sink = new SilentPlaybackSinkFactory().Open(new AudioPlaybackOptions("x", "y"));
        var clock = Stopwatch.StartNew();

        // 0.3 s of stereo audio in ten blocks.
        for (var i = 0; i < 10; i++)
            await sink.WriteAsync(new short[1440 * 2], CancellationToken.None);
        await sink.CompleteAsync(CancellationToken.None);

        clock.Elapsed.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(280));
        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task WriteAsync_ShouldThrow_WhenCancelledWhileWaiting()
    {
        await using var sink = new SilentPlaybackSink();
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        var act = async () => await sink.WriteAsync(new short[48000 * 2 * 5], cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
