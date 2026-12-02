using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PKHeX.Core;

namespace AutoModPlugins;

internal sealed record BatchWorkflow(string Name, IReadOnlyList<BatchPreset> Steps);
internal sealed record BatchWorkflowStepResult(string OperationId, int ChangedSlots, int SkippedSlots);

// Compose registered operations on a detached save. The returned plan is the
// net slot diff, not a list of writes to execute again on the active editor.
internal static class BatchWorkflowCore
{
    internal const string OperationId = "workflow.composite";
    internal const int MaxSteps = 16;

    internal static void Validate(BatchWorkflow workflow, SaveFile save)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        if (string.IsNullOrWhiteSpace(workflow.Name) || workflow.Name.Length > 128 ||
            workflow.Steps is null || workflow.Steps.Count is < 1 or > MaxSteps)
            throw new ArgumentException("Invalid workflow metadata.", nameof(workflow));
        if (!PKHeXCompatibilityCore.SupportsVerifiedSnapshotRollback(save))
            throw new NotSupportedException("Workflow requires verified full-save rollback.");
        foreach (var step in workflow.Steps)
        {
            var definition = BatchPresetCore.Validate(step);
            if (!definition.Supports(save))
                throw new NotSupportedException($"Unsupported workflow operation: {definition.Id}");
            _ = BatchPresetCore.ResolveScope(step.Scope, save);
        }
    }

    internal static BatchPlan Prepare(BatchWorkflow workflow, SaveFile snapshot,
        CancellationToken token, IProgress<int>? progress = null)
    {
        token.ThrowIfCancellationRequested();
        Validate(workflow, snapshot);
        var working = PKHeXCompatibilityCore.CreateBatchSnapshot(snapshot);
        if (!SnapshotStateCore.Matches(snapshot, working))
            throw new InvalidOperationException("Workflow snapshot mismatch.");
        var summaries = new List<BatchWorkflowStepResult>();
        var touched = new HashSet<int>();
        var diagnostics = new List<BatchSlotDiagnostic>();
        int capacity = snapshot.BoxCount * snapshot.BoxSlotCount;
        // Filters are evaluated against the state produced by the preceding step.
        foreach (var step in workflow.Steps)
        {
            token.ThrowIfCancellationRequested();
            var baseline = PKHeXCompatibilityCore.CreateBatchSnapshot(working);
            var plan = BatchPresetCore.Prepare(step, baseline, token);
            if (plan.Diagnostics.Any(z => z.Reason is BatchSkipReason.WrongFormat or
                BatchSkipReason.InvalidCandidateChecksum or BatchSkipReason.NonTargetChange))
                throw new InvalidOperationException($"Unsafe candidate in workflow step {step.OperationId}.");
            token.ThrowIfCancellationRequested();
            var result = BoxBatchCore.Execute(working, plan);
            if (result.Status != BatchWriteStatus.Applied)
                throw new InvalidOperationException($"Workflow step {step.OperationId}: {result.Status}: {result.Detail}");
            foreach (var change in plan.Changes)
                touched.Add(change.Index);
            diagnostics.AddRange(plan.Diagnostics);
            summaries.Add(new(step.OperationId, result.AppliedCount, plan.Diagnostics.Count));
            progress?.Report(capacity * summaries.Count / workflow.Steps.Count);
        }

        var changes = new List<BatchSlotChange>();
        int ivAdjusted = 0;
        // Rebuild the expected final state with exact slot writes only.
        // If any step also changed unrelated save state, fail closed.
        var reconstructed = PKHeXCompatibilityCore.CreateBatchSnapshot(snapshot);
        for (int i = 0; i < capacity; i++)
        {
            token.ThrowIfCancellationRequested();
            var original = snapshot.GetBoxSlotAtIndex(i);
            var candidate = working.GetBoxSlotAtIndex(i);
            if (original.Data.SequenceEqual(candidate.Data))
                continue;
            if (!touched.Contains(i) || snapshot.IsBoxSlotOverwriteProtected(i) ||
                candidate.GetType() != snapshot.PKMType || !candidate.ChecksumValid ||
                candidate.Species == 0 || !new LegalityAnalysis(candidate).Valid)
                throw new InvalidOperationException($"Workflow final validation failed at slot {i}.");
            changes.Add(new(i, original.Data.ToArray(), candidate.Clone()));
            if (!EntityEditCore.HasSameIVs(original, candidate))
                ivAdjusted++;
            reconstructed.SetBoxSlotAtIndex(candidate.Clone(), i, EntityImportSettings.None);
        }
        if (!SnapshotStateCore.Matches(working, reconstructed))
            throw new InvalidOperationException("Workflow contains side effects outside the net slot diff.");
        token.ThrowIfCancellationRequested();
        progress?.Report(capacity);
        return new BatchPlan(snapshot, changes, touched.Count, 0, 0, ivAdjusted, 0, 0, 0)
        {
            OperationId = OperationId,
            ImportSettings = EntityImportSettings.None,
            MutationPolicy = BatchMutationPolicy.Unrestricted,
            Diagnostics = diagnostics.AsReadOnly(),
            WorkflowSteps = summaries.AsReadOnly(),
            ExpectedFinalSnapshot = reconstructed,
        };
    }
}
