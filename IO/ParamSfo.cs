using System.Buffers.Binary;
using System.Text;

namespace TheSimpsonsGame.Boot.IO;

public class ParamSfo
{
    public const uint Magic = 0x46535000; // "\0PSF" Little-Endian

    public string Title { get; set; } = string.Empty;
    public string TitleId { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string AppVersion { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;

    public Dictionary<string, string> RawEntries { get; } = new(StringComparer.OrdinalIgnoreCase);

    public static ParamSfo? Load(string filePath)
    {
        if (!File.Exists(filePath)) return null;

        try
        {
            byte[] data = File.ReadAllBytes(filePath);
            if (data.Length < 20) return null;

            uint magic = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0, 4));
            if (magic != Magic) return null;

            uint keyTableOffset = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8, 4));
            uint dataTableOffset = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12, 4));
            uint entryCount = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16, 4));

            var sfo = new ParamSfo();
            int entryTablePos = 20;

            for (int i = 0; i < entryCount; i++)
            {
                int pos = entryTablePos + (i * 16);
                if (pos + 16 > data.Length) break;

                ushort keyOffset = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos, 2));
                ushort dataFormat = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos + 2, 2));
                uint dataLength = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos + 4, 4));
                uint dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos + 12, 4));

                int keyAbs = (int)keyTableOffset + keyOffset;
                int keyEnd = Array.IndexOf(data, (byte)0, keyAbs);
                if (keyEnd < 0 || keyEnd > data.Length) continue;

                string key = Encoding.ASCII.GetString(data, keyAbs, keyEnd - keyAbs);

                int dataAbs = (int)dataTableOffset + (int)dataOffset;
                if (dataAbs + dataLength > data.Length) continue;

                string value = "";
                if (dataFormat == 0x0204 || dataFormat == 0x0004) // UTF-8 text string
                {
                    int valEnd = Array.IndexOf(data, (byte)0, dataAbs);
                    int actualLen = valEnd >= 0 && valEnd < dataAbs + dataLength ? valEnd - dataAbs : (int)dataLength;
                    value = Encoding.UTF8.GetString(data, dataAbs, actualLen).TrimEnd('\0');
                }
                else if (dataFormat == 0x0404 && dataLength >= 4) // UInt32 LE
                {
                    uint intVal = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(dataAbs, 4));
                    value = intVal.ToString();
                }

                sfo.RawEntries[key] = value;
            }

            sfo.Title = sfo.RawEntries.GetValueOrDefault("TITLE", "Unknown PS3 Title");
            sfo.TitleId = sfo.RawEntries.GetValueOrDefault("TITLE_ID", "UNKNOWN");
            sfo.Version = sfo.RawEntries.GetValueOrDefault("VERSION", "01.00");
            sfo.AppVersion = sfo.RawEntries.GetValueOrDefault("APP_VER", "01.00");
            sfo.Category = sfo.RawEntries.GetValueOrDefault("CATEGORY", "DG");

            return sfo;
        }
        catch
        {
            return null;
        }
    }
}

