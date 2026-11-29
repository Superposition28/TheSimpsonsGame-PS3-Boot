namespace TheSimpsonsGame.Boot.IO;

/// <summary>
/// EA RefPack (QuickBMS dk2 / QFS) decompressor used in RenderWare and EA stream containers.
/// Reimplemented exactly from reversing/docs/PS3_GAME/FormatAnalysis/STR/index.html.
/// </summary>
public static class RefPack
{
    public const ushort RefPackSignature = 0x10FB;

    public static bool IsRefPack(ReadOnlySpan<byte> data)
    {
        if (data.Length < 2) return false;
        ushort sig = (ushort)((data[0] << 8) | data[1]);
        return (sig & 0x7EFF) == 0x10FB;
    }

    public static byte[] Decompress(ReadOnlySpan<byte> data, int expectedSize = -1)
    {
        if (!IsRefPack(data)) {
            throw new InvalidDataException("Invalid or truncated RefPack signature");
        }

        int inPos = 2;
        ushort sig = (ushort)((data[0] << 8) | data[1]);
        int lengthBytes = (sig & 0x8000) != 0 ? 4 : 3;
        int headerLength = 2 + lengthBytes * ((sig & 0x0100) != 0 ? 2 : 1);
        if (data.Length < headerLength) {
            throw new InvalidDataException("RefPack stream too short for header");
        }

        // An optional compressed length precedes the uncompressed length.
        if ((sig & 0x0100) != 0) {
            inPos += lengthBytes;
        }
        uint length = 0;
        for (int i = 0; i < lengthBytes; i++) {
            length = (length << 8) | data[inPos++];
        }
        if (length > int.MaxValue) {
            throw new InvalidDataException("RefPack output is too large");
        }
        int decompressedSize = (int)length;
        if (expectedSize > 0 && decompressedSize != expectedSize)
        {
            // Prefer expected size if specified by container section descriptor
            decompressedSize = expectedSize;
        }

        byte[] output = new byte[decompressedSize];
        int outPos = 0;

        while (inPos < data.Length && outPos < decompressedSize)
        {
            byte b0 = data[inPos++];

            if ((b0 & 0x80) == 0) // 2-byte command
            {
                if (inPos >= data.Length) break;
                byte b1 = data[inPos++];

                int literalCount = b0 & 0x03;
                for (int i = 0; i < literalCount && inPos < data.Length && outPos < decompressedSize; i++)
                    output[outPos++] = data[inPos++];

                int matchLength = ((b0 >> 2) & 0x07) + 3;
                int matchDistance = ((b0 & 0x60) << 3) + b1 + 1;
                int matchSrc = outPos - matchDistance;

                for (int i = 0; i < matchLength && outPos < decompressedSize; i++)
                    output[outPos++] = output[matchSrc + i];
            }
            else if ((b0 & 0xC0) == 0x80) // 3-byte command
            {
                if (inPos + 1 >= data.Length) break;
                byte b1 = data[inPos++];
                byte b2 = data[inPos++];

                int literalCount = b1 >> 6;
                for (int i = 0; i < literalCount && inPos < data.Length && outPos < decompressedSize; i++)
                    output[outPos++] = data[inPos++];

                int matchLength = (b0 & 0x3F) + 4;
                int matchDistance = ((b1 & 0x3F) << 8) + b2 + 1;
                int matchSrc = outPos - matchDistance;

                for (int i = 0; i < matchLength && outPos < decompressedSize; i++)
                    output[outPos++] = output[matchSrc + i];
            }
            else if ((b0 & 0xE0) == 0xC0) // 4-byte command
            {
                if (inPos + 2 >= data.Length) break;
                byte b1 = data[inPos++];
                byte b2 = data[inPos++];
                byte b3 = data[inPos++];

                int literalCount = b0 & 0x03;
                for (int i = 0; i < literalCount && inPos < data.Length && outPos < decompressedSize; i++)
                    output[outPos++] = data[inPos++];

                int matchLength = ((b0 & 0x0C) << 6) + b3 + 5;
                int matchDistance = ((b0 & 0x10) << 12) + (b1 << 8) + b2 + 1;
                int matchSrc = outPos - matchDistance;

                for (int i = 0; i < matchLength && outPos < decompressedSize; i++)
                    output[outPos++] = output[matchSrc + i];
            }
            else // (b0 & 0xE0) == 0xE0: literal block or terminator
            {
                int literalCount = (b0 & 0x1F) * 4 + 4;
                if (literalCount <= 0x70)
                {
                    for (int i = 0; i < literalCount && inPos < data.Length && outPos < decompressedSize; i++)
                        output[outPos++] = data[inPos++];
                }
                else
                {
                    int trailingLiterals = b0 & 0x03;
                    for (int i = 0; i < trailingLiterals && inPos < data.Length && outPos < decompressedSize; i++)
                        output[outPos++] = data[inPos++];
                    break; // Terminator reached
                }
            }
        }

        return output;
    }
}

