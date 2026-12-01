using Pixelbadger.Toolkit.Services.Audio;
using Pixelbadger.Toolkit.Services.Audio.Spectral;

namespace Pixelbadger.Toolkit.Components;

/// <summary>Non-interactive spectrogram playback view: one line at start and one at the end.</summary>
public sealed class PlainSpectrogramView : ISpectrogramPlaybackView
{
    private readonly TextWriter _output;
    private SpectrogramPlaybackInfo? _info;

    public PlainSpectrogramView(TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);
        _output = output;
    }

    public void Start(SpectrogramPlaybackInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        _info = info;
        _output.WriteLine($"Playing '{info.Path}' ({MidiPlaybackTime.Format(info.Audio.Duration)}); the live spectrogram needs an interactive terminal, or use --out-image");
    }

    public void Update(ReadOnlySpan<float> left, ReadOnlySpan<float> right, TimeSpan elapsed)
    {
    }

    public void Finish(TimeSpan elapsed) => _output.WriteLine($"Played '{_info?.Path}' ({MidiPlaybackTime.Format(elapsed)})");

    public void Stop(TimeSpan elapsed) => _output.WriteLine($"Stopped at {MidiPlaybackTime.Format(elapsed)}");

    public void Dispose()
    {
    }
}
