using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins;

public partial class CustomTools
{
    private void AddBatchWorkflowMenu(ToolStripMenuItem parent)
    {
        var item = new ToolStripMenuItem("Batch Workflow") { Name = "Menu_CustomToolsWorkflow" };
        item.Click += (_, _) => ShowBatchWorkflow();
        parent.DropDownItems.Add(item);
    }

    private void ShowBatchWorkflow()
    {
        var active = SaveFileEditor.SAV;
        if (active is null || !PKHeXCompatibilityCore.SupportsVerifiedSnapshotRollback(active))
        {
            WinFormsUtil.Alert("工作流需要支持完整快照回滚的存档。");
            return;
        }
        var steps = new List<BatchPreset>();
        var templates = BatchPresetCore.BuiltIn.Concat(BatchOperationRegistry.All.Where(z => !z.RequiresExplicitPreset).Select(z =>
            BatchPresetCore.CreateDefault(z, DateOnly.FromDateTime(DateTime.Today))))
            .Where(z => BatchPresetCore.Validate(z).Supports(active)).ToArray();
        BatchWorkflow? selected = null;
        string workflowName = "组合工作流";
        using var form = new Form
        {
            Text = "批处理组合工作流", Width = 800, Height = 510,
            StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, ShowInTaskbar = false
        };
        var info = new Label
        {
            Dock = DockStyle.Top, Height = 60,
            Text = "按列表顺序在独立快照中执行。过滤条件以每一步开始时的数据为准。\n无候选可跳过；组合流程不自动更新图鉴、统计记录或导入适配。任何写入失败或最终合法性验证失败将中止。"
        };
        var selector = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
        selector.Items.AddRange(templates.Select(z => (object)z.Name).ToArray());
        if (templates.Length > 0)
            selector.SelectedIndex = 0;
        var list = new ListBox { Dock = DockStyle.Fill };
        var tools = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44 };
        var add = new Button { Text = "添加模板", Width = 100 };
        var import = new Button { Text = "导入单步预设", Width = 120 };
        var remove = new Button { Text = "移除", Width = 80 };
        var up = new Button { Text = "上移", Width = 80 };
        var down = new Button { Text = "下移", Width = 80 };
        var recommended = new Button { Text = "推荐构筑流程", Width = 120 };
        tools.Controls.AddRange([add, import, remove, up, down, recommended]);
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft };
        var close = new Button { Text = "取消", Width = 90, DialogResult = DialogResult.Cancel };
        var preview = new Button { Text = "计算组合预览", Width = 130 };
        var loadWorkflow = new Button { Text = "导入工作流", Width = 110 };
        var saveWorkflow = new Button { Text = "导出工作流", Width = 110 };
        bottom.Controls.AddRange([close, preview, saveWorkflow, loadWorkflow]);
        form.Controls.Add(list);
        form.Controls.Add(tools);
        form.Controls.Add(bottom);
        form.Controls.Add(selector);
        form.Controls.Add(info);
        form.AcceptButton = close;
        form.CancelButton = close;

        void RefreshSteps(int index)
        {
            list.Items.Clear();
            for (int i = 0; i < steps.Count; i++)
                list.Items.Add($"{i + 1}. {steps[i].Name} [{steps[i].OperationId}]");
            if (index >= 0 && index < steps.Count)
                list.SelectedIndex = index;
        }
        void AddStep(BatchPreset preset)
        {
            try
            {
                BatchWorkflowCore.Validate(new("workflow", [preset]), active);
                if (steps.Count >= BatchWorkflowCore.MaxSteps)
                    throw new InvalidOperationException("工作流步骤已达上限。");
                steps.Add(preset);
                RefreshSteps(steps.Count - 1);
            }
            catch (Exception ex) { WinFormsUtil.Alert("无法添加步骤：" + ex.Message); }
        }
        add.Click += (_, _) =>
        {
            if (selector.SelectedIndex >= 0)
                AddStep(templates[selector.SelectedIndex]);
        };
        import.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = "JSON 预设 (*.json)|*.json", CheckFileExists = true };
            if (dialog.ShowDialog(form) != DialogResult.OK)
                return;
            try
            {
                using var reader = new StreamReader(dialog.FileName);
                var buffer = new char[BatchPresetCore.MaxJsonLength + 1];
                int count = reader.ReadBlock(buffer, 0, buffer.Length);
                AddStep(BatchPresetCore.Deserialize(new string(buffer, 0, count)));
            }
            catch (Exception ex) { WinFormsUtil.Alert("导入失败：" + ex.Message); }
        };
        recommended.Click += (_, _) =>
        {
            try
            {
                var workflow = BatchWorkflowCore.CreateRecommendedBuild(active);
                if (steps.Count > 0 && MessageBox.Show(form, "使用推荐流程替换当前步骤？", "推荐构筑",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return;
                steps.Clear();
                steps.AddRange(workflow.Steps);
                workflowName = workflow.Name;
                RefreshSteps(0);
            }
            catch (Exception ex) { WinFormsUtil.Alert("无法创建推荐流程：" + ex.Message); }
        };
        remove.Click += (_, _) =>
        {
            int i = list.SelectedIndex;
            if (i < 0)
                return;
            steps.RemoveAt(i);
            RefreshSteps(Math.Min(i, steps.Count - 1));
        };
        void Move(int delta)
        {
            int i = list.SelectedIndex, j = i + delta;
            if (i < 0 || j < 0 || j >= steps.Count)
                return;
            (steps[i], steps[j]) = (steps[j], steps[i]);
            RefreshSteps(j);
        }
        up.Click += (_, _) => Move(-1);
        down.Click += (_, _) => Move(1);
        loadWorkflow.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = "工作流 JSON (*.json)|*.json", CheckFileExists = true };
            if (dialog.ShowDialog(form) != DialogResult.OK)
                return;
            try
            {
                using var reader = new StreamReader(dialog.FileName);
                var buffer = new char[BatchWorkflowCodec.MaxJsonLength + 1];
                int count = reader.ReadBlock(buffer, 0, buffer.Length);
                var workflow = BatchWorkflowCodec.Deserialize(new string(buffer, 0, count));
                BatchWorkflowCore.Validate(workflow, active);
                // Replace the list only after all validation succeeds.
                steps.Clear();
                steps.AddRange(workflow.Steps);
                workflowName = workflow.Name;
                RefreshSteps(0);
            }
            catch (Exception ex) { WinFormsUtil.Alert("工作流导入失败：" + ex.Message); }
        };
        saveWorkflow.Click += (_, _) =>
        {
            try
            {
                string json = BatchWorkflowCodec.Serialize(new(workflowName, Array.AsReadOnly(steps.ToArray())));
                using var dialog = new SaveFileDialog
                {
                    Filter = "工作流 JSON (*.json)|*.json", FileName = "CustomTools-Workflow.json",
                    DefaultExt = "json", AddExtension = true, OverwritePrompt = true
                };
                if (dialog.ShowDialog(form) == DialogResult.OK)
                    File.WriteAllText(dialog.FileName, json);
            }
            catch (Exception ex) { WinFormsUtil.Alert("工作流导出失败：" + ex.Message); }
        };
        preview.Click += (_, _) =>
        {
            try
            {
                if (!ReferenceEquals(SaveFileEditor.SAV, active))
                    throw new InvalidOperationException("活动存档已变化。");
                var workflow = new BatchWorkflow(workflowName, Array.AsReadOnly(steps.ToArray()));
                BatchWorkflowCore.Validate(workflow, active);
                selected = workflow;
                form.DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { WinFormsUtil.Alert("工作流无效：" + ex.Message); }
        };
        var owner = Form.ActiveForm;
        if ((owner is null ? form.ShowDialog() : form.ShowDialog(owner)) != DialogResult.OK ||
            selected is null || !ReferenceEquals(SaveFileEditor.SAV, active))
            return;
        var target = selected;
        var plan = ShowCandidateBatchProgress(active, target.Name, (snapshot, token, progress) =>
            FromCorePlan(BatchWorkflowCore.Prepare(target, snapshot, token, progress)));
        if (plan is null || !ConfirmAndCommitCandidateBatch(active, plan, target.Name))
            return;
        if (plan.Changes.Count > 0)
            SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"组合工作流完成！步骤：{plan.WorkflowSteps.Count}；净修改槽位：{plan.Changes.Count}。");
    }
}
