using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using Xunit;

namespace AutoModTests;

public class BoxReportGeneratorTests_PdfVolumes
{
    private static BoxReportOptions Options(int limit, bool summary) => new()
    {
        ExportPDF = true, ExportExcel = false, ExportMarkdown = false, ExportDOCX = false,
        ExportPNG = false, PdfVolumeEntryLimit = limit, PdfStrategy = PdfPerformanceStrategy.LowMemory,
        IncludeSummary = summary, IncludeSprite = true, IncludeBasicInfo = true, IncludeMoves = true,
        IncludeRibbons = true, IncludeGameSpecific = true, IncludeLegalityReport = false, LanguageId = 2,
    };

    private static IEnumerable<PKM> Input(int count)
    {
        for (int i = 0; i < count; i++)
        {
            var pk = new PK9 { Species = (ushort)(1 + i % 151), Version = GameVersion.SL, PID = (uint)(1000 + i) };
            pk.CurrentLevel = 50;
            yield return pk;
        }
    }

    private static int[] SpeciesIn(string file)
    {
        using var doc = PdfDocument.Open(file);
        doc.NumberOfPages.Should().BePositive();
        return Regex.Matches(string.Concat(doc.GetPages().Select(page => ContentOrderTextExtractor.GetText(page))), @"#(\d{4})(?=\D)")
            .Select(m => int.Parse(m.Groups[1].Value)).ToArray();
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public void VolumeExport_PreservesEntryOrderAndPublishesCompleteSet(int count, bool summary)
    {
        TestUtil.InitializePKHeXEnvironment();
        QuestPdfHelper.IsAvailable.Should().BeTrue();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            int enumerations = 0;
            IEnumerable<PKM> Source()
            {
                if (++enumerations != 1) throw new InvalidOperationException("Repeated input");
                foreach (var pk in Input(count)) yield return pk;
            }
            var generator = new BoxReportGenerator(Options(2, summary), dir.FullName);
            var result = generator.GenerateReportFromSequence(Source(), new SAV9SV(), count);
            result.ProcessedCount.Should().Be(count);
            result.FailedCount.Should().Be(0);
            enumerations.Should().Be(1);
            var parts = result.GeneratedFiles.Where(p => Path.GetFileName(p).StartsWith("part")).ToArray();
            parts.Length.Should().Be(Math.Max(1, (count + 1) / 2));
            parts.SelectMany(SpeciesIn).Should().Equal(Enumerable.Range(1, count));
            result.GeneratedFiles.Count.Should().Be(parts.Length + (summary ? 1 : 0));
            if (summary)
            {
                Path.GetFileName(result.GeneratedFiles[0]).Should().Be("summary.pdf");
                SpeciesIn(result.GeneratedFiles[0]).Should().BeEmpty();
            }
            Directory.GetDirectories(dir.FullName).Should().ContainSingle();
            Directory.GetFiles(dir.FullName).Should().BeEmpty();
            Directory.GetFiles(Path.GetDirectoryName(parts[0])!).Length.Should().Be(result.GeneratedFiles.Count);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void VolumeExport_CancellationAfterRenderedVolumeRemovesStagingSet()
    {
        TestUtil.InitializePKHeXEnvironment();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var cts = new CancellationTokenSource();
            IEnumerable<PKM> Source()
            {
                int i = 0;
                foreach (var pk in Input(10))
                {
                    if (++i == 4) cts.Cancel();
                    yield return pk;
                }
            }
            var generator = new BoxReportGenerator(Options(2, true), dir.FullName);
            Action run = () => generator.GenerateReportFromSequence(Source(), new SAV9SV(), cancellationToken: cts.Token);
            run.Should().Throw<OperationCanceledException>();
            Directory.GetFileSystemEntries(dir.FullName).Should().BeEmpty();
        }
        finally { dir.Delete(true); }
    }

    [ReportBenchmarkFact]
    public void ExtremePdfVolumes_ValidateAllEntries()
    {
        TestUtil.InitializePKHeXEnvironment();
        int count = int.Parse(Environment.GetEnvironmentVariable("BOX_REPORT_COUNT") ?? "25000");
        int limit = int.Parse(Environment.GetEnvironmentVariable("BOX_REPORT_VOLUME_LIMIT") ?? "1000");
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options(limit, false);
            var generator = new BoxReportGenerator(options, dir.FullName);
            var warmup = generator.GenerateReportFromSequence(Input(2), new SAV9SV(), 2);
            foreach (var file in warmup.GeneratedFiles) File.Delete(file);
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
            var watch = Stopwatch.StartNew();
            BoxReportResult result;
            try { result = generator.GenerateReportFromSequence(Input(count), new SAV9SV(), count); }
            finally { watch.Stop(); stop.Set(); sampler.Join(); }
            process.Refresh();
            peak = Math.Max(peak, process.WorkingSet64);
            long allocated = GC.GetTotalAllocatedBytes(true) - before;
            result.ProcessedCount.Should().Be(count);
            result.FailedCount.Should().Be(0);
            result.GeneratedFiles.Count.Should().Be((count + limit - 1) / limit);
            int seen = 0, pages = 0;
            foreach (var file in result.GeneratedFiles)
            {
                using (var doc = PdfDocument.Open(file)) pages += doc.NumberOfPages;
                var species = SpeciesIn(file);
                species.Length.Should().Be(Math.Min(limit, count - seen));
                foreach (int value in species) value.Should().Be(1 + seen++ % 151);
            }
            seen.Should().Be(count);
            var csv = FormattableString.Invariant($"{count},{limit},{watch.Elapsed.TotalMilliseconds:F3},{allocated},{initial},{peak},{result.GeneratedFiles.Sum(p => new FileInfo(p).Length)},{result.GeneratedFiles.Count},{pages},{seen}");
            string output = Environment.GetEnvironmentVariable("BOX_REPORT_RESULTS") ?? Path.GetTempPath();
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, $"pdf-volumes-{count}.csv"),
                "count,volume_limit,elapsed_ms,allocated_bytes,start_working_set_bytes,sampled_peak_working_set_bytes,file_bytes,volumes,pages,validated_entries\n" + csv + "\n");
        }
        finally { dir.Delete(true); }
    }
}
