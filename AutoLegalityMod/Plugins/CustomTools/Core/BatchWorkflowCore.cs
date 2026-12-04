using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PKHeX.Core;

namespace AutoModPlugins;

internal sealed record BatchWorkflow(string Name, IReadOnlyList<BatchPreset> Steps, int SchemaVersion = 1);
internal sealed record BatchWorkflowStepResult(string OperationId, int ChangedSlots, int SkippedSlots, long ElapsedMilliseconds = 0);

// Compose registered operations on a detached save. The returned plan is the
// net slot diff, not a list of writes to execute again on the active editor.
internal static class BatchWorkflowCore
{
    internal const string OperationId = "workflow.composite";
    internal const int MaxSteps = 16;

    // Conservative built-in: no identity, tracker, shiny or explicit IV changes.
    // SmartStats may still set 0 Speed for its existing Trick Room policy.
    internal static BatchWorkflow CreateRecommendedBuild(SaveFile save)
    {
        var scope = new BatchPresetScope(SkipEggs: true, Legality: BatchLegalityFilter.Valid);
        BatchPreset[] candidates =
        [
            new(1, "智能努力值与性格", BatchOperationRegistry.SmartStats, new(), scope),
            new(1, "推荐招式", BatchOperationRegistry.RecommendedMoves, new(), scope),
            new(1, "重学技能", BatchOperationRegistry.RelearnMoves, new(), scope),
            new(1, "合法极限训练", BatchOperationRegistry.HyperTraining, new(PreserveLowAttackSpeed: true), scope),
        ];
        var workflow = new BatchWorkflow("合法非蛋推荐构筑", Array.AsReadOnly(candidates
            .Where(z => BatchOperationRegistry.Get(z.OperationId).Supports(save)).ToArray()));
        Validate(workflow, save);
        return workflow;
    }

    internal static void ValidateConfiguration(BatchWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        if (workflow.SchemaVersion != 1)
            throw new NotSupportedException($"Unsupported workflow schema: {workflow.SchemaVersion}");
        if (string.IsNullOrWhiteSpace(workflow.Name) || workflow.Name.Length > 128 ||
            workflow.Steps is null || workflow.Steps.Count is < 1 or > MaxSteps)
            throw new ArgumentException("Invalid workflow metadata.", nameof(workflow));
        foreach (var step in workflow.Steps)
            BatchPresetCore.Validate(step);
    }

    internal static void Validate(BatchWorkflow workflow, SaveFile save)
    {
        ValidateConfiguration(workflow);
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
        var diagnostics = new Dictionary<int, BatchSlotDiagnostic>();
        var eligible = new HashSet<int>();
        int capacity = snapshot.BoxCount * snapshot.BoxSlotCount;
        // Filters are evaluated against the state produced by the preceding step.
        foreach (var step in workflow.Steps)
        {
            token.ThrowIfCancellationRequested();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var baseline = PKHeXCompatibilityCore.CreateBatchSnapshot(working);
            // A composite workflow edits existing box slots, not imports.
            // Pinned Core defaults may adapt the handler, register Pokédex
            // entries and increment records. Those are not represented by
            // the final net slot diff, and can differ by the number of steps.
            // Use the identical no-import policy at every staging write and
            // at final commit. Keep the full-state comparison below intact.
            var plan = BatchPresetCore.Prepare(step, baseline, token) with
            {
                ImportSettings = EntityImportSettings.None,
            };
            if (plan.Diagnostics.Any(z => z.Reason is BatchSkipReason.WrongFormat or
                BatchSkipReason.InvalidCandidateChecksum or BatchSkipReason.NonTargetChange))
                throw new InvalidOperationException($"Unsafe candidate in workflow step {step.OperationId}.");
            token.ThrowIfCancellationRequested();
            var result = BoxBatchCore.Execute(working, plan);
            if (result.Status != BatchWriteStatus.Applied)
                throw new InvalidOperationException($"Workflow step {step.OperationId}: {result.Status}: {result.Detail}");
            foreach (var change in plan.Changes)
            {
                touched.Add(change.Index);
                eligible.Add(change.Index);
            }
            foreach (var diagnostic in plan.Diagnostics)
            {
                diagnostics[diagnostic.Index] = diagnostic;
                if (diagnostic.Reason is not (BatchSkipReason.OutsideScope or BatchSkipReason.BadChecksum))
                    eligible.Add(diagnostic.Index);
            }
            summaries.Add(new(step.OperationId, result.AppliedCount, plan.Diagnostics.Count, watch.ElapsedMilliseconds));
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
        foreach (var change in changes)
            diagnostics.Remove(change.Index);
        foreach (int index in touched.Except(changes.Select(z => z.Index)))
            diagnostics[index] = new(index, snapshot.GetBoxSlotAtIndex(index).Species, BatchSkipReason.Identical);
        var finalDiagnostics = diagnostics.Values.OrderBy(z => z.Index).ToArray();
        int Count(BatchSkipReason reason) => finalDiagnostics.Count(z => z.Reason == reason);
        return new BatchPlan(snapshot, changes, eligible.Count, Count(BatchSkipReason.AlreadyMatches),
            Count(BatchSkipReason.Protected), ivAdjusted, Count(BatchSkipReason.BadChecksum),
            Count(BatchSkipReason.NoCandidate), Count(BatchSkipReason.Identical))
        {
            OperationId = OperationId,
            ImportSettings = EntityImportSettings.None,
            MutationPolicy = BatchMutationPolicy.Unrestricted,
            Diagnostics = Array.AsReadOnly(finalDiagnostics),
            WorkflowSteps = summaries.AsReadOnly(),
            ExpectedFinalSnapshot = reconstructed,
        };
    }
}
