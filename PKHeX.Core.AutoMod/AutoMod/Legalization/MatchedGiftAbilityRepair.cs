using System;
using System.Linq;
using static PKHeX.Core.LegalityCheckResultCode;

namespace PKHeX.Core.AutoMod;

/// <summary>Correct only an invalid stored ability ID for an already matched native distribution.</summary>
internal static class MatchedGiftAbilityRepair
{
    internal static PKM? TryRepair(PKM source, LegalityAnalysis analysis)
    {
        if (!analysis.Parsed || analysis.Valid || source.Species == 0 ||
            source.IsEgg || source.WasEgg || !source.FatefulEncounter ||
            source is IHomeTrack { HasTracker: true } ||
            !source.Version.IsValidSavedVersion() || source.Context != source.Version.Context ||
            analysis.EncounterOriginal is not DataMysteryGift gift ||
            gift is not (WC6 or WC7 or WB7 or WC8 or WC9) ||
            gift.IsEgg || gift.Context != source.Context ||
            gift.Species != source.Species || gift.Form != source.Form)
            return null;

        // A single known invalid ability-ID code is required. Do not repair
        // unmatched distributions or unrelated errors via this path.
        if (!analysis.Results.Any(z => !z.Valid && z.Result == AbilityUnexpected) ||
            analysis.Results.Any(z => !z.Valid && z.Result != AbilityUnexpected))
            return null;

        int slot = source.AbilityNumber switch { 1 => 0, 2 => 1, 4 => 2, _ => -1 };
        if (slot < 0) return null;

        var candidate = RepairEntityClone.CopyDecoded(source);
        candidate.RefreshAbility(slot);
        if (candidate.Ability == source.Ability || candidate.AbilityNumber != source.AbilityNumber)
            return null;
        candidate.RefreshChecksum();
        var after = new LegalityAnalysis(candidate);
        if (!after.Valid || after.EncounterOriginal is not DataMysteryGift matched ||
            matched.GetType() != gift.GetType() || !gift.Data.SequenceEqual(matched.Data))
            return null;

        // The same serialized distribution must still match. No card, trainer,
        // PID, EC, encounter metadata, tracker, or ability-slot regeneration.
        return candidate;
    }
}
