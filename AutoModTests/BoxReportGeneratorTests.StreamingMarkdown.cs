using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using Xunit;

namespace AutoModTests;

public class BoxReportGeneratorTests_StreamingMarkdown
{
    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 12)]
    [InlineData(true, 12)]
    public void StreamingMatchesMaterializedMarkdown(bool summary, int count)
    {
        TestUtil.InitializePKHeXEnvironment();
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportMarkdown = true, ExportPDF = false, ExportExcel = false, ExportDOCX = false,
                ExportPNG = false, IncludeSummary = summary, IncludeSprite = true, IncludeBasicInfo = true,
                IncludeMoves = true, IncludeGameSpecific = true, IncludeLegalityReport = true,
                LanguageId = 2, AdvancedFields = ReportAdvancedFields.Identity,
            };
            var input = Enumerable.Range(0, count).Select(i =>
            {
                var pk = new PK9 { Species = (ushort)(i % 2 == 0 ? 25 : 133), Version = GameVersion.SL, PID = (uint)(123 + i) };
                pk.CurrentLevel = 50;
                pk.SetNickname($"N{i}");
                return (PKM)pk;
            }).ToList();
            string Export(bool disable)
            {
                var dir = Directory.CreateDirectory(Path.Combine(root.FullName, disable ? "baseline" : "stream"));
                var generator = new BoxReportGenerator(options, dir.FullName) { DisableStreamingMarkdownForBenchmark = disable };
                var result = generator.GenerateReport(input, new SAV9SV());
                result.ProcessedCount.Should().Be(count);
                result.FailedCount.Should().Be(0);
                var text = File.ReadAllText(result.GeneratedFiles.Single());
                foreach (var folder in Directory.GetDirectories(dir.FullName))
                foreach (var png in Directory.GetFiles(folder, "*.png"))
                {
                    var relative = Path.GetFileName(folder) + "/" + Path.GetFileName(png);
                    text = text.Replace(relative, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(png))), StringComparison.Ordinal);
                }
                return Regex.Replace(text, @"\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}", "<timestamp>");
            }
            Export(false).Should().Be(Export(true));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void StreamingCancellation_DoesNotPublishPartialMarkdownOrAssets()
    {
        TestUtil.InitializePKHeXEnvironment();
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportMarkdown = true, ExportPDF = false, ExportExcel = false, ExportDOCX = false,
                ExportPNG = false, IncludeSprite = true, IncludeSummary = false,
            };
            var pk = new PK9 { Species = 25, Version = GameVersion.SL };
            pk.CurrentLevel = 50;
            using var cancel = new CancellationTokenSource();
            var progress = new InlineProgress(value => { if (value >= 40) cancel.Cancel(); });
            Action run = () => new BoxReportGenerator(options, root.FullName)
                .GenerateReport([pk, pk, pk, pk], new SAV9SV(), cancel.Token, progress);
            run.Should().Throw<OperationCanceledException>();
            Directory.GetFileSystemEntries(root.FullName).Should().BeEmpty();
        }
        finally { root.Delete(true); }
    }

    private sealed class InlineProgress(Action<int> callback) : IProgress<int>
    {
        public void Report(int value) => callback(value);
    }
}
