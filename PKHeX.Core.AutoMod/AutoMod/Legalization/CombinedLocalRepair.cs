namespace PKHeX.Core.AutoMod;

/// <summary>Compose independent local edits on a private working copy, accepting only a complete legal result.</summary>
internal static class CombinedLocalRepair
{
    internal static PKM? TryRepair(PKM source)
    {
        if (source.Species == 0 || source.IsEgg) return null;
        var working = RepairEntityClone.CopyDecoded(source);
        bool changed = IndependentStatRepair.ApplyKnownBounds(working);
        if (changed) working.RefreshChecksum();

        var analysis = new LegalityAnalysis(working);
        if (analysis.Valid) return changed ? working : null;

        var ability = AbilityMetadataRepair.TryCreateCandidate(working, analysis);
        if (ability is not null)
        {
            working = ability;
            changed = true;
            analysis = new LegalityAnalysis(working);
            if (analysis.Valid) return working;
        }

        // A remaining supported string error can be resolved only after the
        // stat and ability corrections have been applied to this same copy.
        if (changed)
            return NativeStringMetadataRepair.TryRepair(working, analysis);
        return null;
    }
}
