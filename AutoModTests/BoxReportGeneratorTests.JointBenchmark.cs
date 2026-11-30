using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests;

public class BoxReportGeneratorTests_JointBenchmark(ITestOutputHelper output)
{
    [Fact]
    public void JointPipeline_SharingTogglePreservesOfficeContent()
    {
        TestUtil.InitializePKHeXEnvironment();
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var input = CreateInput(12);
            var sav = new SAV9SV();
            var options = CreateOptions(pdf: false);
            var generator = new BoxReportGenerator(options, directory.FullName);
            generator.DisableSharedImageEncodingForBenchmark = true;
            var baseline = generator.GenerateReport(input, sav);
            baseline.SharedImageEncodingCount.Should().BeNull();
            generator.DisableSharedImageEncodingForBenchmark = false;
            var optimized = generator.GenerateReport(input, sav);
            optimized.SharedImageEncodingCount.Should().BePositive();
            baseline.ProcessedCount.Should().Be(input.Count);
            optimized.ProcessedCount.Should().Be(input.Count);
            var before = ValidateFiles(baseline, input.Count, pdf: false);
            var after = ValidateFiles(optimized, input.Count, pdf: false);
            after.Signature.Should().Be(before.Signature);
        }
        finally { directory.Delete(true); }
    }

    [ReportBenchmarkFact]
    public void CompareJointPipeline()
    {
        TestUtil.InitializePKHeXEnvironment();
        int count = int.Parse(Environment.GetEnvironmentVariable("BOX_REPORT_COUNT") ?? "1000", CultureInfo.InvariantCulture);
        var resultDir = Environment.GetEnvironmentVariable("BOX_REPORT_RESULTS") ?? Path.GetTempPath();
        Directory.CreateDirectory(resultDir);
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var input = CreateInput(count);
            var sav = new SAV9SV();
            var options = CreateOptions(pdf: true);
            var generator = new BoxReportGenerator(options, directory.FullName);

            // Warm both code paths; excluded from timing and allocation measurements.
            foreach (bool shared in new[] { false, true })
            {
                generator.DisableSharedImageEncodingForBenchmark = !shared;
                var warm = generator.GenerateReport(input.Take(2).ToList(), sav);
                warm.GeneratedFiles.Should().HaveCount(3);
                foreach (var path in warm.GeneratedFiles) File.Delete(path);
            }

            var rows = new List<string>
            {
                "count,strategy,repeat,elapsed_ms,managed_allocated_bytes,start_working_set_bytes,sampled_peak_working_set_bytes,loh_before_bytes,loh_after_gc_bytes,gen2_collections,pdf_bytes,docx_bytes,xlsx_bytes,pdf_pages,shared_encoding_count,content_sha256"
            };
            string? signature = null;
            for (int repeat = 1; repeat <= 2; repeat++)
            foreach (bool shared in repeat % 2 == 1 ? new[] { false, true } : new[] { true, false })
            {
                generator.DisableSharedImageEncodingForBenchmark = !shared;
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                long lohBefore = GC.GetGCMemoryInfo().GenerationInfo[3].SizeAfterBytes;
                int gen2Before = GC.CollectionCount(2);
                using var process = Process.GetCurrentProcess();
                process.Refresh();
                long startWorkingSet = process.WorkingSet64;
                long peak = startWorkingSet;
                using var stop = new ManualResetEventSlim(false);
                var sampler = new Thread(() =>
                {
                    using var sampledProcess = Process.GetCurrentProcess();
                    while (!stop.Wait(20))
                    {
                        sampledProcess.Refresh();
                        peak = Math.Max(peak, sampledProcess.WorkingSet64);
                    }
                }) { IsBackground = true };
                sampler.Start();
                long before = GC.GetTotalAllocatedBytes(precise: true);
                var watch = Stopwatch.StartNew();
                BoxReportResult result;
                try { result = generator.GenerateReport(input, sav); }
                finally { watch.Stop(); stop.Set(); sampler.Join(); }

                long allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
                int gen2 = GC.CollectionCount(2) - gen2Before;
                process.Refresh();
                peak = Math.Max(peak, process.WorkingSet64);
                result.ProcessedCount.Should().Be(count);
                result.FailedCount.Should().Be(0);
                if (shared) result.SharedImageEncodingCount.Should().BePositive();
                else result.SharedImageEncodingCount.Should().BeNull();

                // Post-GC retained LOH, not a peak LOH measurement. Validation is also outside the timed interval.
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                long lohAfter = GC.GetGCMemoryInfo().GenerationInfo[3].SizeAfterBytes;
                var verified = ValidateFiles(result, count, pdf: true);
                signature ??= verified.Signature;
                verified.Signature.Should().Be(signature, "the sharing toggle must not change output content");
                long Size(string extension) => new FileInfo(result.GeneratedFiles.Single(p => p.EndsWith(extension, StringComparison.OrdinalIgnoreCase))).Length;
                var row = FormattableString.Invariant($"{count},{(shared ? "shared" : "independent")},{repeat},{watch.Elapsed.TotalMilliseconds:F3},{allocated},{startWorkingSet},{peak},{lohBefore},{lohAfter},{gen2},{Size(".pdf")},{Size(".docx")},{Size(".xlsx")},{verified.Pages},{result.SharedImageEncodingCount},{verified.Signature}");
                rows.Add(row);
                output.WriteLine("JOINT_PIPELINE_BENCHMARK " + row);
                foreach (var path in result.GeneratedFiles) File.Delete(path);
            }
            File.WriteAllLines(Path.Combine(resultDir, $"joint-pipeline-{count}.csv"), rows);
        }
        finally { directory.Delete(true); }
    }

    private static BoxReportOptions CreateOptions(bool pdf) => new()
    {
        ExportPDF = pdf, ExportDOCX = true, ExportExcel = true, ExcelIncludeImages = true,
        ExportPNG = false, ExportMarkdown = false, IncludeSprite = true, IncludeSummary = false,
        IncludeBasicInfo = true, IncludeMoves = true, IncludeGameSpecific = true,
        IncludeRibbons = true, IncludeLegalityReport = true, LanguageId = 2,
        AdvancedFields = ReportAdvancedFields.Identity,
    };

    private static List<PKM> CreateInput(int count)
    {
        // Synthetic, repeatable species/form fixture; not a legality certification.
        ushort[] species = [25, 133, 6, 1, 4, 7, 94, 149, 479, 700, 908, 741];
        var list = new List<PKM>(count);
        for (int i = 0; i < count; i++)
        {
            var pk = new PK9
            {
                Species = species[i % species.Length], Version = GameVersion.SL,
                Gender = (byte)(i % 2), PID = (uint)(1000 + i), TID16 = 12345,
                OriginalTrainerName = "Benchmark", Language = 2,
                Move1 = (int)Move.Thunderbolt, Move2 = (int)Move.QuickAttack,
            };
            pk.CurrentLevel = 50;
            pk.SetNickname(SpeciesName.GetSpeciesName(pk.Species, 2));
            pk.HealPP();
            list.Add(pk);
        }
        return list;
    }

    private static (string Signature, int Pages) ValidateFiles(BoxReportResult result, int count, bool pdf)
    {
        result.GeneratedFiles.Should().HaveCount(pdf ? 3 : 2);
        var manifest = new List<string>();
        int pages = 0;
        foreach (var path in result.GeneratedFiles.OrderBy(Path.GetExtension, StringComparer.Ordinal))
        {
            var extension = Path.GetExtension(path);
            if (extension == ".pdf")
            {
                using var document = PdfDocument.Open(path);
                pages = document.NumberOfPages;
                pages.Should().BePositive();
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                int found = 0;
                foreach (var page in document.GetPages())
                {
                    var text = ContentOrderTextExtractor.GetText(page);
                    found += System.Text.RegularExpressions.Regex.Matches(text, @"#\d{4}(?=\D)").Count;
                    hash.AppendData(Encoding.UTF8.GetBytes(text));
                    hash.AppendData(new byte[] { 0 });
                }
                found.Should().Be(count);
                manifest.Add($"pdf:{pages}:{Convert.ToHexString(hash.GetHashAndReset())}");
                continue;
            }
            using var zip = ZipFile.OpenRead(path);
            zip.Entries.Should().Contain(e => e.FullName.Contains("/media/"));
            foreach (var entry in zip.Entries.OrderBy(e => e.FullName, StringComparer.Ordinal))
            {
                using var stream = entry.Open();
                manifest.Add($"{extension}:{entry.FullName}:{Convert.ToHexString(SHA256.HashData(stream))}");
            }
        }
        return (Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", manifest)))), pages);
    }
}
