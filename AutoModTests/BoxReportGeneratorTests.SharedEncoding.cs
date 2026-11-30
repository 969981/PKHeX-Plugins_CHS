using System;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using Xunit;

namespace AutoModTests;

public class BoxReportGeneratorTests_SharedEncoding
{
    static BoxReportGeneratorTests_SharedEncoding() => TestUtil.InitializePKHeXEnvironment();

    [Fact]
    public void SharedStore_DocumentMediaIdsRemainIndependentAndExcludeUnusedImages()
    {
        using var red = new Bitmap(8, 8);
        using var blue = new Bitmap(8, 8);
        using var redCopy = new Bitmap(8, 8);
        using (var g = Graphics.FromImage(red)) g.Clear(Color.Red);
        using (var g = Graphics.FromImage(blue)) g.Clear(Color.Blue);
        using (var g = Graphics.FromImage(redCopy)) g.Clear(Color.Red);

        var shared = new ReportImageEncodingCache();
        var first = new ReportImageCache(shared);
        var second = new ReportImageCache(shared);
        first.GetOrAdd(red).Should().Be(1);
        first.GetOrAdd(blue).Should().Be(2);
        second.GetOrAdd(blue).Should().Be(1);
        second.GetOrAdd(blue).Should().Be(1);
        shared.EncodingCount.Should().Be(2);
        second.Media.Should().ContainSingle();
        ReferenceEquals(first.Media[1], second.Media[0]).Should().BeTrue();

        second.GetOrAdd(redCopy).Should().Be(2);
        shared.EncodingCount.Should().Be(3);
        shared.Media.Should().HaveCount(2);
        ReferenceEquals(first.Media[0], second.Media[1]).Should().BeTrue();
    }

    [Fact]
    public void JointOfficeExport_SharesEncodingButDoesNotRetainCacheBetweenReports()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportPDF = false, ExportDOCX = true, ExportExcel = true,
                ExcelIncludeImages = true, IncludeSprite = true, IncludeSummary = false,
                IncludeBasicInfo = false, IncludeMoves = false, IncludeRibbons = false,
                IncludeGameSpecific = false, IncludeLegalityReport = false, LanguageId = 2,
            };
            var generator = new BoxReportGenerator(options, directory.FullName);
            var pk = new PK9 { Species = 25, Version = GameVersion.SL, Gender = 0 };
            pk.CurrentLevel = 50;
            var save = new SAV9SV();

            for (int i = 0; i < 2; i++)
            {
                var result = generator.GenerateReport([pk], save);
                result.ProcessedCount.Should().Be(1);
                result.SharedImageEncodingCount.Should().Be(1);
                foreach (var file in result.GeneratedFiles)
                {
                    using var zip = ZipFile.OpenRead(file);
                    var mediaPrefix = file.EndsWith(".docx", StringComparison.OrdinalIgnoreCase) ? "word/media/" : "xl/media/";
                    zip.Entries.Count(e => e.FullName.StartsWith(mediaPrefix, StringComparison.Ordinal)).Should().Be(1);
                }
            }
        }
        finally { directory.Delete(true); }
    }
}
