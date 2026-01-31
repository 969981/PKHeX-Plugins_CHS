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

    private void B_Export_Click(object sender, EventArgs e)
    {
        var sav = _saveProvider.SAV;
        if (sav == null)
        {
            MessageBox.Show("没有打开的存档文件！", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        // Validate format selection
        if (!CHK_Markdown.Checked && !CHK_PNG.Checked && !CHK_PDF.Checked && !CHK_DOCX.Checked)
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
            var pkList = GatherPokemon(sav);
            if (pkList.Count == 0)
            {
                MessageBox.Show("没有找到可导出的宝可梦！", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // Build report options
            var options = BuildReportOptions();

            // Generate reports
            var generator = new BoxReportGenerator(options, outputFolder);
            var result = generator.GenerateReport(pkList, sav);

            MessageBox.Show($"报告导出完成！\n已处理 {result.ProcessedCount} 只宝可梦。\n导出目录: {outputFolder}",
                "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);

            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导出失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private List<PKM> GatherPokemon(SaveFile sav)
    {
        var list = new List<PKM>();

        if (RB_CurrentPKM.Checked)
        {
            var pk = _pkEditor.Data;
            if (pk.Species != 0)
                list.Add(pk);
        }
        else if (RB_Party.Checked)
        {
            if (sav.HasParty)
            {
                var party = sav.PartyData;
                foreach (var pk in party)
                {
                    if (pk.Species != 0)
                        list.Add(pk);
                }
            }
        }
        else if (RB_CurrentBox.Checked)
        {
            var boxData = sav.GetBoxData(sav.CurrentBox);
            foreach (var pk in boxData)
            {
                if (pk.Species != 0)
                    list.Add(pk);
            }
        }
        else if (RB_AllBoxes.Checked)
        {
            for (int i = 0; i < sav.BoxCount; i++)
            {
                var boxData = sav.GetBoxData(i);
                foreach (var pk in boxData)
                {
                    if (pk.Species != 0)
                        list.Add(pk);
                }
            }
        }

        return list;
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
            NativePDF = RB_PDFNative.Checked,
            ExportDOCX = CHK_DOCX.Checked,

            LanguageId = langId
        };
    }

    private void CHK_PDF_CheckedChanged(object sender, EventArgs e)
    {
        RB_PDFImage.Enabled = CHK_PDF.Checked;
        RB_PDFNative.Enabled = CHK_PDF.Checked;
    }

    private void B_Cancel_Click(object sender, EventArgs e)
    {
        Close();
    }
}

/// <summary>
/// Options for box report generation.
/// 盒子报告生成选项。
/// </summary>
public class BoxReportOptions
{
    // Content options
    /// <summary>Include basic info (PID, Nature, Ability, IVs, EVs, OT) / 包含基础信息</summary>
    public bool IncludeBasicInfo { get; set; } = true;

    /// <summary>Include location info (Box name, Slot) / 包含位置信息</summary>
    public bool IncludeLocationInfo { get; set; } = true;

    /// <summary>Include moves / 包含招式</summary>
    public bool IncludeMoves { get; set; } = true;

    /// <summary>Include sprite images / 包含精灵图片</summary>
    public bool IncludeSprite { get; set; } = true;

    /// <summary>Include additional info (Met location, Date, etc.) / 包含附加信息</summary>
    public bool IncludeAdditionalInfo { get; set; } = true;

    /// <summary>Include ribbons / 包含缎带</summary>
    public bool IncludeRibbons { get; set; }

    /// <summary>Include relearn moves / 包含回忆技能</summary>
    public bool IncludeRelearnMoves { get; set; }

    /// <summary>Include legality report / 包含合法性报告</summary>
    public bool IncludeLegalityReport { get; set; } = true;

    /// <summary>Use verbose legality report / 使用详细合法性报告</summary>
    public bool VerboseLegalityReport { get; set; }

    /// <summary>Include summary header / 包含摘要头部</summary>
    public bool IncludeSummary { get; set; } = true;

    /// <summary>Include game-specific data (Tera Type, Dynamax, etc.) / 包含游戏特殊数据</summary>
    public bool IncludeGameSpecific { get; set; } = true;

    // Export format options
    /// <summary>Export as Markdown / 导出为 Markdown</summary>
    public bool ExportMarkdown { get; set; } = true;

    /// <summary>Export as PNG image / 导出为 PNG 图片</summary>
    public bool ExportPNG { get; set; }

    /// <summary>Export as PDF document / 导出为 PDF 文档</summary>
    public bool ExportPDF { get; set; }


    /// <summary>Use native PDF rendering (vs image-based) / 使用原生PDF渲染</summary>
    public bool NativePDF { get; set; }

    /// <summary>Export as DOCX document / 导出为 DOCX 文档</summary>
    public bool ExportDOCX { get; set; }

    /// <summary>Language ID for localization / 本地化语言ID</summary>
    public int LanguageId { get; set; } = 9; // Default: Simplified Chinese
}

/// <summary>
/// Result of report generation.
/// 报告生成结果。
/// </summary>
public class BoxReportResult
{
    public int ProcessedCount { get; set; }
    public List<string> GeneratedFiles { get; set; } = [];
}

/// <summary>
/// ComboBox item with text and value.
/// 带文本和值的下拉框项。
/// </summary>
public record ComboItem(string Text, int Value)
{
    public override string ToString() => Text;
}
