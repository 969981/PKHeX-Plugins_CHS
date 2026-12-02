using System;
using PKHeX.Core;

namespace AutoModPlugins;

// Centralize pinned-Core format and version semantics; legacy callers use wrappers.
internal static class PKHeXCompatibilityCore
{
    internal static bool IsSameVersionPair(GameVersion v1, GameVersion v2)
    {
        if (v1 is not (GameVersion.Any or GameVersion.Invalid) && v1 == v2) return true;
        if ((v1 is GameVersion.RD or GameVersion.GN or GameVersion.BU or GameVersion.RB) && (v2 is GameVersion.RD or GameVersion.GN or GameVersion.BU or GameVersion.RB)) return true;
        if ((v1 is GameVersion.GD or GameVersion.SI or GameVersion.GS) && (v2 is GameVersion.GD or GameVersion.SI or GameVersion.GS)) return true;
        if ((v1 is GameVersion.D or GameVersion.P or GameVersion.DP) && (v2 is GameVersion.D or GameVersion.P or GameVersion.DP)) return true;
        if ((v1 is GameVersion.HG or GameVersion.SS or GameVersion.HGSS) && (v2 is GameVersion.HG or GameVersion.SS or GameVersion.HGSS)) return true;
        if ((v1 is GameVersion.B or GameVersion.W or GameVersion.BW) && (v2 is GameVersion.B or GameVersion.W or GameVersion.BW)) return true;
        if ((v1 is GameVersion.B2 or GameVersion.W2 or GameVersion.B2W2) && (v2 is GameVersion.B2 or GameVersion.W2 or GameVersion.B2W2)) return true;
        if ((v1 is GameVersion.X or GameVersion.Y or GameVersion.XY) && (v2 is GameVersion.X or GameVersion.Y or GameVersion.XY)) return true;
        if ((v1 is GameVersion.OR or GameVersion.AS or GameVersion.ORAS) && (v2 is GameVersion.OR or GameVersion.AS or GameVersion.ORAS)) return true;
        if ((v1 is GameVersion.SN or GameVersion.MN or GameVersion.SM) && (v2 is GameVersion.SN or GameVersion.MN or GameVersion.SM)) return true;
        if ((v1 is GameVersion.US or GameVersion.UM or GameVersion.USUM) && (v2 is GameVersion.US or GameVersion.UM or GameVersion.USUM)) return true;
        if ((v1 is GameVersion.R or GameVersion.S or GameVersion.RS) && (v2 is GameVersion.R or GameVersion.S or GameVersion.RS)) return true;
        if ((v1 is GameVersion.FR or GameVersion.LG or GameVersion.FRLG) && (v2 is GameVersion.FR or GameVersion.LG or GameVersion.FRLG)) return true;
        if (v1 == GameVersion.E && v2 == GameVersion.E) return true;
        if ((v1 is GameVersion.SW or GameVersion.SH) && (v2 is GameVersion.SW or GameVersion.SH)) return true;
        if ((v1 is GameVersion.BD or GameVersion.SP) && (v2 is GameVersion.BD or GameVersion.SP)) return true;
        if (v1 == GameVersion.PLA && v2 == GameVersion.PLA) return true;
        if ((v1 is GameVersion.GP or GameVersion.GE) && (v2 is GameVersion.GP or GameVersion.GE)) return true;
        if ((v1 is GameVersion.SL or GameVersion.VL) && (v2 is GameVersion.SL or GameVersion.VL)) return true;
        if (v1 == GameVersion.ZA && v2 == GameVersion.ZA) return true;

        return false;
    }

    /// <summary>
    /// Returns true if the save is a pre-Switch generation (Gen 1–7 except LGPE).
    /// 判断存档是否为Switch前世代（Gen 1-7，LGPE除外）。
    /// </summary>
    internal static bool IsPreSwitchGeneration(SaveFile sav)
    {
        return sav.Generation < 7 || (sav.Generation == 7 && sav.Version is not (GameVersion.GP or GameVersion.GE));
    }

