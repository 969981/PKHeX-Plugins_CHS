using System;
using PKHeX.Core;

namespace AutoModPlugins;

internal enum BatchMutationPolicy { Unrestricted, MetDatesOnly, TrackerOnly }

internal static class BatchMutationGuard
{
    // Reconstruct an expected PKM using only the explicitly allowed setters.
    // Compare complete decrypted PKM bytes, including fields not in the UI diff.
    internal static bool Allows(PKM original, PKM candidate, BatchMutationPolicy policy)
    {
        if (policy == BatchMutationPolicy.Unrestricted)
            return true;
        if (original.GetType() != candidate.GetType())
            return false;
        var expected = original.Clone();
        switch (policy)
        {
            case BatchMutationPolicy.MetDatesOnly:
                if (original.Format < 4)
                    return false;
                expected.MetDate = candidate.MetDate;
                if (expected.EggMetDate != candidate.EggMetDate)
                {
                    // Only the existing chronological correction is permitted.
                    if (original.EggLocation == 0 || original.EggMetDate is not { } egg ||
                        candidate.MetDate is not { } met || egg <= met || candidate.EggMetDate != met)
                        return false;
                    expected.EggMetDate = met;
                }
                break;
            case BatchMutationPolicy.TrackerOnly:
                if (expected is not IHomeTrack tracker || candidate is not IHomeTrack target || target.Tracker != 0)
                    return false;
                tracker.Tracker = 0;
                break;
            default:
                return false;
        }
        expected.RefreshChecksum();
        return expected.Data.SequenceEqual(candidate.Data);
    }
}
