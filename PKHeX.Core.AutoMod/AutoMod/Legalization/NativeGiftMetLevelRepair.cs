using System.Diagnostics;
using System.Linq;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// Lost-match recovery for a missing native gift met level. Never changes the
/// encounter RNG identity and never guesses between multiple compatible values.
/// </summary>
internal static class NativeGiftMetLevelRepair
{
    internal static PKM? TryRepair(PKM source, LegalityAnalysis analysis)
    {
        if (analysis.Valid || source.Format < 6 || source.Species == 0 ||
            source.MetLevel != 0 || source.IsEgg || source.WasEgg || !source.FatefulEncounter ||
            source is IHomeTrack { HasTracker: true } ||
            !source.Version.IsValidSavedVersion() || source.Context != source.Version.Context ||
            !source.HasOriginalMetLocation)
            return null;

        PKM? unique = null;
        bool uniqueGift = false;
        var timer = Stopwatch.StartNew();
        // Legal met levels are bounded by 100. Include every nonzero level;
        // do not trust a partial search even after finding a legal candidate.
        for (int level = 1; level <= 100; level++)
        {
            APILegality.CheckSearchBudget();
            if (timer.ElapsedMilliseconds >= 3000)
                return null;
            var copy = RepairEntityClone.CopyDecoded(source);
            copy.MetLevel = (byte)level;
            if (copy.MetLevel != level) continue;
            copy.RefreshChecksum();
            var after = new LegalityAnalysis(copy);
            if (!after.Valid) continue;
            if (unique is not null) return null;
            unique = copy;
            var delta = RepairChangeReport.Compare(source, copy);
            uniqueGift = after.EncounterOriginal is MysteryGift gift &&
                gift.Context == source.Context && gift.Version.Contains(source.Version) &&
                delta.Fields.All(z => z.Field is "MetLevel" or "ChecksumValid");
        }
        // Compatibility within the current Core is not historical provenance.
        return uniqueGift ? unique : null;
    }
}
