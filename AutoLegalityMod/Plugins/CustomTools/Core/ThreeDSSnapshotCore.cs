using System;
using PKHeX.Core;

namespace AutoModPlugins;

// Gen6 and mainline Gen7 use contiguous BEEF-format backing buffers.
// Gen7 battle-team slot pointers additionally live in BoxLayout's array.
// Do not use Write() to compare these saves: it updates checksums/team
// indexes and Gen7 signs a detached copy.
internal static class ThreeDSSnapshotCore
{
    internal static bool Supports(SaveFile save)
        => save is SAV6XY or SAV6AO or SAV7SM or SAV7USUM;

    internal static SaveFile Create(SaveFile active)
    {
        var raw = active.Data.ToArray();
        SaveFile copy = active switch
        {
            SAV6XY => active.State.Exportable ? new SAV6XY(raw) : new SAV6XY(),
            SAV6AO => active.State.Exportable ? new SAV6AO(raw) : new SAV6AO(),
            SAV7SM => active.State.Exportable ? new SAV7SM(raw) : new SAV7SM(),
            SAV7USUM => active.State.Exportable ? new SAV7USUM(raw) : new SAV7USUM(),
            _ => throw new NotSupportedException("Unsupported 3DS save format.")
        };
        // Constructors may clear signature bytes, or initialize blank boxes.
        // Recopy from the original, not from the constructor-owned raw array.
        active.Data.CopyTo(copy.Data);
        CopyTeamSlots(active, copy);
        active.Metadata.ShareExtraInfo(copy.Metadata);
        copy.State.Edited = active.State.Edited;
        if (copy.State.Exportable != active.State.Exportable ||
            !copy.Data.SequenceEqual(active.Data) || !TeamSlotsMatch(active, copy))
            throw new InvalidOperationException("3DS snapshot state mismatch.");
        return copy;
    }

    internal static bool Restore(SaveFile active, SaveFile original)
    {
        if (!Supports(active) || active.GetType() != original.GetType() ||
            active.Data.Length != original.Data.Length ||
            active.State.Exportable != original.State.Exportable)
            return false;
        original.Data.CopyTo(active.Data);
        CopyTeamSlots(original, active);
        return active.Data.SequenceEqual(original.Data) && TeamSlotsMatch(active, original);
    }

    private static void CopyTeamSlots(SaveFile source, SaveFile target)
    {
        if (source is SAV7 from && target is SAV7 to)
            from.BoxLayout.TeamSlots.AsSpan().CopyTo(to.BoxLayout.TeamSlots);
        // Team lock bytes already belong to the contiguous raw buffer.
    }

    internal static bool TeamSlotsMatch(SaveFile left, SaveFile right)
    {
        if (left is not SAV7 a || right is not SAV7 b)
            return left is not SAV7 && right is not SAV7;
        if (!a.BoxLayout.TeamSlots.AsSpan().SequenceEqual(b.BoxLayout.TeamSlots))
            return false;
        for (int team = 0; team < 6; team++)
            if (a.BoxLayout.GetIsTeamLocked(team) != b.BoxLayout.GetIsTeamLocked(team))
                return false;
        return true;
    }
}
