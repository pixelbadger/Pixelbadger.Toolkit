using Pixelbadger.Toolkit.Opus;
using Pixelbadger.Toolkit.Opus.Ogg;

namespace Pixelbadger.Toolkit.Services.Audio.Spectral;

/// <summary>Decodes a whole Ogg Opus file to 48 kHz stereo (mono files are duplicated to both channels), honouring pre-skip and end trim.</summary>
public sealed class OpusPcmDecoder
{
    private const int MaxFrameSamples = 5760; // 120 ms at 48 kHz

    private readonly IOpusCodecFactory _factory;

    public OpusPcmDecoder(IOpusCodecFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factory = factory;
    }

    public StereoPcm Decode(OggOpusFile file, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        var total = file.DurationSamples;
        if (total > int.MaxValue)
            throw new InvalidOperationException("File is too long to analyse");
        var left = new float[total];
        var right = new float[total];
        var skip = (long)file.Head.PreSkip;

        using var decoder = _factory.CreateDecoder(StereoPcm.SampleRate, 2);
        var buffer = new float[MaxFrameSamples * 2];
        long position = 0; // samples decoded so far, counting pre-skip
        foreach (var packet in file.AudioPackets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var decoded = decoder.DecodeFloat(packet, buffer, MaxFrameSamples);
            for (var i = 0; i < decoded; i++)
            {
                var at = position + i - skip;
                if (at < 0) continue;
                if (at >= total) break;
                left[at] = buffer[i * 2];
                right[at] = buffer[i * 2 + 1];
            }

            position += decoded;
            if (position - skip >= total) break;
        }

        return new StereoPcm(left, right);
    }
}
