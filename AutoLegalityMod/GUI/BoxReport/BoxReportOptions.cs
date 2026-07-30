using System;

namespace AutoModPlugins.GUI;

/// <summary>
/// PDF rendering engine selection.
/// PDF 渲染引擎选择。
/// </summary>
public enum PdfEngine
{
    /// <summary>QuestPDF - Modern fluent API PDF engine (default) / QuestPDF - 现代流式 API PDF 引擎（默认）</summary>
    QuestPDF,

    /// <summary>Legacy compatibility value. PDF export now always uses QuestPDF. / 兼容旧配置的保留值，当前 PDF 导出始终使用 QuestPDF。</summary>
    PdfSharpCore,
}

[Flags]
public enum ReportAdvancedFields
{
    None = 0,
    Identity = 1,
    Rng = 2,
    Encounter = 4,
    DetailedLegality = 8,
}

/// <summary>
/// Layout used by the image report exporter.
/// 图片报告导出时使用的布局。
/// </summary>
public enum ImageReportLayout
{
    /// <summary>Three-column overview cards / 三列总览卡片</summary>
    Grid,

    /// <summary>Single-column detail cards / 单列详情卡片</summary>
    SingleColumn,
}

/// <summary>
/// File format used by the image report exporter.
/// 图片报告导出的文件格式。
/// </summary>
public enum ImageReportFormat
{
    Png,
    Jpeg,
    Bmp,
    Gif,
}

/// <summary>
/// Options for box report generation.
/// 盒子报告生成选项。
/// </summary>
public class BoxReportOptions
{
    /// <summary>Historical default language: Simplified Chinese.</summary>
    public const int DefaultLanguageId = 9;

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
    public bool IncludeRibbons { get; set; } = true;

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
    public bool ExportMarkdown { get; set; }

    /// <summary>Export as PNG image / 导出为 PNG 图片</summary>
    public bool ExportPNG { get; set; }

    /// <summary>Export as PDF document / 导出为 PDF 文档</summary>
    public bool ExportPDF { get; set; } = true;


    /// <summary>Legacy compatibility option retained for older serialized settings. PDF export now always uses QuestPDF. / 为兼容旧设置保留，当前 PDF 导出始终使用 QuestPDF。</summary>
    public bool NativePDF { get; set; }

    /// <summary>Legacy compatibility option retained for older callers. PDF export now always uses QuestPDF. / 为兼容旧调用方保留，当前 PDF 导出始终使用 QuestPDF。</summary>
    public PdfEngine PdfEngine { get; set; } = PdfEngine.QuestPDF;

    /// <summary>Export as DOCX document / 导出为 DOCX 文档</summary>
    public bool ExportDOCX { get; set; }

    /// <summary>Export as Excel spreadsheet / 导出为 Excel 表格</summary>
    public bool ExportExcel { get; set; }

    /// <summary>Include sprite images in Excel / Excel 中包含精灵图片</summary>
    public bool ExcelIncludeImages { get; set; }

    /// <summary>PNG image report layout / PNG 图片报告布局</summary>
    public ImageReportLayout ImageLayout { get; set; } = ImageReportLayout.Grid;

    /// <summary>Image report file format / 图片报告文件格式</summary>
    public ImageReportFormat ImageFormat { get; set; } = ImageReportFormat.Png;

    /// <summary>Optional advanced report fields / 可选高级报告字段</summary>
    public ReportAdvancedFields AdvancedFields { get; set; }

    /// <summary>Language ID for localization / 本地化语言ID</summary>
    public int LanguageId { get; set; } = DefaultLanguageId; // Default: Simplified Chinese
}
