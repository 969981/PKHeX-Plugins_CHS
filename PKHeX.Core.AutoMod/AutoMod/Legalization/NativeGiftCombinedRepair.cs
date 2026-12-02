using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace PKHeX.Core.AutoMod;

/// <summary>Bounded lost-match recovery for simultaneous missing native gift fields.</summary>
internal static class NativeGiftCombinedRepair
{
    // Conservative domain: loaded same-context native event templates only.
    // A compatible candidate is not evidence of historical provenance.
    internal static PKM? TryRepair(PKM source, LegalityAnalysis analysis, out bool review)
    {
        review = false;
        if (analysis.Valid || source.Format < 6 || source.Species == 0 ||
            source.IsEgg || source.WasEgg || !source.FatefulEncounter ||
            source is IHomeTrack { HasTracker: true } ||
            !source.Version.IsValidSavedVersion() || source.Version.Context != source.Context ||
            !source.HasOriginalMetLocation)
            return null;
        bool ball = source.Ball == 0;
        bool ability = source.Ability == 0;
        bool location = source.MetLocation == ushort.MaxValue;
        bool level = source.MetLevel == 0;
        if ((ball ? 1 : 0) + (ability ? 1 : 0) + (location ? 1 : 0) + (level ? 1 : 0) < 2)
            return null;
        int slot = source.AbilityNumber switch { 1 => 0, 2 => 1, 4 => 2, _ => -1 };
        if (ability && slot < 0) { review = true; return null; }

        var timer = Stopwatch.StartNew();
        var visited = new HashSet<(int Ball, int Location, int Level)>();
        PKM? unique = null;
        bool fixedMatch = false;
        foreach (var gift in EncounterEvent.GetAllEvents(false))
        {
            APILegality.CheckSearchBudget();
            if (timer.ElapsedMilliseconds >= 3000) { review = true; return null; }
            if (gift.IsEgg || gift.Context != source.Context || gift.Species != source.Species ||
                gift.Form != source.Form || !gift.Version.Contains(source.Version))
                continue;
            if (gift is not (WC6 or WC7 or WB7 or WC8 or WC9))
            { review = true; return null; }

            int met = gift is IMetLevel m ? m.MetLevel : gift.Level;
            int loc = location ? gift.Location : source.MetLocation;
            if (loc == ushort.MaxValue) { review = true; return null; }
            int firstBall = ball ? (gift.Ball == 0 ? 1 : gift.Ball) : source.Ball;
            int lastBall = ball && gift.Ball == 0 ? Math.Min((int)source.MaxBallID, byte.MaxValue) : firstBall;
            int firstLevel = level ? (met == 0 ? 1 : met) : source.MetLevel;
            int lastLevel = level && met == 0 ? 100 : firstLevel;
            if (firstBall <= 0 || lastBall > source.MaxBallID || firstLevel <= 0 || lastLevel > 100)
            { review = true; return null; }

            for (int b = firstBall; b <= lastBall; b++)
            for (int l = firstLevel; l <= lastLevel; l++)
            {
                APILegality.CheckSearchBudget();
                if (timer.ElapsedMilliseconds >= 3000 || visited.Count >= 2048)
                { review = true; return null; }
                if (!visited.Add((b, loc, l))) continue;
                var copy = RepairEntityClone.CopyDecoded(source);
                if (ball) copy.Ball = (byte)b;
                if (location) copy.MetLocation = (ushort)loc;
                if (level) copy.MetLevel = (byte)l;
                if (ability) copy.RefreshAbility(slot);
                if (copy.Ball != b || copy.MetLocation != loc || copy.MetLevel != l ||
                    (ability && (copy.Ability == 0 || copy.AbilityNumber != source.AbilityNumber)))
                    continue;
                copy.RefreshChecksum();
                var after = new LegalityAnalysis(copy);
                if (!after.Valid) continue;

                // Any second distinct legal tuple defeats automatic selection,
                // even if the selected encounter is not a supported gift.
                if (unique is not null) { review = true; return null; }
                unique = copy;
                var delta = RepairChangeReport.Compare(source, copy);
                fixedMatch = after.EncounterOriginal is MysteryGift matched &&
                    matched is WC6 or WC7 or WB7 or WC8 or WC9 &&
                    matched.Context == source.Context && matched.Species == source.Species &&
                    matched.Form == source.Form && matched.Version.Contains(source.Version) &&
                    (!ball || matched.Ball == b) && (!location || matched.Location == loc) &&
                    (!level || (matched is IMetLevel ml ? ml.MetLevel : matched.Level) == l) &&
                    delta.Fields.All(z => z.Field == "ChecksumValid" ||
                        (ball && z.Field == "Ball") || (location && z.Field == "MetLocation") ||
                        (level && z.Field == "MetLevel") || (ability && z.Field == "Ability"));
            }
        }
        APILegality.CheckSearchBudget();
        if (timer.ElapsedMilliseconds >= 3000) { review = true; return null; }
        if (!fixedMatch) { review = true; return null; }
        return unique;
    }
}
