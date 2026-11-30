using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests;

public class BoxReportResourceAuditTests(ITestOutputHelper output)
{
    [DllImport("user32.dll")]
    private static extern uint GetGuiResources(IntPtr process, uint flags);

    [ReportBenchmarkFact]
    public void MeasureRepeatedExports()
    {
        TestUtil.InitializePKHeXEnvironment();
        var format = Environment.GetEnvironmentVariable("BOX_REPORT_RESOURCE_FORMAT") ?? "pdf";
        if (format is not ("pdf" or "png" or "docx" or "xlsx" or "all"))
            throw new ArgumentException("Unknown resource audit format");
        var results = Environment.GetEnvironmentVariable("BOX_REPORT_RESULTS") ?? Path.GetTempPath();
        Directory.CreateDirectory(results);
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            bool all = format == "all";
            var options = new BoxReportOptions
            {
                LanguageId = 2, ExportPDF = all || format == "pdf", ExportPNG = all || format == "png",
                ExportDOCX = all || format == "docx", ExportExcel = all || format == "xlsx",
                ExportMarkdown = all, IncludeSprite = true, ExcelIncludeImages = all || format == "xlsx",
            };
            var generator = new BoxReportGenerator(options, directory.FullName);
            var save = new SAV9SV();
            var input = new List<PKM>(1000);
            for (int i = 0; i < 1000; i++)
            {
                var pk = new PK9
                {
                    Species = (ushort)(i % 2 == 0 ? 25 : 133), CurrentLevel = 50,
                    PID = (uint)(1000 + i), OriginalTrainerName = "Ash",
                    TID16 = 12345, Move1 = (int)Move.Thunderbolt,
                };
                pk.SetNickname(SpeciesName.GetSpeciesName(pk.Species, 2));
                pk.HealPP();
                input.Add(pk);
            }

            void ExportAndClean()
            {
                var report = generator.GenerateReport(input, save);
                report.ProcessedCount.Should().Be(input.Count);
                report.FailedCount.Should().Be(0);
                report.GeneratedFiles.Should().NotBeEmpty();
                if (all)
                {
                    foreach (var extension in new[] { ".pdf", ".png", ".docx", ".xlsx", ".md" })
                        report.GeneratedFiles.Should().Contain(path => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
                }
                foreach (var file in report.GeneratedFiles)
                {
                    File.Exists(file).Should().BeTrue();
                    File.Delete(file);
                }
                // Only clean generated assets inside the dedicated temporary directory.
                foreach (var assets in Directory.GetDirectories(directory.FullName, "*_assets"))
                    Directory.Delete(assets, true);
            }

            // Warm up the same full workload before establishing the baseline.
            ExportAndClean();
            using var process = Process.GetCurrentProcess();
            var rows = new List<string>
            {
                "format,iteration,gdi_objects,user_objects,process_handles,private_bytes,working_set_bytes,managed_heap_bytes,elapsed_ms"
            };

            void Sample(int iteration, double elapsed)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                process.Refresh();
                var row = FormattableString.Invariant(
                    $"{format},{iteration},{GetGuiResources(process.Handle, 0)},{GetGuiResources(process.Handle, 1)},{process.HandleCount},{process.PrivateMemorySize64},{process.WorkingSet64},{GC.GetTotalMemory(false)},{elapsed:F3}");
                rows.Add(row);
                output.WriteLine("REPORT_RESOURCE_AUDIT " + row);
            }

            Sample(0, 0);
            for (int iteration = 1; iteration <= 5; iteration++)
            {
                var timer = Stopwatch.StartNew();
                ExportAndClean();
                timer.Stop();
                Sample(iteration, timer.Elapsed.TotalMilliseconds);
            }
            File.WriteAllLines(Path.Combine(results, $"resources-{format}.csv"), rows);
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
