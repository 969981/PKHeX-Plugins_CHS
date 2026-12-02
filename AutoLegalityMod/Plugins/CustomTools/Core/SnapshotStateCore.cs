using System;
using System.Collections.Generic;
using PKHeX.Core;

namespace AutoModPlugins;

// Exact comparison of the state covered by the transaction adapters.
// Never finalize or serialize the active save when checking a conflict.
internal static class SnapshotStateCore
{
    private static IReadOnlyList<SCBlock>? Blocks(SaveFile save) => save switch
    {
        SAV8SWSH s => s.AllBlocks,
        SAV8LA s => s.AllBlocks,
        SAV9SV s => s.AllBlocks,
        SAV9ZA s => s.AllBlocks,
        _ => null
    };

    internal static bool Matches(SaveFile a, SaveFile b)
    {
        if (a.GetType() != b.GetType() || a.Version != b.Version ||
            a.Language != b.Language || a.BoxCount != b.BoxCount ||
            a.BoxSlotCount != b.BoxSlotCount)
            return false;
        var x = Blocks(a);
        var y = Blocks(b);
        if (x is not null && y is not null)
        {
            // Blank SCBlock saves can be cloned into exportable instances.
            if (x.Count != y.Count || !PKHeXCompatibilityCore.LiveTeamIndexesMatch(a, b))
                return false;
            for (int i = 0; i < x.Count; i++)
            {
                var p = x[i];
                var q = y[i];
                if (p.Key != q.Key || p.Type != q.Type || p.SubType != q.SubType ||
                    !p.Data.SequenceEqual(q.Data))
                    return false;
            }
            return true;
        }
        if (a.State.Exportable != b.State.Exportable || !a.Data.SequenceEqual(b.Data))
            return false;
        if (GameBoySnapshotCore.Supports(a))
            return GameBoySnapshotCore.Matches(a, b);
        if (a is SAV3 gba && b is SAV3 other)
            return gba.Japanese == other.Japanese && gba.Small.SequenceEqual(other.Small) &&
                gba.Large.SequenceEqual(other.Large) && gba.Storage.SequenceEqual(other.Storage);
        if (a is SAV4 ds && b is SAV4 otherDS)
        {
            if (!ds.State.Exportable || !ds.General.SequenceEqual(otherDS.General))
                return false;
            for (int i = 0; i < a.BoxCount * a.BoxSlotCount; i++)
                if (!a.GetBoxSlotAtIndex(i).Data.SequenceEqual(b.GetBoxSlotAtIndex(i).Data))
                    return false;
            return true;
        }
        if (a is SAV5 g5 && b is SAV5 other5)
            return Gen5SnapshotCore.ReadState(g5) == Gen5SnapshotCore.ReadState(other5);
        if (ThreeDSSnapshotCore.Supports(a))
            return ThreeDSSnapshotCore.TeamSlotsMatch(a, b);
        if (SwitchContiguousSnapshotCore.Supports(a))
            return SwitchContiguousSnapshotCore.PointersMatch(a, b);
        return false;
    }

    // Budgeted payload estimate, not a measurement of managed heap usage.
    internal static long EstimateBytes(SaveFile save)
    {
        long total = save.Data.Length + 4096L;
        var blocks = Blocks(save);
        if (blocks is not null)
            foreach (var block in blocks)
                total += block.Data.Length + 128L;
        if (save is SAV3 gba)
            total += gba.Small.Length + gba.Large.Length + gba.Storage.Length;
        if (GameBoySnapshotCore.Supports(save))
            total += GameBoySnapshotCore.GetReserved(save).Length;
        return total;
    }
}
