using System.Buffers.Binary;
using System.Text;

namespace TheSimpsonsGame.Boot.IO;

public record StrSectionDescriptor(
    uint MemoryPolicy,
    uint CompressorId,
    int DataSize,
    int AllocSize,
    int ReadSize,
    int ExtraWord);

public record StrAssetRecord(
    ushort ChunkType,
    string ObjectName,
    byte[] AssetGuid,
    string ResourceType,
    string AssetPath,
    byte[] ExtraData,
    int PayloadOffset,
    int PayloadSize,
    byte[] Payload);

public record StrSimGroupRecord(
    ushort ChunkType,
    int BodySize,
    byte[] Body);

public class StrArchive
{
    public const uint Magic = 0x53546F63; // "SToc"

    public string FilePath { get; }
    public uint Version { get; private set; }
    public byte SectionCount { get; private set; }
    public byte PlatformId { get; private set; }
    public int StreamFileOffset { get; private set; }
    public int SectionArrayOffset { get; private set; }
    public List<StrSectionDescriptor> Sections { get; } = new();
    public List<StrAssetRecord> Assets { get; } = new();
    public List<StrSimGroupRecord> SimGroups { get; } = new();

    public StrArchive(string filePath)
    {
        FilePath = filePath;
    }

    public static StrArchive Load(string filePath)
    {
        var archive = new StrArchive(filePath);
        archive.Read();
        return archive;
    }

    private void Read()
    {
        byte[] fileBytes = File.ReadAllBytes(FilePath);
        if (fileBytes.Length < 20)
            throw new InvalidDataException("STR file too small for SToc header");

        uint magic = BinaryPrimitives.ReadUInt32BigEndian(fileBytes.AsSpan(0, 4));
        if (magic != Magic)
            throw new InvalidDataException($"Invalid STR magic: 0x{magic:X8} (expected 'SToc')");

        Version = BinaryPrimitives.ReadUInt32BigEndian(fileBytes.AsSpan(4, 4));
        SectionCount = fileBytes[8];
        PlatformId = fileBytes[9];
        StreamFileOffset = BinaryPrimitives.ReadInt32BigEndian(fileBytes.AsSpan(12, 4));
        SectionArrayOffset = BinaryPrimitives.ReadInt32BigEndian(fileBytes.AsSpan(16, 4));

        int dataBase = (SectionArrayOffset + (SectionCount * 24) + 0x7FF) & ~0x7FF;

        int descriptorPos = SectionArrayOffset;
        int currentDataPos = dataBase;

        for (int i = 0; i < SectionCount; i++)
        {
            var span = fileBytes.AsSpan(descriptorPos, 24);
            var desc = new StrSectionDescriptor(
                MemoryPolicy: BinaryPrimitives.ReadUInt32BigEndian(span[0..4]),
                CompressorId: BinaryPrimitives.ReadUInt32BigEndian(span[4..8]),
                DataSize: BinaryPrimitives.ReadInt32BigEndian(span[8..12]),
                AllocSize: BinaryPrimitives.ReadInt32BigEndian(span[12..16]),
                ReadSize: BinaryPrimitives.ReadInt32BigEndian(span[16..20]),
                ExtraWord: BinaryPrimitives.ReadInt32BigEndian(span[20..24])
            );
            Sections.Add(desc);
            descriptorPos += 24;

            if (currentDataPos + desc.ReadSize > fileBytes.Length)
                break;

            ReadOnlySpan<byte> sectionSpan = fileBytes.AsSpan(currentDataPos, desc.ReadSize);
            byte[] sectionBytes;

            if (RefPack.IsRefPack(sectionSpan) || desc.CompressorId == 0xB9F0B9EC)
            {
                sectionBytes = RefPack.Decompress(sectionSpan, desc.DataSize);
            }
            else
            {
                sectionBytes = sectionSpan[..Math.Min(desc.DataSize, sectionSpan.Length)].ToArray();
            }

            ParseSectionRecords(sectionBytes);
            currentDataPos += desc.ReadSize;
        }
    }

