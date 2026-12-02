using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace PKHeX.Core.AutoMod;

public enum RepairBatchOutcome { Empty, Protected, AlreadyLegal, Repaired, Unrepaired, RejectedCandidate }

/// <summary>Completed scan slots, not just nonempty Pokémon. Coordinates are zero-based.</summary>
public sealed record RepairBatchProgress(int ProcessedSlots, int TotalSlots, int Written, int Box, int Slot, RepairBatchOutcome Outcome);

/// <summary>Coordinates are zero-based; differences describe the accepted candidate immediately before the save write.</summary>
public sealed record RepairBatchEntry(int Box, int Slot, ushort Species, RepairBatchOutcome Outcome,
    RepairPath Path, RepairChangeReport? Changes, RepairAmbiguityReport[] Diagnostics, bool DiagnosticsComplete)
{
    // In-memory guard only. Never serialize the source entity into exported reports.
    internal PKM? PendingSource { get; init; }
    public bool CanSelect => PendingSource is not null && Failed && Diagnostics.Any(z => z.Eligible && z.Complete && z.Candidates.Length != 0);
    public bool Failed => Outcome is RepairBatchOutcome.Unrepaired or RepairBatchOutcome.RejectedCandidate;
    public bool HasAmbiguity => Diagnostics.Any(z => z.Complete && z.Candidates.Length > 1);
    public bool IdentityChanged => Changes?.IdentityChanged == true;
    public bool PIDChanged => Changes?.Fields.Any(z => z.Field == "PID") == true;
    public bool ECChanged => Changes?.Fields.Any(z => z.Field == "EC") == true;
}

public sealed record RepairBatchReport(RepairRegenerationPolicy Policy, int WriteCount, RepairBatchEntry[] Entries)
{
    internal SaveFile? SourceSave { get; init; }
    public int SchemaVersion => 7;
    public string? Interruption { get; init; }
    public int? UncertainWriteBox { get; init; }
    public int? UncertainWriteSlot { get; init; }
    public bool HasUncertainWrite => UncertainWriteBox.HasValue && UncertainWriteSlot.HasValue;
    public int TotalSlots { get; init; } = Entries.Length;
    public bool Cancelled { get; init; }
    public int ProcessedSlots => Entries.Length;
    public int UnprocessedSlots => Math.Max(0, TotalSlots - ProcessedSlots);
    public int DeadlineExceeded => Entries.Count(z => z.Path == RepairPath.RepairDeadlineExceeded);
    public RepairBatchSelectionResult? SelectionResult { get; init; }
    public int VerifiedSelectionWrites => SelectionResult?.Written ?? 0;
    public int TotalVerifiedWrites => Math.Max(WriteCount, 0) + VerifiedSelectionWrites;
    public int PendingSelection => Entries.Count(z => z.CanSelect);
    // Failed is the legacy count of all unsuccessful automatic repairs.
    // Split it without changing the meaning of existing consumers' fields.
    public int AwaitingSelection => PendingSelection;
    public int UnresolvedWithoutSelection => Failed - AwaitingSelection;
    public int CandidateSearchIncomplete => Entries.Count(z => z.Path == RepairPath.CandidateSearchIncomplete);
    public bool ValidScope => WriteCount >= 0;
    public int Repaired => Entries.Count(z => z.Outcome == RepairBatchOutcome.Repaired);
    public int Empty => Entries.Count(z => z.Outcome == RepairBatchOutcome.Empty);
    public int Protected => Entries.Count(z => z.Outcome == RepairBatchOutcome.Protected);
    public int AlreadyLegal => Entries.Count(z => z.Outcome == RepairBatchOutcome.AlreadyLegal);
    public int Failed => Entries.Count(z => z.Failed);
    public int Ambiguous => Entries.Count(z => z.HasAmbiguity);
    public int IncompleteDiagnostics => Entries.Count(z => z.Failed && !z.DiagnosticsComplete);
    public int Regenerated => Entries.Count(z => z.Outcome == RepairBatchOutcome.Repaired && z.Path == RepairPath.Regeneration);
    public int LocalRepaired => Repaired - Regenerated;
    public int PIDChanged => Entries.Count(z => z.PIDChanged);
    public int ECChanged => Entries.Count(z => z.ECChanged);
    public int IdentityChanged => Entries.Count(z => z.IdentityChanged);

    // Contains observed field values (including trainer names/IDs); export explicitly by the caller.
    public string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    });
}

internal sealed class RepairBatchCollector(RepairRegenerationPolicy policy, int? totalSlots = null)
{
    private readonly List<RepairBatchEntry> entries = [];
    private int written;
    // Soft aggregate budget for optional diagnostics, not for repair. A single Core
    // legality call cannot be interrupted here. Incomplete enumeration is explicit.
    private readonly Stopwatch diagnosticTime = new();
    private const int DiagnosticBudgetMilliseconds = 30000;

    public void Add(int box, int slot, PKM source, RepairBatchOutcome outcome,
        RepairPath path = RepairPath.Unrepaired, RepairChangeReport? changes = null, CancellationToken cancellationToken = default)
    {
        var diagnostics = new List<RepairAmbiguityReport>();
        bool complete = true;
        if (outcome is RepairBatchOutcome.Unrepaired or RepairBatchOutcome.RejectedCandidate)
        {
            // Do not restart diagnostics after an exhausted repair deadline or cancellation.
            complete = path != RepairPath.RepairDeadlineExceeded && !cancellationToken.IsCancellationRequested;
            diagnosticTime.Start();
            try
            {
                foreach (var field in Enum.GetValues<RepairDiagnosticField>())
                {
                    if (path == RepairPath.RepairDeadlineExceeded || cancellationToken.IsCancellationRequested ||
                        diagnosticTime.ElapsedMilliseconds >= DiagnosticBudgetMilliseconds)
                    {
                        complete = false;
                        break;
                    }
                    var result = RepairAmbiguityDiagnostic.Inspect(source, field, cancellationToken);
                    if (!result.Eligible)
                        continue;
                    diagnostics.Add(result);
                    complete &= result.Complete;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { complete = false; }
            finally { diagnosticTime.Stop(); }
        }
        var snapshot = diagnostics.Any(z => z.Eligible && z.Complete && z.Candidates.Length != 0)
            ? RepairEntityClone.CopyDecoded(source) : null;
        entries.Add(new(box, slot, source.Species, outcome, path, changes, diagnostics.ToArray(), complete)
            { PendingSource = snapshot });
        if (outcome == RepairBatchOutcome.Repaired) written++;
    }

    public RepairBatchProgress GetProgress()
    {
        var last = entries[^1];
        return new(entries.Count, totalSlots ?? entries.Count, written, last.Box, last.Slot, last.Outcome);
    }

    public RepairBatchReport Finish(int count, bool cancelled = false) => new(policy, count, entries.ToArray())
    {
        TotalSlots = totalSlots ?? entries.Count,
        Cancelled = cancelled,
    };
}
