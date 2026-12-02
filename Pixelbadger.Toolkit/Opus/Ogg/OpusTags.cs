using System.Buffers.Binary;
using System.Text;

namespace Pixelbadger.Toolkit.Opus.Ogg;

/// <summary>The OpusTags comment header (RFC 7845 §5.2): a vendor string and KEY=value user comments.</summary>
public sealed record OpusTags(string Vendor, IReadOnlyList<KeyValuePair<string, string>> Comments)
{
    private static ReadOnlySpan<byte> Magic => "OpusTags"u8;

    /// <summary>The value of the first comment whose key matches case-insensitively, as the format specifies.</summary>
    public string? this[string key] =>
        Comments.FirstOrDefault(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase)).Value;

    public static OpusTags Parse(ReadOnlySpan<byte> packet)
    {
        if (!packet.StartsWith(Magic))
            throw new InvalidDataException("Not an OpusTags header");
        var at = Magic.Length;
        var vendor = ReadString(packet, ref at);
        var count = ReadLength(packet, ref at);
        var comments = new List<KeyValuePair<string, string>>();
        for (var i = 0; i < count; i++)
        {
            var comment = ReadString(packet, ref at);
            var eq = comment.IndexOf('=');
            if (eq > 0)
                comments.Add(new(comment[..eq], comment[(eq + 1)..]));
        }

        return new OpusTags(vendor, comments);
    }

    public byte[] ToBytes()
    {
        using var stream = new MemoryStream();
        stream.Write(Magic);
        WriteString(stream, Vendor);
        WriteLength(stream, Comments.Count);
        foreach (var (key, value) in Comments)
        {
            if (key.Length == 0 || key.Contains('='))
                throw new ArgumentException($"Invalid comment key '{key}'");
            WriteString(stream, key + "=" + value);
        }

        return stream.ToArray();
    }

    private static int ReadLength(ReadOnlySpan<byte> packet, ref int at)
    {
        if (at + 4 > packet.Length)
            throw new InvalidDataException("Truncated OpusTags header");
        var length = BinaryPrimitives.ReadUInt32LittleEndian(packet[at..]);
        at += 4;
        if (length > packet.Length - at)
            throw new InvalidDataException("Truncated OpusTags header");
        return (int)length;
    }

    private static string ReadString(ReadOnlySpan<byte> packet, ref int at)
    {
        var length = ReadLength(packet, ref at);
        var value = Encoding.UTF8.GetString(packet.Slice(at, length));
        at += length;
        return value;
    }

    private static void WriteLength(Stream stream, int length)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)length);
        stream.Write(bytes);
    }

    private static void WriteString(Stream stream, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        WriteLength(stream, bytes.Length);
        stream.Write(bytes);
    }
}
