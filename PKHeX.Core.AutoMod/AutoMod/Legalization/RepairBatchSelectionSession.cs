using System;
using System.Collections.Generic;
using System.Linq;

namespace PKHeX.Core.AutoMod;

public sealed record RepairBatchSelectionAudit(int Box, int Slot, RepairDiagnosticField Field, int Value,
    string Status, RepairChangeReport? Changes);

public sealed record RepairBatchSelectionResult(int Requested, int Written, string? Error, int? FailedBox = null, int? FailedSlot = null)
{
    public bool Complete => Error is null && Requested == Written;
    public RepairBatchSelectionAudit[] Entries { get; init; } = [];
    public bool RollbackAttempted { get; init; }
    public int RolledBack => Entries.Count(z => z.Status == "RolledBack");
    public int Uncertain => Entries.Count(z => z.Status == "Uncertain");
    public bool RollbackComplete => RollbackAttempted && Uncertain == 0 && Written == 0;
}

/// <summary>
/// One in-memory review session, tied to the save instance and scan-time snapshots.
/// Call synchronously on the save editor thread; not a concurrent/atomic save transaction.
/// </summary>
public sealed class RepairBatchSelectionSession
{
    private readonly SaveFile save;
    private readonly Action<PKM, int, int> writeSlot;
    private readonly Dictionary<(int Box, int Slot), RepairBatchEntry> pending;
    private readonly Dictionary<(int Box, int Slot), Selection> staged = new();
    private bool finished;
    private sealed record Selection(RepairDiagnosticField Field, int Value, PKM Preview);

    public RepairBatchSelectionSession(SaveFile save, RepairBatchReport report)
        : this(save, report, (pk, box, slot) => save.SetBoxSlotAtIndex(pk, box, slot, EntityImportSettings.None)) { }

    // Injection seam for deterministic write-failure tests only.
    internal RepairBatchSelectionSession(SaveFile save, RepairBatchReport report, Action<PKM, int, int> writeSlot)
    {
        this.save = save;
        this.writeSlot = writeSlot;
        if (!report.ValidScope || !ReferenceEquals(save, report.SourceSave))
            throw new ArgumentException("Report is not bound to this save.", nameof(report));
        pending = report.Entries.Where(z => z.CanSelect).ToDictionary(z => (z.Box, z.Slot));
    }

    public RepairBatchEntry[] Entries => pending.Values.OrderBy(z => z.Box).ThenBy(z => z.Slot).ToArray();
    public int StagedCount => staged.Count;
    public bool IsStaged(int box, int slot) => staged.ContainsKey((box, slot));

    public PKM? GetSource(int box, int slot) => TryGetCurrent(box, slot, out var current)
        ? RepairEntityClone.CopyDecoded(current!) : null;

    public bool TryStage(int box, int slot, RepairDiagnosticField field, int value, out RepairChangeReport? changes)
    {
        changes = null;
        if (finished || !TryGetCurrent(box, slot, out var current))
            return false;
        var entry = pending[(box, slot)];
        if (!entry.Diagnostics.Any(z => z.Field == field && z.Eligible && z.Complete &&
            z.Candidates.Any(c => c.Value == value)))
            return false;
        var candidate = RepairAmbiguityDiagnostic.TryCreateSelected(current!, field, value);
        if (candidate is null)
            return false;
        changes = RepairChangeReport.Compare(current!, candidate);
        staged[(box, slot)] = new(field, value, candidate);
        return true;
    }

    public void Unstage(int box, int slot) => staged.Remove((box, slot));

