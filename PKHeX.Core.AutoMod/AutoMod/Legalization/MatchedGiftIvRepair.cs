using System;
using System.Diagnostics;

namespace PKHeX.Core.AutoMod;

/// <summary>Bounded unique single-IV correction for a matched native WC9 gift.</summary>
internal static class MatchedGiftIvRepair
{
    internal static PKM? TryRepair(PKM source, LegalityAnalysis analysis)
    {
        if (analysis.Valid || !analysis.Parsed || source is not PK9 ||
            source.Species == 0 || source.IsEgg || source.WasEgg || !source.FatefulEncounter ||
            source is IHomeTrack { HasTracker: true } ||
            !source.Version.IsValidSavedVersion() || source.Version.Context != source.Context ||
            analysis.EncounterOriginal is not WC9 enc)
            return null;
        if (enc.Context != source.Context || enc.Species != source.Species ||
            enc.Form != source.Form || !enc.Version.Contains(source.Version))
            return null;

        // Check every single-stat alternative rather than assuming HP was the
        // corrupt field. A second valid candidate or an incomplete search
        // means we cannot establish uniqueness; leave existing fallback intact.
        Span<int> original = stackalloc int[6];
        source.GetIVs(original);
        Span<int> trial = stackalloc int[6];
        PKM? unique = null;
        var timer = Stopwatch.StartNew();
        for (int stat = 0; stat < original.Length; stat++)
        {
            for (int value = 0; value <= 31; value++)
            {
                APILegality.CheckSearchBudget();
                if (value == original[stat]) continue;
                if (timer.ElapsedMilliseconds >= 1500) return null;
                var candidate = RepairEntityClone.CopyDecoded(source);
                original.CopyTo(trial);
                trial[stat] = value;
                candidate.SetIVs(trial);
                candidate.RefreshChecksum();
                var after = new LegalityAnalysis(candidate);
                if (!after.Valid) continue;
                if (!Equals(enc, after.EncounterOriginal) ||
                    candidate.PID != source.PID ||
                    candidate.EncryptionConstant != source.EncryptionConstant ||
                    candidate.IsShiny != source.IsShiny)
                    return null;
                if (unique is not null) return null;
                unique = candidate;
            }
        }
        return unique;
    }
}
