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

public class BoxReportGeneratorTests_SequenceInput
{
    private static List<PKM> CreateInput() => Enumerable.Range(0, 12).Select(i =>
    {
        var pk = new PK9 { Species = (ushort)(i + 1), Version = i % 2 == 0 ? GameVersion.SL : GameVersion.VL, PID = (uint)(100 + i) };
        pk.CurrentLevel = 50;
        pk.SetNickname($"N{i}");
        return (PKM)pk;
    }).ToList();

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Sequence_MatchesListAndEnumeratesOnlyOnce(bool excel, bool summary)
    {
        TestUtil.InitializePKHeXEnvironment();
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var input = CreateInput();
            var sav = new SAV9SV();
            var options = new BoxReportOptions
            {
                ExportExcel = excel, ExportMarkdown = !excel, ExportPDF = false, ExportDOCX = false,
                ExportPNG = false, IncludeSprite = false, ExcelIncludeImages = false, IncludeBasicInfo = false,
                IncludeRibbons = false, IncludeMoves = false, IncludeGameSpecific = false,
                IncludeSummary = summary, IncludeLegalityReport = false, LanguageId = 2,
            };
            int enumerations = 0, yielded = 0;
            IEnumerable<PKM> SingleUse()
            {
                if (++enumerations != 1) throw new InvalidOperationException("Repeated enumeration");
                foreach (var pk in input)
                {
                    yielded++;
                    yield return pk;
                }
            }
            string Normalize(string text) => Regex.Replace(text, @"\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}", "<timestamp>");
            Dictionary<string, string> Manifest(BoxReportResult result)
            {
                result.ProcessedCount.Should().Be(input.Count);
                result.FailedCount.Should().Be(0);
                var file = result.GeneratedFiles.Single();
                if (!excel) return new() { ["markdown"] = Normalize(File.ReadAllText(file)) };
                using var zip = ZipFile.OpenRead(file);
                var manifest = new Dictionary<string, string>();
                foreach (var entry in zip.Entries)
                {
                    using var reader = new StreamReader(entry.Open());
                    manifest.Add(entry.FullName, Normalize(reader.ReadToEnd()));
                }
                return manifest;
            }
            var generator = new BoxReportGenerator(options, root.FullName) { ExcelWorksheetRowLimit = 5 };
            var baseline = Manifest(generator.GenerateReport(input, sav));
            var progress = new List<int>();
            var candidate = Manifest(generator.GenerateReportFromSequence(SingleUse(), sav, input.Count,
                progress: new InlineProgress(progress.Add)));
            candidate.Should().BeEquivalentTo(baseline);
            enumerations.Should().Be(1);
            yielded.Should().Be(input.Count);
            progress.Should().BeInAscendingOrder();
            progress.Last().Should().Be(100);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void LocatedSequence_CancellationDisposesEnumeratorAndNeverPublishesPartialFile()
    {
        TestUtil.InitializePKHeXEnvironment();
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportExcel = true, ExportMarkdown = false, ExportPDF = false, ExportDOCX = false,
                ExportPNG = false, IncludeSprite = false, ExcelIncludeImages = false,
                IncludeGameSpecific = false, IncludeSummary = true,
            };
            using var cts = new CancellationTokenSource();
            int yielded = 0;
            bool disposed = false;
            IEnumerable<(PKM, int, int)> Input()
            {
                try
                {
                    foreach (var pk in CreateInput())
                    {
                        yielded++;
                        if (yielded == 4) cts.Cancel();
                        yield return (pk, 0, yielded - 1);
                    }
                }
                finally { disposed = true; }
            }
            var generator = new BoxReportGenerator(options, root.FullName);
            Action run = () => generator.GenerateReportFromLocatedSequence(Input(), new SAV9SV(),
                cancellationToken: cts.Token);
            run.Should().Throw<OperationCanceledException>();
            disposed.Should().BeTrue();
            yielded.Should().BeLessThan(12);
            Directory.GetFileSystemEntries(root.FullName).Should().BeEmpty();
        }
        finally { root.Delete(true); }
    }

    private sealed class InlineProgress(Action<int> callback) : IProgress<int>
    {
        public void Report(int value) => callback(value);
    }
}
