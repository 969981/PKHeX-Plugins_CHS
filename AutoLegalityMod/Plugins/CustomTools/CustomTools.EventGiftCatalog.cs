using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Windows.Forms;

namespace AutoModPlugins;

public partial class CustomTools
{
    private void ShowEventGiftCatalog()
    {
        using var form = new Form { Text = "配信模板目录（只读）", Width = 1250, Height = 720,
            StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false };
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 42 };
        var generation = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
        generation.Items.AddRange(["全部世代", "Gen4", "Gen5", "Gen6", "Gen7", "Gen8", "Gen9"]);
        generation.SelectedIndex = 0;
        var fixedOnly = new CheckBox { Text = "仅明确固定训练家", AutoSize = true };
        var external = new CheckBox { Text = "包含本地外部卡片", AutoSize = true };
        var search = new Button { Text = "刷新", Width = 90 };
        var export = new Button { Text = "导出筛选结果", Width = 120, Enabled = false };
        toolbar.Controls.AddRange([generation, fixedOnly, external, search, export]);
        var summary = new Label { Dock = DockStyle.Bottom, Height = 65 };
        var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells };
        foreach (var header in new[] { "世代", "格式", "卡号", "卡片标题", "物种", "形态", "版本", "闪光规则", "固定训练家", "模板 OT", "TID16", "SID16", "内置", "外部", "模板 ID" })
            grid.Columns.Add("c" + grid.Columns.Count, header);
        form.Controls.Add(grid);
        form.Controls.Add(toolbar);
        form.Controls.Add(summary);
        EventGiftCatalog? catalog = null;
        EventGiftCatalog? filtered = null;
        void Render()
        {
            if (catalog is null) return;
            var rows = catalog.Rows.Where(z => (generation.SelectedIndex == 0 || z.Generation == generation.SelectedIndex + 3)
                && (!fixedOnly.Checked || z.FixedTrainer == true)).ToArray();
            filtered = new(1, Array.AsReadOnly(rows));
            grid.Rows.Clear();
            foreach (var row in rows)
                grid.Rows.Add(row.Generation, row.TemplateType, row.CardId, row.CardTitle, row.Species, row.Form,
                    row.Version, row.ShinyPolicy, row.FixedTrainer, row.TemplateOT, row.TemplateTID16,
                    row.TemplateSID16, row.Embedded, row.External, row.TemplateId);
            summary.Text = $"卡片模板 {rows.Length}/{catalog.Count} | 明确固定训练家 {filtered.FixedTrainerCount} | 仅内置或已加载外部 Gen4–9 卡片。\n" +
                "卡号不是唯一标识；不同语言或原始数据保留独立条目。模板 OT/ID 为原始字段，不代表可变训练家的实际值。";
            export.Enabled = true;
        }
        void Refresh()
        {
            try { catalog = EventGiftCatalogCore.Build(external.Checked, CancellationToken.None); Render(); }
            catch (Exception ex) { catalog = filtered = null; grid.Rows.Clear(); export.Enabled = false; summary.Text = "读取失败：" + ex.Message; }
        }
        search.Click += (_, _) => Refresh();
        generation.SelectedIndexChanged += (_, _) => Render();
        fixedOnly.CheckedChanged += (_, _) => Render();
        external.CheckedChanged += (_, _) => Refresh();
        export.Click += (_, _) =>
        {
            if (filtered is null) return;
            using var dialog = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "EventGiftCatalog.json",
                AddExtension = true, DefaultExt = "json" };
            if (dialog.ShowDialog(form) != DialogResult.OK) return;
            try
            {
                string json = JsonSerializer.Serialize(filtered, BatchPresetCore.Options);
                using var stream = new FileStream(dialog.FileName, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                using var writer = new StreamWriter(stream);
                writer.Write(json);
            }
            catch (Exception ex) { WinFormsUtil.Alert("导出失败：" + ex.Message); }
        };
        Refresh();
        var owner = Form.ActiveForm;
        if (owner is null) form.ShowDialog(); else form.ShowDialog(owner);
    }
}
