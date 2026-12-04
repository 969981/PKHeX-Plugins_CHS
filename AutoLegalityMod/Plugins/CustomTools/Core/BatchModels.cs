using System.Collections.Generic;
using PKHeX.Core;

namespace AutoModPlugins;

internal sealed record BatchSlotChange(int Index, byte[] Original, PKM Candidate);

internal enum BatchSkipReason
{
    OutsideScope, BadChecksum, Protected, AlreadyMatches, NoCandidate,
    WrongFormat, InvalidCandidateChecksum, Identical, NonTargetChange
}

internal sealed record BatchSlotDiagnostic(int Index, ushort Species, BatchSkipReason Reason);

internal sealed record BatchPlan(SaveFile Snapshot, List<BatchSlotChange> Changes,
    int TotalCount, int UnchangedCount, int ProtectedCount, int IVAdjustedCount,
    int BadChecksumCount, int NoCandidateCount, int IdenticalCount)
{
    public string? OperationId { get; init; }
    public SaveFile? ExpectedFinalSnapshot { get; init; }
    public IReadOnlyList<BatchWorkflowStepResult> WorkflowSteps { get; init; } = [];
    public BatchOperationParameters? OperationParameters { get; init; }
    public EntityImportSettings? ImportSettings { get; init; }
    public BatchMutationPolicy MutationPolicy { get; init; }
    public IReadOnlyList<BatchSlotDiagnostic> Diagnostics { get; init; } = [];
    public int UnresolvedCount => NoCandidateCount + IdenticalCount;
}

internal enum BatchWriteStatus
{
    Applied, Conflict, SlotRollbackVerified, RollbackUnverified, PreflightFailed, SaveRollbackVerified
}

internal sealed record BatchResult(BatchWriteStatus Status, string? Detail, int AppliedCount);
