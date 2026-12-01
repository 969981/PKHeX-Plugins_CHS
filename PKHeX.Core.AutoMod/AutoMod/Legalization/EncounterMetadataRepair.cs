using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using static PKHeX.Core.LegalityCheckResultCode;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// Conservative native encounter metadata repair. Do not modify transfer, egg,
/// gift/event or tracker provenance. Only location and met level may change.
/// </summary>
internal static class EncounterMetadataRepair
{
    internal static bool CanRepair(PKM pk, LegalityAnalysis analysis) =>
        pk.Species != 0 && pk.Format >= 3 && !pk.IsEgg && !pk.WasEgg &&
        !pk.FatefulEncounter && pk.Version.IsValidSavedVersion() &&
        pk.Context == pk.Version.Context && pk.HasOriginalMetLocation &&
        (analysis.EncounterMatch is EncounterInvalid ||
         analysis.Results.Any(z => z.Result is LevelMetBelow or LevelMetGiftFail or LevelMetSane));

    internal static PKM? TryRepair(SaveFile sav, PKM source, LegalityAnalysis analysis)
    {
        if (!CanRepair(source, analysis)) return null;
        // Separate small bounded local search; no encounter RNG generation.
        var timer = Stopwatch.StartNew();
        var candidate = source.Clone();
        var seen = new HashSet<(ushort Location, byte Level)>();
        bool Available() => seen.Count < 256 && timer.ElapsedMilliseconds < 1500;
        PKM? Try(ushort location, int level)
        {
            if (!Available() || level < 0 || level > source.CurrentLevel ||
                (location == source.MetLocation && level == source.MetLevel)) return null;
            if (!seen.Add((location, (byte)level))) return null;
            candidate.MetLocation = location;
            candidate.MetLevel = (byte)level;
            if (candidate.MetLocation != location || candidate.MetLevel != level) return null;
            candidate.RefreshChecksum();
            return FinalLegalityValidator.IsAccepted(candidate) ? candidate : null;
        }

        PKM? TryRange(ushort location, int min, int max)
        {
            if (min > max) return null;
            if (source.MetLevel >= min && source.MetLevel <= max &&
                Try(location, source.MetLevel) is { } originalLevel) return originalLevel;
            // Favor keeping the original location before replacing it.
            for (int level = Math.Max(1, min); level <= Math.Min(source.CurrentLevel, max) && Available(); level++)
                if (Try(source.MetLocation, level) is { } originalLocation) return originalLocation;
            for (int level = Math.Max(1, min); level <= Math.Min(source.CurrentLevel, max) && Available(); level++)
                if (Try(location, level) is { } changed) return changed;
            return null;
        }

        if (analysis.EncounterOriginal is { } matched && matched is not EncounterInvalid && !matched.IsEgg)
        {
            var result = TryRange(matched.Location, matched.LevelMin, matched.LevelMax);
            if (result != null) return result;
        }

        var suggestion = EncounterSuggestion.GetSuggestedMetInfo(source);
        if (suggestion != null)
        {
            var result = TryRange(suggestion.Location, suggestion.LevelMin, suggestion.LevelMax);
            if (result != null) return result;
        }

        // The single suggested encounter is not necessarily consistent with the
        // original PID/IVs. Check other native encounter locations/level ranges,
        // without generating a new PID or writing any original trainer fields.
        if (!Available() || sav.Context != source.Context) return null;
        var template = source.Clone();
        var encounters = EncounterMovesetGenerator.GenerateEncounters(template, sav,
            ReadOnlyMemory<ushort>.Empty, source.Version);
        foreach (var enc in encounters.Take(128))
        {
            if (!Available()) break;
            if (enc.IsEgg || !enc.Version.Contains(source.Version)) continue;
            var result = TryRange(enc.Location, enc.LevelMin, enc.LevelMax);
            if (result != null) return result;
        }
        return null;
    }
}
