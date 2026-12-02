using System.Diagnostics;

namespace Pixelbadger.Toolkit.Services.Audio.Spectral;

/// <summary>A playback sink that plays nothing but keeps real time, so a muted spectrogram reveals at the speed it would sound.</summary>
public sealed class SilentPlaybackSink : IAudioPlaybackSink
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private long _frames;

    public async ValueTask WriteAsync(ReadOnlyMemory<short> interleavedStereo, CancellationToken cancellationToken)
    {
        _frames += interleavedStereo.Length / 2;
        var due = TimeSpan.FromTicks(_frames * TimeSpan.TicksPerSecond / StereoPcm.SampleRate) - _clock.Elapsed;
        if (due > TimeSpan.Zero)
            await Task.Delay(due, cancellationToken).ConfigureAwait(false);
    }

    public Task CompleteAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

public sealed class SilentPlaybackSinkFactory : IAudioPlaybackSinkFactory
{
    public IAudioPlaybackSink Open(AudioPlaybackOptions options) => new SilentPlaybackSink();
}
