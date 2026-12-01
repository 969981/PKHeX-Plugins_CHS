using System;
using System.Collections.Generic;
using System.IO;

namespace AutoModPlugins.GUI;

internal sealed record ReportDiskSpaceCheck(string Location, long SuggestedBytes, long? AvailableBytes)
{
    internal bool HasWarning => !AvailableBytes.HasValue || AvailableBytes.Value < SuggestedBytes;
}

internal sealed record ReportExportPreflight(int Count, int? ExcelSheets, int? PdfVolumes, bool StreamImages,
    bool JointSpool, long OutputBytes, long ScratchBytes, IReadOnlyList<ReportDiskSpaceCheck> Drives)
{
    private const long MiB = 1024L * 1024;
    private const long KiB = 1024L;
    internal bool HasWarning
    {
        get
        {
            foreach (var drive in Drives)
                if (drive.HasWarning) return true;
            return false;
        }
    }

    /// <summary>
    /// Advisory sizing heuristic, not an upper bound or reservation. Evaluate already-resolved
    /// options. Keep output and temporary storage separate unless their path roots match.
    /// </summary>
    internal static ReportExportPreflight Inspect(BoxReportOptions options, int count, string outputPath,
        string tempPath, Func<string, long?>? probe = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        probe ??= AvailableSpace;
        int formats = (options.ExportMarkdown ? 1 : 0) + (options.ExportExcel ? 1 : 0) +
            (options.ExportDOCX ? 1 : 0) + (options.ExportPDF ? 1 : 0) + (options.ExportPNG ? 1 : 0);
        bool joint = options.StreamJointReports && formats > 1 &&
            (!options.ExportPDF || options.PdfVolumeEntryLimit > 0) &&
            (!options.ExportPNG || options.StreamImagePages);
        int? sheets = options.ExportExcel ? Divide(count, 1048575) : null;
        int? volumes = options.ExportPDF ? options.PdfVolumeEntryLimit > 0
            ? Divide(count, options.PdfVolumeEntryLimit) : 1 : null;

        // Deliberately round upward from typical observed report sizes. Rich reports
        // can exceed these planning rates substantially, especially with unique media.
        long outputRate = (options.ExportExcel ? 2L : 0) + (options.ExportDOCX ? 4L : 0) +
            (options.ExportMarkdown ? 8L : 0) + (options.ExportPDF ? 8L : 0) +
            (options.ExportPNG ? options.ImageFormat == ImageReportFormat.Bmp ? 1024L : 64L : 0);
        if (options.IncludeSprite || options.IncludeRibbons)
            outputRate += formats * 8L;
        if (options.VerboseLegalityReport)
            outputRate += formats * 8L;

        // Scratch XML for dynamic spreadsheets and streaming DOCX can be much
        // larger than compressed output. Sum budgets rather than assume overlap.
        long scratchRate = (options.ExportExcel && options.IncludeGameSpecific ? 16L : 0) +
            (options.ExportDOCX ? 32L : 0) + (options.ExportMarkdown ? 8L : 0) +
            (joint ? 8L : 0) + (formats > 1 ? 8L : 0) +
            (options.ExportExcel && options.ExcelIncludeImages && options.IncludeSprite ? 1L : 0);
        long outputBytes = checked(64 * MiB + count * outputRate * KiB);
        long scratchBytes = scratchRate == 0 ? 0 : checked(64 * MiB + count * scratchRate * KiB);
        var drives = new List<ReportDiskSpaceCheck>(2);
        string? outputRoot = GetRoot(outputPath), tempRoot = GetRoot(tempPath);
        if (scratchBytes > 0 && outputRoot != null && tempRoot != null &&
            string.Equals(outputRoot, tempRoot, StringComparison.OrdinalIgnoreCase))
        {
            drives.Add(new("输出与临时目录（相同路径根） " + outputRoot,
                checked(outputBytes + scratchBytes), SafeProbe(outputRoot, probe)));
        }
        else
        {
            drives.Add(new("输出目录 " + (outputRoot ?? outputPath), outputBytes, SafeProbe(outputRoot, probe)));
            if (scratchBytes > 0)
                drives.Add(new("临时目录 " + (tempRoot ?? tempPath), scratchBytes, SafeProbe(tempRoot, probe)));
        }
        return new(count, sheets, volumes, options.ExportPNG && options.StreamImagePages, joint,
            outputBytes, scratchBytes, drives);
    }

    private static int Divide(int count, int capacity) =>
        Math.Max(1, (int)(((long)count + capacity - 1) / capacity));

    private static string? GetRoot(string path)
    {
        try { return Path.GetPathRoot(Path.GetFullPath(path)); }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        { return null; }
    }

    private static long? SafeProbe(string? root, Func<string, long?> probe)
    {
        if (root == null) return null;
        try
        {
            long? available = probe(root);
            return available >= 0 ? available : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        { return null; }
    }

    private static long? AvailableSpace(string root)
    {
        var drive = new DriveInfo(root);
        return drive.IsReady ? drive.AvailableFreeSpace : null;
    }

    private static string Size(long bytes) => $"{bytes / (double)MiB:N1} MiB";

    internal string Describe()
    {
        var lines = new List<string> { $"待处理：{Count:N0} 只宝可梦" };
        if (ExcelSheets.HasValue) lines.Add($"Excel：预计 {ExcelSheets.Value:N0} 张数据工作表（汇总表另计）");
        if (PdfVolumes.HasValue) lines.Add($"PDF：预计 {PdfVolumes.Value:N0} 卷（分卷时汇总文件另计）");
        if (StreamImages) lines.Add("图片：逐页输出，汇总独立保存");
        lines.Add(JointSpool ? "联合报告：使用压缩磁盘中间层" : "联合磁盘中间层：未启用");
        lines.Add($"建议预留输出空间：{Size(OutputBytes)}");
        if (ScratchBytes > 0) lines.Add($"建议预留临时空间：{Size(ScratchBytes)}");
        foreach (var drive in Drives)
        {
            string available = drive.AvailableBytes.HasValue ? Size(drive.AvailableBytes.Value) : "无法查询";
            lines.Add($"{drive.Location}：可用 {available}，建议 {Size(drive.SuggestedBytes)}");
        }
        if (HasWarning) lines.Add("注意：可用空间可能不足或无法确认。");
        lines.Add("上述空间仅为经验估算，并非容量上限；实际受图片、字段、压缩率及磁盘挂载方式影响。是否继续？");
        return string.Join(Environment.NewLine, lines);
    }
}
