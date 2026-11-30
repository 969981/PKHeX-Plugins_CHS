using System.Collections.Generic;

namespace AutoModPlugins.GUI;

/// <summary>
/// Result of report generation.
/// 报告生成结果。
/// </summary>
public class BoxReportResult
{
    // Diagnostic count for joint document exports; null when no shared store was used.
    internal int? SharedImageEncodingCount { get; set; }
    internal long? JointSpoolBytes { get; set; }
    internal int? JointSpoolBitmapCount { get; set; }
    public int ProcessedCount { get; set; }
    public int FailedCount { get; set; }
    public List<string> Failures { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
    public List<string> GeneratedFiles { get; set; } = [];
}
