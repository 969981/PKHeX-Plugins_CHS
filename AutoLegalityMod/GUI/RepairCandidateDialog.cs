using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins.GUI;

/// <summary>Explicit local candidate selection for the active Pokémon only.</summary>
internal sealed class RepairCandidateDialog : Form
{
    private readonly ListView candidates = new()
    {
        Dock = DockStyle.Fill,
        View = View.Details,
        FullRowSelect = true,
        MultiSelect = false,
        HideSelection = false,
    };
    private readonly Button accept = new() { Text = "应用所选 / Apply", AutoSize = true, Enabled = false };
    private sealed record Selection(RepairDiagnosticField Field, int Value);
    private readonly List<ListViewItem> allItems = new();
    private readonly TextBox search = new() { Dock = DockStyle.Fill, PlaceholderText = "搜索名称、编码、版本 / Search name, ID, version" };
    private readonly Label count = new() { AutoSize = true };

    internal RepairDiagnosticField SelectedField { get; private set; }
    internal int SelectedValue { get; private set; }

    internal RepairCandidateDialog(PKM source, IReadOnlyList<RepairAmbiguityReport> reports)
    {
        Text = "局部合法化候选 / Local repair candidates";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(640, 360);
        ClientSize = new Size(840, 480);
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        var info = new Label
        {
            Dock = DockStyle.Fill,
            Text = "以下候选均通过当前 Core 的合法性检查，但无法证明真实历史属性。请明确选择；取消将保留原始个体。\n" +
                   $"PID: {source.PID:X8}   EC: {source.EncryptionConstant:X8} (保持不变 / unchanged)",
        };
        candidates.Columns.Add("字段 / Field", 145);
        candidates.Columns.Add("当前值 / Before", 120);
        candidates.Columns.Add("候选 / After", 145);
        candidates.Columns.Add("遭遇 / Encounter", 185);
        candidates.Columns.Add("版本 / Version", 130);

        foreach (var report in reports)
        {
            if (!report.Eligible || !report.Complete) continue;
            foreach (var value in report.GetPreviewOrder())
            {
                var item = new ListViewItem(report.Field.ToString()) { Tag = new Selection(report.Field, value.Value) };
                item.SubItems.Add(FormatValue(source, report.Field, OriginalValue(source, report.Field)));
                item.SubItems.Add(FormatValue(source, report.Field, value.Value));
                item.SubItems.Add(value.EncounterType);
                item.SubItems.Add(value.EncounterVersion);
                allItems.Add(item);
            }
        }

        candidates.SelectedIndexChanged += (_, _) => accept.Enabled = candidates.SelectedItems.Count == 1;
        accept.Click += (_, _) =>
        {
            if (candidates.SelectedItems.Count != 1 || candidates.SelectedItems[0].Tag is not Selection choice)
                return;
            SelectedField = choice.Field;
            SelectedValue = choice.Value;
            DialogResult = DialogResult.OK;
            Close();
        };
        var cancel = new Button { Text = "取消 / Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(accept);
        layout.Controls.Add(info, 0, 0);
        var filter = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        filter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filter.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        filter.Controls.Add(search, 0, 0);
        filter.Controls.Add(count, 1, 0);
        search.TextChanged += (_, _) => FilterCandidates();
        layout.Controls.Add(filter, 0, 1);
        layout.Controls.Add(candidates, 0, 2);
        layout.Controls.Add(buttons, 0, 3);
        FilterCandidates();
        Controls.Add(layout);
        AcceptButton = accept;
        CancelButton = cancel;
        ActiveControl = cancel; // Never select a candidate implicitly.
    }

    private static int OriginalValue(PKM source, RepairDiagnosticField field) => field switch
    {
        RepairDiagnosticField.Ball => source.Ball,
        RepairDiagnosticField.OriginVersion => (int)source.Version,
        RepairDiagnosticField.MetLocation => source.MetLocation,
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };

    private void FilterCandidates()
    {
        var query = search.Text.Trim();
        candidates.BeginUpdate();
        try
        {
            candidates.Items.Clear();
            foreach (var item in allItems)
            {
                bool match = query.Length == 0;
                foreach (ListViewItem.ListViewSubItem cell in item.SubItems)
                    match |= cell.Text.Contains(query, StringComparison.OrdinalIgnoreCase);
                if (match) { item.Selected = false; candidates.Items.Add(item); }
            }
        }
        finally { candidates.EndUpdate(); }
        accept.Enabled = false;
        count.Text = $"{candidates.Items.Count}/{allItems.Count}";
    }

    private static string FormatValue(PKM source, RepairDiagnosticField field, int value)
    {
        string name = field switch
        {
            RepairDiagnosticField.Ball when (uint)value < GameInfo.Strings.balllist.Length => GameInfo.Strings.balllist[value],
            RepairDiagnosticField.Ball => ((Ball)value).ToString(),
            RepairDiagnosticField.OriginVersion => GameInfo.GetVersionName((GameVersion)value),
            RepairDiagnosticField.MetLocation when source.Version.IsValidSavedVersion() =>
                GameInfo.GetLocationName(false, (ushort)value, source.Format, source.Generation, source.Version),
            _ => "",
        };
        return string.IsNullOrWhiteSpace(name) ? value.ToString() : $"{name} ({value})";
    }
}
