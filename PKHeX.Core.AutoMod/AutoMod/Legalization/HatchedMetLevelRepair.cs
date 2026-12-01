using System.Linq;
using static PKHeX.Core.LegalityCheckResultCode;

namespace PKHeX.Core.AutoMod;

/// <summary>Repair the fixed native hatch level without guessing a hatch location or changing egg history.</summary>
internal static class HatchedMetLevelRepair
{
    internal static PKM? TryRepair(PKM source, LegalityAnalysis analysis)
    {
        if (!analysis.Parsed || analysis.Valid || source.Species == 0 ||
            source.IsEgg || !source.WasEgg || source.FatefulEncounter ||
            !source.Version.IsValidSavedVersion() || source.Context != source.Version.Context ||
            !source.HasOriginalMetLocation || !source.HasOriginalMetLevel ||
            source is IHomeTrack { HasTracker: true })
            return null;

        // No Gen3 pilot (egg provenance is not stored in the same way).
        // Exclude non-breeding formats and all transfer/event candidates.
        int expected = source.Context switch
        {
            EntityContext.Gen4 => EggStateLegality.EggMetLevel34,
            EntityContext.Gen5 or EntityContext.Gen6 or EntityContext.Gen7 or
                EntityContext.Gen8 or EntityContext.Gen8b or EntityContext.Gen9 => EggStateLegality.EggMetLevel,
            _ => -1,
        };
        if (expected < 0 || source.MetLevel == expected || source.CurrentLevel < expected)
            return null;
        if (analysis.EncounterOriginal is not (IEncounterEgg or EncounterInvalid) ||
            analysis.EncounterOriginal is MysteryGift)
            return null;
        if (analysis.EncounterMatch is not EncounterInvalid &&
            !analysis.Results.Any(z => !z.Valid && z.Result == EggFMetLevel_0))
            return null;

        var candidate = RepairEntityClone.CopyDecoded(source);
        candidate.MetLevel = (byte)expected;
        if (candidate.MetLevel != expected) return null;
        candidate.RefreshChecksum();

        // Re-identify the original encounter after the edit. Accept ordinary
        // breeding encounters only, never a gift, transfer, or unrelated match.
        var after = new LegalityAnalysis(candidate);
        if (!after.Valid || after.EncounterOriginal is not IEncounterEgg egg ||
            egg.Context != source.Context || !egg.Version.Contains(source.Version))
            return null;
        return candidate;
    }
}
