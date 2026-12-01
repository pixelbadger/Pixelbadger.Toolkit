using FluentAssertions;
using Moq;
using Pixelbadger.Toolkit.Opus;
using Pixelbadger.Toolkit.Services.Audio;
using Pixelbadger.Toolkit.Services.Audio.Spectral;

namespace Pixelbadger.Toolkit.Tests;

public class OpusPcmDecoderTests
{
    private static Pixelbadger.Toolkit.Opus.Ogg.OggOpusFile Encode(short[] pcm, int channels)
    {
        var encoded = new OpusPcmEncoder(new OpusCodecFactory()).Encode(pcm, new OpusEncodeSettings(channels, 128000));
        return OpusSpliceEditor.CreateRecording(encoded, channels);
    }

    [Fact]
    public void Decode_ShouldReturnExactlyTheRecordedLength_WithPreSkipRemoved()
    {
        var file = Encode(OpusTestHelpers.Sine(2, 30000, 1000), 2);

        var pcm = new OpusPcmDecoder(new OpusCodecFactory()).Decode(file);

        pcm.Frames.Should().Be(30000);
        // The tone starts at sample 0, so after pre-skip the start is already near full swing within a few ms.
        pcm.Left.Skip(1000).Take(5000).Max().Should().BeGreaterThan(0.3f);
    }

    [Fact]
    public void Decode_ShouldDuplicateMonoToBothChannels()
    {
        var file = Encode(OpusTestHelpers.Sine(1, 9600, 600), 1);

        var pcm = new OpusPcmDecoder(new OpusCodecFactory()).Decode(file);

        pcm.Left.Should().Equal(pcm.Right);
        pcm.Left.Max().Should().BeGreaterThan(0.3f);
    }

    [Fact]
    public void Decode_ShouldKeepTheToneFrequency()
    {
        var file = Encode(OpusTestHelpers.Sine(2, 48000, 2750), 2);

        var pcm = new OpusPcmDecoder(new OpusCodecFactory()).Decode(file);

        var spectrum = SpectrogramAnalyzer.Analyze(pcm, 1, 10, new SpectrumRange(500, 5500));
        // 500 Hz rows from 5500 Hz down: 2750 Hz is the centre of row 5 (5500 - 5.5 * 500).
        Enumerable.Range(0, 10).MaxBy(y => spectrum.Level[y]).Should().Be(5);
    }

    [Fact]
    public void Decode_ShouldThrow_WhenCancelled()
    {
        var file = Encode(OpusTestHelpers.Sine(2, 9600), 2);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = () => new OpusPcmDecoder(new OpusCodecFactory()).Decode(file, cts.Token);

        act.Should().Throw<OperationCanceledException>();
    }

    private sealed class CountingDecoder : IOpusDecoder
    {
        public int Disposed { get; private set; }
        public int SampleRate => 48000;
        public int Channels => 2;
        public int Gain { get; set; }
        public int LastPacketDuration => 960;
        public uint FinalRange => 0;
        public OpusBandwidth Bandwidth => OpusBandwidth.Fullband;
        public int Decode(ReadOnlySpan<byte> packet, Span<short> pcm, int frameSize, bool decodeFec = false) => throw new NotSupportedException();
        public int DecodeFloat(ReadOnlySpan<byte> packet, Span<float> pcm, int frameSize, bool decodeFec = false) { pcm[..1920].Fill(0.25f); return 960; }
        public int GetSampleCount(ReadOnlySpan<byte> packet) => 960;
        public void ResetState() { }
        public void Dispose() => Disposed++;
    }

    [Fact]
    public void Decode_ShouldUseAStereoDecoderAndDisposeIt()
    {
        var file = Encode(OpusTestHelpers.Sine(2, 1920), 2);
        var decoder = new CountingDecoder();
        var factory = new Mock<IOpusCodecFactory>();
        factory.Setup(f => f.CreateDecoder(48000, 2)).Returns(decoder);

        var pcm = new OpusPcmDecoder(factory.Object).Decode(file);

        pcm.Frames.Should().Be(1920);
        pcm.Left.Should().OnlyContain(v => v == 0.25f);
        decoder.Disposed.Should().Be(1);
    }

    [Fact]
    public void Constructor_And_Decode_ShouldThrow_WhenArgumentIsNull()
    {
        ((Action)(() => new OpusPcmDecoder(null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => new OpusPcmDecoder(new OpusCodecFactory()).Decode(null!))).Should().Throw<ArgumentNullException>();
    }
}