    public RepairBatchSelectionResult Commit(SaveFile currentSave)
    {
        int requested = staged.Count;
        var statuses = new Dictionary<(int Box, int Slot), string>();
        var audit = new Dictionary<(int Box, int Slot), RepairChangeReport>();
        bool rollbackAttempted = false;
        RepairBatchSelectionResult Finish(string? error, int? box = null, int? slot = null)
        {
            var entries = staged.OrderBy(z => z.Key.Box).ThenBy(z => z.Key.Slot).Select(z =>
            {
                var key = z.Key;
                return new RepairBatchSelectionAudit(key.Box, key.Slot, z.Value.Field, z.Value.Value,
                    statuses.GetValueOrDefault(key, "NotWritten"), audit.GetValueOrDefault(key));
            }).ToArray();
            return new(requested, entries.Count(z => z.Status == "Verified"), error, box, slot)
                { Entries = entries, RollbackAttempted = rollbackAttempted };
        }
        if (finished || !ReferenceEquals(save, currentSave))
            return Finish("Review session ended or save changed.");
        if (requested == 0)
            return Finish(null);

        // Recompute every choice and keep detached before/after snapshots.
        var plan = new List<((int Box, int Slot) Key, PKM Before, PKM Candidate)>();
        foreach (var (key, selection) in staged.OrderBy(z => z.Key.Box).ThenBy(z => z.Key.Slot))
        {
            try
            {
                if (!TryGetCurrent(key.Box, key.Slot, out var source))
                    return Finish("Slot changed or is protected.", key.Box, key.Slot);
                var candidate = RepairAmbiguityDiagnostic.TryCreateSelected(source!, selection.Field, selection.Value);
                if (candidate is null || !SameBytes(candidate, selection.Preview))
                    return Finish("Candidate changed or cannot be revalidated.", key.Box, key.Slot);
                audit[key] = RepairChangeReport.Compare(source!, candidate);
                plan.Add((key, RepairEntityClone.CopyDecoded(source!), RepairEntityClone.CopyDecoded(candidate)));
            }
            catch (Exception ex)
            {
                return Finish($"Preflight failed: {ex.Message}", key.Box, key.Slot);
            }
        }

        finished = true;
        var attempted = new List<((int Box, int Slot) Key, PKM Before, PKM Candidate)>();
        RepairBatchSelectionResult Compensate(string error, (int Box, int Slot) failed)
        {
            rollbackAttempted = attempted.Count != 0;
            for (int i = attempted.Count - 1; i >= 0; i--)
            {
                var (key, before, candidate) = attempted[i];
                // A failed write might have done nothing, fully written, or left
                // unknown bytes. Restore only our exact candidate, never unknown
                // or externally modified contents, and never a protected slot.
                statuses[key] = "Uncertain";
                try
                {
                    var actual = save.GetBoxSlotAtIndex(key.Box, key.Slot);
                    if (SameBytes(actual, before))
                    {
                        statuses[key] = "RolledBack";
                        continue;
                    }
                    if (!SameBytes(actual, candidate) ||
                        save.IsBoxSlotOverwriteProtected(key.Box * save.BoxSlotCount + key.Slot))
                        continue;
                    try { writeSlot(RepairEntityClone.CopyDecoded(before), key.Box, key.Slot); }
                    catch (Exception) { /* A write can throw after completion; inspect below. */ }
                    actual = save.GetBoxSlotAtIndex(key.Box, key.Slot);
                    if (SameBytes(actual, before))
                        statuses[key] = "RolledBack";
                    else if (SameBytes(actual, candidate) && new LegalityAnalysis(actual).Valid)
                        statuses[key] = "Verified";
                }
                catch (Exception) { /* Unknown readback stays Uncertain; continue compensating other slots. */ }
            }
            return Finish(error, failed.Box, failed.Slot);
        }

        foreach (var item in plan)
        {
            var (key, before, candidate) = item;
            try
            {
                if (!TryGetCurrent(key.Box, key.Slot, out _))
                    return Compensate("Slot changed or is protected before write.", key);
                attempted.Add(item);
                // Pass a clone: the save writer must not alter the expected bytes.
                writeSlot(RepairEntityClone.CopyDecoded(candidate), key.Box, key.Slot);
                var actual = save.GetBoxSlotAtIndex(key.Box, key.Slot);
                if (!SameBytes(candidate, actual) || !new LegalityAnalysis(actual).Valid)
                    return Compensate("Write could not be verified.", key);
                statuses[key] = "Verified";
            }
            catch (Exception ex)
            {
                return Compensate($"Write failed: {ex.Message}", key);
            }
        }
        return Finish(null);
    }

    private bool TryGetCurrent(int box, int slot, out PKM? current)
    {
        current = null;
        if (!pending.TryGetValue((box, slot), out var entry) ||
            entry.PendingSource is not { } snapshot || !save.HasBox ||
            (uint)box >= save.BoxCount || (uint)slot >= save.BoxSlotCount ||
            save.IsBoxSlotOverwriteProtected(box * save.BoxSlotCount + slot))
            return false;
        current = save.GetBoxSlotAtIndex(box, slot);
        return SameBytes(snapshot, current);
    }

    internal static bool SameBytes(PKM left, PKM right) =>
        left.GetType() == right.GetType() && left.Data.SequenceEqual(right.Data) &&
        left.NicknameTrash.SequenceEqual(right.NicknameTrash) &&
        left.OriginalTrainerTrash.SequenceEqual(right.OriginalTrainerTrash) &&
        left.HandlingTrainerTrash.SequenceEqual(right.HandlingTrainerTrash);
}
