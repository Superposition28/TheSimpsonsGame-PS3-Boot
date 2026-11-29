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
        0x52 => "DXT1",
        0x53 => "DXT3",
        0x54 => "DXT5",
        0x86 => "ARGB8888",
        0x02 => "A8/L8",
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

    public static TextureDictionary? Parse(byte[] payload)
    {
        if (payload.Length < 24) return null;

        var txd = new TextureDictionary();
        ReadOnlySpan<byte> span = payload;

        uint rootChunk = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(0, 4));
        uint rootSize = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(4, 4));
        if (rootChunk != 0x16) // rwID_TEXDICTIONARY
            return null;

        int rootEnd = Math.Min(payload.Length, 12 + (int)Math.Min(rootSize, (uint)(payload.Length - 12)));
        int pos = 12;

        if (pos + 12 > rootEnd) return txd;
        uint structChunk = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(pos, 4));
        uint structSize = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(pos + 4, 4));
        if (structChunk != 0x01 || pos + 12 + structSize > rootEnd)
            return null;

        if (structSize >= 4)
        {
            txd.TextureCount = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(pos + 12, 2));
            txd.DeviceId = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(pos + 14, 2));
        }

        pos += 12 + (int)structSize;

        // Strict RenderWare 0x16 -> 0x01 -> count-controlled 0x15 -> 0x01 traversal
        for (int t = 0; t < txd.TextureCount && pos + 12 <= rootEnd; t++)
        {
            uint texChunk = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(pos, 4));
            uint texSize = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(pos + 4, 4));
            int texEnd = pos + 12 + (int)texSize;
            if (texEnd > rootEnd) break;

            if (texChunk == 0x15) // rwID_TEXTURENATIVE
            {
                int innerPos = pos + 12;
                while (innerPos + 12 <= texEnd)
                {
                    uint childType = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(innerPos, 4));
                    uint childSize = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(innerPos + 4, 4));
                    int childData = innerPos + 12;
                    int childEnd = childData + (int)childSize;
                    if (childEnd > texEnd) break;

                    if (childType == 0x01 && childSize >= 0x5C) // rwID_STRUCT native PS3 raster header
                    {
                        int hdr = childData;
                        int namePos = hdr + 0x08;
                        int maxNameLen = Math.Min(32, childEnd - namePos);
                        string texName = maxNameLen > 0 ? Encoding.ASCII.GetString(payload, namePos, maxNameLen) : string.Empty;
                        int nullIdx = texName.IndexOf('\0');
                        if (nullIdx >= 0) texName = texName.Substring(0, nullIdx);

                        // Exact verified PS3 raster metadata offsets relative to struct payload (hdr = marker + 4):
                        // hdr+0x4F: FormatCode (0x52=DXT1, 0x53=DXT3, 0x54=DXT5, 0x86=ARGB8888, 0x02=A8/L8)
                        // hdr+0x50: Width (BE16), hdr+0x52: Height (BE16)
                        // hdr+0x54: Depth (byte), hdr+0x55: MipCount (byte)
                        // hdr+0x58: Mip0 DataSize (LE32)
                        byte formatCode = span[hdr + 0x4F];
                        ushort width = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(hdr + 0x50, 2));
                        ushort height = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(hdr + 0x52, 2));
                        byte depth = span[hdr + 0x54];
                        byte mipCount = span[hdr + 0x55];
                        int dataSize = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(hdr + 0x58, 4));

                        int pixelDataStart = hdr + 0x5C;
                        byte[] pixelData = Array.Empty<byte>();
                        if (dataSize > 0 && dataSize <= childEnd - pixelDataStart)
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
                        break;
                    }

                    innerPos = childEnd;
                }
            }

            pos = texEnd;
        }

        return txd;
    }
}
