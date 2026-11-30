using System;
using System.Collections.Generic;
using System.Drawing;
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

public class BoxReportGeneratorTests_JointStreaming
{
    [Fact]
    public void Spool_ReplaysRichEntriesAndPreservesBorrowedImageIdentity()
    {
        using var bitmap = new Bitmap(2, 2);
        var entry = new PokemonReportEntry
        {
            Species = 25, Nickname = "皮卡丘\nPikachu", HomeTracker = ulong.MaxValue,
            MetDate = new DateOnly(2026, 11, 30), SpriteImage = bitmap, Type1Icon = bitmap,
            FieldCapabilities = new(false, false, true, false, true),
            GenerationStats = new() { CombatPower = 0, DVs = "1/2/3/4/5" },
            Moves = [new MoveInfo { MoveId = 85, Name = "Thunderbolt", TypeIcon = bitmap, CurrentPP = 15 }],
            RibbonInfos = [new RibbonInfo { Name = "Ribbon", Icon = bitmap, IconPath = "r.png" }],
        };
        using var spool = new ReportEntrySpool();
        spool.Append(entry);
        entry.Nickname = "second";
        spool.Append(entry);
        spool.Seal();
        spool.Count.Should().Be(2);
        spool.BitmapCount.Should().Be(1);
        spool.CompressedBytes.Should().BePositive();
        foreach (int pass in Enumerable.Range(0, 2))
        {
            var restored = spool.Replay().ToArray();
            restored.Select(x => x.Nickname).Should().Equal("皮卡丘\nPikachu", "second");
            restored[0].HomeTracker.Should().Be(ulong.MaxValue);
            restored[0].MetDate.Should().Be(new DateOnly(2026, 11, 30));
            restored[0].FieldCapabilities.Should().Be(entry.FieldCapabilities);
            restored[0].GenerationStats.Should().Be(entry.GenerationStats);
            restored[0].SpriteImage.Should().BeSameAs(bitmap);
            restored[0].Type1Icon.Should().BeSameAs(bitmap);
            restored[0].Moves![0].TypeIcon.Should().BeSameAs(bitmap);
            restored[0].RibbonInfos![0].Icon.Should().BeSameAs(bitmap);
            restored[0].RibbonInfos[0].IconPath.Should().Be("r.png");
        }
        spool.Dispose();
        bitmap.Width.Should().Be(2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(12)]
    public void JointStreaming_MatchesMaterializedMarkdownExcelDocx(int count)
    {
        TestUtil.InitializePKHeXEnvironment();
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportMarkdown = true, ExportDOCX = true, ExportExcel = true, ExportPDF = false, ExportPNG = false,
                IncludeSummary = true, IncludeSprite = true, ExcelIncludeImages = true, IncludeBasicInfo = true,
                IncludeGameSpecific = true, IncludeLegalityReport = true, IncludeMoves = true, IncludeRibbons = true,
                LanguageId = 2, AdvancedFields = ReportAdvancedFields.Identity,
            };
            var input = Enumerable.Range(0, count).Select(i =>
            {
                var pk = new PK9 { Species = (ushort)(i % 2 == 0 ? 25 : 133), Version = GameVersion.SL, PID = (uint)(123 + i) };
                pk.CurrentLevel = 50;
                pk.SetNickname($"N{i}");
                if (i == count - 1) pk.HT_HP = true;
                return (PKM)pk;
            }).ToList();

            string Normalize(string value) => Regex.Replace(value, @"\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}", "<timestamp>");
            Dictionary<string, string> Export(bool streaming)
            {
                options.StreamJointReports = streaming;
                var dir = Directory.CreateDirectory(Path.Combine(root.FullName, streaming ? "stream" : "baseline"));
                var generator = new BoxReportGenerator(options, dir.FullName) { ReportImagePayloadBudget = 0 };
                int enumerations = 0;
                IEnumerable<PKM> Source()
                {
                    if (++enumerations != 1) throw new InvalidOperationException("Repeated input");
                    foreach (var pk in input) yield return pk;
                }
                var result = generator.GenerateReportFromSequence(Source(), new SAV9SV(), count);
                enumerations.Should().Be(1);
                result.ProcessedCount.Should().Be(count);
                result.FailedCount.Should().Be(0);
                result.GeneratedFiles.Count.Should().Be(3);
                var manifest = new Dictionary<string, string>();
                foreach (var file in result.GeneratedFiles)
                {
                    string ext = Path.GetExtension(file);
                    if (ext == ".md")
                    {
                        var text = File.ReadAllText(file);
                        foreach (var folder in Directory.GetDirectories(dir.FullName))
                        foreach (var png in Directory.GetFiles(folder, "*.png"))
                            text = text.Replace(Path.GetFileName(folder) + "/" + Path.GetFileName(png),
                                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(png))), StringComparison.Ordinal);
                        manifest[ext] = Normalize(text);
                        continue;
                    }
                    using var zip = ZipFile.OpenRead(file);
                    foreach (var part in zip.Entries)
                    {
                        using var content = part.Open();
                        manifest[ext + part.FullName] = part.FullName.EndsWith(".png")
                            ? Convert.ToHexString(SHA256.HashData(content))
                            : Normalize(new StreamReader(content).ReadToEnd());
                    }
                }
                return manifest;
            }
            Export(true).Should().BeEquivalentTo(Export(false));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void JointStreaming_CancellationDuringCollectionPublishesNothing()
    {
        TestUtil.InitializePKHeXEnvironment();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var cts = new CancellationTokenSource();
            var options = new BoxReportOptions { ExportPDF = false, ExportMarkdown = true, ExportExcel = true,
                StreamJointReports = true, IncludeSummary = false, IncludeSprite = true };
            var pk = new PK9 { Species = 25, Version = GameVersion.SL };
            pk.CurrentLevel = 50;
            IEnumerable<PKM> Source()
            {
                yield return pk;
                cts.Cancel();
                yield return pk;
            }
            var generator = new BoxReportGenerator(options, dir.FullName);
            Action run = () => generator.GenerateReportFromSequence(Source(), new SAV9SV(), cancellationToken: cts.Token);
            run.Should().Throw<OperationCanceledException>();
            Directory.GetFileSystemEntries(dir.FullName).Should().BeEmpty();
        }
        finally { dir.Delete(true); }
    }
}
