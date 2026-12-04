using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

// Adapter for the existing repair engine, not a new legality implementation.
internal static class LegalityCore
{
    internal static PKM? GetLegalizationCandidate(PKM source, SaveFile context)
    {
        if (new LegalityAnalysis(source).Valid)
            return null;
        var candidate = context.LegalizeWithTrashAndTerminator(source.Clone());
        if (candidate is null)
            return null;
        candidate.RefreshChecksum();
        return FinalLegalityValidator.IsAccepted(candidate) ? candidate : null;
    }
}
