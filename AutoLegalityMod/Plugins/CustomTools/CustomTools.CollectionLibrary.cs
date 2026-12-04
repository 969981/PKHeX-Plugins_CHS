using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AutoModPlugins;

public partial class CustomTools
{
    private void ShowCollectionLibrary()
    {
        using var form = new Form { Text = "跨存档收藏分析（只读）", Width = 1200, Height = 750,
            StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, ShowInTaskbar = false };
        var summary = new Label { Dock = DockStyle.Top, Height = 85 };
        var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect };
        foreach (var header in new[] { "来源文件", "格式", "盒", "槽", "物种", "形态", "装饰", "头目", "闪光", "合法性", "保护", "相同数据", "重复收藏" })
            grid.Columns.Add("c" + grid.Columns.Count, header);
        var tools = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48 };
        var open = new Button { Text = "选择存档", Width = 100 };
        var legal = new CheckBox { Text = "检查合法性", AutoSize = true };
        var filter = new ComboBox { Width = 145, DropDownStyle = ComboBoxStyle.DropDownList };
        filter.Items.AddRange(["全部", "相同数据", "重复收藏", "非法/坏校验和", "受保护"]);
        filter.SelectedIndex = 0;
        var targetButton = new Button { Text = "导入目标", Width = 100, Enabled = false };
        var diagnostics = new Button { Text = "导入记录", Width = 100, Enabled = false };
        var export = new Button { Text = "导出报告", Width = 100, Enabled = false };
        var close = new Button { Text = "关闭", Width = 90, DialogResult = DialogResult.Cancel };
        var evidence = new Button { Text = "遭遇证据", Width = 100, Enabled = false };
        var observed = new Button { Text = "样本目标", Width = 100, Enabled = false };
        tools.Controls.AddRange([open, legal, filter, targetButton, evidence, observed, diagnostics, export, close]);
        form.Controls.Add(grid);
        form.Controls.Add(tools);
        form.Controls.Add(summary);
        form.CancelButton = close;
        CollectionFileImport? imported = null;
        CollectionTarget? target = null;
        CollectionLibraryReport? report = null;

        void Render()
        {
            if (report is not { } r)
                return;
            var library = r.Library;
            var names = library.Sources.ToDictionary(z => z.SourceId, z => z.Label, StringComparer.Ordinal);
            var exact = r.ExactDuplicates.SelectMany(z => z.Locations).ToHashSet();
            var repeated = r.RepeatedVariants.SelectMany(z => z.Locations).ToHashSet();
            grid.Rows.Clear();
            foreach (var item in library.Entries)
            {
                var entry = item.Entry;
                bool e = exact.Contains(item.Location), v = repeated.Contains(item.Location);
                bool show = filter.SelectedIndex switch
                {
                    1 => e, 2 => v,
                    3 => entry.Legality is CollectionLegality.Invalid or CollectionLegality.BadChecksum,
                    4 => entry.Protected, _ => true
                };
                if (show)
                    grid.Rows.Add(names[item.Location.SourceId] + " [" + item.Location.SourceId[..8] + "]",
                        item.StorageFormat, item.Location.Box, item.Location.Slot, entry.Key.Species,
                        entry.Key.Form, entry.Key.FormArgument?.ToString() ?? "—", entry.Key.Alpha?.ToString() ?? "—", entry.Key.Shiny ? "是" : "否", entry.Legality,
                        entry.Protected ? "是" : "否", e ? "是" : "", v ? "是" : "");
            }
            summary.Text = $"导入 {library.Sources.Count}/{r.Files.Count} | 占用 {library.Occupied}/{library.Capacity} | 收藏类型 {library.UniqueVariants} | 合法 {library.Valid} | 未检查 {library.NotChecked}\n" +
                $"相同数据组 {r.ExactDuplicates.Count} | 重复收藏组 {r.RepeatedVariants.Count} | 仅扫描文件内盒子；不会修改源文件。";
            if (r.InventoryCoverage is { } ic && r.LegalCoverage is { } lc)
                summary.Text += $"\n目标 {r.Target!.Name}：收藏 {ic.PresentCount}/{ic.ExpectedCount}，已验证合法 {lc.PresentCount}/{lc.ExpectedCount}";
            targetButton.Enabled = diagnostics.Enabled = export.Enabled = true;
            evidence.Enabled = r.EvidenceAudit is not null;
            observed.Enabled = library.Entries.Any(z => z.Entry.EncounterEvidence is not null);
        }
        open.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Multiselect = true, CheckFileExists = true,
                Filter = "存档文件 (*.*)|*.*" };
            if (dialog.ShowDialog(form) != DialogResult.OK)
                return;
            try
            {
                // Keep PKHeX legality operations serialized with the editor.
                var candidate = CollectionFileCore.Import(dialog.FileNames, legal.Checked, CancellationToken.None);
                var next = CollectionLibraryReportCore.Create(candidate, target);
                imported = candidate;
                report = next;
                Render();
            }
            catch (Exception ex) { WinFormsUtil.Alert("导入失败：" + ex.Message); }
        };
        filter.SelectedIndexChanged += (_, _) => Render();
        targetButton.Click += (_, _) =>
        {
            if (imported is null) return;
            using var dialog = new OpenFileDialog { Filter = "目标清单 JSON (*.json)|*.json", CheckFileExists = true };
            if (dialog.ShowDialog(form) != DialogResult.OK) return;
            try
            {
                using var reader = new StreamReader(dialog.FileName);
                var buffer = new char[CollectionTargetCore.MaxJsonLength + 1];
                int count = reader.ReadBlock(buffer, 0, buffer.Length);
                var candidate = CollectionTargetCore.Deserialize(new string(buffer, 0, count));
                report = CollectionLibraryReportCore.Create(imported, candidate);
                target = candidate;
                Render();
            }
            catch (Exception ex) { WinFormsUtil.Alert("目标导入失败：" + ex.Message); }
        };
        evidence.Click += (_, _) =>
        {
            if (report?.EvidenceAudit is { } audit)
                ShowCollectionEvidenceAudit(form, audit);
        };
        observed.Click += (_, _) =>
        {
            if (imported is null) return;
            try
            {
                var candidate = CollectionEvidenceCore.CreateObservedTarget(imported.Library, "已验证样本目标");
                report = CollectionLibraryReportCore.Create(imported, candidate);
                target = candidate;
                Render();
            }
            catch (Exception ex) { WinFormsUtil.Alert("样本目标生成失败：" + ex.Message); }
        };
        diagnostics.Click += (_, _) =>
        {
            if (report is not { } r) return;
            using var details = new Form { Text = "存档导入记录", Width = 850, Height = 450, StartPosition = FormStartPosition.CenterParent };
            var list = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
                AllowUserToDeleteRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
            foreach (var header in new[] { "文件", "状态", "存档校验和", "说明" })
                list.Columns.Add("c" + list.Columns.Count, header);
            foreach (var result in r.Files)
                list.Rows.Add(result.FileName, result.Status, result.SaveChecksumsValid?.ToString() ?? "—", result.Detail);
            details.Controls.Add(list);
            details.ShowDialog(form);
        };
        export.Click += (_, _) =>
        {
            if (report is not { } r) return;
            using var dialog = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "CollectionLibrary.json",
                DefaultExt = "json", AddExtension = true };
            if (dialog.ShowDialog(form) != DialogResult.OK) return;
            try
            {
                // Never overwrite an existing file, including any selected source save.
                string json = CollectionLibraryReportCore.ToJson(r);
                using var stream = new FileStream(dialog.FileName, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                using var writer = new StreamWriter(stream);
                writer.Write(json);
            }
            catch (Exception ex) { WinFormsUtil.Alert("导出失败（报告必须使用新文件名）：" + ex.Message); }
        };
        summary.Text = "请选择要分析的存档文件；同一文件内容只统计一次。";
        var owner = Form.ActiveForm;
        if (owner is null) form.ShowDialog(); else form.ShowDialog(owner);
    }
}
