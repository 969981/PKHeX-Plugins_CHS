using System;
using System.Collections.Generic;
using System.Linq;

namespace PKHeX.Core.AutoMod;

public sealed record RepairBatchSelectionResult(int Requested, int Written, string? Error, int? FailedBox = null, int? FailedSlot = null)
{
    public bool Complete => Error is null && Requested == Written;
}

/// <summary>
/// One in-memory review session, tied to the save instance and scan-time snapshots.
/// Call synchronously on the save editor thread; not a concurrent/atomic save transaction.
/// </summary>
public sealed class RepairBatchSelectionSession
{
    private readonly SaveFile save;
    private readonly Dictionary<(int Box, int Slot), RepairBatchEntry> pending;
    private readonly Dictionary<(int Box, int Slot), Selection> staged = new();
    private bool finished;
    private sealed record Selection(RepairDiagnosticField Field, int Value, PKM Preview);

    public RepairBatchSelectionSession(SaveFile save, RepairBatchReport report)
    {
        this.save = save;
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
        if (finished || !ReferenceEquals(save, currentSave))
            return new(requested, 0, "Review session ended or save changed.");
        if (requested == 0)
            return new(0, 0, null);

        // Preflight every selected slot before any write. Recompute candidates
        // from fresh bytes and require the exact preview, not just legality.
        var plan = new List<((int Box, int Slot) Key, PKM Candidate)>();
        foreach (var (key, selection) in staged.OrderBy(z => z.Key.Box).ThenBy(z => z.Key.Slot))
        {
            if (!TryGetCurrent(key.Box, key.Slot, out var source))
                return new(requested, 0, "Slot changed or is protected.", key.Box, key.Slot);
            var candidate = RepairAmbiguityDiagnostic.TryCreateSelected(source!, selection.Field, selection.Value);
            if (candidate is null || !SameBytes(candidate, selection.Preview))
                return new(requested, 0, "Candidate changed or cannot be revalidated.", key.Box, key.Slot);
            plan.Add((key, candidate));
        }

        finished = true;
        int written = 0;
        foreach (var (key, candidate) in plan)
        {
            if (!TryGetCurrent(key.Box, key.Slot, out _))
                return new(requested, written, "Slot changed or is protected before write.", key.Box, key.Slot);
            try
            {
                // No Heal, trainer update, or dex side effects requested.
                save.SetBoxSlotAtIndex(candidate, key.Box, key.Slot, EntityImportSettings.Verbatim);
                var actual = save.GetBoxData(key.Box)[key.Slot];
                if (!SameBytes(candidate, actual) || !new LegalityAnalysis(actual).Valid)
                    return new(requested, written, "Write could not be verified; inspect this slot.", key.Box, key.Slot);
                written++;
            }
            catch (Exception ex)
            {
                // A save API exception may follow a partial write. Do not claim rollback.
                return new(requested, written, $"Write failed; inspect this slot: {ex.Message}", key.Box, key.Slot);
            }
        }
        return new(requested, written, null);
    }

    private bool TryGetCurrent(int box, int slot, out PKM? current)
    {
        current = null;
        if (!pending.TryGetValue((box, slot), out var entry) ||
            entry.PendingSource is not { } snapshot || !save.HasBox ||
            (uint)box >= save.BoxCount || (uint)slot >= save.BoxSlotCount ||
            save.IsBoxSlotOverwriteProtected(box * save.BoxSlotCount + slot))
            return false;
        current = save.GetBoxData(box)[slot];
        return SameBytes(snapshot, current);
    }

    private static bool SameBytes(PKM left, PKM right) =>
        left.GetType() == right.GetType() && left.Data.SequenceEqual(right.Data) &&
        left.NicknameTrash.SequenceEqual(right.NicknameTrash) &&
        left.OriginalTrainerTrash.SequenceEqual(right.OriginalTrainerTrash) &&
        left.HandlingTrainerTrash.SequenceEqual(right.HandlingTrainerTrash);
}
