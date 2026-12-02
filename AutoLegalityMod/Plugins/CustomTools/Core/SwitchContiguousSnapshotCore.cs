using System;
using System.Reflection;
using PKHeX.Core;

namespace AutoModPlugins;

// LGPE and BDSP use contiguous raw buffers but maintain live storage
// pointers separately. Earlier BDSP layouts can contain detached fallback
// blocks (GetSafe), so only the complete v1.3-sized layout is supported.
internal static class SwitchContiguousSnapshotCore
{
    internal static bool Supports(SaveFile save)
        => save is SAV7b || save is SAV8BS && save.Data.Length == SaveUtil.SIZE_G8BDSP_3;

    private static int[] GetLGPEPointers(SAV7b save)
    {
        var field = typeof(PokeListHeader).GetField("PokeListInfo", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
        if (field?.FieldType != typeof(int[]) || field.GetValue(save.Storage) is not int[] { Length: 7 } slots)
            throw new NotSupportedException("Unsupported LGPE storage-pointer layout.");
        return slots;
    }

    private static void CopyPointers(SaveFile source, SaveFile target)
    {
        if (source is SAV7b from && target is SAV7b to)
        {
            var src = GetLGPEPointers(from);
            var dst = GetLGPEPointers(to);
            to.Storage.PartyCount = from.Storage.PartyCount;
            src.AsSpan().CopyTo(dst);
        }
        else if (source is SAV8BS a && target is SAV8BS b)
        {
            a.BoxLayout.TeamSlots.AsSpan().CopyTo(b.BoxLayout.TeamSlots);
        }
    }

    internal static bool PointersMatch(SaveFile a, SaveFile b)
    {
        if (a is SAV7b x && b is SAV7b y)
            return x.Storage.PartyCount == y.Storage.PartyCount &&
                GetLGPEPointers(x).AsSpan().SequenceEqual(GetLGPEPointers(y));
        if (a is SAV8BS m && b is SAV8BS n)
            return m.BoxLayout.TeamSlots.AsSpan().SequenceEqual(n.BoxLayout.TeamSlots) &&
                m.BoxLayout.LockedTeam == n.BoxLayout.LockedTeam;
        return false;
    }

    internal static SaveFile Create(SaveFile active)
    {
        if (!Supports(active))
            throw new NotSupportedException("Unsupported Switch contiguous layout.");
        var raw = active.Data.ToArray();
        SaveFile copy = active switch
        {
            SAV7b => active.State.Exportable ? new SAV7b(raw) : new SAV7b(),
            SAV8BS => new SAV8BS(raw, active.State.Exportable),
            _ => throw new NotSupportedException()
        };
        active.Data.CopyTo(copy.Data);
        CopyPointers(active, copy);
        active.Metadata.ShareExtraInfo(copy.Metadata);
        copy.State.Edited = active.State.Edited;
        if (copy.State.Exportable != active.State.Exportable ||
            !copy.Data.SequenceEqual(active.Data) || !PointersMatch(active, copy))
            throw new InvalidOperationException("Switch snapshot state mismatch.");
        return copy;
    }

    internal static bool Restore(SaveFile active, SaveFile original)
    {
        if (!Supports(active) || active.GetType() != original.GetType() ||
            active.Data.Length != original.Data.Length ||
            active.State.Exportable != original.State.Exportable)
            return false;
        // Check the reflection-dependent pointer layout before mutation.
        if (active is SAV7b a && original is SAV7b b)
        {
            _ = GetLGPEPointers(a);
            _ = GetLGPEPointers(b);
        }
        original.Data.CopyTo(active.Data);
        CopyPointers(original, active);
        return active.Data.SequenceEqual(original.Data) && PointersMatch(active, original);
    }
}
