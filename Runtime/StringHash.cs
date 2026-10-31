namespace TheSimpsonsGame.Boot.Runtime;

/// <summary>
/// ASCII lowercase folding 65599 hash function recovered from function 0x00522090.
/// Verified against all 149 named registrations in 009_APPLICATION_REGISTRY.md.
/// </summary>
public static class StringHash
{
    public const uint Multiplier = 65599;

    public static uint Hash(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        uint hash = 0;
        foreach (char c in text)
        {
            char lower = char.ToLowerInvariant(c);
            hash = hash * Multiplier + (byte)lower;
        }

        return hash;
    }
}

