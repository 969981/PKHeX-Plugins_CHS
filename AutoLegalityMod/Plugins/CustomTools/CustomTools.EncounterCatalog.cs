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
        var multi = new Button { Text = "跨版本导出", Width = 110 };
        toolbar.Controls.AddRange([new Label { Text = "物种 ID", AutoSize = true }, species,
            new Label { Text = "形态", AutoSize = true }, variant, search, export, multi]);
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
        multi.Click += (_, _) => ShowEncounterBatchExport(form, new((ushort)species.Value, (byte)variant.Value, false));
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

    private static void ShowEncounterBatchExport(Form owner, CollectionKey initial)
    {
        using var form = new Form { Text = "跨版本遭遇候选导出", Width = 620, Height = 430,
            StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false };
        var games = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true };
        GameVersion[] supported = [GameVersion.E, GameVersion.Pt, GameVersion.B, GameVersion.SW,
            GameVersion.BD, GameVersion.PLA, GameVersion.SL, GameVersion.ZA];
        foreach (var version in supported)
            games.Items.Add(version, version == GameVersion.SL);
        CollectionTarget target = new(2, "Selected species/form", "User-selected query", [initial]);
        var summary = new Label { Dock = DockStyle.Top, Height = 75,
            Text = $"当前物种 {initial.Species} / 形态 {initial.Form}；可导入目标 JSON。\n按选择的原生游戏上下文查询，不验证传输或闪光/头目可获得性。\n查询同步执行，大清单可能耗时。" };
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42 };
        var import = new Button { Text = "导入目标", Width = 105 };
        var export = new Button { Text = "查询并导出", Width = 120 };
        toolbar.Controls.AddRange([import, export]);
        form.Controls.Add(games);
        form.Controls.Add(summary);
        form.Controls.Add(toolbar);
        import.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = "目标 JSON (*.json)|*.json", CheckFileExists = true };
            if (dialog.ShowDialog(form) != DialogResult.OK) return;
            try
            {
                using var reader = new StreamReader(dialog.FileName);
                var buffer = new char[CollectionTargetCore.MaxJsonLength + 1];
                int count = reader.ReadBlock(buffer, 0, buffer.Length);
                target = CollectionTargetCore.Deserialize(new string(buffer, 0, count));
                summary.Text = $"目标 {target.Name}：{target.Entries.Count} 条；按物种/形态合并查询。\n仅原生候选，不验证闪光/头目及传输。大清单同步执行。";
            }
            catch (Exception ex) { WinFormsUtil.Alert("导入失败：" + ex.Message); }
        };
        export.Click += (_, _) =>
        {
            var versions = games.CheckedItems.Cast<GameVersion>().ToArray();
            if (versions.Length == 0) { WinFormsUtil.Alert("请选择游戏版本。"); return; }
            using var dialog = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "EncounterBatchCatalog.json",
                AddExtension = true, DefaultExt = "json" };
            if (dialog.ShowDialog(form) != DialogResult.OK) return;
            try
            {
                var contexts = versions.Select(z => BlankSaveFile.Get(z, "ALM")).ToArray();
                var result = EncounterBatchCatalogCore.Build(contexts, target, CancellationToken.None);
                string json = JsonSerializer.Serialize(result, BatchPresetCore.Options);
                using var stream = new FileStream(dialog.FileName, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                using var writer = new StreamWriter(stream);
                writer.Write(json);
                summary.Text = $"请求 {result.RequestedQueries} | 不支持 {result.UnsupportedQueries} | 未处理 {result.UnprocessedQueries} | 截断 {result.TruncatedQueries} | 候选 {result.CandidateCount}";
            }
            catch (Exception ex) { WinFormsUtil.Alert("查询或导出失败：" + ex.Message); }
        };
        form.ShowDialog(owner);
    }
}
