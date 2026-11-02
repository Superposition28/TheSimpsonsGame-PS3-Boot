using System.Buffers.Binary;
using System.Text;

namespace TheSimpsonsGame.Boot.Formats;

public class PreinstancedSubmesh
{
    public int SubmeshIndex { get; set; }
    public uint Flags { get; set; }
    public float BoundsRadius { get; set; }
    public uint MaterialId { get; set; }
    public string MaterialTextureName { get; set; } = string.Empty;

    public uint VertexTotalSize { get; set; }
    public uint VertexStride { get; set; }
    public uint VertexCount => VertexStride > 0 ? VertexTotalSize / VertexStride : 0;
    public uint VertexStartRel { get; set; }

    public uint FaceByteLen { get; set; }
    public uint IndexCount => FaceByteLen / 2;
    public uint FaceStartRel { get; set; }

    public List<(float X, float Y, float Z)> Positions { get; } = new();
    public List<ushort> Indices { get; } = new();
}

public class PreinstancedMesh
{
    public string ObjectName { get; set; } = string.Empty;
    public uint FormatVersion { get; private set; }
    public uint HeaderDataSize { get; private set; }
    public uint GpuDataSize { get; private set; }
    public uint RelocCount { get; private set; }
    public uint SubmeshCount { get; private set; }

    public List<string> MaterialTextureNames { get; } = new();
    public List<PreinstancedSubmesh> Submeshes { get; } = new();

