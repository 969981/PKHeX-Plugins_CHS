using System;
using System.Collections.Generic;

namespace PKHeX.Core.AutoMod;

/// <summary>Conservative local recovery for missing version in the audited single-title contexts.</summary>
internal static class NativeOriginVersionRepair
{
    internal static PKM? TryRepair(PKM source, LegalityAnalysis analysis)
    {
        if (analysis.Valid || source.Version.IsValidSavedVersion() || source.Species == 0 ||
            source.IsEgg || source.WasEgg || source.FatefulEncounter ||
            source is IHomeTrack { HasTracker: true } ||
            (source.Context != GameVersion.PLA.Context && source.Context != GameVersion.ZA.Context))
            return null;

        // The source format and untracked native encounter constrain the
        // candidate domain; compatibility is not proof of historical origin.
        PKM? unique = null;
        var seen = new HashSet<GameVersion>();
        foreach (var version in Enum.GetValues<GameVersion>())
        {
            APILegality.CheckSearchBudget();
            if (!seen.Add(version) || !version.IsValidSavedVersion() || version.Context != source.Context)
                continue;
            var candidate = RepairEntityClone.CopyDecoded(source);
            candidate.Version = version;
            if (candidate.Version != version) continue;
            candidate.RefreshChecksum();
            var after = new LegalityAnalysis(candidate);
            if (!after.Valid) continue;
            var enc = after.EncounterOriginal;
            if (enc is EncounterInvalid or MysteryGift || enc.Context != source.Context ||
                enc.Species != source.Species || enc.Form != source.Form ||
                !enc.Version.Contains(version))
                return null;
            if (unique is not null) return null;
            unique = candidate;
        }
        return unique;
    }
}
