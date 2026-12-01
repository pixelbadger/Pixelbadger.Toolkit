using FluentAssertions;
using Pixelbadger.Toolkit.Opus.Ogg;
using Pixelbadger.Toolkit.Services.Audio.Spectral;

namespace Pixelbadger.Toolkit.Tests;

public class SpectralSignatureTests
{
    private static OggOpusFile FileWithTags(byte[] tags) =>
        new(new OpusHead(1, 2, 312, 48000, 0, 0).ToBytes(), tags, [], 0);

    [Fact]
    public void ToTags_ShouldRoundTripThroughFrom()
    {
        var signature = new SpectralSignature(new SpectrumRange(500.5, 16000), 1.33333);

        var tags = signature.ToTags();

        tags.Vendor.Should().Be("Pixelbadger.Toolkit");
        tags[SpectralSignature.LowKey].Should().Be("500.5");
        tags[SpectralSignature.HighKey].Should().Be("16000");
        tags[SpectralSignature.AspectKey].Should().Be("1.3333");
        SpectralSignature.From(OpusTags.Parse(tags.ToBytes())).Should().Be(new SpectralSignature(new SpectrumRange(500.5, 16000), 1.3333));
    }

    [Fact]
    public void From_ShouldReturnNull_WhenTagsAreAbsent()
    {
        SpectralSignature.From(new OpusTags("v", [])).Should().BeNull();
        SpectralSignature.From(new OpusTags("v", [new(SpectralSignature.LowKey, "500"), new(SpectralSignature.HighKey, "16000")])).Should().BeNull();
    }

    [Theory]
    [InlineData("abc", "16000", "1")]
    [InlineData("500", "16000", "0")]
    [InlineData("500", "16000", "-2")]
    [InlineData("500", "16000", "NaN")]
    [InlineData("10", "16000", "1")]
    [InlineData("500", "30000", "1")]
    [InlineData("9000", "8000", "1")]
    public void From_ShouldReturnNull_WhenTagsAreMalformed(string low, string high, string aspect)
    {
        var tags = new OpusTags("v", [new(SpectralSignature.LowKey, low), new(SpectralSignature.HighKey, high), new(SpectralSignature.AspectKey, aspect)]);

        SpectralSignature.From(tags).Should().BeNull();
    }

    [Fact]
    public void From_ShouldReadAFilesTagsPacket()
    {
        var signature = new SpectralSignature(new SpectrumRange(1000, 9000), 2);

        SpectralSignature.From(FileWithTags(signature.ToTags().ToBytes())).Should().Be(signature);
    }

    [Fact]
    public void From_ShouldReturnNull_WhenFilesTagsPacketIsCorrupt()
    {
        SpectralSignature.From(FileWithTags([.. "OpusTags"u8.ToArray(), 99])).Should().BeNull();
    }
}
