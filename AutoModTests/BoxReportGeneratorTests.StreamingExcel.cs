using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using Xunit;

namespace AutoModTests;

public class BoxReportGeneratorTests_StreamingExcel
{
    [Theory]
    [InlineData(false, 0, false, 0)]
    [InlineData(false, 20, false, 0)]
    [InlineData(true, 20, false, 0)]
    [InlineData(false, 0, true, 0)]
    [InlineData(false, 20, true, 0)]
    [InlineData(true, 20, true, 0)]
    [InlineData(true, 0, true, 1)]
    [InlineData(false, 20, false, 1)]
    [InlineData(false, 20, true, 2)]
    [InlineData(true, 20, true, 3)]
    public void StreamingExcel_MatchesMaterializedPackage(bool summary, int count, bool images, int generationCase)
    {
        TestUtil.InitializePKHeXEnvironment();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportExcel = true, ExportPDF = false, ExportDOCX = false, ExportMarkdown = false,
                ExportPNG = false, IncludeSprite = images, ExcelIncludeImages = images,
                IncludeGameSpecific = generationCase != 0, IncludeSummary = summary, LanguageId = 2,
                AdvancedFields = ReportAdvancedFields.Identity,
            };
            var sav = new SAV9SV();
            var input = Enumerable.Range(0, count).Select(i =>
            {
                var pk = new PK9 { Species = (ushort)(i % 2 == 0 ? 25 : 133), Version = GameVersion.SL, PID = (uint)(1000 + i) };
                pk.CurrentLevel = 50;
                pk.SetNickname($"N{i}");
                if ((generationCase == 2 && i == count - 1) || (generationCase == 3 && i == 0))
                    pk.HT_HP = true;
                return (PKM)pk;
            }).ToList();
            Dictionary<string, string> Export(bool disable)
            {
                var generator = new BoxReportGenerator(options, dir.FullName)
                {
                    DisableStreamingExcelForBenchmark = disable, ExcelSharedStringLimit = 8, ExcelSharedStringCharLimit = 128,
                    ReportImagePayloadBudget = 0,
                };
                var result = generator.GenerateReport(input, sav);
                result.ProcessedCount.Should().Be(count);
                result.FailedCount.Should().Be(0);
                using var zip = ZipFile.OpenRead(result.GeneratedFiles.Single());
                var manifest = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var part in zip.Entries)
                {
                    using var content = part.Open();
                    if (part.FullName.EndsWith(".png", StringComparison.Ordinal))
                        manifest.Add(part.FullName, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(content)));
                    else
                    {
                        using var reader = new StreamReader(content);
                        manifest.Add(part.FullName, Regex.Replace(reader.ReadToEnd(),
                            @"\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}", "<timestamp>"));
                    }
                }
                if (images && count > 0)
                    manifest.Keys.Should().Contain("xl/drawings/drawing1.xml");
                else
                    manifest.Keys.Should().NotContain("xl/drawings/drawing1.xml");
                if (generationCase >= 2)
                    manifest["xl/worksheets/sheet1.xml"].Should().Contain("<autoFilter");
                return manifest;
            }
            Export(false).Should().BeEquivalentTo(Export(true));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void StreamingExcel_CancellationNeverPublishesPartialWorkbook()
    {
        TestUtil.InitializePKHeXEnvironment();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportExcel = true, ExportPDF = false, ExportDOCX = false, ExportMarkdown = false,
                ExportPNG = false, IncludeSprite = false, ExcelIncludeImages = false,
                IncludeGameSpecific = false, IncludeSummary = false,
            };
            using var cts = new CancellationTokenSource();
            var pk = new PK9 { Species = 25, Version = GameVersion.SL };
            pk.CurrentLevel = 50;
            var progress = new InlineProgress(value => { if (value >= 40) cts.Cancel(); });
            Action run = () => new BoxReportGenerator(options, dir.FullName)
                .GenerateReport([pk, pk, pk, pk], new SAV9SV(), cts.Token, progress);
            run.Should().Throw<OperationCanceledException>();
            Directory.GetFileSystemEntries(dir.FullName).Should().BeEmpty();
        }
        finally { dir.Delete(true); }
    }

    private sealed class InlineProgress(Action<int> callback) : IProgress<int>
    {
        public void Report(int value) => callback(value);
    }
}
