using System;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using Xunit;

namespace AutoModTests;

public class BoxReportGeneratorTests_BoundedMedia
{
    [Theory]
    [InlineData(0)]
    [InlineData(180)]
    public void Spool_PreservesStableMediaIdsContentAndCleanup(int budget)
    {
        using var red = new Bitmap(32, 32);
        using var redCopy = new Bitmap(32, 32);
        using var blue = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(red)) g.Clear(Color.Red);
        using (var g = Graphics.FromImage(redCopy)) g.Clear(Color.Red);
        using (var g = Graphics.FromImage(blue)) g.Clear(Color.Blue);
        string? path;
        using (var store = new ReportImageEncodingCache(budget))
        using (var first = new ReportImageCache(store))
        using (var second = new ReportImageCache(store))
        {
            first.GetOrAdd(red).Should().Be(1);
            first.GetOrAdd(blue).Should().Be(2);
            second.GetOrAdd(blue).Should().Be(1);
            second.GetOrAdd(redCopy).Should().Be(2);
            second.GetOrAdd(red).Should().Be(2);
            store.EncodingCount.Should().Be(3);
            store.Media.Count.Should().Be(2);
            store.ResidentPayloadBytes.Should().BeLessThanOrEqualTo(budget);
            store.SpilledPayloadBytes.Should().BePositive();
            path = store.SpillPath;
            path.Should().NotBeNullOrEmpty();
            for (int i = 0; i < 2; i++)
            {
                using var bytes = new MemoryStream();
                first.CopyMediaTo(i, bytes);
                bytes.ToArray().Should().Equal(first.Media[i]);
                first.Media[i].Should().Equal(second.Media[1 - i]);
                using var imageStream = new MemoryStream(first.Media[i]);
                using var bitmap = new Bitmap(imageStream);
                bitmap.GetPixel(0, 0).ToArgb().Should().Be((i == 0 ? Color.Red : Color.Blue).ToArgb());
            }
        }
        File.Exists(path).Should().BeFalse();
    }

    [Fact]
    public void ForcedSpill_JointMarkdownPdfOfficePreservesOutputs()
    {
        TestUtil.InitializePKHeXEnvironment();
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportMarkdown = true, ExportPDF = true, ExportDOCX = true, ExportExcel = true,
                ExcelIncludeImages = true, ExportPNG = false, IncludeSprite = true, IncludeSummary = false,
                IncludeBasicInfo = false, IncludeMoves = false, IncludeGameSpecific = false,
                IncludeRibbons = false, IncludeLegalityReport = false, LanguageId = 2,
            };
            var pk = new PK9 { Species = 25, Version = GameVersion.SL, Gender = 0 };
            pk.CurrentLevel = 50;
            var generator = new BoxReportGenerator(options, directory.FullName) { ReportImagePayloadBudget = 0 };
            var result = generator.GenerateReport([pk], new SAV9SV());
            result.ProcessedCount.Should().Be(1);
            result.FailedCount.Should().Be(0);
            result.GeneratedFiles.Should().HaveCount(4);
            // The PDF header renders the sprite and its Electric type icon.
            result.SharedImageEncodingCount.Should().Be(2);
            var png = Directory.GetFiles(Directory.GetDirectories(directory.FullName).Single(), "*.png").Single();
            byte[] expected = SHA256.HashData(File.ReadAllBytes(png));
            foreach (string extension in new[] { ".docx", ".xlsx" })
            {
                using var zip = ZipFile.OpenRead(result.GeneratedFiles.Single(p => p.EndsWith(extension)));
                var entry = zip.Entries.Single(e => e.FullName.Contains("/media/"));
                using var stream = entry.Open();
                SHA256.HashData(stream).Should().Equal(expected);
            }
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(result.GeneratedFiles.Single(p => p.EndsWith(".pdf")));
            pdf.NumberOfPages.Should().BePositive();
        }
        finally { directory.Delete(true); }
    }
}
