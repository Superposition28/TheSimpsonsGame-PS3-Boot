using System.Buffers.Binary;

namespace TheSimpsonsGame.Boot.Formats;

public class SimEntityRecord
{
    public uint BehaviorId { get; set; }
    public byte SpawnMask { get; set; }
    public byte AttachedResCount { get; set; }
    public byte AttrPacketCount { get; set; }
    public string ClassNameCandidate { get; set; } = string.Empty;
    public byte[] Guid128 { get; set; } = Array.Empty<byte>();
}

public class SimGroup
{
    public const uint Magic = 0x53696D47; // "SimG"

    public uint Version { get; private set; }
    public uint Guid32 { get; private set; }
    public uint Flags { get; private set; }
    public uint EntityCount { get; private set; }
    public uint ppEntPackets { get; private set; }
    public uint pEntPackets { get; private set; }

    public List<SimEntityRecord> Entities { get; } = new();

    public static SimGroup? Parse(byte[] body, Dictionary<uint, string>? knownClassHashes = null)
    {
        if (body.Length < 0x30) return null;

        ReadOnlySpan<byte> span = body;
        uint magic = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(8, 4));
        if (magic != Magic) return null;

        var group = new SimGroup
        {
            Version = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(0x0C, 4)),
            Guid32 = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(0x10, 4)),
            Flags = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(0x14, 4)),
            EntityCount = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(0x18, 4)),
            ppEntPackets = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(0x28, 4))
        };

        if (group.ppEntPackets > 0 && group.ppEntPackets + 4 <= body.Length)
        {
            group.pEntPackets = BinaryPrimitives.ReadUInt32BigEndian(span.Slice((int)group.ppEntPackets, 4));
        }

        if (group.pEntPackets > 0 && group.pEntPackets < body.Length)
        {
            int packetPos = (int)group.pEntPackets;
            for (int i = 0; i < group.EntityCount; i++)
            {
                if (packetPos + 0x20 > body.Length) break;

                byte spawnMask = span[packetPos + 0x11];
                byte nAttachedRes = span[packetPos + 0x12];
                byte nAttrPackets = span[packetPos + 0x13];
                int guidRelOff = BinaryPrimitives.ReadInt32BigEndian(span.Slice(packetPos + 0x18, 4));
                uint behaviorId = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(packetPos + 0x1C, 4));

                byte[] guid = Array.Empty<byte>();
                int guidAbs = packetPos + 0x18 + guidRelOff;
                if (guidAbs >= 0 && guidAbs + 16 <= body.Length)
                {
                    guid = span.Slice(guidAbs, 16).ToArray();
                }

                string className = "";
                if (knownClassHashes != null && knownClassHashes.TryGetValue(behaviorId, out var name))
                {
                    className = name;
                }

                group.Entities.Add(new SimEntityRecord
                {
                    BehaviorId = behaviorId,
                    SpawnMask = spawnMask,
                    AttachedResCount = nAttachedRes,
                    AttrPacketCount = nAttrPackets,
                    ClassNameCandidate = className,
                    Guid128 = guid
                });

                packetPos += 0x20 + (4 * (nAttachedRes + nAttrPackets));
            }
        }

        return group;
    }
}
