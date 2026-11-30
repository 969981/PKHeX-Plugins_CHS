using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace AutoModPlugins.GUI;

/// <summary>Standalone performance tab, so layout and preference actions can be tested without a save editor.</summary>
internal sealed class ReportPerformancePage : TabPage
{
    private readonly ComboBox _profile = new();
    private readonly NumericUpDown _volume = new();
    private readonly Label _hint = new();
    private readonly Label _status = new();
    private readonly string _path;

    internal ReportPerformancePage(string path) : base("性能")
    {
        _path = path;
        Name = "TP_Performance";
        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoScroll = true, Padding = new Padding(10), Name = "FLP_ReportPerformance",
        };
        layout.Controls.Add(new Label { Text = "报告导出策略", AutoSize = true });
        _profile.Name = "CB_ReportPerformance";
        _profile.AccessibleName = "报告导出策略";
        _profile.DropDownStyle = ComboBoxStyle.DropDownList;
        _profile.Width = 330;
        _profile.Items.Add(new ComboItem("兼容（保持原有输出，默认）", (int)ReportPerformanceProfile.Compatible));
        _profile.Items.Add(new ComboItem("自动（大型报告允许分卷与磁盘流式）", (int)ReportPerformanceProfile.Automatic));
        _profile.Items.Add(new ComboItem("低内存（始终使用可用流式模式）", (int)ReportPerformanceProfile.LowMemory));
        layout.Controls.Add(_profile);
        layout.Controls.Add(new Label { Text = "PDF 分卷条目上限（自动或低内存模式）", AutoSize = true, Margin = new Padding(3, 12, 3, 3) });
        _volume.Name = "NUD_PdfVolumeLimit";
        _volume.AccessibleName = "PDF 分卷条目上限";
        _volume.Minimum = 100;
        _volume.Maximum = 10000;
        _volume.Increment = 100;
        _volume.Width = 120;
        layout.Controls.Add(_volume);
        _hint.AutoSize = true;
        _hint.Name = "LBL_PerformanceHint";
        _hint.MaximumSize = new Size(465, 0);
        _hint.Margin = new Padding(3, 10, 3, 3);
        layout.Controls.Add(_hint);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
        var save = new Button { Name = "B_SavePerformance", Text = "保存为默认", AutoSize = true };
        var reset = new Button { Name = "B_ResetPerformance", Text = "恢复默认", AutoSize = true };
        save.Click += (_, _) => SaveSelection();
        reset.Click += (_, _) =>
        {
            SetSelection(ReportPerformancePreferences.Default);
            _status.Text = "已恢复默认选择；点击保存为默认后才会写入设置。";
        };
        actions.Controls.AddRange([save, reset]);
        layout.Controls.Add(actions);
        _status.AutoSize = true;
        _status.Name = "LBL_PerformanceStatus";
        _status.MaximumSize = new Size(465, 0);
        layout.Controls.Add(_status);
        _profile.SelectedIndexChanged += (_, _) => UpdateHint();
        SetSelection(ReportPerformancePreferencesStore.Load(path, out var warning));
        _status.Text = warning ?? "";
        Controls.Add(layout);
        layout.ClientSizeChanged += (_, _) =>
        {
            int width = Math.Max(100, layout.ClientSize.Width - layout.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 8);
            _hint.MaximumSize = new Size(width, 0);
            _status.MaximumSize = new Size(width, 0);
            _profile.Width = Math.Min(330, width);
        };
    }

    internal ReportPerformancePreferences Selection => new(
        _profile.SelectedItem is ComboItem item ? (ReportPerformanceProfile)item.Value : ReportPerformanceProfile.Compatible,
        (int)_volume.Value);

    internal void SetSelection(ReportPerformancePreferences preferences)
    {
        var normalized = preferences.Normalize();
        _volume.Value = normalized.PdfVolumeEntries;
        _profile.SelectedIndex = (int)normalized.Profile;
        UpdateHint();
    }

    internal bool SaveSelection()
    {
        try
        {
            ReportPerformancePreferencesStore.Save(_path, Selection);
            _status.Text = "已保存为下次打开时的默认设置。";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _status.Text = "保存设置失败；本次选择仍然有效：" + ex.Message;
            return false;
        }
    }

    private void UpdateHint()
    {
        var mode = Selection.Profile;
        _volume.Enabled = mode != ReportPerformanceProfile.Compatible;
        _hint.Text = mode switch
        {
            ReportPerformanceProfile.Automatic =>
                "达到阈值时启用低内存路径：PDF／图片 6,000 条，联合导出 25,000 条。联合流式需要 PDF 分卷及图片分页；可能生成独立文件夹和汇总文件。",
            ReportPerformanceProfile.LowMemory =>
                "选中的 PDF 将分卷，图片将逐页输出，联合报告将使用临时磁盘中间层。汇总文件独立保存；可能增加耗时和磁盘占用。PDF 布局使用低内存模式。",
            _ => "保持原有 PDF 单文件、图片布局及联合导出行为。独立 Markdown、Excel、DOCX 仍使用现有流式优化。",
        };
    }
}