    /// <summary>
    /// Gets the PKM file extension for a save's generation.
    /// 获取存档对应世代的宝可梦文件扩展名。
    /// </summary>
    internal static string GetFileExtensionForGeneration(SaveFile sav)
    {
        return sav.Generation switch
        {
            1 => "pk1",
            2 => "pk2",
            3 => "pk3",
            4 => "pk4",
            5 => "pk5",
            6 => "pk6",
            7 => sav.Version switch
            {
                GameVersion.GP or GameVersion.GE or GameVersion.GO => "pb7",
                _ => "pk7"
            },
            8 => sav.Version switch
            {
                GameVersion.PLA => "pa8",
                GameVersion.BD or GameVersion.SP => "pb8",
                _ => "pk8"
            },
            9 => sav.Version switch
            {
                GameVersion.ZA => "pa9",
                _ => "pk9"
            },
            _ => string.Empty
        };
    }

    internal static bool SupportsBlockSnapshotRollback(SaveFile save)
        => save is SAV8SWSH or SAV8LA or SAV9SV or SAV9ZA;

    // GBA stores both the serialized sectors and independent live buffers.
    // Restore both representations without serializing or mutating the source.
    internal static bool SupportsVerifiedSnapshotRollback(SaveFile save)
        => SupportsBlockSnapshotRollback(save) || save is SAV3RS or SAV3E or SAV3FRLG ||
            save is SAV4 && save.State.Exportable || save is SAV5BW or SAV5B2W2 ||
            save is SAV6XY or SAV6AO or SAV7SM or SAV7USUM || SwitchContiguousSnapshotCore.Supports(save) || GameBoySnapshotCore.Supports(save);

    internal static bool RestoreAndVerifySnapshot(SaveFile active, SaveFile snapshot)
    {
        if (active.GetType() != snapshot.GetType())
            return false;
        if (active is SAV3 gba && snapshot is SAV3 original)
        {
            if (gba.State.Exportable != original.State.Exportable || gba.Data.Length != original.Data.Length ||
                gba.Japanese != original.Japanese)
                return false;
            original.Data.CopyTo(gba.Data);
            original.Small.CopyTo(gba.Small);
            original.Large.CopyTo(gba.Large);
            original.Storage.CopyTo(gba.Storage);
            gba.Version = original.Version;
            gba.Language = original.Language;
            return gba.Data.SequenceEqual(original.Data) && gba.Small.SequenceEqual(original.Small) &&
                gba.Large.SequenceEqual(original.Large) &&
                gba.Storage.SequenceEqual(original.Storage) &&
                gba.Version == original.Version && gba.Language == original.Language;
        }
        if (active is SAV4 ds && snapshot is SAV4 originalDS && ds.State.Exportable && originalDS.State.Exportable)
        {
            if (ds.Data.Length != originalDS.Data.Length)
                return false;
            // Loaded Gen4 live and backup blocks are views into the raw partitions.
            // Copy raw bytes directly; no finalization or checksum rewriting.
            originalDS.Data.CopyTo(ds.Data);
            return ds.Data.SequenceEqual(originalDS.Data) &&
                ds.General.SequenceEqual(originalDS.General) && AllBoxSlotsMatch(ds, originalDS);
        }
        if (active is SAV5 gen5 && snapshot is SAV5 original5)
            return Gen5SnapshotCore.Restore(gen5, original5);
        if (ThreeDSSnapshotCore.Supports(active))
            return ThreeDSSnapshotCore.Restore(active, snapshot);
        if (SwitchContiguousSnapshotCore.Supports(active))
            return SwitchContiguousSnapshotCore.Restore(active, snapshot);
        if (GameBoySnapshotCore.Supports(active))
            return GameBoySnapshotCore.Restore(active, snapshot);
        if (!SupportsBlockSnapshotRollback(active))
            return false;
        active.CopyChangesFrom(snapshot);
        CopyLiveTeamIndexes(snapshot, active);
        // Serialize detached copies only.
        var actual = CreateBatchSnapshot(active).Write();
        var expected = CreateBatchSnapshot(snapshot).Write();
        return actual.Span.SequenceEqual(expected.Span) && LiveTeamIndexesMatch(active, snapshot);
    }

