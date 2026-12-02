using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PKHeX.Core;

namespace AutoModPlugins;

// Headless transaction engine; no dependency on CustomTools or WinForms.
internal static class BoxBatchCore
{
    internal static BatchPlan PrepareCandidateBatch(SaveFile snapshot,
        Func<PKM, SaveFile, PKM?> compute, CancellationToken token,
        IProgress<int>? progress = null, Func<PKM, bool>? alreadyMatches = null, Func<int, PKM, bool>? include = null, EntityImportSettings? importSettings = null, BatchMutationPolicy mutationPolicy = BatchMutationPolicy.Unrestricted)
    {
        token.ThrowIfCancellationRequested();
        var changes = new List<BatchSlotChange>();
        var diagnostics = new List<BatchSlotDiagnostic>();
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
            // Cheap integrity/protection gates run before optional filters that may analyze legality.
            if (!source.ChecksumValid)
            {
                badChecksum++;
                diagnostics.Add(new(i, source.Species, BatchSkipReason.BadChecksum));
                continue;
            }
            if (include is not null && !include(i, source))
            {
                diagnostics.Add(new(i, source.Species, BatchSkipReason.OutsideScope));
                continue;
            }
            total++;
            if (snapshot.IsBoxSlotOverwriteProtected(i))
            {
                locked++;
                diagnostics.Add(new(i, source.Species, BatchSkipReason.Protected));
                continue;
            }
            if (alreadyMatches?.Invoke(source) == true)
            {
                unchanged++;
                diagnostics.Add(new(i, source.Species, BatchSkipReason.AlreadyMatches));
                continue;
            }
            var original = source.Data.ToArray();
            var candidate = compute(source.Clone(), snapshot);
            token.ThrowIfCancellationRequested();
            if (candidate is null)
            {
                noCandidate++;
                diagnostics.Add(new(i, source.Species, BatchSkipReason.NoCandidate));
                continue;
            }
            if (candidate.GetType() != snapshot.PKMType || !candidate.ChecksumValid)
            {
                noCandidate++;
                diagnostics.Add(new(i, source.Species, candidate.GetType() != snapshot.PKMType
                    ? BatchSkipReason.WrongFormat : BatchSkipReason.InvalidCandidateChecksum));
                continue;
            }
            if (!BatchMutationGuard.Allows(source, candidate, mutationPolicy))
            {
                noCandidate++;
                diagnostics.Add(new(i, source.Species, BatchSkipReason.NonTargetChange));
                continue;
            }
            if (candidate.Data.SequenceEqual(original))
            {
                identical++;
                diagnostics.Add(new(i, source.Species, BatchSkipReason.Identical));
                continue;
            }
            changes.Add(new BatchSlotChange(i, original, candidate));
            if (!EntityEditCore.HasSameIVs(source, candidate))
                ivAdjusted++;
        }
        token.ThrowIfCancellationRequested();
        progress?.Report(capacity);
        return new BatchPlan(snapshot, changes, total, unchanged, locked, ivAdjusted,
            badChecksum, noCandidate, identical) { ImportSettings = importSettings, Diagnostics = diagnostics, MutationPolicy = mutationPolicy };
    }

    // UI-thread-only commit. Preflight every planned slot before the first
    // write; a stale source or newly protected slot rejects the entire plan.
    // Restore a verified save snapshot on supported formats, otherwise
    // restore attempted slots only. External editor state is not covered.
    internal static BatchWriteStatus CommitCandidateBatch(SaveFile active, BatchPlan plan,
        out string? detail, Action<SaveFile, PKM, int>? writer = null)
    {
        detail = null;
        var snapshot = plan.Snapshot;
        if (active.GetType() != snapshot.GetType() || active.Version != snapshot.Version ||
            active.ID32 != snapshot.ID32 || active.OT != snapshot.OT ||
            active.Language != snapshot.Language || active.Gender != snapshot.Gender ||
            active.BoxCount != snapshot.BoxCount || active.BoxSlotCount != snapshot.BoxSlotCount)
            return BatchWriteStatus.Conflict;
        if (plan.ExpectedFinalSnapshot is not null &&
            (!PKHeXCompatibilityCore.SupportsVerifiedSnapshotRollback(active) ||
             !SnapshotStateCore.Matches(active, snapshot)))
        {
            detail = "Workflow baseline changed or full rollback unsupported.";
            return BatchWriteStatus.Conflict;
        }
        var originals = new List<PKM>(plan.Changes.Count);
        var seen = new HashSet<int>();
        int capacity = active.BoxCount * active.BoxSlotCount;
        foreach (var change in plan.Changes)
        {
            if ((uint)change.Index >= (uint)capacity || !seen.Add(change.Index) ||
                active.IsBoxSlotOverwriteProtected(change.Index) ||
                change.Candidate.GetType() != active.PKMType || !change.Candidate.ChecksumValid)
                return BatchWriteStatus.Conflict;
            var current = active.GetBoxSlotAtIndex(change.Index);
            if (!current.Data.SequenceEqual(change.Original))
                return BatchWriteStatus.Conflict;
            if (!BatchMutationGuard.Allows(current, change.Candidate, plan.MutationPolicy))
            {
                detail = $"Box slot {change.Index}: candidate contains non-target changes.";
                return BatchWriteStatus.PreflightFailed;
            }
            originals.Add(current.Clone());
        }
        // Preserve the legacy import behavior and normalize expected bytes through
        // the same pinned Core writer on an isolated save before touching the editor.
        if (plan.Changes.Count == 0)
        {
            if (plan.ExpectedFinalSnapshot is not null && !SnapshotStateCore.Matches(active, plan.ExpectedFinalSnapshot))
                return BatchWriteStatus.PreflightFailed;
            return BatchWriteStatus.Applied;
        }
        var settings = plan.ImportSettings ?? default;
        SaveFile? rollbackSnapshot = null;
        bool originalEdited = active.State.Edited;
        var expected = new List<byte[]>(plan.Changes.Count);
        try
        {
            // Capture the full supported state before a single live write.
            if (PKHeXCompatibilityCore.SupportsVerifiedSnapshotRollback(active))
                rollbackSnapshot = PKHeXCompatibilityCore.CreateBatchSnapshot(active);
            var shadow = PKHeXCompatibilityCore.CreateBatchSnapshot(active);
            foreach (var change in plan.Changes)
            {
                shadow.SetBoxSlotAtIndex(change.Candidate.Clone(), change.Index, settings);
                var normalized = shadow.GetBoxSlotAtIndex(change.Index);
                if (!BatchMutationGuard.Allows(originals[expected.Count], normalized, plan.MutationPolicy))
                    throw new InvalidOperationException($"Box slot {change.Index}: normalized write contains non-target changes.");
                expected.Add(normalized.Data.ToArray());
            }
            if (plan.ExpectedFinalSnapshot is not null && !SnapshotStateCore.Matches(shadow, plan.ExpectedFinalSnapshot))
                throw new InvalidOperationException("Workflow final shadow state mismatch.");
        }
        catch (Exception ex)
        {
            detail = ex.Message;
            return BatchWriteStatus.PreflightFailed;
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
            if (plan.ExpectedFinalSnapshot is not null && !SnapshotStateCore.Matches(active, plan.ExpectedFinalSnapshot))
                throw new InvalidOperationException("Workflow final full-state read-back mismatch.");
            return BatchWriteStatus.Applied;
        }
        catch (Exception ex)
        {
            detail = ex.Message;
            if (rollbackSnapshot is not null)
            {
                try
                {
                    if (PKHeXCompatibilityCore.RestoreAndVerifySnapshot(active, rollbackSnapshot) &&
                        plan.Changes.All(z => active.GetBoxSlotAtIndex(z.Index).Data.SequenceEqual(z.Original)) &&
                        (plan.ExpectedFinalSnapshot is null || SnapshotStateCore.Matches(active, rollbackSnapshot)))
                    {
                        active.State.Edited = originalEdited;
                        return BatchWriteStatus.SaveRollbackVerified;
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
            // A failing writer may also disturb a later, not-yet-attempted
            // planned slot. Do not report verified rollback when that happened.
            try
            {
                restored &= plan.Changes.All(z => active.GetBoxSlotAtIndex(z.Index).Data.SequenceEqual(z.Original));
            }
            catch (Exception verify)
            {
                restored = false;
                detail += "\nFinal rollback verification: " + verify.Message;
            }
            return restored && plan.ExpectedFinalSnapshot is null ? BatchWriteStatus.SlotRollbackVerified : BatchWriteStatus.RollbackUnverified;
        }
    }

    internal static BatchResult Execute(SaveFile active, BatchPlan plan)
    {
        var status = CommitCandidateBatch(active, plan, out var detail);
        return new(status, detail, status == BatchWriteStatus.Applied ? plan.Changes.Count : 0);
    }

    internal static BatchResult Run(SaveFile active, Func<PKM, SaveFile, PKM?> compute,
        EntityImportSettings? importSettings = null, BatchMutationPolicy mutationPolicy = BatchMutationPolicy.Unrestricted)
    {
        var plan = PrepareCandidateBatch(PKHeXCompatibilityCore.CreateBatchSnapshot(active), compute, CancellationToken.None, importSettings: importSettings, mutationPolicy: mutationPolicy);
        return Execute(active, plan);
    }
}
