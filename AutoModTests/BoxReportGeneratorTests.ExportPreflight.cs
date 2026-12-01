using System;
using System.IO;
using AutoModPlugins.GUI;
using FluentAssertions;
using Xunit;

namespace AutoModTests;

public class BoxReportGeneratorTests_ExportPreflight
{
    [Fact]
    public void SameRoot_CombinesOutputAndScratchWithoutDoubleCountingFreeSpace()
    {
        var options = new BoxReportOptions
        {
            ExportPDF = false, ExportExcel = true, ExportDOCX = true,
            IncludeGameSpecific = true, StreamJointReports = true,
        };
        int probes = 0;
        string root = Path.GetTempPath();
        var plan = ReportExportPreflight.Inspect(options, 2_000_000, root, root, _ =>
        {
            probes++;
            return long.MaxValue;
        });
        probes.Should().Be(1);
        plan.Drives.Should().ContainSingle();
        plan.Drives[0].SuggestedBytes.Should().Be(plan.OutputBytes + plan.ScratchBytes);
        plan.ExcelSheets.Should().Be(2);
        plan.JointSpool.Should().BeTrue();
        plan.HasWarning.Should().BeFalse();
        plan.ScratchBytes.Should().BeGreaterThan(int.MaxValue);
    }

    [Theory]
    [InlineData(1048575, 1)]
    [InlineData(1048576, 2)]
    [InlineData(2000000, 2)]
    [InlineData(0, 1)]
    public void ExcelSheetEstimate_UsesDataRowCapacity(int count, int sheets)
    {
        var options = new BoxReportOptions { ExportPDF = false, ExportExcel = true };
        string root = Path.GetTempPath();
        var plan = ReportExportPreflight.Inspect(options, count, root, root, _ => 0);
        plan.ExcelSheets.Should().Be(sheets);
        plan.HasWarning.Should().BeTrue();
    }

    [Fact]
    public void UnsupportedJointAndUnknownFreeSpace_RemainAdvisory()
    {
        var options = new BoxReportOptions { ExportPDF = true, ExportExcel = true, StreamJointReports = true };
        string root = Path.GetTempPath();
        var plan = ReportExportPreflight.Inspect(options, 6000, root, root, _ => throw new IOException("Unavailable"));
        plan.JointSpool.Should().BeFalse();
        plan.PdfVolumes.Should().Be(1);
        plan.HasWarning.Should().BeTrue();
        plan.Drives[0].AvailableBytes.Should().BeNull();
        options.PdfVolumeEntryLimit = 1000;
        var split = ReportExportPreflight.Inspect(options, 6001, root, root, _ => long.MaxValue);
        split.PdfVolumes.Should().Be(7);
        split.JointSpool.Should().BeTrue();
    }

    [Fact]
    public void DifferentRoots_SeparateOutputAndScratchBudgets()
    {
        if (!OperatingSystem.IsWindows()) return;
        var options = new BoxReportOptions { ExportPDF = false, ExportDOCX = true };
        var plan = ReportExportPreflight.Inspect(options, 10000, @"C:\reports", @"D:\scratch",
            root => root.StartsWith("C:", StringComparison.OrdinalIgnoreCase) ? long.MaxValue : 0);
        plan.Drives.Count.Should().Be(2);
        plan.Drives[0].SuggestedBytes.Should().Be(plan.OutputBytes);
        plan.Drives[0].HasWarning.Should().BeFalse();
        plan.Drives[1].SuggestedBytes.Should().Be(plan.ScratchBytes);
        plan.Drives[1].HasWarning.Should().BeTrue();
    }
}
