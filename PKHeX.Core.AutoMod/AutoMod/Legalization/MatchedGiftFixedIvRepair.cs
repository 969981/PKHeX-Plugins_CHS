using System;
using System.Linq;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// Restore multiple explicitly fixed IVs from an already matched native WC9
/// distribution. Does not solve or regenerate PID/EC or random IV correlations.
/// </summary>
internal static class MatchedGiftFixedIvRepair
{
    internal static PKM? TryRepair(PKM source, LegalityAnalysis analysis)
    {
        if (analysis.Valid || !analysis.Parsed || source is not PK9 ||
            source.Species == 0 || source.IsEgg || source.WasEgg || !source.FatefulEncounter ||
            source is IHomeTrack { HasTracker: true } ||
            !source.Version.IsValidSavedVersion() || source.Version.Context != source.Context ||
            analysis.EncounterOriginal is not WC9 gift ||
            gift.IsEgg || gift.Context != source.Context || gift.Species != source.Species ||
            gift.Form != source.Form || !gift.Version.Contains(source.Version))
            return null;

        Span<int> expected = stackalloc int[6];
        Span<int> values = stackalloc int[6];
        gift.GetIVs(expected);
        source.GetIVs(values);
        int changed = 0;
        for (int i = 0; i < values.Length; i++)
        {
            // Values outside 0..31 encode random/guaranteed-perfect
            // generation rules, not an individual fixed IV.
            if ((uint)expected[i] > 31 || values[i] == expected[i]) continue;
            values[i] = expected[i];
            changed++;
        }
        // Keep the single-IV repair path and its established behavior.
        if (changed < 2) return null;

        APILegality.CheckSearchBudget();
        var copy = RepairEntityClone.CopyDecoded(source);
        copy.SetIVs(values);
        copy.RefreshChecksum();
        var after = new LegalityAnalysis(copy);
        if (!after.Valid || after.EncounterOriginal is not WC9 matched ||
            !gift.Data.SequenceEqual(matched.Data))
            return null;
        Span<int> actual = stackalloc int[6];
        copy.GetIVs(actual);
        if (!actual.SequenceEqual(values) || copy.PID != source.PID ||
            copy.EncryptionConstant != source.EncryptionConstant || copy.ID32 != source.ID32 ||
            copy.IsShiny != source.IsShiny)
            return null;
        var delta = RepairChangeReport.Compare(source, copy);
        return delta.Fields.All(z => z.Field is "IVs" or "ChecksumValid") ? copy : null;
    }
}
