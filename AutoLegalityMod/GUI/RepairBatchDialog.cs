using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins.GUI;

/// <summary>Post-write summary, not a preview or rollback dialog.</summary>
internal sealed class RepairBatchDialog : Form
{
    internal bool SelectionAttempted { get; private set; }

    internal RepairBatchDialog(SaveFile save, RepairBatchReport report, Func<SaveFile> currentSave)
    {
        Text = "批量合法化结果 / Batch repair results";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(820, 540);
        MinimumSize = new Size(560, 360);
        AutoScaleMode = AutoScaleMode.Dpi;
        ShowInTaskbar = false;
        MinimizeBox = false;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 195));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        var summary = new Label { Dock = DockStyle.Fill, Text =
            $"策略 / Policy: {report.Policy} | 有效范围 / Valid scope: {report.ValidScope}\n" +
            $"已扫描 / Processed: {report.ProcessedSlots}/{report.TotalSlots} | 未处理 / Unprocessed: {report.UnprocessedSlots} | 取消 / Cancelled: {report.Cancelled} | 超时 / Deadline: {report.DeadlineExceeded}\n" +
            $"已写入 / Repaired: {report.Repaired} (Local: {report.LocalRepaired}, Regen: {report.Regenerated}) | Failed: {report.Failed}\n" +
            $"待人工选择 / Awaiting choice: {report.AwaitingSelection} | 其他未修复 / Other unresolved: {report.UnresolvedWithoutSelection}\n" +
            $"Already legal: {report.AlreadyLegal} | Empty: {report.Empty} | Protected: {report.Protected}\n" +
            $"Ambiguous: {report.Ambiguous} | Incomplete diagnostics: {report.IncompleteDiagnostics} | PID: {report.PIDChanged} | EC: {report.ECChanged}\n" +
            "已完成的写入已保留；取消或关闭不撤销。 / Completed writes retained; cancellation or closing does not undo." };
        var text = new StringBuilder();
        if (report.Interruption is { } interruption)
        {
            summary.Text += "\n操作中断 / Interrupted; inspect report.";
            text.AppendLine(interruption);
        }
        if (report.HasUncertainWrite)
            text.AppendLine($"Uncertain write: Box {report.UncertainWriteBox + 1}, Slot {report.UncertainWriteSlot + 1}");
        foreach (var entry in report.Entries)
        {
            if (entry.Outcome is RepairBatchOutcome.Empty or RepairBatchOutcome.AlreadyLegal)
                continue;
            text.AppendLine($"Box {entry.Box + 1}, Slot {entry.Slot + 1} | #{entry.Species} | {entry.Outcome} | {entry.Path}");
            if (entry.Changes is { } changes)
                foreach (var field in changes.Fields)
                    text.AppendLine($"  {field.Field}: {field.Before} → {field.After}");
            foreach (var diagnostic in entry.Diagnostics)
            {
                text.AppendLine($"  {diagnostic.Field}: {diagnostic.Status} ({diagnostic.Attempted} attempted)");
                foreach (var candidate in diagnostic.Candidates)
                    text.AppendLine($"    {candidate.Value}: {candidate.EncounterType} / {candidate.EncounterVersion}");
            }
            if (!entry.DiagnosticsComplete)
                text.AppendLine("  Diagnostic coverage incomplete.");
        }
        var details = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = false, ScrollBars = ScrollBars.Both, Text = text.ToString() };
        var close = new Button { Text = "关闭 / Close", AutoSize = true, DialogResult = DialogResult.OK };
        var export = new Button { Text = "导出 JSON / Export JSON", AutoSize = true };
        export.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "报告可能含训练家名称与 ID。 / Report may contain trainer names and IDs. Export?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;
            using var picker = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "legalization-batch-report.json", AddExtension = true, DefaultExt = "json" };
            if (picker.ShowDialog(this) != DialogResult.OK)
                return;
            try { File.WriteAllText(picker.FileName, report.ToJson()); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        buttons.Controls.Add(close);
        buttons.Controls.Add(export);
        var review = new Button { Text = $"处理待选择 / Review ({report.PendingSelection})", AutoSize = true,
            Enabled = report.ValidScope && !report.HasUncertainWrite && report.Interruption is null && report.PendingSelection > 0 };
        review.Click += (_, _) =>
        {
            if (!ReferenceEquals(save, currentSave()))
            {
                MessageBox.Show(this, "存档已切换 / Save changed.", Text);
                return;
            }
            using var manager = new RepairBatchSelectionDialog(new RepairBatchSelectionSession(save, report), currentSave);
            manager.ShowDialog(this);
            if (manager.CommitAttempted)
            {
                SelectionAttempted = true;
                review.Enabled = false;
                report = report with { SelectionResult = manager.SelectionResult };
                if (manager.SelectionResult is { } result)
                {
                    summary.Text += $"\n人工选择保留 / Retained: {result.Written}/{result.Requested} | Restored: {result.RolledBack} | Uncertain: {result.Uncertain}";
                    var followup = new StringBuilder();
                    followup.AppendLine("\n--- Explicit candidate commit ---");
                    foreach (var choice in result.Entries)
                    {
                        followup.AppendLine($"Box {choice.Box + 1}, Slot {choice.Slot + 1} | {choice.Field}={choice.Value} | {choice.Status}");
                        if (choice.Changes is { } changes)
                            foreach (var field in changes.Fields)
                                followup.AppendLine($"  Preview {field.Field}: {field.Before} → {field.After}");
                    }
                    if (result.Error is not null) followup.AppendLine(result.Error);
                    details.AppendText(followup.ToString());
                }
            }
        };
        buttons.Controls.Add(review);
        layout.Controls.Add(summary, 0, 0);
        layout.Controls.Add(details, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        Controls.Add(layout);
        CancelButton = close;
        ActiveControl = close;
    }
}
