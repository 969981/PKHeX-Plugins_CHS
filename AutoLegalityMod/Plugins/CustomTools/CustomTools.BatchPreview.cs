using System;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    private static bool ConfirmCandidateBatch(OTBatchPlan plan, string operation)
    {
        if (plan.Changes.Count == 0 && plan.Diagnostics.Count == 0)
            return true;
        using var form = new Form
        {
            Text = operation + " — 修改预览",
            Width = 1050, Height = 650, StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false, ShowInTaskbar = false
        };
        var summary = new Label
        {
            Dock = DockStyle.Top, Height = 70,
            Text = $"有效个体：{plan.TotalCount}   拟修改：{plan.Changes.Count}   IV 调整：{plan.IVAdjustedCount}   受保护：{plan.ProtectedCount}\n" +
                   $"已匹配：{plan.UnchangedCount}   校验和错误：{plan.BadChecksumCount}   无候选：{plan.NoCandidateCount}   无变化：{plan.IdenticalCount}\n" +
                   "以下为候选差异；实际写入还会执行 PKHeX 格式验证。"
        };
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None
        };
        grid.Columns.Add("slot", "盒子 / 槽位");
        grid.Columns.Add("entity", "宝可梦");
        grid.Columns.Add("fields", "字段差异 / 跳过原因");
        grid.Columns[0].Width = 100;
        grid.Columns[1].Width = 155;
        grid.Columns[2].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        var detail = new TextBox
        {
            Dock = DockStyle.Bottom, Height = 160, Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Vertical
        };
        foreach (var change in plan.Changes)
        {
            var source = plan.Snapshot.GetBoxSlotAtIndex(change.Index);
            var diff = BatchFieldDiff.Describe(source, change.Candidate);
            int box = change.Index / plan.Snapshot.BoxSlotCount + 1;
            int slot = change.Index % plan.Snapshot.BoxSlotCount + 1;
            int row = grid.Rows.Add($"{box} / {slot}", $"#{source.Species} {source.Nickname}", string.Join("；", diff));
            grid.Rows[row].Tag = string.Join(Environment.NewLine, diff);
        }
        foreach (var skipped in plan.Diagnostics)
        {
            int box = skipped.Index / plan.Snapshot.BoxSlotCount + 1;
            int slot = skipped.Index % plan.Snapshot.BoxSlotCount + 1;
            var reason = skipped.Reason switch
            {
                BatchSkipReason.OutsideScope => "范围或过滤条件不匹配",
                BatchSkipReason.BadChecksum => "原始校验和错误",
                BatchSkipReason.Protected => "受保护槽位",
                BatchSkipReason.AlreadyMatches => "已匹配目标",
                BatchSkipReason.NoCandidate => "未生成候选",
                BatchSkipReason.WrongFormat => "候选格式不匹配",
                BatchSkipReason.InvalidCandidateChecksum => "候选校验和错误",
                BatchSkipReason.Identical => "候选无变化",
                _ => skipped.Reason.ToString()
            };
            int row = grid.Rows.Add($"{box} / {slot}", $"#{skipped.Species}", "跳过：" + reason);
            grid.Rows[row].Tag = reason;
        }
        grid.SelectionChanged += (_, _) => detail.Text = grid.CurrentRow?.Tag as string ?? string.Empty;
        if (grid.Rows.Count != 0)
            detail.Text = grid.Rows[0].Tag as string ?? string.Empty;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft };
        var cancel = new Button { Text = "取消", Width = 100, DialogResult = DialogResult.Cancel };
        var commit = new Button { Text = "确认提交", Width = 110, DialogResult = DialogResult.OK };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(commit);
        form.Controls.Add(grid);
        form.Controls.Add(detail);
        form.Controls.Add(buttons);
        form.Controls.Add(summary);
        form.AcceptButton = cancel;
        form.CancelButton = cancel;
        var owner = Form.ActiveForm;
        return (owner is null ? form.ShowDialog() : form.ShowDialog(owner)) == DialogResult.OK;
    }
}
