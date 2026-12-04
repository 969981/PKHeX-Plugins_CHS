using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    private void AddCollectionMenu(ToolStripMenuItem parent)
    {
        var item = new ToolStripMenuItem("Collection Analysis") { Name = "Menu_CustomToolsCollection" };
        item.Click += (_, _) => ShowCollectionAnalysis();
        parent.DropDownItems.Add(item);
        var library = new ToolStripMenuItem("跨存档收藏分析") { Name = "Menu_CustomToolsCollectionLibrary" };
        library.Click += (_, _) => ShowCollectionLibrary();
        parent.DropDownItems.Add(library);
        var encounters = new ToolStripMenuItem("原版遭遇候选查询") { Name = "Menu_CustomToolsEncounterCatalog" };
        encounters.Click += (_, _) => ShowEncounterCatalog();
        parent.DropDownItems.Add(encounters);
        var gifts = new ToolStripMenuItem("配信模板目录") { Name = "Menu_CustomToolsEventGiftCatalog" };
        gifts.Click += (_, _) => ShowEventGiftCatalog();
        parent.DropDownItems.Add(gifts);
    }

    private void ShowCollectionAnalysis()
    {
        var active = SaveFileEditor.SAV;
        if (active is null || active.BoxCount <= 0 || active.BoxSlotCount <= 0)
            return;
        using var form = new Form
        {
            Text = "收藏分析（只读）", Width = 1100, Height = 700,
            StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, ShowInTaskbar = false
        };
        var summary = new Label { Dock = DockStyle.Top, Height = 100 };
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect
        };
        foreach (var header in new[] { "盒", "槽", "物种 ID", "形态", "装饰", "头目", "闪光", "蛋", "保护", "合法性", "来源", "OT", "重复数据", "重复收藏" })
            grid.Columns.Add("c" + grid.Columns.Count, header);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48 };
        var scan = new Button { Text = "重新扫描", Width = 100 };
        var export = new Button { Text = "导出 JSON", Width = 100 };
        var close = new Button { Text = "关闭", Width = 90, DialogResult = DialogResult.Cancel };
        var legal = new CheckBox { Text = "检查合法性", AutoSize = true, Checked = false };
        var filter = new ComboBox { Width = 150, DropDownStyle = ComboBoxStyle.DropDownList };
        filter.Items.AddRange(["全部个体", "相同数据", "重复物种形态闪光", "非法/坏校验和", "受保护槽位"]);
        filter.SelectedIndex = 0;
        var targetImport = new Button { Text = "导入目标清单", Width = 120 };
        var missing = new Button { Text = "缺失清单", Width = 100, Enabled = false };
        var builtin = new Button { Text = "结构目标", Width = 90 };
        var audit = new Button { Text = "遭遇证据", Width = 90, Enabled = false };
        buttons.Controls.AddRange([scan, legal, filter, targetImport, builtin, missing, audit, export, close]);
        form.Controls.Add(grid);
        form.Controls.Add(buttons);
        form.Controls.Add(summary);
        form.CancelButton = close;
        CollectionReport? report = null;
        CollectionTarget? target = null;
        CollectionCatalog? policy = null;
        void Render()
        {
            if (report is not { } current)
                return;
            var exact = current.ExactDuplicates.SelectMany(z => z.Indices).ToHashSet();
            var repeated = current.RepeatedVariants.SelectMany(z => z.Indices).ToHashSet();
            grid.Rows.Clear();
            foreach (var row in current.Index.Entries)
            {
                bool show = filter.SelectedIndex switch
                {
                    1 => exact.Contains(row.Index),
                    2 => repeated.Contains(row.Index),
                    3 => row.Legality is CollectionLegality.Invalid or CollectionLegality.BadChecksum,
                    4 => row.Protected,
                    _ => true,
                };
                if (!show)
                    continue;
                grid.Rows.Add(row.Box, row.Slot, row.Key.Species, row.Key.Form, row.Key.FormArgument?.ToString() ?? "—", row.Key.Alpha?.ToString() ?? "—",
                    row.Key.Shiny ? "是" : "否", row.IsEgg ? "是" : "否", row.Protected ? "是" : "否",
                    row.Legality, row.Origin, row.Trainer.OT, exact.Contains(row.Index) ? "是" : "",
                    repeated.Contains(row.Index) ? "是" : "");
            }
            var x = current.Index;
            summary.Text = $"占用 {x.Occupied}/{x.Capacity} | 物种 {x.UniqueSpecies} | 形态 {x.UniqueForms} | 闪光区分 {x.UniqueVariants} | 蛋 {x.Eggs} | 保护 {x.Protected}\n" +
                $"合法 {x.Valid} | 非法 {x.Invalid} | 未检查 {x.Entries.Count(z => z.Legality == CollectionLegality.NotChecked)} | 坏校验和 {x.BadChecksum} | 相同数据组 {current.ExactDuplicates.Count} | 重复收藏组 {current.RepeatedVariants.Count}\n" +
                "重复收藏不等于克隆，不会删除或修改任何数据。报告是扫描时点快照。";
            missing.Enabled = current.Target is not null;
            audit.Enabled = current.EvidenceAudit is not null;
            if (current.Target is { } t && current.LegalCoverage is { } lc && current.InventoryCoverage is { } ic)
                summary.Text += $"\n目标：{t.Name} | 实际收藏 {ic.PresentCount}/{ic.ExpectedCount} | 已验证合法 {lc.PresentCount}/{lc.ExpectedCount}（未检查不计为合法）";
        }
        void Refresh()
        {
            if (!ReferenceEquals(SaveFileEditor.SAV, active))
            {
                form.Close();
                return;
            }
            try
            {
                // Read on the UI thread to avoid concurrent editor/save access.
                report = CollectionReportCore.Create(CollectionCore.Scan(active, legal.Checked, CancellationToken.None));
                if (target is not null)
                    report = CollectionReportCore.WithTarget(report, target, policy);
                Render();
                export.Enabled = true;
            }
            catch (Exception ex)
            {
                report = null;
                grid.Rows.Clear();
                summary.Text = "扫描失败：" + ex.Message;
                export.Enabled = false;
                missing.Enabled = false;
                audit.Enabled = false;
            }
        }
        scan.Click += (_, _) => Refresh();
        filter.SelectedIndexChanged += (_, _) => Render();
        builtin.Click += (_, _) =>
        {
            if (report is not { } current || !ReferenceEquals(SaveFileEditor.SAV, active))
                return;
            using var choice = new Form { Text = "生成结构目标（非遭遇验收）", Width = 590, Height = 250,
                StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, ShowInTaskbar = false };
            var mode = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
            mode.Items.AddRange(["非闪光形态", "闪光政策允许的形态", "闪光优先，锁闪采用非闪光", "全部闪光结构（仅证据审计）"]);
            mode.SelectedIndex = 0;
            var note = new Label { Dock = DockStyle.Fill, Text = "依据当前游戏个人数据及 Living Dex 生成规则。\n不证明每个形态有合法遭遇；奶油仙子装饰已区分；头目状态不限。\n闪光锁仅代表生成器现行政策，不是全球配信可获得性结论。" };
            var ok = new Button { Text = "生成结构目标", Dock = DockStyle.Bottom, DialogResult = DialogResult.OK };
            choice.Controls.Add(note);
            choice.Controls.Add(mode);
            choice.Controls.Add(ok);
            choice.AcceptButton = ok;
            if (choice.ShowDialog(form) != DialogResult.OK)
                return;
            try
            {
                var catalog = CollectionCatalogCore.Build(active, (CollectionCatalogMode)mode.SelectedIndex, CancellationToken.None);
                report = CollectionReportCore.WithTarget(current, catalog.ProjectedTarget, catalog);
                policy = catalog;
                target = catalog.ProjectedTarget;
                Render();
                WinFormsUtil.Alert($"结构条目：{catalog.StructuralTargets.Count}；政策锁闪：{catalog.ShinyPolicyLockedCount}；合并装饰参数：{catalog.DecorationVariantsCollapsed}。\n不代表已验证可获得的完整图鉴。");
            }
            catch (Exception ex) { WinFormsUtil.Alert("目标生成失败：" + ex.Message); }
        };
        targetImport.Click += (_, _) =>
        {
            if (report is not { } current)
                return;
            using var dialog = new OpenFileDialog { Filter = "目标清单 JSON (*.json)|*.json", CheckFileExists = true };
            if (dialog.ShowDialog(form) != DialogResult.OK)
                return;
            try
            {
                using var reader = new StreamReader(dialog.FileName);
                var buffer = new char[CollectionTargetCore.MaxJsonLength + 1];
                int count = reader.ReadBlock(buffer, 0, buffer.Length);
                var candidate = CollectionTargetCore.Deserialize(new string(buffer, 0, count));
                report = CollectionReportCore.WithTarget(current, candidate);
                target = candidate;
                policy = null;
                Render();
            }
            catch (Exception ex) { WinFormsUtil.Alert("目标清单导入失败：" + ex.Message); }
        };
        audit.Click += (_, _) =>
        {
            if (report?.EvidenceAudit is { } evidence)
                ShowCollectionEvidenceAudit(form, evidence);
        };
        missing.Click += (_, _) =>
        {
            if (report?.Target is not { } t || report.InventoryCoverage is not { } ic || report.LegalCoverage is not { } lc)
                return;
            using var details = new Form { Text = "缺失收藏 — " + t.Name, Width = 700, Height = 540,
                StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, ShowInTaskbar = false };
            var list = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
                AllowUserToDeleteRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
            foreach (var header in new[] { "物种 ID", "形态", "装饰", "头目", "闪光", "状态" })
                list.Columns.Add("c" + list.Columns.Count, header);
            var absent = ic.Missing.ToHashSet();
            foreach (var key in lc.Missing)
                list.Rows.Add(key.Species, key.Form, key.FormArgument?.ToString() ?? "不限", key.Alpha?.ToString() ?? "不限", key.Shiny ? "是" : "否", absent.Contains(key) ? "未收藏" : "尚无已验证合法个体");
            details.Controls.Add(list);
            details.ShowDialog(form);
        };
        export.Click += (_, _) =>
        {
            if (report is null)
                return;
            using var dialog = new SaveFileDialog
            {
                Filter = "JSON (*.json)|*.json", FileName = "CollectionReport.json",
                DefaultExt = "json", AddExtension = true, OverwritePrompt = true
            };
            if (dialog.ShowDialog(form) != DialogResult.OK)
                return;
            try { File.WriteAllText(dialog.FileName, CollectionReportCore.ToJson(report)); }
            catch (Exception ex) { WinFormsUtil.Alert("导出失败：" + ex.Message); }
        };
        Refresh();
        var owner = Form.ActiveForm;
        if (owner is null) form.ShowDialog();
        else form.ShowDialog(owner);
    }

    private static void ShowCollectionEvidenceAudit(Form owner, CollectionEvidenceAudit audit)
    {
        using var form = new Form { Text = "收藏遭遇证据（样本级）", Width = 1050, Height = 600,
            StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false };
        var summary = new Label { Dock = DockStyle.Top, Height = 76,
            Text = $"有合法样本 {audit.Verified}/{audit.Rows.Count} | 未验证 {audit.Unverified} | 政策锁闪 {audit.PolicyLocked} | 锁闪但有样本 {audit.PolicyLockedWithSample}（政策：{audit.PolicyGame ?? "未指定"}）\n" +
                "未验证不等于不可获得；证据仅适用于记录的样本及存储游戏，不代表官方来源或 HOME 传输保证。" };
        var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells };
        foreach (var header in new[] { "物种", "形态", "装饰", "闪光", "头目", "样本数量", "政策锁闪", "样本游戏", "来源 ID", "盒/槽", "原始遭遇", "固定训练家", "遭遇头目", "头目标记" })
            grid.Columns.Add("c" + grid.Columns.Count, header);
        foreach (var row in audit.Rows)
        {
            var witness = row.Witness;
            var key = row.Target;
            grid.Rows.Add(key.Species, key.Form, key.FormArgument?.ToString() ?? "不限", key.Shiny, key.Alpha?.ToString() ?? "不限",
                row.VerifiedSamples, row.ShinyPolicyLocked?.ToString() ?? "—", witness?.Game,
                witness?.Location.SourceId, witness is null ? "—" : $"{witness.Location.Box}/{witness.Location.Slot}",
                witness?.Encounter.EncounterType, witness?.Encounter.FixedTrainer, witness?.Encounter.EncounterAlpha, witness?.Encounter.AlphaMark);
        }
        form.Controls.Add(grid);
        form.Controls.Add(summary);
        form.ShowDialog(owner);
    }
}