    // GBA Clone() calls GetFinalData(), which writes live buffers into the
    // source's serialized sectors and fails outright for blank saves.
    // Construct from detached raw bytes, then restore the exact live buffers.
    internal static SaveFile CreateBatchSnapshot(SaveFile active)
    {
        SaveFile snapshot;
        if (GameBoySnapshotCore.Supports(active))
        {
            snapshot = GameBoySnapshotCore.Create(active);
        }
        else if (active is SAV3 gba)
        {
            SAV3 copy;
            if (gba.State.Exportable)
            {
                var raw = gba.Data.ToArray();
                copy = gba switch
                {
                    SAV3RS => new SAV3RS(raw),
                    SAV3E => new SAV3E(raw),
                    SAV3FRLG => new SAV3FRLG(raw),
                    _ => throw new NotSupportedException("Unsupported loaded GBA save format.")
                };
                if (copy.Japanese != gba.Japanese)
                    throw new InvalidOperationException("GBA snapshot language-region mismatch.");
                gba.Data.CopyTo(copy.Data);
            }
            else
            {
                copy = gba switch
                {
                    SAV3RS => new SAV3RS(gba.Japanese),
                    SAV3E => new SAV3E(gba.Japanese),
                    SAV3FRLG => new SAV3FRLG(gba.Japanese),
                    _ => throw new NotSupportedException("Unsupported blank GBA save format.")
                };
            }
            gba.Small.CopyTo(copy.Small);
            gba.Large.CopyTo(copy.Large);
            gba.Storage.CopyTo(copy.Storage);
            copy.Version = gba.Version;
            copy.Language = gba.Language;
            gba.Metadata.ShareExtraInfo(copy.Metadata);
            snapshot = copy;
        }
        else if (active is SAV4 ds)
        {
            // SAV4.CloneInternal invokes SetData on the source object, marking
            // it edited. Restore that flag even if construction throws.
            bool edited = ds.State.Edited;
            try
            {
                snapshot = ds.Clone();
            }
            finally
            {
                ds.State.Edited = edited;
            }
            if (ds.State.Exportable &&
                (!ds.Data.SequenceEqual(snapshot.Data) ||
                 !ds.General.SequenceEqual(((SAV4)snapshot).General) ||
                 !AllBoxSlotsMatch(ds, snapshot)))
                throw new InvalidOperationException("Gen4 snapshot does not preserve active partition data.");
        }
        else if (active is SAV5 gen5)
        {
            snapshot = Gen5SnapshotCore.Create(gen5);
        }
        else if (ThreeDSSnapshotCore.Supports(active))
        {
            snapshot = ThreeDSSnapshotCore.Create(active);
        }
        else if (SwitchContiguousSnapshotCore.Supports(active))
        {
            snapshot = SwitchContiguousSnapshotCore.Create(active);
        }
        else
        {
            snapshot = active.Clone();
        }

        // Battle team pointers are cached in RAM. Clone constructors reload the
        // serialized block, which can be stale or zero-filled in a blank save.
        CopyLiveTeamIndexes(active, snapshot);
        snapshot.State.Edited = active.State.Edited;
        return snapshot;
    }

    private static bool AllBoxSlotsMatch(SaveFile a, SaveFile b)
    {
        if (a.BoxCount != b.BoxCount || a.BoxSlotCount != b.BoxSlotCount)
            return false;
        for (int i = 0; i < a.BoxCount * a.BoxSlotCount; i++)
            if (!a.GetBoxSlotAtIndex(i).Data.SequenceEqual(b.GetBoxSlotAtIndex(i).Data))
                return false;
        return true;
    }

    private static TeamIndexes8? GetTeamIndexes(SaveFile save) => save switch
    {
        SAV8SWSH swsh => swsh.TeamIndexes,
        SAV9SV sv => sv.TeamIndexes,
        SAV9ZA za => za.TeamIndexes,
        _ => null
    };

    internal static void CopyLiveTeamIndexes(SaveFile source, SaveFile destination)
    {
        var src = GetTeamIndexes(source);
        var dst = GetTeamIndexes(destination);
        if (src is null || dst is null)
            return;
        src.TeamSlots.AsSpan().CopyTo(dst.TeamSlots);
        for (int team = 0; team < 6; team++)
            dst.SetIsTeamLocked(team, src.GetIsTeamLocked(team));
    }

    internal static bool LiveTeamIndexesMatch(SaveFile left, SaveFile right)
    {
        var a = GetTeamIndexes(left);
        var b = GetTeamIndexes(right);
        if (a is null || b is null)
            return a is null && b is null;
        if (!a.TeamSlots.AsSpan().SequenceEqual(b.TeamSlots))
            return false;
        for (int team = 0; team < 6; team++)
            if (a.GetIsTeamLocked(team) != b.GetIsTeamLocked(team))
                return false;
        return true;
    }
}
