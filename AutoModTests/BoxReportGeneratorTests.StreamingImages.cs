using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using Xunit;

namespace AutoModTests;

public class BoxReportGeneratorTests_StreamingImages
{
    private static BoxReportOptions Options(bool summary = false) => new()
    {
        ExportPDF = false, ExportPNG = true, ExportDOCX = false, ExportExcel = false, ExportMarkdown = false,
        StreamImagePages = true, IncludeSummary = summary, IncludeSprite = true,
        IncludeGameSpecific = true, IncludeLegalityReport = false, LanguageId = 2,
    };

    private static IEnumerable<PKM> Input(int count, bool lateStats = false)
    {
        for (int i = 0; i < count; i++)
        {
            var pk = new PK9 { Species = (ushort)(1 + i % 151), Version = GameVersion.SL, PID = (uint)(100 + i) };
            pk.CurrentLevel = 50;
            if (lateStats && i == count - 1) pk.HT_HP = true;
            yield return pk;
        }
    }

    private static void CheckBitmap(string path)
    {
        using var bmp = new Bitmap(path);
        bmp.Width.Should().BeInRange(1, BoxReportGenerator.ImageMaxDimension);
        bmp.Height.Should().BeInRange(1, BoxReportGenerator.ImageMaxDimension);
        ((long)bmp.Width * bmp.Height * 4).Should().BeLessThanOrEqualTo(BoxReportGenerator.ImageMaxBitmapBytes);
    }

    [Theory]
    [InlineData(0, false, ImageReportFormat.Png)]
    [InlineData(4, false, ImageReportFormat.Png)]
    [InlineData(5, true, ImageReportFormat.Png)]
    [InlineData(5, true, ImageReportFormat.Jpeg)]
    [InlineData(5, true, ImageReportFormat.Bmp)]
    [InlineData(5, true, ImageReportFormat.Gif)]
    public void PageSets_RespectBoundsAndEnumerateOnce(int count, bool summary, ImageReportFormat format)
    {
        TestUtil.InitializePKHeXEnvironment();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options(summary);
            options.ImageFormat = format;
            int enumerations = 0;
            IEnumerable<PKM> Source()
            {
                if (++enumerations != 1) throw new InvalidOperationException("Repeated input");
                foreach (var pk in Input(count, true)) yield return pk;
            }
            var generator = new BoxReportGenerator(options, dir.FullName) { StreamingImagePageEntryLimit = 2 };
            var result = generator.GenerateReportFromSequence(Source(), new SAV9SV(), count);
            result.ProcessedCount.Should().Be(count);
            result.FailedCount.Should().Be(0);
            enumerations.Should().Be(1);
            result.GeneratedFiles.Count.Should().Be(Math.Max(1, (count + 1) / 2) + (summary ? 1 : 0));
            Directory.GetDirectories(dir.FullName).Should().ContainSingle();
            Directory.GetFiles(dir.FullName).Should().BeEmpty();
            foreach (var file in result.GeneratedFiles) CheckBitmap(file);
            if (summary) Path.GetFileNameWithoutExtension(result.GeneratedFiles[0]).Should().Be("summary");
            if (format == ImageReportFormat.Png)
                foreach (var file in result.GeneratedFiles) File.ReadAllBytes(file)[25].Should().Be(2);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void StreamingPage_CardPixelsMatchExistingRenderer()
    {
        TestUtil.InitializePKHeXEnvironment();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options();
            options.StreamImagePages = false;
            var generator = new BoxReportGenerator(options, dir.FullName);
            var baseline = generator.GenerateReport(Input(3, true).ToList(), new SAV9SV()).GeneratedFiles.Single();
            options.StreamImagePages = true;
            var candidate = generator.GenerateReportFromSequence(Input(3, true), new SAV9SV(), 3).GeneratedFiles.Single();
            using var a = new Bitmap(baseline);
            using var b = new Bitmap(candidate);
            a.Size.Should().Be(b.Size);
            int differences = 0;
            for (int y = 86; y < a.Height; y++)
                for (int x = 0; x < a.Width; x++)
                    if (a.GetPixel(x, y).ToArgb() != b.GetPixel(x, y).ToArgb()) differences++;
            differences.Should().Be(0);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void StreamingPages_CancellationRemovesStagingAfterRenderedPage()
    {
        TestUtil.InitializePKHeXEnvironment();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var cts = new CancellationTokenSource();
            var generator = new BoxReportGenerator(Options(true), dir.FullName) { StreamingImagePageEntryLimit = 2 };
            generator.ImagePageMeasured = (_, _) => cts.Cancel();
            Action run = () => generator.GenerateReportFromSequence(Input(10), new SAV9SV(), 10, cts.Token);
            run.Should().Throw<OperationCanceledException>();
            Directory.GetFileSystemEntries(dir.FullName).Should().BeEmpty();
        }
        finally { dir.Delete(true); }
    }

    [ReportBenchmarkFact]
    public void ExtremeStreamingImages_ValidatePageBounds()
    {
        TestUtil.InitializePKHeXEnvironment();
        int count = int.Parse(Environment.GetEnvironmentVariable("BOX_REPORT_COUNT") ?? "6000");
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var generator = new BoxReportGenerator(Options(true), dir.FullName);
            generator.GenerateReportFromSequence(Input(3), new SAV9SV(), 3);
            foreach (var folder in Directory.GetDirectories(dir.FullName)) Directory.Delete(folder, true);
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            using var process = Process.GetCurrentProcess();
            process.Refresh();
            long initial = process.WorkingSet64, peak = initial;
            using var stop = new ManualResetEventSlim(false);
            var sampler = new Thread(() =>
            {
                using var sample = Process.GetCurrentProcess();
                while (!stop.Wait(20))
                {
                    sample.Refresh();
                    peak = Math.Max(peak, sample.WorkingSet64);
                }
            }) { IsBackground = true };
            sampler.Start();
            long before = GC.GetTotalAllocatedBytes(true);
            var timer = Stopwatch.StartNew();
            BoxReportResult result;
            try { result = generator.GenerateReportFromSequence(Input(count, true), new SAV9SV(), count); }
            finally { timer.Stop(); stop.Set(); sampler.Join(); }
            process.Refresh();
            peak = Math.Max(peak, process.WorkingSet64);
            long allocated = GC.GetTotalAllocatedBytes(true) - before;
            result.ProcessedCount.Should().Be(count);
            result.FailedCount.Should().Be(0);
            foreach (var file in result.GeneratedFiles) CheckBitmap(file);
            var output = Environment.GetEnvironmentVariable("BOX_REPORT_RESULTS") ?? Path.GetTempPath();
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, $"streaming-images-{count}.csv"),
                "count,elapsed_ms,allocated_bytes,start_working_set_bytes,sampled_peak_working_set_bytes,file_bytes,pages\n" +
                FormattableString.Invariant($"{count},{timer.Elapsed.TotalMilliseconds:F3},{allocated},{initial},{peak},{result.GeneratedFiles.Sum(p => new FileInfo(p).Length)},{result.GeneratedFiles.Count - 1}\n"));
        }
        finally { dir.Delete(true); }
    }
}
