using System.Buffers.Binary;

namespace TheSimpsonsGame.Boot.Formats;

public class SoundBank
{
    public const uint Magic = 0x6B6E6273; // "knbs" (sbnk)

    public uint HeaderSize { get; private set; }
    public uint StreamCount { get; private set; }
    public uint DataSize { get; private set; }

    public static SoundBank? Parse(byte[] data)
    {
        if (data.Length < 16) return null;

        ReadOnlySpan<byte> span = data;
        uint magic = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(0, 4));
        if (magic != Magic) return null;

        var sbk = new SoundBank
        {
            HeaderSize = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(4, 4)),
            StreamCount = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(8, 4)),
            DataSize = (uint)data.Length
        };

        return sbk;
    }
}

