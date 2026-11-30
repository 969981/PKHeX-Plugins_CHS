using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using System.Collections.Generic;
using System.Threading;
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

    [Fact]
    public void MaterializedBoundary_PublishesExactlyAtLimitAndRejectsOverflow()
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
                DisableStreamingExcelForBenchmark = true,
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

    [Theory]
    [InlineData(0, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(6, true)]
    [InlineData(7, true)]
    public void StreamingSplit_PreservesEveryRowAndWorkbookRelationship(int count, bool summary)
    {
        TestUtil.InitializePKHeXEnvironment();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportExcel = true, ExportPDF = false, ExportDOCX = false, ExportMarkdown = false,
                ExportPNG = false, IncludeSprite = false, ExcelIncludeImages = false,
                IncludeGameSpecific = false, IncludeSummary = summary, IncludeLegalityReport = false,
            };
            var generator = new BoxReportGenerator(options, dir.FullName)
            {
                ExcelWorksheetRowLimit = 4, ExcelSharedStringLimit = 8,
            };
            var input = Enumerable.Range(0, count).Select(i =>
            {
                var pk = new PK9 { Species = (ushort)(1 + i), Version = GameVersion.SL, PID = (uint)(100 + i) };
                pk.CurrentLevel = 50;
                return (PKM)pk;
            }).ToList();
            var result = generator.GenerateReport(input, new SAV9SV());
            result.ProcessedCount.Should().Be(count);
            result.FailedCount.Should().Be(0);
            using var zip = ZipFile.OpenRead(result.GeneratedFiles.Single());
            XDocument Read(string path)
            {
                using var stream = zip.GetEntry(path)!.Open();
                return XDocument.Load(stream);
            }
            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            XNamespace docRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            XNamespace rel = "http://schemas.openxmlformats.org/package/2006/relationships";
            XNamespace types = "http://schemas.openxmlformats.org/package/2006/content-types";
            var sheets = Read("xl/workbook.xml").Descendants(ns + "sheet").ToArray();
            var relationships = Read("xl/_rels/workbook.xml.rels").Descendants(rel + "Relationship")
                .ToDictionary(x => (string)x.Attribute("Id")!, x => (string)x.Attribute("Target")!);
            var overrides = Read("[Content_Types].xml").Descendants(types + "Override")
                .Select(x => (string)x.Attribute("PartName")!).ToHashSet();
            var strings = Read("xl/sharedStrings.xml");
            int unique = strings.Descendants(ns + "si").Count();
            unique.Should().BeLessThanOrEqualTo(8);
            int expectedSheets = Math.Max(1, (count + 2) / 3);
            sheets.Length.Should().Be(expectedSheets + (summary ? 1 : 0));
            sheets.Select(x => (string)x.Attribute("name")!).Distinct().Count().Should().Be(sheets.Length);
            int sequence = 0, references = 0;
            foreach (var sheet in sheets)
            {
                string target = "xl/" + relationships[(string)sheet.Attribute(docRel + "id")!];
                overrides.Should().Contain("/" + target);
                var xml = Read(target);
                var rows = xml.Descendants(ns + "row").ToArray();
                foreach (var cell in xml.Descendants(ns + "c").Where(c => (string?)c.Attribute("t") == "s"))
                {
                    int.Parse(cell.Element(ns + "v")!.Value).Should().BeInRange(0, unique - 1);
                    references++;
                }
                if (target.EndsWith("/sheet2.xml")) continue;
                rows.Length.Should().BeInRange(1, 4);
                for (int i = 0; i < rows.Length; i++)
                    ((string)rows[i].Attribute("r")!).Should().Be((i + 1).ToString());
                for (int i = 1; i < rows.Length; i++)
                {
                    var cells = rows[i].Elements(ns + "c").ToArray();
                    int.Parse(cells[0].Element(ns + "v")!.Value).Should().Be(++sequence);
                    int.Parse(cells[1].Element(ns + "v")!.Value).Should().Be(sequence);
                }
                ((string)xml.Descendants(ns + "autoFilter").Single().Attribute("ref")!).Should().EndWith(rows.Length.ToString());
            }
            sequence.Should().Be(count);
            strings.Root!.Attribute("count")!.Value.Should().Be(references.ToString());
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void StreamingSplit_CancellationAfterFirstSheetDoesNotPublishWorkbook()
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
            var generator = new BoxReportGenerator(options, dir.FullName) { ExcelWorksheetRowLimit = 3 };
            var pk = new PK9 { Species = 25, Version = GameVersion.SL };
            pk.CurrentLevel = 50;
            using var cts = new CancellationTokenSource();
            Action run = () => generator.GenerateReport(Enumerable.Repeat<PKM>(pk, 8).ToList(), new SAV9SV(),
                cts.Token, new InlineProgress(value => { if (value >= 40) cts.Cancel(); }));
            run.Should().Throw<OperationCanceledException>();
            Directory.GetFileSystemEntries(dir.FullName).Should().BeEmpty();
        }
        finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StreamingSplit_ImagesShareMediaAcrossWorksheets(bool memory)
    {
        TestUtil.InitializePKHeXEnvironment();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportExcel = true, ExportPDF = false, ExportDOCX = false, ExportMarkdown = false,
                ExportPNG = false, IncludeSprite = true, ExcelIncludeImages = true,
                IncludeGameSpecific = false, IncludeSummary = false,
            };
            var generator = new BoxReportGenerator(options, dir.FullName)
            {
                ExcelWorksheetRowLimit = 3, ReportImagePayloadBudget = 0,
                UseMemoryExcelDrawingIndexForBenchmark = memory,
            };
            var pk = new PK9 { Species = 25, Version = GameVersion.SL };
            pk.CurrentLevel = 50;
            var result = generator.GenerateReport(Enumerable.Repeat<PKM>(pk, 5).ToList(), new SAV9SV());
            result.ProcessedCount.Should().Be(5);
            using var zip = ZipFile.OpenRead(result.GeneratedFiles.Single());
            zip.Entries.Count(x => x.FullName.StartsWith("xl/media/")).Should().Be(1);
            XNamespace drawing = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
            XNamespace art = "http://schemas.openxmlformats.org/drawingml/2006/main";
            XNamespace rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            foreach (var (id, expected) in new[] { (1, 2), (3, 2), (4, 1) })
            {
                using var stream = zip.GetEntry($"xl/drawings/drawing{id}.xml")!.Open();
                var xml = XDocument.Load(stream);
                var anchors = xml.Descendants(drawing + "twoCellAnchor").ToArray();
                anchors.Length.Should().Be(expected);
                anchors.Select(a => a.Element(drawing + "from")!.Element(drawing + "row")!.Value)
                    .Should().Equal(Enumerable.Range(1, expected).Select(n => n.ToString()));
                xml.Descendants(art + "blip").Select(x => x.Attribute(rel + "embed")!.Value)
                    .Should().OnlyContain(x => x == "rId1");
                using var reader = new StreamReader(zip.GetEntry($"xl/worksheets/_rels/sheet{id}.xml.rels")!.Open());
                reader.ReadToEnd().Should().Contain($"../drawings/drawing{id}.xml");
            }
        }
        finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(2, true)]
    [InlineData(6, true)]
    public void DynamicSplit_UsesOneSchemaEvenWhenStatsFirstAppearOnLastSheet(int statsIndex, bool images)
    {
        TestUtil.InitializePKHeXEnvironment();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportExcel = true, ExportPDF = false, ExportDOCX = false, ExportMarkdown = false,
                ExportPNG = false, IncludeSprite = images, ExcelIncludeImages = images,
                IncludeGameSpecific = true, IncludeSummary = true, IncludeLegalityReport = false, LanguageId = 2,
            };
            int enumerations = 0;
            IEnumerable<PKM> Input()
            {
                if (++enumerations != 1) throw new InvalidOperationException("Repeated source enumeration");
                for (int i = 0; i < 7; i++)
                {
                    var pk = new PK9 { Species = 25, Version = GameVersion.SL };
                    pk.CurrentLevel = 50;
                    if (i == statsIndex) pk.HT_HP = true;
                    yield return pk;
                }
            }
            var generator = new BoxReportGenerator(options, dir.FullName)
            {
                ExcelWorksheetRowLimit = 4, ReportImagePayloadBudget = 0, ExcelSharedStringLimit = 8,
            };
            var result = generator.GenerateReportFromSequence(Input(), new SAV9SV(), 7);
            result.ProcessedCount.Should().Be(7);
            result.FailedCount.Should().Be(0);
            enumerations.Should().Be(1);
            using var zip = ZipFile.OpenRead(result.GeneratedFiles.Single());
            XDocument Read(string path)
            {
                using var stream = zip.GetEntry(path)!.Open();
                return XDocument.Load(stream);
            }
            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            XNamespace drawing = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
            var sst = Read("xl/sharedStrings.xml");
            var strings = sst.Descendants(ns + "si").Select(x => x.Value).ToArray();
            string Value(XElement cell) => (string?)cell.Attribute("t") == "s"
                ? strings[int.Parse(cell.Element(ns + "v")!.Value)] : cell.Value;
            var headers = new List<string[]>();
            int sequence = 0, shared = 0;
            foreach (int id in new[] { 1, 3, 4 })
            {
                var xml = Read($"xl/worksheets/sheet{id}.xml");
                var rows = xml.Descendants(ns + "row").ToArray();
                rows.Length.Should().Be(id == 4 ? 2 : 4);
                headers.Add(rows[0].Elements(ns + "c").Select(Value).ToArray());
                foreach (var row in rows.Skip(1))
                {
                    var cells = row.Elements(ns + "c").ToArray();
                    cells.Length.Should().Be(headers[0].Length);
                    int.Parse(cells[images ? 1 : 0].Element(ns + "v")!.Value).Should().Be(++sequence);
                }
                shared += xml.Descendants(ns + "c").Count(c => (string?)c.Attribute("t") == "s");
                if (images)
                    Read($"xl/drawings/drawing{id}.xml").Descendants(drawing + "twoCellAnchor").Count().Should().Be(rows.Length - 1);
            }
            headers[1].Should().Equal(headers[0]);
            headers[2].Should().Equal(headers[0]);
            string label = GenerationSpecificStats.GetColumnLabels(2)[0];
            headers[0].Contains(label).Should().Be(statsIndex >= 0);
            sequence.Should().Be(7);
            shared += Read("xl/worksheets/sheet2.xml").Descendants(ns + "c").Count(c => (string?)c.Attribute("t") == "s");
            sst.Root!.Attribute("count")!.Value.Should().Be(shared.ToString());
            if (images) zip.Entries.Count(x => x.FullName.StartsWith("xl/media/")).Should().Be(1);
        }
        finally { dir.Delete(true); }
    }

    private sealed class InlineProgress(Action<int> callback) : IProgress<int>
    {
        public void Report(int value) => callback(value);
    }
}
