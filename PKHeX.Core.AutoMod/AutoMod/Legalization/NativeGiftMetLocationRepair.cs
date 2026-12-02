using System.Diagnostics;
using System.Linq;

namespace PKHeX.Core.AutoMod;

/// <summary>Native gift missing-location recovery using loaded gift templates and Core location data.</summary>
internal static class NativeGiftMetLocationRepair
{
    internal static PKM? TryRepair(PKM source, LegalityAnalysis analysis)
    {
        if (analysis.Valid || source.Format < 6 || source.Species == 0 ||
            source.MetLocation != ushort.MaxValue || source.IsEgg || source.WasEgg ||
            !source.FatefulEncounter || source is IHomeTrack { HasTracker: true } ||
            !source.Version.IsValidSavedVersion() || source.Context != source.Version.Context ||
            !source.HasOriginalMetLocation)
            return null;

        var timer = Stopwatch.StartNew();
        // Include every loaded same-context gift location (including external MGDB)
        // rather than filtering on damaged metadata or guessing a specific gift.
        var locations = EncounterEvent.GetAllEvents(false)
            .Where(z => z.Context == source.Context)
            .Select(z => (int)z.Location)
            .Concat(GameInfo.GetLocationList(source.Version, source.Context, egg: false).Select(z => z.Value))
            .Where(z => z >= 0 && z < ushort.MaxValue)
            .Distinct().ToArray();
        PKM? unique = null;
        bool uniqueGift = false;
        foreach (int location in locations)
        {
            APILegality.CheckSearchBudget();
            if (timer.ElapsedMilliseconds >= 3000)
                return null;
            var copy = RepairEntityClone.CopyDecoded(source);
            copy.MetLocation = (ushort)location;
            if (copy.MetLocation != location) continue;
            copy.RefreshChecksum();
            var after = new LegalityAnalysis(copy);
            if (!after.Valid) continue;
            if (unique is not null) return null;
            unique = copy;
            var delta = RepairChangeReport.Compare(source, copy);
            // Require the actual matched template to specify the recovered value.
            // A UI-list-only match or an evolved/transfer gift is not sufficient.
            uniqueGift = after.EncounterOriginal is MysteryGift gift &&
                gift.Context == source.Context && gift.Species == source.Species &&
                gift.Form == source.Form && gift.Version.Contains(source.Version) &&
                gift.Location == location &&
                delta.Fields.All(z => z.Field is "MetLocation" or "ChecksumValid");
        }
        return uniqueGift ? unique : null;
    }
}
