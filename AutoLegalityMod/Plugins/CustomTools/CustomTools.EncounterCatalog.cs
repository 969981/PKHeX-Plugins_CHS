using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    private void ShowEncounterCatalog()
    {
        var active = SaveFileEditor.SAV;
        using var form = new Form { Text = "原版遭遇候选查询（只读）", Width = 1150, Height = 690,
            StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false };
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40 };
        var species = new NumericUpDown { Minimum = 1, Maximum = active.Personal.MaxSpeciesID, Value = 1, Width = 80 };
        var variant = new NumericUpDown { Minimum = 0, Maximum = 255, Width = 65 };
        var search = new Button { Text = "查询", Width = 90 };
        var export = new Button { Text = "导出 JSON", Width = 110, Enabled = false };
        toolbar.Controls.AddRange([new Label { Text = "物种 ID", AutoSize = true }, species,
            new Label { Text = "形态", AutoSize = true }, variant, search, export]);
        var summary = new Label { Dock = DockStyle.Bottom, Height = 65,
            Text = "仅当前游戏版本的弱匹配候选；不生成个体，不证明目标可获得或可传 HOME。" };
        var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells };
        foreach (var header in new[] { "分类", "遭遇类型", "名称", "原始物种", "形态", "版本", "等级", "地点", "蛋地点", "闪光规则", "固定球", "固定训练家", "头目" })
            grid.Columns.Add("c" + grid.Columns.Count, header);
        form.Controls.Add(grid);
        form.Controls.Add(toolbar);
        form.Controls.Add(summary);
        EncounterCatalogResult? result = null;
        search.Click += (_, _) =>
        {
            if (!ReferenceEquals(SaveFileEditor.SAV, active)) { form.Close(); return; }
            result = null;
            export.Enabled = false;
            grid.Rows.Clear();
            try
            {
                result = EncounterCatalogCore.Query(active,
                    new((ushort)species.Value, (byte)variant.Value, false), CancellationToken.None);
                foreach (var row in result.Candidates)
                    grid.Rows.Add(row.Group, row.EncounterType, row.Name, row.Species, row.Form, row.Version,
                        $"{row.LevelMin}-{row.LevelMax}", row.Location, row.EggLocation, row.ShinyPolicy,
                        row.FixedBall, row.FixedTrainer, row.Alpha);
                summary.Text = $"当前查询版本 {result.QueryVersion} | 候选 {result.Count} | {(result.Truncated ? "达到上限，结果不完整" : "本次枚举完成")}\n" +
                    "候选可能是进化前物种、其他形态或固定 PID 配信；无候选不等于无法获得。";
                export.Enabled = true;
            }
            catch (Exception ex) { summary.Text = "查询失败：" + ex.Message; }
        };
        export.Click += (_, _) =>
        {
            if (result is null) return;
            using var dialog = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "EncounterCandidates.json", AddExtension = true, DefaultExt = "json" };
            if (dialog.ShowDialog(form) != DialogResult.OK) return;
            try
            {
                string json = JsonSerializer.Serialize(result, BatchPresetCore.Options);
                using var stream = new FileStream(dialog.FileName, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                using var writer = new StreamWriter(stream);
                writer.Write(json);
            }
            catch (Exception ex) { WinFormsUtil.Alert("导出失败：" + ex.Message); }
        };
        var owner = Form.ActiveForm;
        if (owner is null) form.ShowDialog(); else form.ShowDialog(owner);
    }
}
