using System;
using System.Collections.Generic;

namespace AutoModPlugins.GUI;

public partial class BoxReportGenerator
{
    /// <summary>
    /// Generates a PDF report using QuestPDF only.
    /// 使用 QuestPDF 生成 PDF 报告。
    /// </summary>
    private void GeneratePDF(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
    {
        if (!QuestPdfHelper.IsAvailable)
        {
            var reason = QuestPdfHelper.UnavailableReason ?? "native library load failure";
            throw new InvalidOperationException(
                $"QuestPDF 引擎不可用，无法导出 PDF。原因: {reason}");
        }

        try
        {
            GenerateQuestPDF(entries, path, summary);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("QuestPDF 导出失败，请查看详细异常信息。", ex);
        }
    }
}
