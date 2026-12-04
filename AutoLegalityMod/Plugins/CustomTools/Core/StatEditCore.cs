using System;
using System.Collections.Generic;
using System.Linq;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

// Existing legality-checked stat and offline build algorithms.
internal static class StatEditCore
{
    internal static bool IsSmogonFormatSupported(string format) =>
        format is "OU" or "UU" or "RU" or "NU" or "PU" or "Ubers" or "VGC" or "Doubles OU" or "LC";

    internal static PKM? GetOfflineSmogonCandidate(PKM source, string? preference, bool includeMoves)
        => BindOfflineSmogon(preference, includeMoves)(source, null!);

    internal static Func<PKM, SaveFile, PKM?> BindOfflineSmogon(string? preference, bool includeMoves)
    {
        // Cache lifetime is exactly one prepared operation; no global mutable cache.
        var profiles = new Dictionary<(Type Format, ushort Species, byte Form), ShowdownSet[]>();
        return (source, _) =>
        {
            if (!SupportsTraditionalEVs(source) || source.IsEgg)
                return null;
            var key = (source.GetType(), source.Species, source.Form);
            if (!profiles.TryGetValue(key, out var sets))
            {
                var info = new SmogonSetGenerator(source, cacheOnly: true);
                sets = info.SelectSets(preference).ToArray();
                profiles.Add(key, sets);
            }
            return GetCachedSmogonBuildCandidate(source, sets, includeMoves);
        };
    }

    internal static PKM? GetCachedSmogonBuildCandidate(PKM source, IEnumerable<ShowdownSet> sets, bool includeMoves)
    {
        if (!SupportsTraditionalEVs(source) || source.IsEgg)
            return null;
        var original = new LegalityAnalysis(source);
        if (!original.Valid)
            return null;
        foreach (var set in sets)
        {
            if (set.Species != source.Species || set.Form != source.Form || set.InvalidLines.Count != 0 ||
                (set.Ability >= 0 && set.Ability != source.Ability))
                continue;
            var candidate = TryBuild(set.EVs, set.Nature, includeMoves ? set.Moves : null, out bool accepted);
            if (accepted)
                return candidate;
        }
        // Offline fallback intentionally does not use the legacy smart-stat
        // routine, which can also adjust IVs. This mode promises to keep IVs.
        var profile = LivingDexRecommendedBuild.GetProfile(source);
        Span<int> evs = stackalloc int[6];
        profile.CopyEVs(evs);
        return TryBuild(evs, source.Format < 5 ? source.Nature : profile.Nature, null, out _);

        PKM? TryBuild(ReadOnlySpan<int> requestedEVs, Nature nature, ushort[]? moves, out bool accepted)
        {
            accepted = false;
            if (requestedEVs.Length != 6 || (uint)nature >= 25)
                return null;
            int total = 0;
            foreach (int ev in requestedEVs)
            {
                if ((uint)ev > (source.Format < 6 ? 255u : 252u))
                    return null;
                total += ev;
            }
            if (total > 510)
                return null;
            var candidate = source.Clone();
            candidate.SetEVs(requestedEVs);
            if (candidate.Format >= 8)
                candidate.StatAlignment = nature;
            else if (candidate.Format >= 5)
                candidate.Nature = nature;
            else if (candidate.Nature != nature)
                return null;
            if (moves is not null)
            {
                if (moves.Length != 4 || moves[0] == 0)
                    return null;
                candidate.SetMoves(moves, false);
            }
            candidate.ResetPartyStats();
            candidate.RefreshChecksum();
            if (candidate.PID != source.PID || candidate.EncryptionConstant != source.EncryptionConstant ||
                candidate.ID32 != source.ID32 || candidate.IsShiny != source.IsShiny ||
                candidate.Form != source.Form || candidate.Gender != source.Gender ||
                candidate.Ability != source.Ability || candidate.HeldItem != source.HeldItem ||
                candidate.CurrentLevel != source.CurrentLevel || candidate.MetLevel != source.MetLevel ||
                !EntityEditCore.HasSameIVs(source, candidate))
                return null;
            var final = new LegalityAnalysis(candidate);
            accepted = final.Valid && Equals(final.EncounterOriginal, original.EncounterOriginal);
            return accepted && !candidate.Data.SequenceEqual(source.Data) ? candidate : null;
        }
    }

