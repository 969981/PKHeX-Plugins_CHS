using System;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    private static bool ConfirmCandidateBatch(OTBatchPlan plan, string operation, out bool exportAfter)
    {
        exportAfter = false;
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
            Dock = DockStyle.Top, Height = plan.WorkflowSteps.Count > 0 ? 110 : 70,
            Text = $"有效个体：{plan.TotalCount}   拟修改：{plan.Changes.Count}   IV 调整：{plan.IVAdjustedCount}   受保护：{plan.ProtectedCount}\n" +
                   $"已匹配：{plan.UnchangedCount}   校验和错误：{plan.BadChecksumCount}   无候选：{plan.NoCandidateCount}   无变化：{plan.IdenticalCount}\n" +
                   "以下为候选差异；实际写入还会执行 PKHeX 格式验证。" +
                   (plan.WorkflowSteps.Count == 0 ? string.Empty : "\n组合步骤：" + string.Join("；", System.Linq.Enumerable.Select(plan.WorkflowSteps, z => $"{z.OperationId}: {z.ChangedSlots} 修改 / {z.SkippedSlots} 跳过")))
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
                BatchSkipReason.NonTargetChange => "候选含非目标字段变化",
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
        var export = new Button { Text = "导出预览", Width = 110 };
        export.Click += (_, _) =>
        {
            try { ExportBatchAudit(BatchAuditCore.Create(operation, ToCorePlan(plan))); }
            catch (Exception ex) { WinFormsUtil.Alert("预览报告生成失败：" + ex.Message); }
        };
        var auditAfter = new CheckBox { Text = "成功提交后导出实际报告", Width = 210, Height = 30 };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(commit);
        buttons.Controls.Add(export);
        buttons.Controls.Add(auditAfter);
        form.Controls.Add(grid);
        form.Controls.Add(detail);
        form.Controls.Add(buttons);
        form.Controls.Add(summary);
        form.AcceptButton = cancel;
        form.CancelButton = cancel;
        var owner = Form.ActiveForm;
        bool confirmed = (owner is null ? form.ShowDialog() : form.ShowDialog(owner)) == DialogResult.OK;
        exportAfter = confirmed && auditAfter.Checked;
        return confirmed;
    }

    private static void ExportBatchAudit(BatchAuditReport report)
    {
        using var dialog = new SaveFileDialog
        {
            Title = "导出批处理报告（包含训练家等修改字段）",
            Filter = "JSON 报告 (*.json)|*.json|CSV 报告 (*.csv)|*.csv",
            FileName = "CustomTools-" + report.Stage + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"),
            AddExtension = true, DefaultExt = "json", OverwritePrompt = true
        };
        if (dialog.ShowDialog() != DialogResult.OK)
            return;
        try { BatchAuditCore.Write(dialog.FileName, report); }
        catch (Exception ex) { WinFormsUtil.Alert("报告导出失败：" + ex.Message); }
    }
}
