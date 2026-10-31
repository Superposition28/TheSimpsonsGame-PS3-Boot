using System.Buffers.Binary;
using System.Text;

namespace TheSimpsonsGame.Boot.Formats;

public class LocalizationTable
{
    public const uint Magic = 0x3248434C; // "2HCL"

    public uint DeclaredFileSize { get; private set; }
    public uint EntryCount { get; private set; }
    public uint TableCount { get; private set; }

    public Dictionary<uint, List<string>> Entries { get; } = new();

    public static LocalizationTable? Parse(byte[] data)
    {
        if (data.Length < 0x20) return null;

        ReadOnlySpan<byte> span = data;
        uint magic = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(0, 4));
        if (magic != Magic) return null;

        var table = new LocalizationTable
        {
            DeclaredFileSize = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(4, 4)),
            EntryCount = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(0x10, 4)),
            TableCount = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(0x14, 4))
        };

        int n = (int)table.EntryCount;
        int t = (int)table.TableCount;

        int idArrayOffset = 0x20;
        int pointerMatrixOffset = idArrayOffset + (4 * n);
        int requiredSize = pointerMatrixOffset + (4 * n * t);

        if (requiredSize > data.Length) return null;

        uint[] ids = new uint[n];
        for (int i = 0; i < n; i++)
        {
            ids[i] = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(idArrayOffset + (i * 4), 4));
            table.Entries[ids[i]] = new List<string>();
        }

        for (int col = 0; col < t; col++)
        {
            int colBase = pointerMatrixOffset + (col * n * 4);
            for (int e = 0; e < n; e++)
            {
                uint strOffset = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(colBase + (e * 4), 4));
                string text = "";
                if (strOffset < data.Length)
                {
                    int start = (int)strOffset;
                    int end = Array.IndexOf(data, (byte)0, start);
                    int len = end >= 0 ? end - start : data.Length - start;
                    text = Encoding.Latin1.GetString(data, start, len);
                }
                table.Entries[ids[e]].Add(text);
            }
        }

        return table;
    }
}

