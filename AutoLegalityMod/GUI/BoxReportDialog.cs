using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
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

    /// <summary>
    /// Initializes a new instance of the <see cref="BoxReportDialog"/> class.
    /// 初始化 <see cref="BoxReportDialog"/> 类的新实例。
    /// </summary>
    public BoxReportDialog(ISaveFileProvider saveProvider, IPKMView pkEditor)
    {
        _saveProvider = saveProvider;
        _pkEditor = pkEditor;
        InitializeComponent();
        InitializeLanguageComboBox();
        InitializePdfEngineState();
        InitializeBoxRangeControls();
        this.Text = "宝可梦报告生成器 (Box Report Generator)";
    }

    private void InitializeLanguageComboBox()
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
        CB_Language.SelectedIndex = 0;
    }

    /// <summary>
    /// Probes QuestPDF availability and adjusts UI accordingly.
    /// 探测 QuestPDF 可用性并相应调整 UI。
    /// </summary>
    private void InitializePdfEngineState()
    {
        if (!QuestPdfHelper.IsAvailable)
        {
            // QuestPDF is not usable — select PdfSharpCore and disable the QuestPDF option
            RB_EnginePdfSharp.Checked = true;
            RB_EngineQuestPDF.Enabled = false;

            // Short label text — full details go to tooltip only
            RB_EngineQuestPDF.Text = "QuestPDF (不可用)";

            var reason = QuestPdfHelper.UnavailableReason ?? "native library load failure";
            _questPdfTooltip = new ToolTip { AutoPopDelay = 15000 };
            _questPdfTooltip.SetToolTip(RB_EngineQuestPDF,
                $"QuestPDF 引擎不可用，已自动选择 PdfSharpCore。\n原因: {reason}\n\n请查看插件目录下的 QuestPdfHelper_diagnostic.log 获取详细信息。");

            // Ensure PdfSharpCore defaults to image mode (图片转PDF)
            RB_PDFImage.Checked = true;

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

    private void B_Export_Click(object sender, EventArgs e)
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

            // Generate reports
            var generator = new BoxReportGenerator(options, outputFolder);
            var result = generator.GenerateReport(pkWithLocation, sav);

            MessageBox.Show($"报告导出完成！\n已处理 {result.ProcessedCount} 只宝可梦。\n导出目录: {outputFolder}",
                "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);

            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导出失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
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
        int langId = langItem?.Value ?? 9;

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
            IncludeLegalityReport = CHK_Legality.Checked,
            VerboseLegalityReport = RB_LegalityVerbose.Checked,

            // Format
            ExportMarkdown = CHK_Markdown.Checked,
            ExportPNG = CHK_PNG.Checked,
            ExportPDF = CHK_PDF.Checked,
            PdfEngine = RB_EngineQuestPDF.Checked ? PdfEngine.QuestPDF : PdfEngine.PdfSharpCore,
            NativePDF = RB_PDFNative.Checked,
            ExportDOCX = CHK_DOCX.Checked,
            ExportExcel = CHK_Excel.Checked,
            ExcelIncludeImages = CHK_ExcelImages.Checked,

            LanguageId = langId
        };
    }

    private void CHK_PDF_CheckedChanged(object sender, EventArgs e)
    {
        var pdfChecked = CHK_PDF.Checked;
        PNL_PdfOptions.Visible = pdfChecked;
        if (pdfChecked)
        {
            RB_EngineQuestPDF.Enabled = QuestPdfHelper.IsAvailable;
            PNL_PdfSharpMode.Visible = RB_EnginePdfSharp.Checked;
        }
    }

    private void RB_PdfEngine_CheckedChanged(object sender, EventArgs e)
    {
        PNL_PdfSharpMode.Visible = CHK_PDF.Checked && RB_EnginePdfSharp.Checked;
    }

    private void CHK_Excel_CheckedChanged(object sender, EventArgs e)
    {
        CHK_ExcelImages.Visible = CHK_Excel.Checked;
    }

    private void B_Cancel_Click(object sender, EventArgs e)
    {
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
