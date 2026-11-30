using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using PKHeX.Core;

namespace AutoModPlugins.GUI;

/// <summary>
/// Dialog for configuring and generating Pokémon box reports.
/// 配置并生成宝可梦盒子报告的对话框。
/// </summary>
public partial class BoxReportDialog : Form
{
    private readonly ISaveFileProvider _saveProvider;
    private readonly IPKMView _pkEditor;
    private readonly CheckBox _chkAdvancedIdentity = new();
    private readonly CheckBox _chkAdvancedRng = new();
    private readonly CheckBox _chkAdvancedEncounter = new();
    private readonly CheckBox _chkAdvancedLegality = new();
    private readonly ComboBox _pdfStrategy = new();
    private readonly ComboBox _reportPerformance = new();
    private readonly NumericUpDown _pdfVolumeLimit = new();
    private readonly Label _performanceHint = new();
    private readonly ProgressBar _exportProgress = new();
    private readonly Label _exportStatus = new();
    private CancellationTokenSource? _exportCancellation;

    /// <summary>
    /// Initializes a new instance of the <see cref="BoxReportDialog"/> class.
    /// 初始化 <see cref="BoxReportDialog"/> 类的新实例。
    /// </summary>
    public BoxReportDialog(ISaveFileProvider saveProvider, IPKMView pkEditor)
    {
        _saveProvider = saveProvider;
        _pkEditor = pkEditor;
        InitializeComponent();
        InitializeExportProgress();
        InitializeContentTabs();
        InitializeLanguageComboBox(BoxReportGenerator.GetDefaultLanguageId(_saveProvider.SAV));
        InitializeImageOptions();
        InitializePdfStrategy();
        InitializePdfAvailabilityState();
        InitializeBoxRangeControls();
        UpdateImageOptionsState();
        FormClosing += BoxReportDialog_FormClosing;
        this.Text = "宝可梦报告生成器 (Box Report Generator)";
    }

    private void InitializeExportProgress()
    {
        _exportStatus.AutoSize = true;
        _exportStatus.Location = new Point(12, 464);
        _exportStatus.Text = "";
        _exportStatus.Visible = false;

        _exportProgress.Location = new Point(12, 484);
        _exportProgress.Size = new Size(350, 20);
        _exportProgress.Minimum = 0;
        _exportProgress.Maximum = 100;
        _exportProgress.Visible = false;

        Controls.Add(_exportStatus);
        Controls.Add(_exportProgress);
    }

    private void InitializeContentTabs()
    {
        GB_Content.Visible = false;
        GB_Legality.Visible = false;
        GB_Format.Visible = false;
        GB_ImageOptions.Visible = false;

        var tabs = new TabControl
        {
            Location = new Point(12, 100),
            Size = new Size(560, 292),
            Name = "TC_Content",
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };

        var basicPage = new TabPage("基础信息") { Name = "TP_Basic" };
        foreach (Control control in GB_Content.Controls.Cast<Control>().ToArray())
            basicPage.Controls.Add(control);

        var advancedPage = new TabPage("高级信息") { Name = "TP_Advanced" };
        ConfigureAdvancedCheckBox(_chkAdvancedIdentity, "标识信息（PID / EC / TID / SID / TSV / HOME）", 12);
        ConfigureAdvancedCheckBox(_chkAdvancedRng, "RNG / PID 方法", 42);
        ConfigureAdvancedCheckBox(_chkAdvancedEncounter, "遭遇来源（名称 / 类型）", 72);
        ConfigureAdvancedCheckBox(_chkAdvancedLegality, "详细合法性诊断", 102);
        advancedPage.Controls.AddRange([_chkAdvancedIdentity, _chkAdvancedRng, _chkAdvancedEncounter, _chkAdvancedLegality]);

        var formatPage = new TabPage("导出格式") { Name = "TP_Format" };
        foreach (Control control in GB_Format.Controls.Cast<Control>().ToArray())
            formatPage.Controls.Add(control);

        GB_Legality.Visible = true;
        GB_Legality.Location = new Point(10, 118);
        formatPage.Controls.Add(GB_Legality);

        GB_Language.Visible = true;
        GB_Language.Location = new Point(252, 118);
        formatPage.Controls.Add(GB_Language);

        GB_ImageOptions.Visible = true;
        GB_ImageOptions.Location = new Point(10, 178);
        formatPage.Controls.Add(GB_ImageOptions);

        tabs.TabPages.AddRange([basicPage, advancedPage, formatPage, CreatePerformancePage()]);
        Controls.Add(tabs);
        tabs.BringToFront();
    }

