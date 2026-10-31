using System.Buffers.Binary;
using System.Text;

namespace TheSimpsonsGame.Boot.Formats;

public class NativeTexture
{
    public string Name { get; set; } = string.Empty;
    public ushort Width { get; set; }
    public ushort Height { get; set; }
    public byte Depth { get; set; }
    public byte MipCount { get; set; }
    public byte FormatCode { get; set; }
    public string FormatName => FormatCode switch
    {
        0x86 => "DXT1",
        0x87 => "DXT3",
        0x88 => "DXT5",
        0x85 or 0xA5 => "ARGB8888",
        0x82 => "RGB565",
        _ => $"0x{FormatCode:X2}"
    };
    public int DataSize { get; set; }
    public byte[] PixelData { get; set; } = Array.Empty<byte>();
}

public class TextureDictionary
{
    public ushort TextureCount { get; private set; }
    public ushort DeviceId { get; private set; }
    public List<NativeTexture> Textures { get; } = new();

    // Native PS3 texture marker: 2D 00 02 1C 00 00 00 0A
    private static readonly byte[] Ps3NativeMarker = new byte[] { 0x2D, 0x00, 0x02, 0x1C, 0x00, 0x00, 0x00, 0x0A };

    public static TextureDictionary? Parse(byte[] payload)
    {
        if (payload.Length < 24) return null;

        var txd = new TextureDictionary();
        ReadOnlySpan<byte> span = payload;

        uint rootChunk = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(0, 4));
        if (rootChunk != 0x16) // rwID_TEXDICTIONARY
            return null;

        uint structChunk = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(12, 4));
        if (structChunk == 0x01 && span.Length >= 28)
        {
            txd.TextureCount = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(24, 2));
            txd.DeviceId = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(26, 2));
        }

        // Scan for PS3 native texture records
        for (int i = 0; i <= payload.Length - 0x64; i++)
        {
            if (span.Slice(i, Ps3NativeMarker.Length).SequenceEqual(Ps3NativeMarker))
            {
                int markerPos = i;
                int namePos = markerPos + 12;

                // Read texture name (up to 32 chars)
                int maxNameLen = Math.Min(32, payload.Length - namePos);
                string texName = Encoding.ASCII.GetString(payload, namePos, maxNameLen);
                int nullIdx = texName.IndexOf('\0');
                if (nullIdx >= 0) texName = texName.Substring(0, nullIdx);

                // Exact PS3 Texture Metadata offsets from marker:
                // +0x54: Width (BE UInt16)
                // +0x56: Height (BE UInt16)
                // +0x58: Depth (byte)
                // +0x59: MipCount (byte)
                // +0x5B: FormatCode (byte)
                // +0x5C: DataSize (BE Int32)
                int metaPos = markerPos + 0x54;
                if (metaPos + 12 <= payload.Length)
                {
                    ushort width = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(metaPos, 2));
                    ushort height = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(metaPos + 2, 2));
                    byte depth = span[metaPos + 4];
                    byte mipCount = span[metaPos + 5];
                    byte formatCode = span[metaPos + 7];

                    int dataSize = BinaryPrimitives.ReadInt32BigEndian(span.Slice(metaPos + 8, 4));

                    int pixelDataStart = markerPos + 0x60;
                    byte[] pixelData = Array.Empty<byte>();
                    if (dataSize > 0 && pixelDataStart + dataSize <= payload.Length)
                    {
                        pixelData = span.Slice(pixelDataStart, dataSize).ToArray();
                    }

                    txd.Textures.Add(new NativeTexture
                    {
                        Name = texName,
                        Width = width,
                        Height = height,
                        Depth = depth,
                        MipCount = mipCount,
                        FormatCode = formatCode,
                        DataSize = dataSize,
                        PixelData = pixelData
                    });

                    // Advance past this texture payload
                    if (dataSize > 0)
                    {
                        i = pixelDataStart + dataSize - 1;
                    }
                }
            }
        }

        return txd;
    }
}
