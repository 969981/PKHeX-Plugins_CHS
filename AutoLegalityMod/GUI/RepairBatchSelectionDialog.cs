using System;
using System.Drawing;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins.GUI;

internal sealed class RepairBatchSelectionDialog : Form
{
    private readonly RepairBatchSelectionSession session;
    private readonly Func<SaveFile> currentSave;
    private readonly ListView list = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false };
    private readonly Button choose = new() { Text = "选择并预览 / Choose", AutoSize = true, Enabled = false };
    private readonly Button remove = new() { Text = "撤销选择 / Unstage", AutoSize = true, Enabled = false };
    private readonly Button apply = new() { Text = "统一提交 / Commit", AutoSize = true, Enabled = false };
    private readonly Label status = new() { Dock = DockStyle.Fill };
    internal bool CommitAttempted { get; private set; }
    internal RepairBatchSelectionResult? SelectionResult { get; private set; }

    internal RepairBatchSelectionDialog(RepairBatchSelectionSession session, Func<SaveFile> currentSave)
    {
        this.session = session;
        this.currentSave = currentSave;
        Text = "批量待选择个体 / Pending repair choices";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(820, 480);
        MinimumSize = new Size(600, 360);
        AutoScaleMode = AutoScaleMode.Dpi;
        ShowInTaskbar = false;
        list.Columns.Add("Box", 80); list.Columns.Add("Slot", 80);
        list.Columns.Add("Species", 110); list.Columns.Add("Path", 230); list.Columns.Add("Status", 190);
        foreach (var entry in session.Entries)
        {
            var item = new ListViewItem((entry.Box + 1).ToString()) { Tag = entry };
            item.SubItems.Add((entry.Slot + 1).ToString());
            item.SubItems.Add(entry.Species.ToString());
            item.SubItems.Add(entry.Path.ToString());
            item.SubItems.Add("待选择 / Pending");
            list.Items.Add(item);
        }
        list.SelectedIndexChanged += (_, _) => RefreshStatus();
        choose.Click += (_, _) => Choose();
        remove.Click += (_, _) =>
        {
            if (Selected is { } entry) session.Unstage(entry.Box, entry.Slot);
            RefreshStatus();
        };
        apply.Click += (_, _) => Apply();
        var close = new Button { Text = "取消 / Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        buttons.Controls.Add(close); buttons.Controls.Add(apply); buttons.Controls.Add(remove); buttons.Controls.Add(choose);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.Controls.Add(status, 0, 0); layout.Controls.Add(list, 0, 1); layout.Controls.Add(buttons, 0, 2);
        Controls.Add(layout);
        CancelButton = close;
        ActiveControl = close;
        RefreshStatus();
    }

    private RepairBatchEntry? Selected => list.SelectedItems.Count == 1 ? list.SelectedItems[0].Tag as RepairBatchEntry : null;

    private void RefreshStatus()
    {
        foreach (ListViewItem item in list.Items)
        {
            var entry = (RepairBatchEntry)item.Tag!;
            item.SubItems[4].Text = session.IsStaged(entry.Box, entry.Slot) ? "已暂存 / Staged" : "待选择 / Pending";
        }
        choose.Enabled = Selected is not null;
        remove.Enabled = Selected is { } e && session.IsStaged(e.Box, e.Slot);
        apply.Enabled = session.StagedCount > 0;
        status.Text = $"已暂存 / Staged: {session.StagedCount} / {list.Items.Count}\n" +
            "候选兼容不代表真实历史；统一提交前不会写入。 / No write until Commit.";
    }

    private void Choose()
    {
        if (Selected is not { } entry) return;
        var source = session.GetSource(entry.Box, entry.Slot);
        if (source is null) { MessageBox.Show(this, "盒位已变化或受保护 / Slot changed or protected.", Text); return; }
        using var picker = new RepairCandidateDialog(source, entry.Diagnostics);
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        if (!session.TryStage(entry.Box, entry.Slot, picker.SelectedField, picker.SelectedValue, out var delta))
        {
            MessageBox.Show(this, "候选已失效 / Candidate no longer valid.", Text);
            return;
        }
        using var preview = new RepairChangeDialog(RepairPath.ExplicitCandidate, delta!);
        if (preview.ShowDialog(this) != DialogResult.OK)
            session.Unstage(entry.Box, entry.Slot);
        RefreshStatus();
    }

    private void Apply()
    {
        if (session.StagedCount == 0 || MessageBox.Show(this,
            $"提交 {session.StagedCount} 个明确选择的候选？ / Commit staged choices?",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        CommitAttempted = true;
        var result = session.Commit(currentSave());
        SelectionResult = result;
        string failed = result.FailedBox is int box && result.FailedSlot is int slot ? $"\nBox {box + 1}, Slot {slot + 1}" : "";
        MessageBox.Show(this, $"最终保留写入 / Retained writes: {result.Written}/{result.Requested}\n已恢复 / Restored: {result.RolledBack} | 待核对 / Uncertain: {result.Uncertain}\n{result.Error}{failed}",
            Text, MessageBoxButtons.OK, result.Complete ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        // Even a partial write ends this UI session; re-scan before retry.
        DialogResult = DialogResult.OK;
        Close();
    }
}
