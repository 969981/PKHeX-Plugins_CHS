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
        IProgress<int>? progress = null, Func<PKM, bool>? alreadyMatches = null, Func<int, PKM, bool>? include = null, EntityImportSettings? importSettings = null)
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
            badChecksum, noCandidate, identical) { ImportSettings = importSettings };
    }

    // UI-thread-only commit. Preflight every planned slot before the first
    // write; a stale source or newly protected slot rejects the entire plan.
    // Restore a verified save snapshot on supported block formats, otherwise
    // restore attempted slots only. External editor state is not covered.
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
        if (plan.Changes.Count == 0)
            return BatchCommitStatus.Applied;
        var settings = plan.ImportSettings ?? default;
        SaveFile? rollbackSnapshot = null;
        bool originalEdited = active.State.Edited;
        var expected = new List<byte[]>(plan.Changes.Count);
        try
        {
            // These pinned Core formats implement CopyChangesFrom for all save blocks.
            if (PKHeXCompatibilityCore.SupportsBlockSnapshotRollback(active))
                rollbackSnapshot = active.Clone();
            var shadow = active.Clone();
            foreach (var change in plan.Changes)
            {
                shadow.SetBoxSlotAtIndex(change.Candidate.Clone(), change.Index, settings);
                expected.Add(shadow.GetBoxSlotAtIndex(change.Index).Data.ToArray());
            }
        }
        catch (Exception ex)
        {
            detail = ex.Message;
            return BatchCommitStatus.PreflightFailed;
        }
        writer ??= (save, pk, index) => save.SetBoxSlotAtIndex(pk, index, settings);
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
            // Detect interference with earlier slots, not just the most recent write.
            for (int i = 0; i < plan.Changes.Count; i++)
                if (!active.GetBoxSlotAtIndex(plan.Changes[i].Index).Data.SequenceEqual(expected[i]))
                    throw new InvalidOperationException($"Box slot {plan.Changes[i].Index} final read-back mismatch.");
            return BatchCommitStatus.Applied;
        }
        catch (Exception ex)
        {
            detail = ex.Message;
            if (rollbackSnapshot is not null)
            {
                try
                {
                    active.CopyChangesFrom(rollbackSnapshot);
                    // Serialize only clones: Write may update checksums or detached state.
                    var actual = active.Clone().Write();
                    var expectedSave = rollbackSnapshot.Clone().Write();
                    if (actual.Span.SequenceEqual(expectedSave.Span) &&
                        plan.Changes.All(z => active.GetBoxSlotAtIndex(z.Index).Data.SequenceEqual(z.Original)))
                    {
                        active.State.Edited = originalEdited;
                        return BatchCommitStatus.SaveRollbackVerified;
                    }
                    detail += "\nSave snapshot verification mismatch.";
                }
                catch (Exception rollback)
                {
                    detail += "\nSave snapshot rollback: " + rollback.Message;
                }
            }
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
