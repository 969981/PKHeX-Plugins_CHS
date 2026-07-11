using System.Collections.Generic;

namespace AutoModPlugins.GUI;

/// <summary>
/// Result of report generation.
/// 报告生成结果。
/// </summary>
public class BoxReportResult
{
    public int ProcessedCount { get; set; }
    public int FailedCount { get; set; }
    public List<string> Failures { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
    public List<string> GeneratedFiles { get; set; } = [];
}
