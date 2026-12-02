using System;
using System.Collections.Generic;
using PKHeX.Core;

namespace AutoModPlugins;

internal enum HistoryStatus
{
    Applied, Empty, WrongSave, Conflict, Unsupported, RestoreFailed, RollbackUnverified
}

internal sealed record HistoryResult(HistoryStatus Status, string? Detail = null);
internal sealed record HistoryCommitResult(BatchResult Batch, bool Recorded, string? HistoryDetail = null);
internal sealed record HistoryEntryInfo(string Operation, int ChangedSlots, DateTimeOffset Timestamp, long EstimatedBytes, string? OperationId = null, BatchOperationParameters? OperationParameters = null, IReadOnlyList<BatchWorkflowStepResult>? WorkflowSteps = null);

// One instance per active editor/save session. All methods are UI-thread-only.
// Snapshots are private; caller must never replay history against a different save.
internal sealed class UndoRedoCore
{
    private sealed record Entry(SaveFile Before, SaveFile After, HistoryEntryInfo Info);
    private readonly SaveFile owner;
    private readonly int maxEntries;
    private readonly long maxBytes;
    private readonly List<Entry> undo = [];
    private readonly List<Entry> redo = [];

    internal UndoRedoCore(SaveFile owner, int maxEntries = 16, long maxBytes = 64L * 1024 * 1024)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxEntries, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 1);
        this.owner = owner;
        this.maxEntries = maxEntries;
        this.maxBytes = maxBytes;
    }

    internal int UndoCount => undo.Count;
    internal int RedoCount => redo.Count;
    internal long EstimatedBytes { get; private set; }
    internal HistoryEntryInfo? NextUndo => undo.Count == 0 ? null : undo[^1].Info;
    internal HistoryEntryInfo? NextRedo => redo.Count == 0 ? null : redo[^1].Info;

    // Metadata only: never expose mutable save snapshots to UI callers.
    internal IReadOnlyList<HistoryEntryInfo> GetEntries(bool redoEntries)
    {
        var source = redoEntries ? redo : undo;
        var result = new HistoryEntryInfo[source.Count];
        for (int i = 0; i < source.Count; i++)
            result[i] = source[source.Count - 1 - i].Info;
        return result;
    }

    internal void Clear()
    {
        undo.Clear();
        redo.Clear();
        EstimatedBytes = 0;
    }

    internal HistoryCommitResult Execute(SaveFile active, BatchPlan plan, string operation)
    {
        if (!ReferenceEquals(owner, active))
            return new(new(BatchWriteStatus.Conflict, "History belongs to another save.", 0), false);
        if (!PKHeXCompatibilityCore.SupportsVerifiedSnapshotRollback(active))
            return new(new(BatchWriteStatus.PreflightFailed, "Full history is unsupported for this save format.", 0), false);
        if (plan.Changes.Count == 0)
            return new(BoxBatchCore.Execute(active, plan), false);

        if (plan.ExpectedFinalSnapshot is not null)
            return ExecuteRequiredHistory(active, plan, operation);

        // A known oversized entry cannot be retained. Let the transaction
        // engine keep its own rollback snapshot, without allocating two more
        // history snapshots just to discard them after the write.
        try
        {
            if (SnapshotStateCore.EstimateBytes(active) > maxBytes / 2)
            {
                var oversized = BoxBatchCore.Execute(active, plan);
                if (oversized.Status is BatchWriteStatus.Applied or BatchWriteStatus.RollbackUnverified or BatchWriteStatus.SlotRollbackVerified)
                    Clear();
                return new(oversized, false, oversized.Status == BatchWriteStatus.Applied
                    ? "Operation committed; snapshot exceeds history budget." : null);
            }
        }
        catch (Exception ex)
        {
            return new(new(BatchWriteStatus.PreflightFailed, ex.Message, 0), false);
        }

        SaveFile before;
        try
        {
            before = PKHeXCompatibilityCore.CreateBatchSnapshot(active);
            if (!SnapshotStateCore.Matches(active, before))
                throw new InvalidOperationException("Before snapshot mismatch.");
        }
        catch (Exception ex)
        {
            return new(new(BatchWriteStatus.PreflightFailed, ex.Message, 0), false);
        }

        var batch = BoxBatchCore.Execute(active, plan);
        if (batch.Status != BatchWriteStatus.Applied)
        {
            if (batch.Status is BatchWriteStatus.RollbackUnverified or BatchWriteStatus.SlotRollbackVerified)
                Clear();
            return new(batch, false);
        }
        try
        {
            var after = PKHeXCompatibilityCore.CreateBatchSnapshot(active);
            if (!SnapshotStateCore.Matches(active, after))
                throw new InvalidOperationException("After snapshot mismatch.");
            // Do not preserve a stale chain if external edits occurred before this operation.
            if (undo.Count > 0 && !SnapshotStateCore.Matches(before, undo[^1].After))
                Clear();
            foreach (var old in redo)
                EstimatedBytes -= old.Info.EstimatedBytes;
            redo.Clear();
            long size = SnapshotStateCore.EstimateBytes(before) + SnapshotStateCore.EstimateBytes(after);
            if (size > maxBytes)
            {
                Clear();
                return new(batch, false, "Operation committed; snapshot exceeds history budget.");
            }
            while (undo.Count >= maxEntries || EstimatedBytes + size > maxBytes)
            {
                EstimatedBytes -= undo[0].Info.EstimatedBytes;
                undo.RemoveAt(0);
            }
            undo.Add(new(before, after, new(operation, batch.AppliedCount, DateTimeOffset.UtcNow, size, plan.OperationId, plan.OperationParameters, plan.WorkflowSteps)));
            EstimatedBytes += size;
            return new(batch, true);
        }
        catch (Exception ex)
        {
            Clear();
            return new(batch, false, "Operation committed; history capture failed: " + ex.Message);
        }
    }

    // Composite commits require an undo entry. Prepare all history allocations
    // before any live write, then publish the entry only after full-state readback.
    private HistoryCommitResult ExecuteRequiredHistory(SaveFile active, BatchPlan plan, string operation)
    {
        Entry entry;
        bool preserveChain;
        try
        {
            var before = PKHeXCompatibilityCore.CreateBatchSnapshot(active);
            if (!SnapshotStateCore.Matches(active, before) || !SnapshotStateCore.Matches(before, plan.Snapshot))
                return new(new(BatchWriteStatus.Conflict, "Workflow baseline changed.", 0), false);
            var after = PKHeXCompatibilityCore.CreateBatchSnapshot(plan.ExpectedFinalSnapshot!);
            if (!SnapshotStateCore.Matches(after, plan.ExpectedFinalSnapshot!))
                throw new InvalidOperationException("Workflow after snapshot mismatch.");
            long size = checked(SnapshotStateCore.EstimateBytes(before) + SnapshotStateCore.EstimateBytes(after));
            if (size > maxBytes)
                throw new InvalidOperationException("Workflow exceeds history budget; no changes committed.");
            preserveChain = undo.Count == 0 || SnapshotStateCore.Matches(before, undo[^1].After);
            entry = new(before, after, new(operation, plan.Changes.Count, DateTimeOffset.UtcNow,
                size, plan.OperationId, plan.OperationParameters, plan.WorkflowSteps));
            undo.EnsureCapacity(undo.Count + 1);
        }
        catch (Exception ex)
        {
            return new(new(BatchWriteStatus.PreflightFailed, ex.Message, 0), false);
        }

        var result = BoxBatchCore.Execute(active, plan);
        if (result.Status != BatchWriteStatus.Applied)
        {
            if (result.Status is BatchWriteStatus.RollbackUnverified or BatchWriteStatus.SlotRollbackVerified)
                Clear();
            return new(result, false);
        }

        if (!preserveChain)
            Clear();
        foreach (var old in redo)
            EstimatedBytes -= old.Info.EstimatedBytes;
        redo.Clear();
        while (undo.Count >= maxEntries || EstimatedBytes > maxBytes - entry.Info.EstimatedBytes)
        {
            EstimatedBytes -= undo[0].Info.EstimatedBytes;
            undo.RemoveAt(0);
        }
        undo.Add(entry);
        EstimatedBytes += entry.Info.EstimatedBytes;
        return new(result, true);
    }

    internal HistoryResult Undo(SaveFile active) => Move(active, undo, redo, true);
    internal HistoryResult Redo(SaveFile active) => Move(active, redo, undo, false);

    private HistoryResult Move(SaveFile active, List<Entry> source, List<Entry> destination, bool reverse)
    {
        if (!ReferenceEquals(owner, active))
            return new(HistoryStatus.WrongSave);
        if (!PKHeXCompatibilityCore.SupportsVerifiedSnapshotRollback(active))
            return new(HistoryStatus.Unsupported);
        if (source.Count == 0)
            return new(HistoryStatus.Empty);
        var entry = source[^1];
        var expected = reverse ? entry.After : entry.Before;
        var target = reverse ? entry.Before : entry.After;
        SaveFile rescue;
        bool edited = active.State.Edited;
        try
        {
            if (!SnapshotStateCore.Matches(active, expected))
                return new(HistoryStatus.Conflict, "Save changed outside history; no data was restored.");
            rescue = PKHeXCompatibilityCore.CreateBatchSnapshot(active);
            if (!SnapshotStateCore.Matches(active, rescue))
                return new(HistoryStatus.Conflict, "Rescue snapshot mismatch.");
        }
        catch (Exception ex)
        {
            return new(HistoryStatus.RestoreFailed, ex.Message);
        }
        try
        {
            if (!PKHeXCompatibilityCore.RestoreAndVerifySnapshot(active, target) ||
                !SnapshotStateCore.Matches(active, target))
                throw new InvalidOperationException("History restore verification failed.");
            // An undo/redo is itself an edit; exporting must not silently skip it.
            active.State.Edited = true;
            source.RemoveAt(source.Count - 1);
            destination.Add(entry);
            return new(HistoryStatus.Applied);
        }
        catch (Exception ex)
        {
            try
            {
                if (PKHeXCompatibilityCore.RestoreAndVerifySnapshot(active, rescue) &&
                    SnapshotStateCore.Matches(active, rescue))
                {
                    active.State.Edited = edited;
                    return new(HistoryStatus.RestoreFailed, ex.Message);
                }
            }
            catch (Exception restore)
            {
                Clear();
                return new(HistoryStatus.RollbackUnverified, ex.Message + "\n" + restore.Message);
            }
            Clear();
            return new(HistoryStatus.RollbackUnverified, ex.Message);
        }
    }
}