    public static PreinstancedMesh? Parse(byte[] payload, string objectName = "")
    {
        if (payload.Length < 12) return null;

        var mesh = new PreinstancedMesh { ObjectName = objectName };
        ReadOnlySpan<byte> span = payload;

        // 1. Scan RenderWare Clump chunks for material texture names and EA_EARS_MESH (0xEA33)
        int earsMeshOffset = -1;
        int earsMeshSize = 0;

        int offset = 0;
        while (offset + 12 <= payload.Length)
        {
            uint chunkType = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(offset, 4));
            uint chunkSize = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(offset + 4, 4));
            uint chunkVer = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(offset + 8, 4));

            if (chunkType == 0x02) // rwID_STRING (inside rwID_TEXTURE)
            {
                int strLen = (int)chunkSize;
                if (offset + 12 + strLen <= payload.Length)
                {
                    string str = Encoding.ASCII.GetString(payload, offset + 12, strLen);
                    int nullIdx = str.IndexOf('\0');
                    if (nullIdx >= 0) str = str.Substring(0, nullIdx);
                    if (!string.IsNullOrWhiteSpace(str))
                    {
                        mesh.MaterialTextureNames.Add(str);
                    }
                }
            }
            else if (chunkType == 0xEA33) // EA_EARS_MESH
            {
                earsMeshOffset = offset + 12;
                earsMeshSize = (int)chunkSize;
                break;
            }

            // Standard RW Clump chunk walk: container chunks (Clump, GeometryList, MatList, etc.)
            // contain child chunks starting at offset + 12. For leaf chunks, skip 12 + chunkSize.
            if (chunkType == 0x10 || chunkType == 0x0E || chunkType == 0x1A || chunkType == 0x0F || 
                chunkType == 0x08 || chunkType == 0x07 || chunkType == 0x06 || chunkType == 0x03)
            {
                offset += 12; // Enter container
            }
            else
            {
                offset += 12 + (int)chunkSize; // Skip leaf
            }
        }

        if (earsMeshOffset < 0 || earsMeshOffset + 12 > payload.Length)
            return null;

        // 2. Parse EARS_MESH Stream Header (12 bytes LE) - 0x005542A0
        mesh.FormatVersion = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(earsMeshOffset, 4));
        mesh.HeaderDataSize = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(earsMeshOffset + 4, 4));
        mesh.GpuDataSize = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(earsMeshOffset + 8, 4));

        int buf1Base = earsMeshOffset + 12;
        int buf2Base = buf1Base + (int)mesh.HeaderDataSize;

        if (buf2Base + (int)mesh.GpuDataSize > payload.Length)
            return null;

        byte[] buf1 = span.Slice(buf1Base, (int)mesh.HeaderDataSize).ToArray();
        byte[] buf2 = span.Slice(buf2Base, (int)mesh.GpuDataSize).ToArray();

        // 3. Relocate Pointers (0x005549A4)
        if (buf1.Length >= 0x20)
        {
            mesh.RelocCount = BinaryPrimitives.ReadUInt32BigEndian(buf1.AsSpan(0x14, 4));
            mesh.SubmeshCount = BinaryPrimitives.ReadUInt32BigEndian(buf1.AsSpan(0x18, 4));

            int relocTableOffset = 0x1C;
            for (int i = 0; i < mesh.RelocCount; i++)
            {
                int entryOff = relocTableOffset + (i * 8);
                if (entryOff + 8 > buf1.Length) break;

                uint targetOffset = BinaryPrimitives.ReadUInt32BigEndian(buf1.AsSpan(entryOff, 4));
                uint bufferTarget = BinaryPrimitives.ReadUInt32BigEndian(buf1.AsSpan(entryOff + 4, 4));

                // Verification of relocation table entries
            }

            // 4. Parse Submeshes
            int submeshTableOffset = relocTableOffset + (int)(mesh.RelocCount * 8);
            for (int s = 0; s < mesh.SubmeshCount; s++)
            {
                int entryOff = submeshTableOffset + (s * 12);
                if (entryOff + 12 > buf1.Length) break;

                uint submeshRelOff = BinaryPrimitives.ReadUInt32BigEndian(buf1.AsSpan(entryOff + 8, 4));
                if (submeshRelOff + 16 > buf1.Length) continue;

                uint rawMatId = BinaryPrimitives.ReadUInt32BigEndian(buf1.AsSpan((int)submeshRelOff + 8, 4));
                uint matIdx = (s < mesh.MaterialTextureNames.Count) ? (uint)s : (rawMatId < mesh.MaterialTextureNames.Count ? rawMatId : 0);

                var submesh = new PreinstancedSubmesh
                {
                    SubmeshIndex = s,
                    Flags = BinaryPrimitives.ReadUInt32BigEndian(buf1.AsSpan((int)submeshRelOff, 4)),
                    BoundsRadius = BinaryPrimitives.ReadSingleBigEndian(buf1.AsSpan((int)submeshRelOff + 4, 4)),
                    MaterialId = matIdx,
                };

                if (submesh.MaterialId < mesh.MaterialTextureNames.Count)
                {
                    submesh.MaterialTextureName = mesh.MaterialTextureNames[(int)submesh.MaterialId];
                }

                uint vinfoRelOff = BinaryPrimitives.ReadUInt32BigEndian(buf1.AsSpan((int)submeshRelOff + 12, 4));
                if (vinfoRelOff + 0x34 <= buf1.Length)
                {
                    submesh.VertexTotalSize = BinaryPrimitives.ReadUInt32BigEndian(buf1.AsSpan((int)vinfoRelOff, 4));
                    submesh.VertexStride = BinaryPrimitives.ReadUInt32BigEndian(buf1.AsSpan((int)vinfoRelOff + 4, 4));
                    submesh.VertexStartRel = BinaryPrimitives.ReadUInt32BigEndian(buf1.AsSpan((int)vinfoRelOff + 0x10, 4));
                    submesh.FaceByteLen = BinaryPrimitives.ReadUInt32BigEndian(buf1.AsSpan((int)vinfoRelOff + 0x28, 4));
                    submesh.FaceStartRel = BinaryPrimitives.ReadUInt32BigEndian(buf1.AsSpan((int)vinfoRelOff + 0x30, 4));

                    // 5. Extract Vertex Positions from Buffer 2
                    if (submesh.VertexStride >= 12 && submesh.VertexStartRel + submesh.VertexTotalSize <= buf2.Length)
                    {
                        int vPos = (int)submesh.VertexStartRel;
                        for (int v = 0; v < submesh.VertexCount; v++)
                        {
                            float x = BinaryPrimitives.ReadSingleBigEndian(buf2.AsSpan(vPos, 4));
                            float y = BinaryPrimitives.ReadSingleBigEndian(buf2.AsSpan(vPos + 4, 4));
                            float z = BinaryPrimitives.ReadSingleBigEndian(buf2.AsSpan(vPos + 8, 4));
                            submesh.Positions.Add((x, y, z));
                            vPos += (int)submesh.VertexStride;
                        }
                    }

                    // 6. Extract Triangle Strip Indices from Buffer 2
                    if (submesh.FaceStartRel + submesh.FaceByteLen <= buf2.Length)
                    {
                        int iPos = (int)submesh.FaceStartRel;
                        for (int idx = 0; idx < submesh.IndexCount; idx++)
                        {
                            ushort index = BinaryPrimitives.ReadUInt16BigEndian(buf2.AsSpan(iPos, 2));
                            submesh.Indices.Add(index);
                            iPos += 2;
                        }
                    }
                }

                mesh.Submeshes.Add(submesh);
            }
        }

        return mesh;
    }
}

