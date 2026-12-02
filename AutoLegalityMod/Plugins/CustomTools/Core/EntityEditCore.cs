using System;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

internal static class EntityEditCore
{
    internal static bool HasSameIVs(PKM a, PKM b) =>
        a.IV_HP == b.IV_HP && a.IV_ATK == b.IV_ATK && a.IV_DEF == b.IV_DEF &&
        a.IV_SPA == b.IV_SPA && a.IV_SPD == b.IV_SPD && a.IV_SPE == b.IV_SPE;

    internal static PKM? GetRecommendedMoveCandidate(PKM source)
    {
        Span<ushort> moves = stackalloc ushort[4];
        moves.Clear();
        var candidate = source.Clone();
        candidate.GetMoveSet(moves);
        bool hasMove = false;
        foreach (var move in moves)
            hasMove |= move != 0;
        if (!hasMove || moves.SequenceEqual(source.Moves))
            return null;
        candidate.SetMoves(moves);
        candidate.RefreshChecksum();
        return new LegalityAnalysis(candidate).Valid ? candidate : null;
    }

    internal static PKM? GetRelearnMoveCandidate(PKM source)
    {
        if (source.Format < 6)
            return null;
        var analysis = new LegalityAnalysis(source);
        if (!analysis.Parsed || analysis.EncounterMatch is EncounterInvalid)
            return null;
        Span<ushort> suggested = stackalloc ushort[4];
        Span<ushort> existing = stackalloc ushort[4];
        suggested.Clear();
        analysis.GetSuggestedRelearnMoves(suggested, analysis.EncounterMatch);
        source.GetRelearnMoves(existing);
        if (suggested.SequenceEqual(existing))
            return null;
        var candidate = source.Clone();
        candidate.SetRelearnMoves(suggested);
        candidate.RefreshChecksum();
        return FinalLegalityValidator.IsAccepted(candidate) ? candidate : null;
    }

    internal static PKM? GetMinimumLevelCandidate(PKM source)
    {
        var candidate = source.Clone();
        var isLegal = new LegalityAnalysis(candidate).Valid;
        if (!EncounterSuggestion.IterateMinimumCurrentLevel(candidate, isLegal) ||
            !new LegalityAnalysis(candidate).Valid ||
            candidate.CurrentLevel == source.CurrentLevel)
            return null;
        candidate.RefreshChecksum();
        return candidate;
    }
}
