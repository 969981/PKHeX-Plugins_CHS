using System;

namespace PKHeX.Core.AutoMod;

/// <summary>Copy an in-memory decoded entity without trusting file encryption detection.</summary>
internal static class RepairEntityClone
{
    internal static PKM CopyDecoded(PKM source)
    {
        // Core's constructor-based Clone can run file decryption heuristics.
        // The input here is already a parsed, decoded PKM, not an imported file.
        var copy = source.Clone();
        if (copy.GetType() != source.GetType() || copy.Data.Length != source.Data.Length)
            throw new InvalidOperationException("Unexpected clone type or size.");
        source.Data.CopyTo(copy.Data);
        return copy;
    }
}
