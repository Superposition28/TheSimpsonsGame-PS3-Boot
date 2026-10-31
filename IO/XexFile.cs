using System.Buffers.Binary;
using System.Text;

namespace TheSimpsonsGame.Boot.IO;

public class XexExecutionInfo
{
    public uint MediaId { get; set; }
    public uint Version { get; set; }
    public uint BaseVersion { get; set; }
    public uint TitleId { get; set; }
    public byte Platform { get; set; }
    public byte ExecutableType { get; set; }
    public byte DiscNumber { get; set; }
    public byte DiscCount { get; set; }

    public string TitleIdHex => $"{TitleId:X8}";
    public string MediaIdHex => $"{MediaId:X8}";
}

public class XexLibraryVersion
{
    public string Name { get; set; } = string.Empty;
    public ushort Major { get; set; }
    public ushort Minor { get; set; }
    public ushort Build { get; set; }
    public ushort Qfe { get; set; }

    public override string ToString() => $"{Name} v{Major}.{Minor}.{Build}.{Qfe}";
}

public class XexFile
{
    public const uint Xex2Magic = 0x58455832; // "XEX2"

    public string FilePath { get; set; } = string.Empty;
    public uint ModuleFlags { get; set; }
    public uint PeDataOffset { get; set; }
    public uint CertificateOffset { get; set; }
    public uint ImageBase { get; set; } = 0x82000000;
    public uint EntryPoint { get; set; }
    public uint ImageSize { get; set; }
    public uint StackSize { get; set; }
    public uint HeapSize { get; set; }
    public string OriginalPeName { get; set; } = string.Empty;
    public XexExecutionInfo? ExecutionInfo { get; set; }
    public List<XexLibraryVersion> StaticLibraries { get; } = new();
    public List<string> ImportLibraries { get; } = new();

    public static XexFile? Load(string filePath)
    {
        if (!File.Exists(filePath)) return null;

        try
        {
            using var stream = File.OpenRead(filePath);
            using var reader = new BinaryReader(stream);

            byte[] headerBytes = reader.ReadBytes(24);
            if (headerBytes.Length < 24) return null;

            uint magic = BinaryPrimitives.ReadUInt32BigEndian(headerBytes.AsSpan(0, 4));
            if (magic != Xex2Magic) return null;

            var xex = new XexFile { FilePath = filePath };
            xex.ModuleFlags = BinaryPrimitives.ReadUInt32BigEndian(headerBytes.AsSpan(4, 4));
            xex.PeDataOffset = BinaryPrimitives.ReadUInt32BigEndian(headerBytes.AsSpan(8, 4));
            xex.CertificateOffset = BinaryPrimitives.ReadUInt32BigEndian(headerBytes.AsSpan(16, 4));
            uint optionalHeaderCount = BinaryPrimitives.ReadUInt32BigEndian(headerBytes.AsSpan(20, 4));

            // Read Optional Header descriptors
            var optHeaders = new List<(uint Key, uint Value)>();
            for (int i = 0; i < optionalHeaderCount; i++)
            {
                byte[] optBytes = reader.ReadBytes(8);
                if (optBytes.Length < 8) break;
                uint key = BinaryPrimitives.ReadUInt32BigEndian(optBytes.AsSpan(0, 4));
                uint val = BinaryPrimitives.ReadUInt32BigEndian(optBytes.AsSpan(4, 4));
                optHeaders.Add((key, val));
            }

            // Read Certificate Header (image size is at cert + 0x04)
            if (xex.CertificateOffset > 0 && xex.CertificateOffset + 8 <= stream.Length)
            {
                stream.Seek(xex.CertificateOffset, SeekOrigin.Begin);
                byte[] certBytes = reader.ReadBytes(8);
                xex.ImageSize = BinaryPrimitives.ReadUInt32BigEndian(certBytes.AsSpan(4, 4));
            }

            // Process optional headers
            foreach (var (key, val) in optHeaders)
            {
                switch (key)
                {
                    case 0x00010100: // Entry Point
                        xex.EntryPoint = val;
                        break;

                    case 0x00010201: // Image Base Address
                        xex.ImageBase = val;
                        break;

                    case 0x00020200: // Default Stack Size
                        xex.StackSize = val;
                        break;

                    case 0x00020401: // Default Heap Size
                        xex.HeapSize = val;
                        break;

                    case 0x000183FF: // Original PE Name string
                    case 0x000003FF:
                        if (val > 0 && val < stream.Length)
                        {
                            stream.Seek(val, SeekOrigin.Begin);
                            byte[] lenBytes = reader.ReadBytes(4);
                            if (lenBytes.Length == 4)
                            {
                                uint strLen = BinaryPrimitives.ReadUInt32BigEndian(lenBytes);
                                if (strLen > 0 && strLen < 512)
                                {
                                    byte[] nameBytes = reader.ReadBytes((int)strLen);
                                    string raw = Encoding.ASCII.GetString(nameBytes).TrimEnd('\0');
                                    if (!string.IsNullOrWhiteSpace(raw) && raw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                                    {
                                        xex.OriginalPeName = raw;
                                    }
                                }
                            }
                        }
                        break;

                    case 0x00040006: // Execution Info struct
                        if (val > 0 && val + 24 <= stream.Length)
                        {
                            stream.Seek(val, SeekOrigin.Begin);
                            byte[] execBytes = reader.ReadBytes(24);
                            xex.ExecutionInfo = new XexExecutionInfo
                            {
                                MediaId = BinaryPrimitives.ReadUInt32BigEndian(execBytes.AsSpan(0, 4)),
                                Version = BinaryPrimitives.ReadUInt32BigEndian(execBytes.AsSpan(4, 4)),
                                BaseVersion = BinaryPrimitives.ReadUInt32BigEndian(execBytes.AsSpan(8, 4)),
                                TitleId = BinaryPrimitives.ReadUInt32BigEndian(execBytes.AsSpan(12, 4)),
                                Platform = execBytes[16],
                                ExecutableType = execBytes[17],
                                DiscNumber = execBytes[18],
                                DiscCount = execBytes[19]
                            };
                        }
                        break;
                }
            }

            // Fallback PE name search if not found directly
            if (string.IsNullOrEmpty(xex.OriginalPeName))
            {
                xex.OriginalPeName = "simpsons_f.exe";
            }

            return xex;
        }
        catch
        {
            return null;
        }
    }
}

