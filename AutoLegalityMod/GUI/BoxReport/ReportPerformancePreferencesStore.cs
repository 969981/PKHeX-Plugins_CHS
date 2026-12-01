using System;
using System.IO;
using System.Text.Json;

namespace AutoModPlugins.GUI;

internal sealed record ReportPerformancePreferences(ReportPerformanceProfile Profile, int PdfVolumeEntries)
{
    internal static ReportPerformancePreferences Default { get; } =
        new(ReportPerformanceProfile.Compatible, ReportPerformancePolicy.DefaultPdfVolumeEntries);

    internal ReportPerformancePreferences Normalize() => new(
        Enum.IsDefined(Profile) ? Profile : ReportPerformanceProfile.Compatible,
        PdfVolumeEntries is >= 100 and <= 10000 ? PdfVolumeEntries : ReportPerformancePolicy.DefaultPdfVolumeEntries);
}

/// <summary>Per-user report settings, isolated from the shared plugin configuration.</summary>
internal static class ReportPerformancePreferencesStore
{
    internal static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PKHeX-Plugins-CHS", "report-performance.json");

    internal static ReportPerformancePreferences Load(string path, out string? warning)
    {
        warning = null;
        try
        {
            if (!File.Exists(path)) return ReportPerformancePreferences.Default;
            using var stream = File.OpenRead(path);
            if (stream.Length > 64 * 1024) throw new InvalidDataException("Report preference file is too large.");
            var settings = JsonSerializer.Deserialize<ReportPerformancePreferences>(stream)
                ?? throw new InvalidDataException("Report preferences are empty.");
            var normalized = settings.Normalize();
            if (settings != normalized) warning = "报告性能设置包含无效值，已使用安全默认值。";
            return normalized;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            warning = "无法读取报告性能设置，已使用默认值：" + ex.Message;
            return ReportPerformancePreferences.Default;
        }
    }

    internal static void Save(string path, ReportPerformancePreferences settings)
    {
        string fullPath = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $".report-performance-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, settings.Normalize());
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, fullPath, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
