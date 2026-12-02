using System.Text;
using FluentAssertions;
using Pixelbadger.Toolkit.Opus.Ogg;

namespace Pixelbadger.Toolkit.Tests;

public class OpusTagsTests
{
    [Fact]
    public void ToBytes_ShouldRoundTripThroughParse()
    {
        var tags = new OpusTags("vendor ✓", [new("TITLE", "Badger"), new("ARTIST", "a=b")]);

        var parsed = OpusTags.Parse(tags.ToBytes());

        parsed.Vendor.Should().Be("vendor ✓");
        parsed.Comments.Should().Equal(new KeyValuePair<string, string>("TITLE", "Badger"), new KeyValuePair<string, string>("ARTIST", "a=b"));
    }

    [Fact]
    public void ToBytes_ShouldMatchRfc7845Layout()
    {
        var bytes = new OpusTags("v", [new("K", "x")]).ToBytes();

        bytes.Should().Equal([.. "OpusTags"u8.ToArray(), 1, 0, 0, 0, (byte)'v', 1, 0, 0, 0, 3, 0, 0, 0, (byte)'K', (byte)'=', (byte)'x']);
    }

    [Fact]
    public void Parse_ShouldReadToolkitWrittenEmptyHeader()
    {
        var vendor = Encoding.UTF8.GetBytes("Pixelbadger.Toolkit");
        byte[] packet = [.. "OpusTags"u8.ToArray(), (byte)vendor.Length, 0, 0, 0, .. vendor, 0, 0, 0, 0];

        var tags = OpusTags.Parse(packet);

        tags.Vendor.Should().Be("Pixelbadger.Toolkit");
        tags.Comments.Should().BeEmpty();
    }

    [Fact]
    public void Indexer_ShouldMatchKeysCaseInsensitively_AndReturnNullWhenMissing()
    {
        var tags = new OpusTags("v", [new("Title", "first"), new("TITLE", "second")]);

        tags["title"].Should().Be("first");
        tags["missing"].Should().BeNull();
    }

    [Fact]
    public void Parse_ShouldSkipCommentsWithoutKey()
    {
        var tags = OpusTags.Parse([.. "OpusTags"u8.ToArray(), 0, 0, 0, 0, 2, 0, 0, 0, 2, 0, 0, 0, (byte)'=', (byte)'x', 3, 0, 0, 0, (byte)'A', (byte)'=', (byte)'1']);

        tags.Comments.Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, string>("A", "1"));
    }

    [Fact]
    public void Parse_ShouldThrow_WhenMagicIsWrong()
    {
        var act = () => OpusTags.Parse("OpusHead\0\0\0\0\0\0\0\0"u8);

        act.Should().Throw<InvalidDataException>().WithMessage("Not an OpusTags header");
    }

    [Fact]
    public void Parse_ShouldThrow_WhenLengthsRunPastTheEnd()
    {
        var act = () => OpusTags.Parse([.. "OpusTags"u8.ToArray(), 50, 0, 0, 0, 1, 2]);
        var shortCount = () => OpusTags.Parse([.. "OpusTags"u8.ToArray(), 0, 0, 0, 0, 1]);

        act.Should().Throw<InvalidDataException>().WithMessage("Truncated OpusTags header");
        shortCount.Should().Throw<InvalidDataException>().WithMessage("Truncated OpusTags header");
    }

    [Theory]
    [InlineData("")]
    [InlineData("A=B")]
    public void ToBytes_ShouldThrow_WhenKeyIsInvalid(string key)
    {
        var act = () => new OpusTags("v", [new(key, "x")]).ToBytes();

        act.Should().Throw<ArgumentException>().WithMessage("Invalid comment key*");
    }
}