    private TabPage CreatePerformancePage()
    {
        var page = new TabPage("性能") { Name = "TP_Performance", AutoScroll = true };
        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoScroll = true, Padding = new Padding(10),
        };
        layout.Controls.Add(new Label { Text = "报告导出策略", AutoSize = true });
        _reportPerformance.Name = "CB_ReportPerformance";
        _reportPerformance.AccessibleName = "报告导出策略";
        _reportPerformance.DropDownStyle = ComboBoxStyle.DropDownList;
        _reportPerformance.Width = 330;
        _reportPerformance.Items.Add(new ComboItem("兼容（保持原有输出，默认）", (int)ReportPerformanceProfile.Compatible));
        _reportPerformance.Items.Add(new ComboItem("自动（大型报告允许分卷与磁盘流式）", (int)ReportPerformanceProfile.Automatic));
        _reportPerformance.Items.Add(new ComboItem("低内存（始终使用可用流式模式）", (int)ReportPerformanceProfile.LowMemory));
        layout.Controls.Add(_reportPerformance);
        layout.Controls.Add(new Label { Text = "PDF 分卷条目上限（自动或低内存模式）", AutoSize = true, Margin = new Padding(3, 12, 3, 3) });
        _pdfVolumeLimit.Name = "NUD_PdfVolumeLimit";
        _pdfVolumeLimit.AccessibleName = "PDF 分卷条目上限";
        _pdfVolumeLimit.Minimum = 100;
        _pdfVolumeLimit.Maximum = 10000;
        _pdfVolumeLimit.Increment = 100;
        _pdfVolumeLimit.Value = ReportPerformancePolicy.DefaultPdfVolumeEntries;
        _pdfVolumeLimit.Width = 120;
        layout.Controls.Add(_pdfVolumeLimit);
        _performanceHint.AutoSize = true;
        _performanceHint.MaximumSize = new Size(465, 0);
        _performanceHint.Margin = new Padding(3, 10, 3, 3);
        layout.Controls.Add(_performanceHint);
        _reportPerformance.SelectedIndexChanged += (_, _) => UpdatePerformanceHint();
        _reportPerformance.SelectedIndex = 0;
        page.Controls.Add(layout);
        return page;
    }

    private ReportPerformanceProfile SelectedPerformanceProfile =>
        _reportPerformance.SelectedItem is ComboItem item
            ? (ReportPerformanceProfile)item.Value : ReportPerformanceProfile.Compatible;

    private void UpdatePerformanceHint()
    {
        var mode = SelectedPerformanceProfile;
        _pdfVolumeLimit.Enabled = mode != ReportPerformanceProfile.Compatible;
        _performanceHint.Text = mode switch
        {
            ReportPerformanceProfile.Automatic =>
                "达到阈值时启用低内存路径：PDF／图片 6,000 条，联合导出 25,000 条。联合流式需要 PDF 分卷及图片分页；可能生成独立文件夹和汇总文件。",
            ReportPerformanceProfile.LowMemory =>
                "选中的 PDF 将分卷，图片将逐页输出，联合报告将使用临时磁盘中间层。汇总文件独立保存；可能增加耗时和磁盘占用。PDF 布局使用低内存模式。",
            _ => "保持原有 PDF 单文件、图片布局及联合导出行为。独立 Markdown、Excel、DOCX 仍使用现有流式优化。",
        };
    }

    private static void ConfigureAdvancedCheckBox(CheckBox checkBox, string text, int y)
    {
        checkBox.AutoSize = true;
        checkBox.Checked = false;
        checkBox.Location = new Point(12, y);
        checkBox.Text = text;
        checkBox.UseVisualStyleBackColor = true;
    }

    private void InitializeLanguageComboBox(int defaultLanguageId)
    {
        CB_Language.Items.Clear();
        CB_Language.Items.Add(new ComboItem("简体中文 (CHS)", 9));
        CB_Language.Items.Add(new ComboItem("繁體中文 (CHT)", 10));
        CB_Language.Items.Add(new ComboItem("English", 2));
        CB_Language.Items.Add(new ComboItem("日本語", 1));
        CB_Language.Items.Add(new ComboItem("한국어", 8));
        CB_Language.Items.Add(new ComboItem("Français", 3));
        CB_Language.Items.Add(new ComboItem("Deutsch", 5));
        CB_Language.Items.Add(new ComboItem("Español", 7));
        CB_Language.Items.Add(new ComboItem("Italiano", 4));
        CB_Language.Items.Add(new ComboItem("Español (Latinoamérica)", 11));

        var defaultItem = CB_Language.Items.Cast<ComboItem>()
            .FirstOrDefault(item => item.Value == defaultLanguageId);
        CB_Language.SelectedItem = defaultItem ?? CB_Language.Items[0];
    }

    private void InitializeImageOptions()
    {
        CB_ImageFormat.Items.Clear();
        CB_ImageFormat.Items.Add(new ComboItem("PNG（无损）", (int)ImageReportFormat.Png));
        CB_ImageFormat.Items.Add(new ComboItem("JPG（照片）", (int)ImageReportFormat.Jpeg));
        CB_ImageFormat.Items.Add(new ComboItem("BMP（位图）", (int)ImageReportFormat.Bmp));
        CB_ImageFormat.Items.Add(new ComboItem("GIF（兼容格式）", (int)ImageReportFormat.Gif));
        CB_ImageFormat.SelectedIndex = 0;
    }

    private void InitializePdfStrategy()
    {
        LBL_PdfEngine.Text = "PDF 性能策略：";
        _pdfStrategy.DropDownStyle = ComboBoxStyle.DropDownList;
        _pdfStrategy.Location = new Point(120, 0);
        _pdfStrategy.Width = 300;
        _pdfStrategy.AccessibleName = "PDF 性能策略";
        _pdfStrategy.Items.Add(new ComboItem("自动（推荐）", (int)PdfPerformanceStrategy.Automatic));
        _pdfStrategy.Items.Add(new ComboItem("高速（可能占用更多内存）", (int)PdfPerformanceStrategy.Fast));
        _pdfStrategy.Items.Add(new ComboItem("低内存（可能耗时更长）", (int)PdfPerformanceStrategy.LowMemory));
        _pdfStrategy.SelectedIndex = 0;
        PNL_PdfOptions.Controls.Add(_pdfStrategy);
        PNL_PdfOptions.Height = Math.Max(PNL_PdfOptions.Height, _pdfStrategy.PreferredHeight + 2);
    }

    /// <summary>
    /// Probes QuestPDF availability and adjusts UI accordingly.
    /// 探测 QuestPDF 可用性并相应调整 UI。
    /// </summary>
    private void InitializePdfAvailabilityState()
    {
        if (!QuestPdfHelper.IsAvailable)
        {
            var reason = QuestPdfHelper.UnavailableReason ?? "native library load failure";
            _questPdfTooltip = new ToolTip { AutoPopDelay = 15000 };
            _pdfStrategy.Enabled = false;
            CHK_PDF.Enabled = false;
            CHK_PDF.Checked = false;
            LBL_PdfEngine.Text = "QuestPDF 当前不可用";
            _questPdfTooltip.SetToolTip(CHK_PDF,
                $"QuestPDF 引擎不可用，PDF 导出已禁用。\n原因: {reason}\n\n请查看插件目录下的 QuestPdfHelper_diagnostic.log 获取详细信息。");
            _questPdfTooltip.SetToolTip(LBL_PdfEngine,
                $"QuestPDF 引擎不可用，PDF 导出已禁用。\n原因: {reason}");

            System.Diagnostics.Debug.WriteLine($"[BoxReport] QuestPDF unavailable: {reason}");
        }
    }

    private ToolTip? _questPdfTooltip;

    /// <summary>
    /// Initializes box range NumericUpDown controls based on the save file.
    /// 根据存档文件初始化盒子范围数值控件。
    /// </summary>
    private void InitializeBoxRangeControls()
    {
        var sav = _saveProvider.SAV;
        if (sav != null)
        {
            NUD_BoxFrom.Maximum = sav.BoxCount;
            NUD_BoxTo.Maximum = sav.BoxCount;
            NUD_BoxFrom.Value = 1;
            NUD_BoxTo.Value = Math.Min(sav.BoxCount, 5);
        }
    }

    private void RB_BoxRange_CheckedChanged(object sender, EventArgs e)
    {
        PNL_BoxRange.Visible = RB_BoxRange.Checked;
    }

    private async void B_Export_Click(object sender, EventArgs e)
    {
        var sav = _saveProvider.SAV;
        if (sav == null)
        {
            MessageBox.Show("没有打开的存档文件！", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        // Validate format selection
        if (!CHK_Markdown.Checked && !CHK_PNG.Checked && !CHK_PDF.Checked && !CHK_DOCX.Checked && !CHK_Excel.Checked)
        {
            MessageBox.Show("请至少选择一种导出格式！", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        // Get target folder
        using var fbd = new FolderBrowserDialog
        {
            Description = "选择报告导出目录 (Select export folder)",
            ShowNewFolderButton = true
        };

        if (fbd.ShowDialog() != DialogResult.OK)
            return;

        var outputFolder = fbd.SelectedPath;

        var cancellation = new CancellationTokenSource();
        _exportCancellation = cancellation;
        SetExporting(true);

        try
        {
            // Gather Pokémon based on scope
            var pkWithLocation = GatherPokemonWithLocation(sav);
            if (pkWithLocation.Count == 0)
            {
                MessageBox.Show("没有找到可导出的宝可梦！", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // Build report options
            var options = BuildReportOptions();
            ReportPerformancePolicy.Apply(options, SelectedPerformanceProfile, pkWithLocation.Count, (int)_pdfVolumeLimit.Value);

            var progress = new Progress<int>(value =>
            {
                if (IsDisposed)
                    return;

                _exportProgress.Value = Math.Clamp(value, 0, 100);
                _exportStatus.Text = $"正在导出报告... {_exportProgress.Value}%";
            });

            // Keep expensive report generation off the WinForms UI thread.
            var result = await Task.Run(() =>
                new BoxReportGenerator(options, outputFolder).GenerateReport(
                    pkWithLocation, sav, cancellation.Token, progress), cancellation.Token);

            var fileText = $"\n生成文件 {result.GeneratedFiles.Count} 个。";
            var failureText = result.FailedCount > 0 ? $"\n失败 {result.FailedCount} 只。" : string.Empty;
            var warningText = result.Warnings.Count > 0 ? $"\n警告 {result.Warnings.Count} 条。" : string.Empty;
            MessageBox.Show($"报告导出完成！\n已处理 {result.ProcessedCount} 只宝可梦。{fileText}{failureText}{warningText}\n导出目录: {outputFolder}",
                "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);

            SetExporting(false);
            _exportCancellation = null;
            cancellation.Dispose();
            Close();
            return;
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed)
                MessageBox.Show("报告导出已取消。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导出失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            if (ReferenceEquals(_exportCancellation, cancellation))
            {
                _exportCancellation = null;
                SetExporting(false);
                cancellation.Dispose();
            }
        }
    }

    private void SetExporting(bool exporting)
    {
        B_Export.Enabled = !exporting;
        B_Cancel.Text = exporting ? "取消导出" : "取消";
        _exportProgress.Visible = exporting;
        _exportStatus.Visible = exporting;
        if (exporting)
        {
            _exportProgress.Value = 0;
            _exportStatus.Text = "准备导出...";
        }
    }

    private void BoxReportDialog_FormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_exportCancellation is null)
            return;

        _exportCancellation.Cancel();
        e.Cancel = true;
    }

    private List<(PKM pk, int boxIndex, int slotIndex)> GatherPokemonWithLocation(SaveFile sav)
    {
        var list = new List<(PKM pk, int boxIndex, int slotIndex)>();

        if (RB_CurrentPKM.Checked)
        {
            var pk = _pkEditor.Data;
            if (pk.Species != 0)
                list.Add((pk, sav.CurrentBox, -1));
        }
        else if (RB_Party.Checked)
        {
            GatherParty(sav, list);
        }
        else if (RB_CurrentBox.Checked)
        {
            var box = sav.CurrentBox;
            GatherBox(sav, box, list);
        }
        else if (RB_AllBoxes.Checked)
        {
            GatherAllBoxes(sav, list);
        }
        else if (RB_BoxRange.Checked)
        {
            int from = (int)NUD_BoxFrom.Value - 1; // 0-based
            int to = (int)NUD_BoxTo.Value - 1;
            if (from > to) (from, to) = (to, from); // swap if reversed
            for (int b = from; b <= to && b < sav.BoxCount; b++)
            {
                GatherBox(sav, b, list);
            }
        }
        else if (RB_AllPokemon.Checked)
        {
            // Party + All Boxes
            GatherParty(sav, list);
            GatherAllBoxes(sav, list);
        }

        return list;
    }

    private static void GatherParty(SaveFile sav, List<(PKM pk, int boxIndex, int slotIndex)> list)
    {
        if (!sav.HasParty) return;
        var party = sav.PartyData;
        for (int i = 0; i < party.Count; i++)
        {
            if (party[i].Species != 0)
                list.Add((party[i], -1, i));
        }
    }

    private static void GatherBox(SaveFile sav, int box, List<(PKM pk, int boxIndex, int slotIndex)> list)
    {
        var boxData = sav.GetBoxData(box);
        for (int i = 0; i < boxData.Length; i++)
        {
            if (boxData[i].Species != 0)
                list.Add((boxData[i], box, i));
        }
    }

    private static void GatherAllBoxes(SaveFile sav, List<(PKM pk, int boxIndex, int slotIndex)> list)
    {
        for (int b = 0; b < sav.BoxCount; b++)
        {
            GatherBox(sav, b, list);
        }
    }

    private BoxReportOptions BuildReportOptions()
    {
        var langItem = (ComboItem?)CB_Language.SelectedItem;
        int langId = BoxReportGenerator.NormalizeLanguageId(langItem?.Value ?? BoxReportOptions.DefaultLanguageId);

        return new BoxReportOptions
        {
            // Content
            IncludeSummary = CHK_Summary.Checked,
            IncludeBasicInfo = CHK_BasicInfo.Checked,
            IncludeLocationInfo = CHK_LocationInfo.Checked,
            IncludeMoves = CHK_Moves.Checked,
            IncludeSprite = CHK_Sprite.Checked,
            IncludeAdditionalInfo = CHK_AdditionalInfo.Checked,
            IncludeGameSpecific = CHK_GameSpecific.Checked,
            IncludeRibbons = CHK_Ribbons.Checked,
            IncludeRelearnMoves = CHK_RelearnMoves.Checked,
            IncludeLegalityReport = CHK_Legality.Checked || _chkAdvancedLegality.Checked,
            VerboseLegalityReport = RB_LegalityVerbose.Checked || _chkAdvancedLegality.Checked,

            AdvancedFields = GetAdvancedFields(),

            // Format
            ExportMarkdown = CHK_Markdown.Checked,
            ExportPNG = CHK_PNG.Checked,
            ExportPDF = CHK_PDF.Checked,
            PdfStrategy = _pdfStrategy.SelectedItem is ComboItem strategy
                ? (PdfPerformanceStrategy)strategy.Value : PdfPerformanceStrategy.Automatic,
            ExportDOCX = CHK_DOCX.Checked,
            ExportExcel = CHK_Excel.Checked,
            ExcelIncludeImages = CHK_ExcelImages.Checked,
            ImageLayout = RB_ImageSingleColumn.Checked ? ImageReportLayout.SingleColumn : ImageReportLayout.Grid,
            ImageFormat = GetSelectedImageFormat(),

            LanguageId = langId
        };
    }

    private ReportAdvancedFields GetAdvancedFields()
    {
        var fields = ReportAdvancedFields.None;
        if (_chkAdvancedIdentity.Checked)
            fields |= ReportAdvancedFields.Identity;
        if (_chkAdvancedRng.Checked)
            fields |= ReportAdvancedFields.Rng;
        if (_chkAdvancedEncounter.Checked)
            fields |= ReportAdvancedFields.Encounter;
        if (_chkAdvancedLegality.Checked)
            fields |= ReportAdvancedFields.DetailedLegality;
        return fields;
    }

    private void CHK_PDF_CheckedChanged(object sender, EventArgs e)
    {
        PNL_PdfOptions.Visible = CHK_PDF.Checked;
    }

    private void CHK_Excel_CheckedChanged(object sender, EventArgs e)
    {
        CHK_ExcelImages.Visible = CHK_Excel.Checked;
    }

    private void CHK_PNG_CheckedChanged(object sender, EventArgs e)
    {
        UpdateImageOptionsState();
    }

    private void UpdateImageOptionsState()
    {
        GB_ImageOptions.Enabled = CHK_PNG.Checked;
    }

    private ImageReportFormat GetSelectedImageFormat()
    {
        var item = (ComboItem?)CB_ImageFormat.SelectedItem;
        return item is null ? ImageReportFormat.Png : (ImageReportFormat)item.Value;
    }

    private void B_Cancel_Click(object sender, EventArgs e)
    {
        if (_exportCancellation is not null)
        {
            _exportCancellation.Cancel();
            _exportStatus.Text = "正在取消导出...";
            return;
        }

        Close();
    }
}

/// <summary>
/// ComboBox item with text and value.
/// 带文本和值的下拉框项。
/// </summary>
public record ComboItem(string Text, int Value)
{
    public override string ToString() => Text;
}
