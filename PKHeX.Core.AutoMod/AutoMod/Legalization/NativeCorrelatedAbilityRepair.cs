using System.Linq;
using static PKHeX.Core.LegalityCheckResultCode;

namespace PKHeX.Core.AutoMod;

/// <summary>Native stored ability ID repair using an existing PID-derived or birth slot.</summary>
internal static class NativeCorrelatedAbilityRepair
{
    internal static PKM? TryRepair(PKM source, LegalityAnalysis analysis)
    {
        if (!analysis.Parsed || analysis.Valid || source.Species == 0 ||
            source.IsEgg || source.FatefulEncounter || source is IHomeTrack { HasTracker: true } ||
            !source.Version.IsValidSavedVersion() || source.Context != source.Version.Context ||
            source is not (PK4 or PK5 or PA9))
            return null;

        var encounter = analysis.EncounterOriginal;
        // PA9 can lose the encounter match when its stored ability ID is zero.
        // Permit exactly one same-slot ID probe, only for native non-gift ZA
        // with an existing ordinary slot and no evidence of another error.
        bool zaProbe = source is PA9 && source.Ability == 0 && source.AbilityNumber is 1 or 2 &&
            encounter is EncounterInvalid && !source.WasEgg;
        if (!zaProbe && (encounter is EncounterInvalid or MysteryGift ||
            encounter.Context != source.Context || encounter.Species != source.Species ||
            encounter.Form != source.Form))
            return null;
        // Exclude Gen5's exceptional blue-striped Basculin mapping.
        if (source is PK5 && source.Species == (ushort)Species.Basculin)
            return null;
        if (!analysis.Results.Any(z => !z.Valid && z.Result is AbilityUnexpected or AbilityMismatch or AbilityMismatchPID) ||
            analysis.Results.Any(z => !z.Valid && z.Result is not (AbilityUnexpected or AbilityMismatch or AbilityMismatchPID) &&
                !(zaProbe && z.Result == EncInvalid)))
            return null;

        int slot = source.AbilityNumber switch { 1 => 0, 2 => 1, 4 => 2, _ => -1 };
        if (slot < 0 || slot >= source.PersonalInfo.AbilityCount)
            return null;
        // In Gen4/5 the slot is computed by Core from PID (and the PK5
        // hidden flag). In native non-evolved Z-A it is the stored birth slot.
        // Never rewrite that bit, PID, or hidden-ability state.
        var candidate = RepairEntityClone.CopyDecoded(source);
        candidate.Ability = source.PersonalInfo.GetAbilityAtIndex(slot);
        if (candidate.Ability == source.Ability || candidate.AbilityNumber != source.AbilityNumber)
            return null;
        candidate.RefreshChecksum();

        var after = new LegalityAnalysis(candidate);
        if (!after.Valid)
            return null;
        if (!zaProbe)
            return Equals(encounter, after.EncounterOriginal) ? candidate : null;

        // The old match was invalid, so equality with it cannot establish
        // anything. Require a genuine ordinary native encounter recovered
        // without editing anything except the ability ID and checksum.
        var recovered = after.EncounterOriginal;
        if (recovered is EncounterInvalid or MysteryGift || recovered.IsEgg ||
            recovered.Context != source.Context || recovered.Species != source.Species ||
            recovered.Form != source.Form || !recovered.Version.Contains(source.Version))
            return null;
        return candidate;
    }
}
