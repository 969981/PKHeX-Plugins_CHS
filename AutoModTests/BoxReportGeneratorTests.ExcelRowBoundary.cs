using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using Xunit;

namespace AutoModTests;

public class BoxReportGeneratorTests_ExcelRowBoundary
{
    [Theory]
    [InlineData(1)]
    [InlineData(1048575)]
    [InlineData(1048576)]
    public void ValidWorksheetRows(int row)
    {
        BoxReportGenerator.ValidateExcelWorksheetRow(row);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1048577)]
    public void InvalidWorksheetRows(int row)
    {
        Action check = () => BoxReportGenerator.ValidateExcelWorksheetRow(row, int.MaxValue);
        check.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BoundaryExport_PublishesExactlyAtLimitAndRejectsOverflow(bool materialized)
    {
        TestUtil.InitializePKHeXEnvironment();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportExcel = true, ExportPDF = false, ExportDOCX = false, ExportMarkdown = false,
                ExportPNG = false, IncludeSprite = false, ExcelIncludeImages = false,
                IncludeGameSpecific = false, IncludeSummary = false, IncludeLegalityReport = false,
            };
            var generator = new BoxReportGenerator(options, dir.FullName)
            {
                ExcelWorksheetRowLimit = 4,
                DisableStreamingExcelForBenchmark = materialized,
            };
            var pk = new PK9 { Species = 25, Version = GameVersion.SL };
            pk.CurrentLevel = 50;
            var sav = new SAV9SV();
            var result = generator.GenerateReport([pk, pk, pk], sav);
            result.ProcessedCount.Should().Be(3);
            var published = result.GeneratedFiles.Single();
            using (var zip = ZipFile.OpenRead(published))
            using (var stream = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open())
            using (var reader = XmlReader.Create(stream))
            {
                int rows = 0;
                while (reader.Read())
                    if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "row")
                        reader.GetAttribute("r").Should().Be((++rows).ToString());
                rows.Should().Be(4);
            }
            Action overflow = () => generator.GenerateReport([pk, pk, pk, pk], sav);
            overflow.Should().Throw<InvalidOperationException>().WithMessage("*row limit exceeded*");
            Directory.GetFileSystemEntries(dir.FullName).Should().Equal(published);
        }
        finally { dir.Delete(true); }
    }
}
