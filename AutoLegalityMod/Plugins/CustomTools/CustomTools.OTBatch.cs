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
        int TotalCount, int UnchangedCount, int ProtectedCount, int IVAdjustedCount);

    // The caller owns an isolated SaveFile clone. Never touch the active editor
    // save from this method; cancellation leaves only a discarded local plan.
    internal static OTBatchPlan PrepareOTBatch(SaveFile snapshot, TrainerData target, bool allowClosestIV,
        CancellationToken token, IProgress<int>? progress = null)
        => PrepareCandidateBatch(snapshot, (source, context) => TryReplaceOT(source, target, context, allowClosestIV),
            token, progress, source => source.OriginalTrainerName == target.OT && source.TID16 == target.TID16 &&
                source.SID16 == target.SID16 && source.OriginalTrainerGender == target.Gender &&
                source.Language == target.Language);

    internal static OTBatchPlan PrepareCandidateBatch(SaveFile snapshot,
        Func<PKM, SaveFile, PKM?> compute, CancellationToken token,
        IProgress<int>? progress = null, Func<PKM, bool>? alreadyMatches = null)
    {
        token.ThrowIfCancellationRequested();
        var changes = new List<OTSlotChange>();
        int total = 0, unchanged = 0, locked = 0, ivAdjusted = 0;
        int capacity = snapshot.BoxCount * snapshot.BoxSlotCount;
        for (int i = 0; i < capacity; i++)
        {
            token.ThrowIfCancellationRequested();
            if ((i & 15) == 0)
                progress?.Report(i);
            var source = snapshot.GetBoxSlotAtIndex(i);
            if (source.Species == 0 || !source.ChecksumValid)
                continue;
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
            var candidate = compute(source, snapshot);
            token.ThrowIfCancellationRequested();
            if (candidate is null || candidate.Data.SequenceEqual(original))
                continue;
            changes.Add(new OTSlotChange(i, original, candidate));
            if (!HasSameIVs(source, candidate))
                ivAdjusted++;
        }
        token.ThrowIfCancellationRequested();
        progress?.Report(capacity);
        return new OTBatchPlan(snapshot, changes, total, unchanged, locked, ivAdjusted);
    }

    // UI-thread-only commit. Preflight every planned slot before the first
    // write; a stale source or newly protected slot rejects the entire plan.
    internal static bool TryCommitOTBatch(SaveFile active, OTBatchPlan plan)
    {
        var snapshot = plan.Snapshot;
        if (active.GetType() != snapshot.GetType() || active.Version != snapshot.Version ||
            active.ID32 != snapshot.ID32 || active.OT != snapshot.OT ||
            active.Language != snapshot.Language || active.Gender != snapshot.Gender ||
            active.BoxCount != snapshot.BoxCount || active.BoxSlotCount != snapshot.BoxSlotCount)
            return false;
        foreach (var change in plan.Changes)
        {
            if (active.IsBoxSlotOverwriteProtected(change.Index) ||
                !active.GetBoxSlotAtIndex(change.Index).Data.SequenceEqual(change.Original))
                return false;
        }
        foreach (var change in plan.Changes)
            active.SetBoxSlotAtIndex(change.Candidate.Clone(), change.Index);
        return true;
    }

    private static OTBatchPlan? ShowOTBatchProgress(SaveFile active, TrainerData target, bool allowClosestIV)
        => ShowCandidateBatchProgress(active, "自ID", (snapshot, token, progress) =>
            PrepareOTBatch(snapshot, target, allowClosestIV, token, progress));

    private int? RunStagedCandidateBatch(SaveFile active, string operation, Func<PKM, SaveFile, PKM?> compute)
    {
        var plan = ShowCandidateBatchProgress(active, operation, (snapshot, token, progress) =>
            PrepareCandidateBatch(snapshot, compute, token, progress));
        if (plan is null)
            return null;
        if (!ReferenceEquals(SaveFileEditor.SAV, active) || !TryCommitOTBatch(active, plan))
        {
            WinFormsUtil.Alert("存档或待修改槽位已变化，未提交本次结果，请重新执行。");
            return null;
        }
        return plan.Changes.Count;
    }

    private static OTBatchPlan? ShowCandidateBatchProgress(SaveFile active, string operation,
        Func<SaveFile, CancellationToken, IProgress<int>, OTBatchPlan> prepare)
    {
        SaveFile snapshot;
        try { snapshot = active.Clone(); }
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