    // Traditional EV formats only. GB stat experience, Let's Go AVs and
    // Legends effort-level formats have different rules.
    internal static bool SupportsTraditionalEVs(PKM pk) =>
        pk is PK3 or PK4 or PK5 or PK6 or PK7 or PK8 or PB8 or PK9;

    internal static PKM? GetSmartStatCandidate(PKM source, bool recommendIVs = false)
    {
        if (!SupportsTraditionalEVs(source) || source.IsEgg)
            return null;
        var original = new LegalityAnalysis(source);
        if (!original.Valid)
            return null;

        var candidate = source.Clone();
        Span<int> evs = stackalloc int[6];
        var profile = LivingDexRecommendedBuild.GetProfile(source);
        profile.CopyEVs(evs);
        var nature = profile.Nature;
        bool trickRoom = nature is Nature.Brave or Nature.Quiet;
        candidate.SetEVs(evs);
        candidate.RefreshChecksum();
        if (!new LegalityAnalysis(candidate).Valid)
            return null;

        if (trickRoom && candidate.IV_SPE != 0)
        {
            int originalSpeed = candidate.IV_SPE;
            candidate.IV_SPE = 0;
            candidate.RefreshChecksum();
            if (!new LegalityAnalysis(candidate).Valid)
                candidate.IV_SPE = originalSpeed;
        }
        // Never alter an original modern nature just to change stat bonuses.
        // Gen3/4 PID-derived nature must not be rewritten.
        if (candidate.Format >= 8)
        {
            var previous = candidate.StatAlignment;
            candidate.StatAlignment = nature;
            candidate.RefreshChecksum();
            if (!new LegalityAnalysis(candidate).Valid)
                candidate.StatAlignment = previous;
        }
        else if (candidate.Format >= 5)
        {
            var previous = candidate.Nature;
            candidate.Nature = nature;
            candidate.RefreshChecksum();
            if (!new LegalityAnalysis(candidate).Valid)
                candidate.Nature = previous;
        }
        candidate.RefreshChecksum();
        if (recommendIVs && source.Generation == source.Format && !source.FatefulEncounter &&
            original.EncounterOriginal is not IFixedTrainer { IsFixedTrainer: true })
        {
            var ivCandidate = candidate.Clone();
            Span<int> ivs = stackalloc int[6];
            profile.CopyIVs(ivs);
            ivCandidate.SetIVs(ivs);
            ivCandidate.RefreshChecksum();
            var ivAnalysis = new LegalityAnalysis(ivCandidate);
            if (ivAnalysis.Valid && Equals(ivAnalysis.EncounterOriginal, original.EncounterOriginal) &&
                ivCandidate.PID == source.PID && ivCandidate.EncryptionConstant == source.EncryptionConstant &&
                ivCandidate.IsShiny == source.IsShiny && ivCandidate.ID32 == source.ID32 &&
                ivCandidate.IV_HP == ivs[0] && ivCandidate.IV_ATK == ivs[1] &&
                ivCandidate.IV_DEF == ivs[2] && ivCandidate.IV_SPE == ivs[3] &&
                ivCandidate.IV_SPA == ivs[4] && ivCandidate.IV_SPD == ivs[5])
                candidate = ivCandidate;
        }
        if (candidate.Data.SequenceEqual(source.Data))
            return null;
        candidate.ResetPartyStats();
        candidate.RefreshChecksum();
        var final = new LegalityAnalysis(candidate);
        return final.Valid && Equals(final.EncounterOriginal, original.EncounterOriginal) &&
            candidate.PID == source.PID && candidate.EncryptionConstant == source.EncryptionConstant &&
            candidate.ID32 == source.ID32 && candidate.IsShiny == source.IsShiny &&
            candidate.Form == source.Form && candidate.Gender == source.Gender &&
            candidate.Ability == source.Ability ? candidate : null;
    }

}
