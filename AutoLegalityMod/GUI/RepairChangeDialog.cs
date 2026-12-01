using System.Drawing;
using System.Text;
using System.Windows.Forms;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins.GUI;

/// <summary>Read-only repair preview, before any editor write.</summary>
internal sealed class RepairChangeDialog : Form
{
    internal RepairChangeDialog(RepairPath path, RepairChangeReport report)
    {
        Text = "合法化修改预览 / Repair change preview";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(760, 460);
        MinimumSize = new Size(520, 320);
        AutoScaleMode = AutoScaleMode.Dpi;
        ShowInTaskbar = false;
        MinimizeBox = false;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        var info = new Label
        {
            Dock = DockStyle.Fill,
            Text = $"修复路径 / Path: {path}\n" +
                (report.IdentityChanged ? "注意：有已审计的身份字段变化。 / Identity fields changed." : "未观察到已审计身份字段变化。 / No audited identity field changes.") +
                "\n确认才加载结果；取消保留原始个体。 / Apply to editor only after confirmation.",
        };
        var text = new StringBuilder();
        foreach (var change in report.Fields)
            text.AppendLine($"{(change.Identity ? "[Identity] " : "")}{change.Field}: {change.Before} → {change.After}");
        text.AppendLine();
        text.AppendLine("二进制差异 / Raw buffer changes (may overlap):");
        foreach (var buffer in report.Buffers)
            text.AppendLine($"{buffer.Buffer}: {buffer.ChangedByteCount} bytes ({buffer.BeforeLength} → {buffer.AfterLength})");
        var details = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Both, WordWrap = false, Text = text.ToString(),
        };
        var apply = new Button { Text = "应用 / Apply", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "取消 / Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(apply);
        layout.Controls.Add(info, 0, 0);
        layout.Controls.Add(details, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        Controls.Add(layout);
        CancelButton = cancel;
        ActiveControl = cancel;
    }
}
