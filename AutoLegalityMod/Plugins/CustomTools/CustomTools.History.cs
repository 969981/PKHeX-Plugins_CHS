using System;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    private SaveFile? historyOwner;
    private UndoRedoCore? batchHistory;

    public override void NotifySaveLoaded()
    {
        batchHistory?.Clear();
        batchHistory = null;
        historyOwner = null;
        base.NotifySaveLoaded();
    }

    private UndoRedoCore? GetBatchHistory(SaveFile active)
    {
        if (!ReferenceEquals(historyOwner, active))
        {
            batchHistory?.Clear();
            batchHistory = null;
            historyOwner = active;
        }
        if (!PKHeXCompatibilityCore.SupportsVerifiedSnapshotRollback(active))
            return null;
        return batchHistory ??= new UndoRedoCore(active);
    }

    private HistoryCommitResult CommitWithHistory(SaveFile active, OTBatchPlan plan, string operation)
    {
        var history = GetBatchHistory(active);
        if (history is not null)
            return history.Execute(active, ToCorePlan(plan), operation);
        if (plan.ExpectedFinalSnapshot is not null)
            return new(new(BatchWriteStatus.PreflightFailed, "组合工作流必须支持完整撤销历史。", 0), false);
        // Preserve the established staged transaction on unsupported formats.
        var batch = BoxBatchCore.Execute(active, ToCorePlan(plan));
        return new(batch, false, batch.Status == BatchWriteStatus.Applied && batch.AppliedCount > 0
            ? "修改已提交；此存档格式暂不支持完整撤销历史。" : null);
    }

    private void AddBatchHistoryMenu(ToolStripMenuItem parent)
    {
        var group = new ToolStripMenuItem("Batch History") { Name = "Menu_CustomToolsHistory" };
        var undo = new ToolStripMenuItem("Undo Last Batch") { Name = "Menu_CustomToolsUndo" };
        var redo = new ToolStripMenuItem("Redo Last Batch") { Name = "Menu_CustomToolsRedo" };
        var show = new ToolStripMenuItem("View Batch History") { Name = "Menu_CustomToolsViewHistory" };
        var clear = new ToolStripMenuItem("Clear Batch History") { Name = "Menu_CustomToolsClearHistory" };
        undo.Click += (_, _) => MoveBatchHistory(SaveFileEditor.SAV, false);
        redo.Click += (_, _) => MoveBatchHistory(SaveFileEditor.SAV, true);
        show.Click += (_, _) => ShowBatchHistory();
        clear.Click += (_, _) =>
        {
            var active = SaveFileEditor.SAV;
            var history = GetBatchHistory(active);
            if (history is null)
                return;
            if (MessageBox.Show("清空本次会话的撤销与重做记录？不会修改存档。", "批处理历史",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes &&
                ReferenceEquals(SaveFileEditor.SAV, active) && ReferenceEquals(GetBatchHistory(active), history))
                history.Clear();
        };
        group.DropDownOpening += (_, _) =>
        {
            var history = GetBatchHistory(SaveFileEditor.SAV);
            undo.Enabled = history?.UndoCount > 0;
            redo.Enabled = history?.RedoCount > 0;
            clear.Enabled = undo.Enabled || redo.Enabled;
        };
        group.DropDownItems.AddRange([undo, redo, show, new ToolStripSeparator(), clear]);
        parent.DropDownItems.Add(group);
    }

    private bool MoveBatchHistory(SaveFile active, bool redo)
    {
        if (!ReferenceEquals(SaveFileEditor.SAV, active))
            return false;
        var history = GetBatchHistory(active);
        var entry = redo ? history?.NextRedo : history?.NextUndo;
        if (entry is null || history is null)
            return false;
        string action = redo ? "重做" : "撤销";
        if (MessageBox.Show($"确认{action}「{entry.Operation}」？\n涉及 {entry.ChangedSlots} 个槽位。\n" +
            "仅恢复当前存档中的事务数据；请先处理尚未写入槽位的个体编辑。",
            action, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return false;
        if (!ReferenceEquals(SaveFileEditor.SAV, active) || !ReferenceEquals(GetBatchHistory(active), history) ||
            !ReferenceEquals(redo ? history.NextRedo : history.NextUndo, entry))
            return false;

        var result = redo ? history.Redo(active) : history.Undo(active);
        if (result.Status == HistoryStatus.Applied)
        {
            SaveFileEditor.ReloadSlots();
            return true;
        }
        if (result.Status == HistoryStatus.RollbackUnverified)
        {
            SaveFileEditor.ReloadSlots();
            WinFormsUtil.Alert("历史恢复失败，无法确认存档完整性。请不要覆盖原始存档，重新载入备份。\n" + result.Detail);
        }
        else if (result.Status == HistoryStatus.Conflict)
            WinFormsUtil.Alert("存档在批处理之外发生了修改，为保护新数据，未执行" + action + "。");
        else
            WinFormsUtil.Alert(action + "未完成：" + result.Status + "\n" + result.Detail);
        return false;
    }

    private void ShowBatchHistory()
    {
        var active = SaveFileEditor.SAV;
        var history = GetBatchHistory(active);
        if (history is null)
        {
            WinFormsUtil.Alert("此存档格式暂不支持完整撤销历史。");
            return;
        }
        using var form = new Form
        {
            Text = "批处理历史", Width = 770, Height = 460,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false, ShowInTaskbar = false
        };
        var summary = new Label { Dock = DockStyle.Top, Height = 54 };
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect
        };
        grid.Columns.Add("state", "状态");
        grid.Columns.Add("operation", "操作");
        grid.Columns.Add("id", "操作 ID");
        grid.Columns.Add("count", "槽位数");
        grid.Columns.Add("time", "时间");
        grid.Columns.Add("size", "快照 MiB（估算）");
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft };
        var close = new Button { Text = "关闭", Width = 100, DialogResult = DialogResult.Cancel };
        var undo = new Button { Text = "撤销", Width = 100 };
        var redo = new Button { Text = "重做", Width = 100 };
        buttons.Controls.AddRange([close, redo, undo]);
        form.Controls.Add(grid);
        form.Controls.Add(buttons);
        form.Controls.Add(summary);
        form.CancelButton = close;
        form.AcceptButton = close;

        void RefreshHistory()
        {
            if (!ReferenceEquals(SaveFileEditor.SAV, active) || !ReferenceEquals(GetBatchHistory(active), history))
            {
                form.Close();
                return;
            }
            grid.Rows.Clear();
            foreach (var item in history.GetEntries(false))
                grid.Rows.Add("可撤销", item.Operation, item.OperationId ?? "—", item.ChangedSlots, item.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
                    (item.EstimatedBytes / (1024d * 1024)).ToString("F2"));
            foreach (var item in history.GetEntries(true))
                grid.Rows.Add("可重做", item.Operation, item.OperationId ?? "—", item.ChangedSlots, item.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
                    (item.EstimatedBytes / (1024d * 1024)).ToString("F2"));
            summary.Text = $"可撤销：{history.UndoCount}    可重做：{history.RedoCount}    快照估算：{history.EstimatedBytes / (1024d * 1024):F2} MiB\n" +
                "仅当前会话有效；其他存档修改可能使历史失效。";
            undo.Enabled = history.UndoCount > 0;
            redo.Enabled = history.RedoCount > 0;
        }
        undo.Click += (_, _) => { MoveBatchHistory(active, false); RefreshHistory(); };
        redo.Click += (_, _) => { MoveBatchHistory(active, true); RefreshHistory(); };
        RefreshHistory();
        var owner = Form.ActiveForm;
        if (owner is null)
            form.ShowDialog();
        else
            form.ShowDialog(owner);
    }
}
