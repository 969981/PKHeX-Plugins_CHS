using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using Xunit;

namespace AutoModTests;

public class BoxReportGeneratorTests_StreamingDocx
{
    [Theory]
    [InlineData(false, false, 0)]
    [InlineData(false, false, 20)]
    [InlineData(false, true, 20)]
    [InlineData(true, true, 20)]
    public void StreamingDocx_MatchesMaterializedPackage(bool summary, bool images, int count)
    {
        TestUtil.InitializePKHeXEnvironment();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportDOCX = true, ExportPDF = false, ExportExcel = false, ExportMarkdown = false,
                ExportPNG = false, IncludeSprite = images, IncludeSummary = summary, IncludeBasicInfo = images,
                IncludeMoves = true, IncludeGameSpecific = true, IncludeRibbons = true,
                IncludeLegalityReport = true, LanguageId = 2, AdvancedFields = ReportAdvancedFields.Identity,
            };
            var input = Enumerable.Range(0, count).Select(i =>
            {
                var pk = new PK9 { Species = (ushort)(i % 2 == 0 ? 25 : 133), Version = GameVersion.SL, PID = (uint)(1000 + i) };
                pk.CurrentLevel = 50;
                pk.Move1 = (int)Move.Thunderbolt;
                pk.SetNickname($"N{i}");
                return (PKM)pk;
            }).ToList();
            var sav = new SAV9SV();
            Dictionary<string, string> Export(bool disable)
            {
                var generator = new BoxReportGenerator(options, dir.FullName)
                {
                    DisableStreamingDocxForBenchmark = disable, ReportImagePayloadBudget = 0,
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
                        manifest.Add(part.FullName, Convert.ToHexString(SHA256.HashData(content)));
                    else
                    {
                        using var reader = new StreamReader(content);
                        manifest.Add(part.FullName, Regex.Replace(reader.ReadToEnd(),
                            @"\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}", "<timestamp>"));
                    }
                }
                return manifest;
            }
            Export(false).Should().BeEquivalentTo(Export(true));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void StreamingDocx_CancellationDoesNotPublishPartialFile()
    {
        TestUtil.InitializePKHeXEnvironment();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportDOCX = true, ExportPDF = false, ExportExcel = false, ExportMarkdown = false,
                ExportPNG = false, IncludeSprite = true, IncludeSummary = true,
            };
            using var cancel = new CancellationTokenSource();
            var pk = new PK9 { Species = 25, Version = GameVersion.SL };
            pk.CurrentLevel = 50;
            var progress = new InlineProgress(value => { if (value >= 40) cancel.Cancel(); });
            Action run = () => new BoxReportGenerator(options, dir.FullName)
                .GenerateReport([pk, pk, pk, pk], new SAV9SV(), cancel.Token, progress);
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
