using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    internal sealed record OTSlotChange(int Index, byte[] Original, PKM Candidate);
    internal sealed record OTBatchPlan(SaveFile Snapshot, List<OTSlotChange> Changes,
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

    internal enum BatchCommitStatus { Applied, Conflict, SlotRollbackVerified, RollbackUnverified, PreflightFailed, SaveRollbackVerified }

    // The caller owns an isolated SaveFile clone. Never touch the active editor
    // save from this method; cancellation leaves only a discarded local plan.
    internal static OTBatchPlan PrepareOTBatch(SaveFile snapshot, TrainerData target, bool allowClosestIV,
        CancellationToken token, IProgress<int>? progress = null, Func<int, PKM, bool>? include = null)
        => PrepareCandidateBatch(snapshot, (source, context) => TryReplaceOT(source, target, context, allowClosestIV),
            token, progress, source => source.OriginalTrainerName == target.OT && source.TID16 == target.TID16 &&
                source.SID16 == target.SID16 && source.OriginalTrainerGender == target.Gender &&
                source.Language == target.Language, include: include);

    internal static OTBatchPlan PrepareCandidateBatch(SaveFile snapshot,
        Func<PKM, SaveFile, PKM?> compute, CancellationToken token,
        IProgress<int>? progress = null, Func<PKM, bool>? alreadyMatches = null,
        Func<int, PKM, bool>? include = null, EntityImportSettings? importSettings = null, BatchMutationPolicy mutationPolicy = BatchMutationPolicy.Unrestricted)
        => FromCorePlan(BoxBatchCore.PrepareCandidateBatch(snapshot, compute, token, progress, alreadyMatches, include, importSettings, mutationPolicy));

    private static OTBatchPlan FromCorePlan(BatchPlan plan)
        => new(plan.Snapshot, plan.Changes.Select(z => new OTSlotChange(z.Index, z.Original, z.Candidate)).ToList(),
            plan.TotalCount, plan.UnchangedCount, plan.ProtectedCount, plan.IVAdjustedCount,
            plan.BadChecksumCount, plan.NoCandidateCount, plan.IdenticalCount)
        { OperationId = plan.OperationId, ExpectedFinalSnapshot = plan.ExpectedFinalSnapshot, WorkflowSteps = plan.WorkflowSteps, OperationParameters = plan.OperationParameters, ImportSettings = plan.ImportSettings, Diagnostics = plan.Diagnostics, MutationPolicy = plan.MutationPolicy };

    private static BatchPlan ToCorePlan(OTBatchPlan plan)
        => new(plan.Snapshot, plan.Changes.Select(z => new BatchSlotChange(z.Index, z.Original, z.Candidate)).ToList(),
            plan.TotalCount, plan.UnchangedCount, plan.ProtectedCount, plan.IVAdjustedCount,
            plan.BadChecksumCount, plan.NoCandidateCount, plan.IdenticalCount)
        { OperationId = plan.OperationId, ExpectedFinalSnapshot = plan.ExpectedFinalSnapshot, WorkflowSteps = plan.WorkflowSteps, OperationParameters = plan.OperationParameters, ImportSettings = plan.ImportSettings, Diagnostics = plan.Diagnostics, MutationPolicy = plan.MutationPolicy };

    internal static bool TryCommitOTBatch(SaveFile active, OTBatchPlan plan)
        => CommitCandidateBatch(active, plan, out _) == BatchCommitStatus.Applied;

    internal static BatchCommitStatus CommitCandidateBatch(SaveFile active, OTBatchPlan plan,
        out string? detail, Action<SaveFile, PKM, int>? writer = null)
        => (BatchCommitStatus)BoxBatchCore.CommitCandidateBatch(active, ToCorePlan(plan), out detail, writer);

    private bool ConfirmAndCommitCandidateBatch(SaveFile active, OTBatchPlan plan, string operation)
    {
        if (!ConfirmCandidateBatch(plan, operation, out var exportAfter))
            return false;
        if (!ReferenceEquals(SaveFileEditor.SAV, active))
        {
            WinFormsUtil.Alert("活动存档已变化，未提交本次结果。");
            return false;
        }
        var result = CommitWithHistory(active, plan, operation);
        var status = (BatchCommitStatus)result.Batch.Status;
        var detail = result.Batch.Detail;
        if (status == BatchCommitStatus.Applied)
        {
            if (result.HistoryDetail is not null)
                WinFormsUtil.Alert(result.HistoryDetail);
            if (exportAfter)
            {
                try { ExportBatchAudit(BatchAuditCore.Create(operation, ToCorePlan(plan), active)); }
                catch (Exception ex) { WinFormsUtil.Alert("修改已提交，但实际写入报告生成失败：" + ex.Message); }
            }
            return true;
        }
        if (status == BatchCommitStatus.Conflict)
        {
            WinFormsUtil.Alert("存档或待修改槽位已变化，未提交本次结果，请重新执行。");
            return false;
        }
        if (status == BatchCommitStatus.PreflightFailed)
        {
            WinFormsUtil.Alert("预写入验证失败，未修改活动存档：" + detail);
            return false;
        }
        SaveFileEditor.ReloadSlots();
        if (status == BatchCommitStatus.SaveRollbackVerified)
        {
            WinFormsUtil.Alert("写入失败，已恢复存档快照并验证序列化数据和槽位，编辑状态已恢复。请检查后再保存。\n" + detail);
            return false;
        }
        WinFormsUtil.Alert(status == BatchCommitStatus.SlotRollbackVerified
            ? "写入失败，已验证尝试写入的槽位恢复原样；图鉴等附带状态未保证恢复。请检查存档。\n" + detail
            : "写入失败，无法确认所有槽位已恢复。请不要覆盖原始存档，重新载入备份检查。\n" + detail);
        return false;
    }

    private OTBatchPlan? ShowOTBatchProgress(SaveFile active, TrainerData target, bool allowClosestIV)
    {
        var scope = SelectBatchScope(active, "自ID");
        if (scope is null || !ReferenceEquals(SaveFileEditor.SAV, active))
            return null;
        return ShowCandidateBatchProgress(active, "自ID", (snapshot, token, progress) =>
            snapshot.Generation < 3
                ? PrepareOTBatch(snapshot, target, allowClosestIV, token, progress, scope.Includes)
                : FromCorePlan(BatchOperationRegistry.Get(BatchOperationRegistry.TrainerReplace).Prepare(snapshot,
                    new(Trainer: new(target.OT, target.TID16, target.SID16, (byte)target.Gender, target.Language),
                        AllowClosestIV: allowClosestIV), token, progress, scope.Includes)));
    }

    private int? RunRegisteredBatch(SaveFile active, string operationId, BatchOperationParameters parameters,
        Func<int, PKM, bool>? include = null, string? displayName = null)
    {
        var definition = BatchOperationRegistry.Get(operationId);
        string label = displayName ?? definition.DisplayName;
        try { _ = definition.Bind(active, parameters); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            WinFormsUtil.Alert("批处理参数或格式不支持：" + ex.Message);
            return null;
        }
        if (include is null)
        {
            var scope = SelectBatchScope(active, label);
            if (scope is null)
                return null;
            include = scope.Includes;
        }
        if (!ReferenceEquals(SaveFileEditor.SAV, active))
            return null;
        var plan = ShowCandidateBatchProgress(active, label, (snapshot, token, progress) =>
            FromCorePlan(definition.Prepare(snapshot, parameters, token, progress, include)));
        if (plan is null || !ConfirmAndCommitCandidateBatch(active, plan, label))
            return null;
        return plan.Changes.Count;
    }

    private int? RunStagedCandidateBatch(SaveFile active, string operation, Func<PKM, SaveFile, PKM?> compute, Func<int, PKM, bool>? include = null, EntityImportSettings? importSettings = null, BatchMutationPolicy mutationPolicy = BatchMutationPolicy.Unrestricted)
    {
        // Date editing already provides its own range selector.
        if (include is null)
        {
            var scope = SelectBatchScope(active, operation);
            if (scope is null)
                return null;
            include = scope.Includes;
        }
        if (!ReferenceEquals(SaveFileEditor.SAV, active))
            return null;
        var plan = ShowCandidateBatchProgress(active, operation, (snapshot, token, progress) =>
            PrepareCandidateBatch(snapshot, compute, token, progress, include: include, importSettings: importSettings, mutationPolicy: mutationPolicy));
        if (plan is null)
            return null;
        if (!ConfirmAndCommitCandidateBatch(active, plan, operation))
            return null;
        return plan.Changes.Count;
    }

    private static OTBatchPlan? ShowCandidateBatchProgress(SaveFile active, string operation,
        Func<SaveFile, CancellationToken, IProgress<int>, OTBatchPlan> prepare)
    {
        SaveFile snapshot;
        try { snapshot = PKHeXCompatibilityCore.CreateBatchSnapshot(active); }
        catch (Exception ex)
        {
            WinFormsUtil.Alert("无法创建独立存档快照，未执行操作：" + ex.Message);
            return null;
        }
        int capacity = snapshot.BoxCount * snapshot.BoxSlotCount;
        using var cancellation = new CancellationTokenSource();
        using var dialog = new Form
        {
            Text = operation + "候选计算",
            Width = 450, Height = 180,
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false
        };
        var label = new Label { Left = 16, Top = 16, Width = 400, Height = 25, Text = "准备候选计算…" };
        var bar = new ProgressBar { Left = 16, Top = 45, Width = 400, Height = 24, Maximum = Math.Max(1, capacity) };
        var cancel = new Button { Left = 326, Top = 82, Width = 90, Text = "取消" };
        dialog.Controls.AddRange([label, bar, cancel]);
        dialog.CancelButton = cancel;
        bool finished = false;
        OTBatchPlan? plan = null;
        Exception? failure = null;
        void RequestCancel()
        {
            cancellation.Cancel();
            cancel.Enabled = false;
            label.Text = "正在取消，当前候选完成后停止；不会写入存档。";
        }
        cancel.Click += (_, _) => RequestCancel();
        dialog.FormClosing += (_, e) =>
        {
            if (finished)
                return;
            e.Cancel = true;
            RequestCancel();
        };
        dialog.Shown += async (_, _) =>
        {
            // Progress<T> captures the WinForms UI synchronization context.
            var progress = new Progress<int>(value =>
            {
                if (finished || cancellation.IsCancellationRequested || dialog.IsDisposed)
                    return;
                bar.Value = Math.Min(value, bar.Maximum);
                label.Text = $"已扫描槽位 {value}/{capacity}，正在计算候选…";
            });
            try
            {
                plan = await Task.Run(() => prepare(snapshot, cancellation.Token, progress), cancellation.Token);
                if (cancellation.IsCancellationRequested)
                    plan = null;
            }
            catch (OperationCanceledException)
            {
                plan = null;
            }
            catch (Exception ex)
            {
                failure = ex;
                plan = null;
            }
            finally
            {
                finished = true;
                dialog.Close();
            }
        };
        var owner = Form.ActiveForm;
        if (owner is null)
            dialog.ShowDialog();
        else
            dialog.ShowDialog(owner);
        if (failure is not null)
            WinFormsUtil.Alert(operation + "候选计算失败，未写入存档：" + failure.Message);
        return plan;
    }
}
