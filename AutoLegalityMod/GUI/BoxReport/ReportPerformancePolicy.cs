using System;

namespace AutoModPlugins.GUI;

/// <summary>Explicit UI/API performance selection; compatibility is the default.</summary>
internal enum ReportPerformanceProfile { Compatible, Automatic, LowMemory }

internal static class ReportPerformancePolicy
{
    internal const int DefaultPdfVolumeEntries = 1000;
    internal const int IndividualThreshold = 6000;
    internal const int JointThreshold = 25000;

    /// <summary>Apply only opt-in changes to a freshly built options object.</summary>
    internal static void Apply(BoxReportOptions options, ReportPerformanceProfile profile, int count,
        int pdfVolumeEntries = DefaultPdfVolumeEntries)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (profile == ReportPerformanceProfile.Compatible) return;
        if (profile is not (ReportPerformanceProfile.Automatic or ReportPerformanceProfile.LowMemory))
            throw new ArgumentOutOfRangeException(nameof(profile));
        if (pdfVolumeEntries < 1) throw new ArgumentOutOfRangeException(nameof(pdfVolumeEntries));
        int formats = (options.ExportMarkdown ? 1 : 0) + (options.ExportExcel ? 1 : 0) +
            (options.ExportDOCX ? 1 : 0) + (options.ExportPDF ? 1 : 0) + (options.ExportPNG ? 1 : 0);
        bool force = profile == ReportPerformanceProfile.LowMemory;
        bool joint = formats > 1 && (force || count >= JointThreshold);
        bool individual = force || count >= IndividualThreshold || joint;
        if (individual && options.ExportPDF)
        {
            options.PdfVolumeEntryLimit = pdfVolumeEntries;
            if (force) options.PdfStrategy = PdfPerformanceStrategy.LowMemory;
        }
        if (individual && options.ExportPNG) options.StreamImagePages = true;
        if (joint) options.StreamJointReports = true;
    }
}
