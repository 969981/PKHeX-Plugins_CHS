using System;

namespace PKHeX.Core.AutoMod;

/// <summary>Compact existing native ZA move slots without selecting or inventing a move.</summary>
internal static class NativeZaMoveGapRepair
{
    internal static PKM? TryRepair(PKM source, LegalityAnalysis analysis)
    {
        if (source is not PA9 || source.IsEgg || source.FatefulEncounter ||
            source is IHomeTrack { HasTracker: true } || source.Version != GameVersion.ZA ||
            !analysis.Parsed || analysis.Valid)
            return null;

        var original = analysis.EncounterOriginal;
        if (original is EncounterInvalid or MysteryGift || original.Context != source.Context)
            return null;

        Span<ushort> moves = stackalloc ushort[4];
        source.GetMoves(moves);
        bool emptySeen = false, hasGap = false;
        foreach (var move in moves)
        {
            APILegality.CheckSearchBudget();
            if (move == 0) emptySeen = true;
            else if (emptySeen) hasGap = true;
        }
        if (!hasGap) return null;

        var candidate = RepairEntityClone.CopyDecoded(source);
        // Core FixMoves preserves the relative order of existing moves and
        // their PP/PP Ups; clears the empty tail. Native ZA PP is healed.
        candidate.FixMoves();
        candidate.Move1_PPUps = candidate.Move2_PPUps = candidate.Move3_PPUps = candidate.Move4_PPUps = 0;
        candidate.HealPP();
        candidate.RefreshChecksum();
        var after = new LegalityAnalysis(candidate);
        return after.Valid && Equals(original, after.EncounterOriginal) ? candidate : null;
    }
}
