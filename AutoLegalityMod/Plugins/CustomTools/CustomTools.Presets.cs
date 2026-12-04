using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    private void AddBatchPresetMenu(ToolStripMenuItem parent)
    {
        var menu = new ToolStripMenuItem("Batch Presets") { Name = "Menu_CustomToolsPresets" };
        menu.Click += (_, _) => ShowBatchPresetManager();
        parent.DropDownItems.Add(menu);
    }

    private void ShowBatchPresetManager()
    {
        var active = SaveFileEditor.SAV;
        if (active is null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var templates = BatchPresetCore.BuiltIn.Concat(BatchOperationRegistry.All.Where(z => !z.RequiresExplicitPreset).Select(z =>
            BatchPresetCore.CreateDefault(z, DateOnly.FromDateTime(DateTime.Today)))).ToArray();
        BatchPreset? selected = null;
        using var form = new Form
        {
            Text = "统一批处理中心 / 配置预设", Width = 850, Height = 690,
            StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, ShowInTaskbar = false
        };
        var selector = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
        foreach (var preset in templates)
            selector.Items.Add(preset.Name + " [" + preset.OperationId + "]");
        var help = new Label
        {
            Dock = DockStyle.Top, Height = 54,
            Text = "选择内置模板，或导入并编辑 JSON 配置。盒子编号从 0 开始，null 表示全部盒子。\n计算预览不会直接写入存档；只有确认候选差异后才提交。"
        };
        var json = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, AcceptsTab = true,
            ScrollBars = ScrollBars.Both, WordWrap = false, MaxLength = BatchPresetCore.MaxJsonLength
        };
        var status = new Label { Dock = DockStyle.Bottom, Height = 65 };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft };
        var close = new Button { Text = "关闭", Width = 84, DialogResult = DialogResult.Cancel };
        var preview = new Button { Text = "计算预览", Width = 106 };
        var validate = new Button { Text = "验证", Width = 84 };
        var export = new Button { Text = "导出 JSON", Width = 106 };
        var import = new Button { Text = "导入 JSON", Width = 106 };
        buttons.Controls.AddRange([close, preview, validate, export, import]);
        form.Controls.Add(json);
        form.Controls.Add(status);
        form.Controls.Add(buttons);
        form.Controls.Add(selector);
        form.Controls.Add(help);
        form.AcceptButton = close;
        form.CancelButton = close;

        BatchPreset? Parse(bool requireTarget)
        {
            try
            {
                var preset = BatchPresetCore.Deserialize(json.Text);
                var operation = BatchPresetCore.Validate(preset);
                bool supported = operation.Supports(active);
                if (requireTarget)
                {
                    if (!ReferenceEquals(SaveFileEditor.SAV, active))
                        throw new InvalidOperationException("活动存档已变化，请重新打开窗口。");
                    _ = BatchPresetCore.ResolveScope(preset.Scope, active);
                    if (!supported)
                        throw new NotSupportedException("当前存档格式不支持此操作。");
                }
                status.Text = $"{operation.DisplayName} / {operation.Id}\n" +
                    (supported ? "当前格式支持；具体个体仍须通过候选与合法性验证。" : "当前格式不支持，可导出后用于其他存档。") +
                    (operation.ResolveMutationPolicy(active, preset.Parameters) != BatchMutationPolicy.Unrestricted ? "  已启用严格字段保护。" : "  沿用原操作保护策略，请仔细核对预览。");
                return preset;
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or
                System.Text.Json.JsonException or System.Collections.Generic.KeyNotFoundException or InvalidOperationException)
            {
                status.Text = "验证失败：" + ex.Message;
                return null;
            }
        }

        selector.SelectedIndexChanged += (_, _) =>
        {
            if (selector.SelectedIndex < 0)
                return;
            json.Text = BatchPresetCore.Serialize(templates[selector.SelectedIndex]);
            _ = Parse(false);
        };
        json.TextChanged += (_, _) => status.Text = "配置已修改；请验证或计算预览。";
        validate.Click += (_, _) => _ = Parse(true);
        import.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = "JSON 预设 (*.json)|*.json", CheckFileExists = true };
            if (dialog.ShowDialog(form) != DialogResult.OK)
                return;
            try
            {
                // Bound the read even if a file is changed while being opened.
                using var reader = new StreamReader(dialog.FileName);
                var buffer = new char[BatchPresetCore.MaxJsonLength + 1];
                int count = reader.ReadBlock(buffer, 0, buffer.Length);
                var preset = BatchPresetCore.Deserialize(new string(buffer, 0, count));
                selector.SelectedIndex = -1;
                json.Text = BatchPresetCore.Serialize(preset);
                _ = Parse(false);
            }
            catch (Exception ex) { WinFormsUtil.Alert("导入失败：" + ex.Message); }
        };
        export.Click += (_, _) =>
        {
            var preset = Parse(false);
            if (preset is null)
                return;
            using var dialog = new SaveFileDialog
            {
                Filter = "JSON 预设 (*.json)|*.json", FileName = "CustomTools-Preset.json",
                DefaultExt = "json", AddExtension = true, OverwritePrompt = true
            };
            if (dialog.ShowDialog(form) != DialogResult.OK)
                return;
            try { File.WriteAllText(dialog.FileName, BatchPresetCore.Serialize(preset)); }
            catch (Exception ex) { WinFormsUtil.Alert("导出失败：" + ex.Message); }
        };
        preview.Click += (_, _) =>
        {
            selected = Parse(true);
            if (selected is not null)
                form.DialogResult = DialogResult.OK;
        };

        selector.SelectedIndex = 0;
        var owner = Form.ActiveForm;
        if ((owner is null ? form.ShowDialog() : form.ShowDialog(owner)) != DialogResult.OK ||
            selected is null || !ReferenceEquals(SaveFileEditor.SAV, active))
            return;
        var target = selected;
        var plan = ShowCandidateBatchProgress(active, target.Name, (snapshot, token, progress) =>
            FromCorePlan(BatchPresetCore.Prepare(target, snapshot, token, progress)));
        if (plan is null || !ConfirmAndCommitCandidateBatch(active, plan, target.Name))
            return;
        if (plan.Changes.Count > 0)
            SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"批处理完成！实际修改：{plan.Changes.Count} 只。");
    }
}
