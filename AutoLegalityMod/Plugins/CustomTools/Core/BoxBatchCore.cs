using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PKHeX.Core;
using static AutoModPlugins.CustomTools;

namespace AutoModPlugins;

// No WinForms dependency. Keep the existing plan types temporarily for source compatibility.
internal static class BoxBatchCore
{
    internal static OTBatchPlan PrepareCandidateBatch(SaveFile snapshot,
        Func<PKM, SaveFile, PKM?> compute, CancellationToken token,
        IProgress<int>? progress = null, Func<PKM, bool>? alreadyMatches = null, Func<int, PKM, bool>? include = null)
    {
        token.ThrowIfCancellationRequested();
        var changes = new List<OTSlotChange>();
        int total = 0, unchanged = 0, locked = 0, ivAdjusted = 0;
        int badChecksum = 0, noCandidate = 0, identical = 0;
        int capacity = snapshot.BoxCount * snapshot.BoxSlotCount;
        for (int i = 0; i < capacity; i++)
        {
            token.ThrowIfCancellationRequested();
            if ((i & 15) == 0)
                progress?.Report(i);
            var source = snapshot.GetBoxSlotAtIndex(i);
            if (source.Species == 0)
                continue;
            if (include is not null && !include(i, source))
                continue;
            if (!source.ChecksumValid)
            {
                badChecksum++;
                continue;
            }
            total++;
            if (snapshot.IsBoxSlotOverwriteProtected(i))
            {
                locked++;
                continue;
            }
            if (alreadyMatches?.Invoke(source) == true)
            {
                unchanged++;
                continue;
            }
            var original = source.Data.ToArray();
            var candidate = compute(source.Clone(), snapshot);
            token.ThrowIfCancellationRequested();
            if (candidate is null)
            {
                noCandidate++;
                continue;
            }
            if (candidate.GetType() != snapshot.PKMType || !candidate.ChecksumValid)
            {
                noCandidate++;
                continue;
            }
            if (candidate.Data.SequenceEqual(original))
            {
                identical++;
                continue;
            }
            changes.Add(new OTSlotChange(i, original, candidate));
            if (!HasSameIVs(source, candidate))
                ivAdjusted++;
        }
        token.ThrowIfCancellationRequested();
        progress?.Report(capacity);
        return new OTBatchPlan(snapshot, changes, total, unchanged, locked, ivAdjusted,
            badChecksum, noCandidate, identical);
    }

    // UI-thread-only commit. Preflight every planned slot before the first
    // write; a stale source or newly protected slot rejects the entire plan.
    // Restore slot contents if the writer throws, including the attempted
    // slot. This does not claim to undo other SaveFile side effects (Dex,
    // records, dirty state). Keep those limitations visible to the user.
    internal static BatchCommitStatus CommitCandidateBatch(SaveFile active, OTBatchPlan plan,
        out string? detail, Action<SaveFile, PKM, int>? writer = null)
    {
        detail = null;
        var snapshot = plan.Snapshot;
        if (active.GetType() != snapshot.GetType() || active.Version != snapshot.Version ||
            active.ID32 != snapshot.ID32 || active.OT != snapshot.OT ||
            active.Language != snapshot.Language || active.Gender != snapshot.Gender ||
            active.BoxCount != snapshot.BoxCount || active.BoxSlotCount != snapshot.BoxSlotCount)
            return BatchCommitStatus.Conflict;
        var originals = new List<PKM>(plan.Changes.Count);
        var seen = new HashSet<int>();
        int capacity = active.BoxCount * active.BoxSlotCount;
        foreach (var change in plan.Changes)
        {
            if ((uint)change.Index >= (uint)capacity || !seen.Add(change.Index) ||
                active.IsBoxSlotOverwriteProtected(change.Index) ||
                change.Candidate.GetType() != active.PKMType || !change.Candidate.ChecksumValid)
                return BatchCommitStatus.Conflict;
            var current = active.GetBoxSlotAtIndex(change.Index);
            if (!current.Data.SequenceEqual(change.Original))
                return BatchCommitStatus.Conflict;
            originals.Add(current.Clone());
        }
        // Preserve the legacy import behavior and normalize expected bytes through
        // the same pinned Core writer on an isolated save before touching the editor.
        var expected = new List<byte[]>(plan.Changes.Count);
        try
        {
            var shadow = active.Clone();
            foreach (var change in plan.Changes)
            {
                shadow.SetBoxSlotAtIndex(change.Candidate.Clone(), change.Index);
                expected.Add(shadow.GetBoxSlotAtIndex(change.Index).Data.ToArray());
            }
        }
        catch (Exception ex)
        {
            detail = ex.Message;
            return BatchCommitStatus.PreflightFailed;
        }
        writer ??= static (save, pk, index) => save.SetBoxSlotAtIndex(pk, index);
        int attempted = 0;
        try
        {
            foreach (var change in plan.Changes)
            {
                attempted++;
                writer(active, change.Candidate.Clone(), change.Index);
                if (!active.GetBoxSlotAtIndex(change.Index).Data.SequenceEqual(expected[attempted - 1]))
                    throw new InvalidOperationException($"Box slot {change.Index} read-back mismatch.");
            }
            return BatchCommitStatus.Applied;
        }
        catch (Exception ex)
        {
            detail = ex.Message;
            bool restored = true;
            for (int i = attempted - 1; i >= 0; i--)
            {
                var change = plan.Changes[i];
                try
                {
                    active.SetBoxSlotAtIndex(originals[i].Clone(), change.Index, EntityImportSettings.None);
                    restored &= active.GetBoxSlotAtIndex(change.Index).Data.SequenceEqual(change.Original);
                }
                catch (Exception rollback)
                {
                    restored = false;
                    detail += "\n" + rollback.Message;
                }
            }
            return restored ? BatchCommitStatus.SlotRollbackVerified : BatchCommitStatus.RollbackUnverified;
        }
    }

}
