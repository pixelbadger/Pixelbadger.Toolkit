namespace Pixelbadger.Toolkit.Services.Audio.Spectral;

/// <summary>What is being played: the path as given, its decoded audio, the band to show and, for a painted file, its image's aspect ratio.</summary>
public sealed record SpectrogramPlaybackInfo(string Path, StereoPcm Audio, SpectrumRange Range, double? Aspect);

/// <summary>Shows spectrogram playback. Called from one playback thread, in order: Start, Update*, then Finish or Stop, then Dispose.</summary>
public interface ISpectrogramPlaybackView : IDisposable
{
    void Start(SpectrogramPlaybackInfo info);

    /// <summary>A block of audio was handed to the output; elapsed is total frames handed over ÷ 48 000. Copy what is needed before returning.</summary>
    void Update(ReadOnlySpan<float> left, ReadOnlySpan<float> right, TimeSpan elapsed);

    void Finish(TimeSpan elapsed);

    void Stop(TimeSpan elapsed);
}
