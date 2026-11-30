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
        public int UnresolvedCount => NoCandidateCount + IdenticalCount;
    }

    internal enum BatchCommitStatus { Applied, Conflict, SlotRollbackVerified, RollbackUnverified }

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
            if (!source.ChecksumValid)
            {
                badChecksum++;
                continue;
            }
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
            if (candidate is null)
            {
                noCandidate++;
                continue;
            }
            if (candidate.Data.SequenceEqual(original))
            {
                identical++;
                continue;
            }
            changes.Add(new OTSlotChange(i, original, candidate));
            if (!HasSameIVs(source, candidate))
                ivAdjusted++;
        }
        token.ThrowIfCancellationRequested();
        progress?.Report(capacity);
        return new OTBatchPlan(snapshot, changes, total, unchanged, locked, ivAdjusted,
            badChecksum, noCandidate, identical);
    }

    // UI-thread-only commit. Preflight every planned slot before the first
    // write; a stale source or newly protected slot rejects the entire plan.
    internal static bool TryCommitOTBatch(SaveFile active, OTBatchPlan plan)
        => CommitCandidateBatch(active, plan, out _) == BatchCommitStatus.Applied;

    // Restore slot contents if the writer throws, including the attempted
    // slot. This does not claim to undo other SaveFile side effects (Dex,
    // records, dirty state). Keep those limitations visible to the user.
    internal static BatchCommitStatus CommitCandidateBatch(SaveFile active, OTBatchPlan plan,
        out string? detail, Action<SaveFile, PKM, int>? writer = null)
    {
        detail = null;
        var snapshot = plan.Snapshot;
        if (active.GetType() != snapshot.GetType() || active.Version != snapshot.Version ||
            active.ID32 != snapshot.ID32 || active.OT != snapshot.OT ||
            active.Language != snapshot.Language || active.Gender != snapshot.Gender ||
            active.BoxCount != snapshot.BoxCount || active.BoxSlotCount != snapshot.BoxSlotCount)
            return BatchCommitStatus.Conflict;
        var originals = new List<PKM>(plan.Changes.Count);
        foreach (var change in plan.Changes)
        {
            if (active.IsBoxSlotOverwriteProtected(change.Index) ||
                change.Candidate.GetType() != active.PKMType)
                return BatchCommitStatus.Conflict;
            var current = active.GetBoxSlotAtIndex(change.Index);
            if (!current.Data.SequenceEqual(change.Original))
                return BatchCommitStatus.Conflict;
            originals.Add(current.Clone());
        }
        writer ??= static (save, pk, index) => save.SetBoxSlotAtIndex(pk, index);
        int attempted = 0;
        try
        {
            foreach (var change in plan.Changes)
            {
                attempted++;
                writer(active, change.Candidate.Clone(), change.Index);
            }
            return BatchCommitStatus.Applied;
        }
        catch (Exception ex)
        {
            detail = ex.Message;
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
            return restored ? BatchCommitStatus.SlotRollbackVerified : BatchCommitStatus.RollbackUnverified;
        }
    }

    private static bool ConfirmCandidateBatch(OTBatchPlan plan, string operation)
    {
        if (plan.Changes.Count == 0)
            return true;
        string sample = string.Join("\n", plan.Changes.Take(8).Select(change =>
        {
            var source = plan.Snapshot.GetBoxSlotAtIndex(change.Index);
            var candidate = change.Candidate;
            int box = change.Index / plan.Snapshot.BoxSlotCount + 1;
            int slot = change.Index % plan.Snapshot.BoxSlotCount + 1;
            return $"盒{box} 槽{slot}：{candidate.Nickname} (#{candidate.Species})" +
                (HasSameIVs(source, candidate) ? "" :
                    $" IV {source.IV_HP}/{source.IV_ATK}/{source.IV_DEF}/{source.IV_SPA}/{source.IV_SPD}/{source.IV_SPE}" +
                    $" → {candidate.IV_HP}/{candidate.IV_ATK}/{candidate.IV_DEF}/{candidate.IV_SPA}/{candidate.IV_SPD}/{candidate.IV_SPE}");
        }));
        var answer = MessageBox.Show(
            $"有效个体：{plan.TotalCount}\n拟修改：{plan.Changes.Count}（其中 IV 调整：{plan.IVAdjustedCount}）\n" +
            $"已匹配：{plan.UnchangedCount}\n受保护：{plan.ProtectedCount}\n校验和错误：{plan.BadChecksumCount}\n" +
            $"未返回候选：{plan.NoCandidateCount}\n候选未变化：{plan.IdenticalCount}\n\n" +
            $"前 {Math.Min(8, plan.Changes.Count)} 项修改预览：\n{sample}\n\n是否提交全部拟修改槽位？",
            operation + "修改预览", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        return answer == DialogResult.Yes;
    }

    private bool ConfirmAndCommitCandidateBatch(SaveFile active, OTBatchPlan plan, string operation)
    {
        if (!ConfirmCandidateBatch(plan, operation))
            return false;
        if (!ReferenceEquals(SaveFileEditor.SAV, active))
        {
            WinFormsUtil.Alert("活动存档已变化，未提交本次结果。");
            return false;
        }
        var status = CommitCandidateBatch(active, plan, out var detail);
        if (status == BatchCommitStatus.Applied)
            return true;
        if (status == BatchCommitStatus.Conflict)
        {
            WinFormsUtil.Alert("存档或待修改槽位已变化，未提交本次结果，请重新执行。");
            return false;
        }
        SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert(status == BatchCommitStatus.SlotRollbackVerified
            ? "写入失败，已验证尝试写入的槽位恢复原样；图鉴等附带状态未保证恢复。请检查存档。\n" + detail
            : "写入失败，无法确认所有槽位已恢复。请不要覆盖原始存档，重新载入备份检查。\n" + detail);
        return false;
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
        if (!ConfirmAndCommitCandidateBatch(active, plan, operation))
            return null;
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
