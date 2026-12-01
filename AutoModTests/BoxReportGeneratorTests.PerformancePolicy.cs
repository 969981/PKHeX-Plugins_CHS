using System;
using AutoModPlugins.GUI;
using FluentAssertions;
using Xunit;

namespace AutoModTests;

public class BoxReportGeneratorTests_PerformancePolicy
{
    [Theory]
    [InlineData(0, 100000, false, false, false)]
    [InlineData(1, 5999, false, false, false)]
    [InlineData(1, 6000, true, true, false)]
    [InlineData(1, 24999, true, true, false)]
    [InlineData(1, 25000, true, true, true)]
    [InlineData(2, 1, true, true, true)]
    public void Apply_ResolvesThresholdsWithoutChangingSelectedFormats(int profile, int count,
        bool pdf, bool image, bool joint)
    {
        var options = new BoxReportOptions
        {
            ExportPDF = true, ExportPNG = true, ExportExcel = true,
            ExportDOCX = false, ExportMarkdown = false,
            PdfStrategy = PdfPerformanceStrategy.Fast,
        };
        ReportPerformancePolicy.Apply(options, (ReportPerformanceProfile)profile, count, 700);
        options.PdfVolumeEntryLimit.Should().Be(pdf ? 700 : 0);
        options.StreamImagePages.Should().Be(image);
        options.StreamJointReports.Should().Be(joint);
        options.PdfStrategy.Should().Be(profile == 2 ? PdfPerformanceStrategy.LowMemory : PdfPerformanceStrategy.Fast);
        options.ExportPDF.Should().BeTrue();
        options.ExportPNG.Should().BeTrue();
        options.ExportExcel.Should().BeTrue();
        options.ExportMarkdown.Should().BeFalse();
        options.ExportDOCX.Should().BeFalse();
    }

    [Fact]
    public void SingleExcel_DoesNotEnableJointOrUnusedFormats()
    {
        var options = new BoxReportOptions { ExportPDF = false, ExportExcel = true };
        ReportPerformancePolicy.Apply(options, ReportPerformanceProfile.LowMemory, 100000);
        options.StreamJointReports.Should().BeFalse();
        options.StreamImagePages.Should().BeFalse();
        options.PdfVolumeEntryLimit.Should().Be(0);
    }

    [Fact]
    public void Compatible_PreservesExplicitOptions()
    {
        var options = new BoxReportOptions { PdfVolumeEntryLimit = 250, StreamImagePages = true, StreamJointReports = true };
        ReportPerformancePolicy.Apply(options, ReportPerformanceProfile.Compatible, 100000);
        options.PdfVolumeEntryLimit.Should().Be(250);
        options.StreamImagePages.Should().BeTrue();
        options.StreamJointReports.Should().BeTrue();
    }
}
