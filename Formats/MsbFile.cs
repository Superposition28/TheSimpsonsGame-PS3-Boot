using System.Buffers.Binary;
using System.Text;

namespace TheSimpsonsGame.Boot.Formats;

public class MsbEventRecord
{
    public string Name { get; set; } = string.Empty;
    public uint Id { get; set; }
}

public class MsbPartRecord
{
    public string Name { get; set; } = string.Empty;
    public int EntryNode { get; set; }
}

public class MsbFile
{
    public const uint ExpectedSignature = 0x38071778;
    public const uint PfdxMagic = 0x50464478; // "PFDx"

    public uint PfdMapSize { get; private set; }
    public uint FormatSignature { get; private set; }
    public string PairedMusFilename { get; private set; } = string.Empty;
    public uint PfdVersion { get; private set; }
    public uint[] SectionOffsets { get; private set; } = Array.Empty<uint>();
    public uint MusFileId { get; private set; }

    public List<MsbEventRecord> Events { get; } = new();
    public List<MsbPartRecord> Parts { get; } = new();
    public Dictionary<string, string> Defines { get; } = new(StringComparer.OrdinalIgnoreCase);

    public static MsbFile? Load(string filePath)
    {
        if (!File.Exists(filePath)) return null;
        byte[] bytes = File.ReadAllBytes(filePath);
        return Parse(bytes);
    }

    public static MsbFile? Parse(byte[] data)
    {
        if (data.Length < 0x54) return null;

        ReadOnlySpan<byte> span = data;

        // Outer Pathfinder header (80 bytes, 0x00..0x4F)
        uint pfdMapSize = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(0x24, 4));
        uint signature = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(0x2C, 4));

        int nameEnd = 0x30;
        while (nameEnd < 0x50 && span[nameEnd] != 0) nameEnd++;
        string pairedMus = Encoding.ASCII.GetString(span.Slice(0x30, nameEnd - 0x30)).Trim();

        // PFDx Chunk starts at offset 0x50
        uint magic = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(0x50, 4));
        if (magic != PfdxMagic) return null;

        uint pfdVersion = 0;
        uint[] sections = new uint[9];
        uint musFileId = 0;

        if (span.Length >= 0x7C)
        {
            pfdVersion = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(0x54, 4));
            for (int i = 0; i < 9; i++)
            {
                sections[i] = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(0x58 + (i * 4), 4));
            }

            // Section 8 track header contains MusFileId at offset +16
            long s8Offset = 0x50L + sections[8];
            if (s8Offset + 20 <= data.Length)
            {
                musFileId = BinaryPrimitives.ReadUInt32BigEndian(span.Slice((int)s8Offset + 16, 4));
            }
        }

        var msb = new MsbFile
        {
            PfdMapSize = pfdMapSize,
            FormatSignature = signature,
            PairedMusFilename = pairedMus,
            PfdVersion = pfdVersion,
            SectionOffsets = sections,
            MusFileId = musFileId
        };

        // Plaintext symbol trailer at 0x50 + pfdMapSize
        int trailerOffset = 0x50 + (int)pfdMapSize;
        if (trailerOffset < data.Length)
        {
            string trailerText = Encoding.Latin1.GetString(span[trailerOffset..]);
            string[] lines = trailerText.Replace("\r\n", "\r").Replace('\n', '\r').Split('\r', StringSplitOptions.RemoveEmptyEntries);

            string currentSection = "";
            foreach (var rawLine in lines)
            {
                string line = rawLine.Trim();
                if (string.IsNullOrEmpty(line)) continue;

                if (line.StartsWith("numevents", StringComparison.OrdinalIgnoreCase))
                {
                    currentSection = "events";
                    continue;
                }
                if (line.StartsWith("numparts", StringComparison.OrdinalIgnoreCase))
                {
                    currentSection = "parts";
                    continue;
                }
                if (line.StartsWith("numdefines", StringComparison.OrdinalIgnoreCase))
                {
                    currentSection = "defines";
                    continue;
                }

                if (currentSection == "events")
                {
                    int colon = line.IndexOf(':');
                    if (colon > 0 && colon + 1 < line.Length)
                    {
                        string evName = line[..colon].Trim();
                        string evIdStr = line[(colon + 1)..].Trim();
                        uint.TryParse(evIdStr, out uint evId);
                        msb.Events.Add(new MsbEventRecord { Name = evName, Id = evId });
                    }
                }
                else if (currentSection == "parts")
                {
                    int entryIdx = line.IndexOf("entry node =", StringComparison.OrdinalIgnoreCase);
                    if (entryIdx >= 0)
                    {
                        string partName = line[..entryIdx].Trim();
                        string nodeStr = line[(entryIdx + "entry node =".Length)..].Trim();
                        int.TryParse(nodeStr, out int node);
                        msb.Parts.Add(new MsbPartRecord { Name = partName, EntryNode = node });
                    }
                    else
                    {
                        msb.Parts.Add(new MsbPartRecord { Name = line, EntryNode = -1 });
                    }
                }
                else if (currentSection == "defines")
                {
                    int space = line.IndexOfAny(new[] { ' ', '\t' });
                    if (space > 0)
                    {
                        string key = line[..space].Trim();
                        string val = line[space..].Trim();
                        msb.Defines[key] = val;
                    }
                }
            }
        }

        return msb;
    }

    public bool VerifyAgainstMus(byte[] musData)
    {
        if (musData.Length < 4) return false;
        uint headerChecksum = BinaryPrimitives.ReadUInt32BigEndian(musData.AsSpan(0, 4));
        return headerChecksum == MusFileId;
    }
}

