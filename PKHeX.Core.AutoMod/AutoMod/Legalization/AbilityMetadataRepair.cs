namespace PKHeX.Core.AutoMod;

/// <summary>Repair an inconsistent stored ability ID without changing its requested slot or encounter identity.</summary>
internal static class AbilityMetadataRepair
{
    internal static PKM? TryRepair(PKM source, LegalityAnalysis analysis)
    {
        var candidate = TryCreateCandidate(source, analysis);
        return candidate is not null && FinalLegalityValidator.IsAccepted(candidate) ? candidate : null;
    }

    // Tentative candidate for the combined repair transaction. Never publish
    // this result without a fresh whole-entity legality check.
    internal static PKM? TryCreateCandidate(PKM source, LegalityAnalysis analysis)
    {
        // Start with ordinary native entities with independent ability fields.
        // Do not infer a hidden ability or rewrite PID-correlated legacy slots.
        if (!analysis.Parsed || analysis.Valid || source.Species == 0 ||
            source.Format < 6 || source is PB7 or PA8 || source.Context == EntityContext.Gen9a ||
            source.IsEgg || source.FatefulEncounter ||
            !source.Version.IsValidSavedVersion() || source.Context != source.Version.Context ||
            analysis.EncounterMatch is EncounterInvalid)
            return null;

        int slot = source.AbilityNumber switch { 1 => 0, 2 => 1, 4 => 2, _ => -1 };
        if (slot < 0) return null;
        var candidate = RepairEntityClone.CopyDecoded(source);
        candidate.RefreshAbility(slot);
        if (candidate.Ability == source.Ability || candidate.AbilityNumber != source.AbilityNumber ||
            candidate.PID != source.PID || candidate.EncryptionConstant != source.EncryptionConstant)
            return null;

        candidate.RefreshChecksum();
        return candidate;
    }
}