    private void ParseSectionRecords(byte[] sectionBytes)
    {
        int offset = 0;
        int memSize = sectionBytes.Length;

        while (offset + 12 <= memSize)
        {
            ushort chunkType = BinaryPrimitives.ReadUInt16BigEndian(sectionBytes.AsSpan(offset, 2));
            ushort chunkPadding = BinaryPrimitives.ReadUInt16BigEndian(sectionBytes.AsSpan(offset + 2, 2));
            int bodySize = BinaryPrimitives.ReadInt32LittleEndian(sectionBytes.AsSpan(offset + 4, 4));
            int chunkVersion = BinaryPrimitives.ReadInt32BigEndian(sectionBytes.AsSpan(offset + 8, 4));

            int bodyOff = offset + 12;
            if (bodySize <= 0 || bodyOff + bodySize > memSize)
                break;

            int recordEnd = bodyOff + bodySize;

            if (chunkType == 0x1607 && bodySize >= 4)
            {
                int headerSize = BinaryPrimitives.ReadInt32BigEndian(sectionBytes.AsSpan(bodyOff, 4));
                int headerEnd = bodyOff + 4 + headerSize;

                if (headerEnd <= recordEnd)
                {
                    int pos = bodyOff + 4;

                    string objectName = ReadString(sectionBytes, ref pos, headerEnd);
                    byte[] guid = ReadBytes(sectionBytes, ref pos, 16, headerEnd);
                    string resourceType = ReadString(sectionBytes, ref pos, headerEnd);
                    string assetPath = ReadString(sectionBytes, ref pos, headerEnd);
                    byte[] extraData = ReadBytesPrefixed(sectionBytes, ref pos, headerEnd);

                    if (pos + 8 <= headerEnd)
                    {
                        uint reserved = BinaryPrimitives.ReadUInt32BigEndian(sectionBytes.AsSpan(pos, 4));
                        int payloadSize = BinaryPrimitives.ReadInt32BigEndian(sectionBytes.AsSpan(pos + 4, 4));

                        int payloadStart = headerEnd;
                        int availablePayload = Math.Min(payloadSize, recordEnd - payloadStart);
                        byte[] payload = sectionBytes.AsSpan(payloadStart, Math.Max(0, availablePayload)).ToArray();

                        Assets.Add(new StrAssetRecord(
                            ChunkType: chunkType,
                            ObjectName: objectName,
                            AssetGuid: guid,
                            ResourceType: resourceType,
                            AssetPath: assetPath,
                            ExtraData: extraData,
                            PayloadOffset: payloadStart,
                            PayloadSize: payloadSize,
                            Payload: payload));
                    }
                }
            }
            else if (chunkType == 0x2207)
            {
                byte[] simGroupBody = sectionBytes.AsSpan(bodyOff, bodySize).ToArray();
                SimGroups.Add(new StrSimGroupRecord(chunkType, bodySize, simGroupBody));
            }

            offset = recordEnd;
        }
    }

    private static string ReadString(byte[] data, ref int pos, int maxPos)
    {
        if (pos + 4 > maxPos) return string.Empty;
        int len = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(pos, 4));
        pos += 4;
        if (len <= 0 || pos + len > maxPos) return string.Empty;

        string str = Encoding.ASCII.GetString(data, pos, len);
        int nullIdx = str.IndexOf('\0');
        if (nullIdx >= 0) str = str.Substring(0, nullIdx);
        pos += len;
        return str;
    }

    private static byte[] ReadBytes(byte[] data, ref int pos, int count, int maxPos)
    {
        if (pos + count > maxPos) return Array.Empty<byte>();
        byte[] bytes = data.AsSpan(pos, count).ToArray();
        pos += count;
        return bytes;
    }

    private static byte[] ReadBytesPrefixed(byte[] data, ref int pos, int maxPos)
    {
        if (pos + 4 > maxPos) return Array.Empty<byte>();
        int len = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(pos, 4));
        pos += 4;
        if (len <= 0 || pos + len > maxPos) return Array.Empty<byte>();
        byte[] bytes = data.AsSpan(pos, len).ToArray();
        pos += len;
        return bytes;
    }
}

