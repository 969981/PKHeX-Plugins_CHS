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

public class BoxReportGeneratorTests_MarkdownAssets
{
    [Fact]
    public void AssetCache_SharesBytesButPreservesDistinctSpritesAndIconNamespaces()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var red = new Bitmap(8, 8);
            using var redCopy = new Bitmap(8, 8);
            using var blue = new Bitmap(8, 8);
            using (var g = Graphics.FromImage(red)) g.Clear(Color.Red);
            using (var g = Graphics.FromImage(redCopy)) g.Clear(Color.Red);
            using (var g = Graphics.FromImage(blue)) g.Clear(Color.Blue);
            var encoding = new ReportImageEncodingCache();
            var assets = new MarkdownAssetCache(dir.FullName, encoding);
            var first = assets.GetOrWrite(red, MarkdownAssetKind.Sprite, 0, "25_00000001.png");
            var same = assets.GetOrWrite(redCopy, MarkdownAssetKind.Sprite, 0, "25_00000002.png");
            same.Should().Be(first);
            var distinct = assets.GetOrWrite(blue, MarkdownAssetKind.Sprite, 0, "25_00000001.png");
            distinct.FullPath.Should().NotBe(first.FullPath);
            Path.GetFileName(distinct.FullPath).Should().Be("25_00000001_2.png");
            using (var bitmap = new Bitmap(first.FullPath)) bitmap.GetPixel(0, 0).ToArgb().Should().Be(Color.Red.ToArgb());
            using (var bitmap = new Bitmap(distinct.FullPath)) bitmap.GetPixel(0, 0).ToArgb().Should().Be(Color.Blue.ToArgb());

            var item = assets.GetOrWrite(red, MarkdownAssetKind.Item, 1, "item_1.png");
            var ribbon = assets.GetOrWrite(red, MarkdownAssetKind.Ribbon, 1, "ribbon_1.png");
            item.FullPath.Should().NotBe(ribbon.FullPath);
            var office = new ReportImageCache(encoding);
            office.GetOrAdd(red).Should().Be(1);
            office.GetOrAdd(blue).Should().Be(2);
            encoding.EncodingCount.Should().Be(3);
            File.ReadAllBytes(first.FullPath).Should().Equal(office.Media[0]);
            File.ReadAllBytes(distinct.FullPath).Should().Equal(office.Media[1]);
            Directory.GetFiles(dir.FullName).Should().HaveCount(4);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void JointMarkdownOffice_UsesOneEncodingAndEachReferenceResolves()
    {
        TestUtil.InitializePKHeXEnvironment();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportMarkdown = true, ExportDOCX = true, ExportPDF = false, ExportExcel = false,
                ExportPNG = false, IncludeSprite = true, IncludeSummary = false, IncludeBasicInfo = false,
                IncludeRibbons = false, IncludeMoves = false, IncludeGameSpecific = false, IncludeLegalityReport = false,
            };
            var first = new PK9 { Species = 25, Version = GameVersion.SL, PID = 123, Gender = 0 };
            first.CurrentLevel = 50;
            var second = new PK9 { Species = 25, Version = GameVersion.SL, PID = 124, Gender = 0 };
            second.CurrentLevel = 50;
            var result = new BoxReportGenerator(options, dir.FullName).GenerateReport([first, second], new SAV9SV());
            result.ProcessedCount.Should().Be(2);
            result.FailedCount.Should().Be(0);
            result.SharedImageEncodingCount.Should().Be(1);
            var assetDir = Directory.GetDirectories(dir.FullName).Single();
            var imagePath = Directory.GetFiles(assetDir, "*.png").Single();
            var markdown = File.ReadAllText(result.GeneratedFiles.Single(p => p.EndsWith(".md")));
            var relative = Path.GetFileName(assetDir) + "/" + Path.GetFileName(imagePath);
            System.Text.RegularExpressions.Regex.Matches(markdown, System.Text.RegularExpressions.Regex.Escape(relative))
                .Count.Should().Be(2);
            using var zip = ZipFile.OpenRead(result.GeneratedFiles.Single(p => p.EndsWith(".docx")));
            var media = zip.Entries.Single(e => e.FullName.StartsWith("word/media/"));
            using var stream = media.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            copy.ToArray().Should().Equal(File.ReadAllBytes(imagePath));
        }
        finally { dir.Delete(true); }
    }
}
