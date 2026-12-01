using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using Xunit;

namespace AutoModTests;

public class BoxReportGeneratorTests_BoundedStrings
{
    [Fact]
    public void BoundedTable_FallsBackToInlineWithoutChangingExistingIndexes()
    {
        var table = new SharedStringTable(2, 8);
        var sb = new StringBuilder("<row>");
        string[] values = ["abc", "de", "abc", " &<😀> ", "de", "oversize"];
        for (int i = 0; i < values.Length; i++)
            table.AppendCell(sb, "A", i + 1, values[i], 4);
        sb.Append("</row>");
        var cells = XElement.Parse(sb.ToString(), LoadOptions.PreserveWhitespace).Elements().ToArray();
        cells.Select(c => (string?)c.Attribute("t")).Should().Equal("s", "s", "s", "inlineStr", "s", "inlineStr");
        cells[2].Element("v")!.Value.Should().Be("0");
        cells[4].Element("v")!.Value.Should().Be("1");
        cells[3].Descendants("t").Single().Value.Should().Be(values[3]);
        cells[3].Descendants("t").Single().Attribute(XNamespace.Xml + "space")!.Value.Should().Be("preserve");
        table.UniqueCount.Should().Be(2);
        table.RetainedChars.Should().Be(5);
        XElement.Parse(table.ToXml()).Attribute("count")!.Value.Should().Be("4");
    }

    [Fact]
    public void CharacterBudget_RejectsLargeStringsWithoutConsumingSlots()
    {
        var table = new SharedStringTable(10, 4);
        var sb = new StringBuilder();
        table.AppendCell(sb, "A", 1, "12345", 1);
        table.AppendCell(sb, "A", 2, "1234", 1);
        table.AppendCell(sb, "A", 3, "1234", 1);
        table.UniqueCount.Should().Be(1);
        table.RetainedChars.Should().Be(4);
        sb.ToString().Should().Contain("inlineStr");
        XElement.Parse(table.ToXml()).Attribute("count")!.Value.Should().Be("2");
    }

    [Fact]
    public void Workbook_InlineFallbackPreservesSummaryAndDataCells()
    {
        TestUtil.InitializePKHeXEnvironment();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportPDF = false, ExportExcel = true, ExportMarkdown = false, ExportDOCX = false,
                ExportPNG = false, IncludeSummary = true, IncludeSprite = false, LanguageId = 2,
                AdvancedFields = ReportAdvancedFields.Identity,
            };
            var pk = new PK9 { Species = 25, Version = GameVersion.SL, PID = 123 };
            pk.CurrentLevel = 50;
            var generator = new BoxReportGenerator(options, dir.FullName) { ExcelSharedStringLimit = 2, ExcelSharedStringCharLimit = 32 };
            var result = generator.GenerateReport([pk], new SAV9SV());
            result.ProcessedCount.Should().Be(1);
            using var zip = ZipFile.OpenRead(result.GeneratedFiles.Single());
            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            XDocument Read(string path)
            {
                using var stream = zip.GetEntry(path)!.Open();
                return XDocument.Load(stream);
            }
            var strings = Read("xl/sharedStrings.xml");
            var values = strings.Descendants(ns + "t").Select(x => x.Value).ToArray();
            values.Length.Should().BeLessThanOrEqualTo(2);
            int refs = 0;
            foreach (var path in new[] { "xl/worksheets/sheet1.xml", "xl/worksheets/sheet2.xml" })
            {
                var cells = Read(path).Descendants(ns + "c").ToArray();
                cells.Should().Contain(c => (string?)c.Attribute("t") == "inlineStr");
                foreach (var cell in cells.Where(c => (string?)c.Attribute("t") == "s"))
                {
                    int.Parse(cell.Element(ns + "v")!.Value).Should().BeInRange(0, values.Length - 1);
                    refs++;
                }
            }
            strings.Root!.Attribute("count")!.Value.Should().Be(refs.ToString());
        }
        finally { dir.Delete(true); }
    }

    [ReportBenchmarkFact]
    public void ExtremeExcel_ValidateEveryRowAndStringReference()
    {
        TestUtil.InitializePKHeXEnvironment();
        int count = int.Parse(Environment.GetEnvironmentVariable("BOX_REPORT_COUNT") ?? "100000");
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportPDF = false, ExportExcel = true, ExportMarkdown = false, ExportDOCX = false,
                ExportPNG = false, IncludeSummary = false, IncludeSprite = false, ExcelIncludeImages = false,
                IncludeLegalityReport = false, IncludeBasicInfo = true, LanguageId = 2,
                AdvancedFields = ReportAdvancedFields.Identity,
            };
            bool lazy = Environment.GetEnvironmentVariable("BOX_REPORT_LAZY_INPUT") == "1";
            bool dynamicColumns = Environment.GetEnvironmentVariable("BOX_REPORT_DYNAMIC_COLUMNS") == "1";
            var sequence = Enumerable.Range(0, count).Select(i =>
            {
                var pk = new PK9 { Species = (ushort)(1 + i % 151), Version = GameVersion.SL, PID = (uint)(100000 + i) };
                pk.CurrentLevel = 50;
                pk.SetNickname($"N{i:D6}");
                if (dynamicColumns && i == count - 1) pk.HT_HP = true;
                return (PKM)pk;
            });
            IEnumerable<PKM> input = lazy ? sequence : sequence.ToList();
            var mode = Environment.GetEnvironmentVariable("BOX_REPORT_STREAMING_EXCEL");
            if (mode is not null) options.IncludeGameSpecific = false;
            bool images = Environment.GetEnvironmentVariable("BOX_REPORT_EXCEL_IMAGES") == "1";
            if (images)
            {
                options.IncludeSprite = true;
                options.ExcelIncludeImages = true;
                options.IncludeGameSpecific = false;
            }
            if (dynamicColumns) options.IncludeGameSpecific = true;
            var generator = new BoxReportGenerator(options, dir.FullName)
            {
                DisableStreamingExcelForBenchmark = mode == "materialized",
                UseMemoryExcelDrawingIndexForBenchmark = mode == "streaming-memory",
            };
            var warm = generator.GenerateReport(input.Take(100).ToList(), new SAV9SV());
            foreach (var file in warm.GeneratedFiles) File.Delete(file);
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            process.Refresh();
            long startWorkingSet = process.WorkingSet64;
            long peak = startWorkingSet;
            using var stop = new System.Threading.ManualResetEventSlim(false);
            var sampler = new System.Threading.Thread(() =>
            {
                using var sample = System.Diagnostics.Process.GetCurrentProcess();
                while (!stop.Wait(20))
                {
                    sample.Refresh();
                    peak = Math.Max(peak, sample.WorkingSet64);
                }
            }) { IsBackground = true };
            sampler.Start();
            long before = GC.GetTotalAllocatedBytes(true);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            BoxReportResult result;
            try { result = lazy ? generator.GenerateReportFromSequence(input, new SAV9SV(), count) : generator.GenerateReport((List<PKM>)input, new SAV9SV()); }
            finally { timer.Stop(); stop.Set(); sampler.Join(); }
            long allocated = GC.GetTotalAllocatedBytes(true) - before;
            process.Refresh();
            peak = Math.Max(peak, process.WorkingSet64);
            result.ProcessedCount.Should().Be(count);
            result.FailedCount.Should().Be(0);
            string filePath = result.GeneratedFiles.Single();
            using var zip = ZipFile.OpenRead(filePath);
            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            XDocument strings;
            using (var stream = zip.GetEntry("xl/sharedStrings.xml")!.Open())
                strings = XDocument.Load(stream);
            var values = strings.Descendants(ns + "t").Select(x => x.Value).ToArray();
            values.Length.Should().BeLessThanOrEqualTo(generator.ExcelSharedStringLimit);
            values.Sum(s => (long)s.Length).Should().BeLessThanOrEqualTo(generator.ExcelSharedStringCharLimit);
            int rows = 0, inline = 0, shared = 0, globalSequence = 0;
            var sheets = zip.Entries.Where(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal)
                && e.FullName.EndsWith(".xml", StringComparison.Ordinal)).OrderBy(e =>
                    int.Parse(e.Name[5..^4])).ToArray();
            sheets.Length.Should().Be(Math.Max(1, (count + 1048574) / 1048575));
            foreach (var sheet in sheets)
            {
                int localRows = 0;
                using var stream = sheet.Open();
                using var reader = XmlReader.Create(stream);
                while (reader.Read())
                {
                    if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "row") continue;
                    using var subtree = reader.ReadSubtree();
                    var row = XElement.Load(subtree);
                    rows++;
                    localRows++;
                    row.Attribute("r")!.Value.Should().Be(localRows.ToString());
                    if (localRows > 1)
                        int.Parse(row.Elements(ns + "c").ElementAt(images ? 1 : 0).Element(ns + "v")!.Value).Should().Be(++globalSequence);
                    foreach (var cell in row.Elements(ns + "c"))
                    {
                        var type = (string?)cell.Attribute("t");
                        if (type == "s")
                        {
                            int.Parse(cell.Element(ns + "v")!.Value).Should().BeInRange(0, values.Length - 1);
                            shared++;
                        }
                        else if (type == "inlineStr")
                        {
                            cell.Element(ns + "is")!.Element(ns + "t").Should().NotBeNull();
                            inline++;
                        }
                    }
                }
                localRows.Should().BeInRange(1, 1048576);
            }
            globalSequence.Should().Be(count);
            rows.Should().Be(count + sheets.Length);
            inline.Should().BePositive();
            strings.Root!.Attribute("count")!.Value.Should().Be(shared.ToString());
            if (images)
            {
                XNamespace drawing = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
                XNamespace art = "http://schemas.openxmlformats.org/drawingml/2006/main";
                XNamespace rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
                int totalAnchors = 0;
                foreach (var sheet in sheets)
                {
                    string id = sheet.Name[5..^4];
                    int anchors = 0;
                    using var drawingStream = zip.GetEntry($"xl/drawings/drawing{id}.xml")!.Open();
                    using var drawingReader = XmlReader.Create(drawingStream);
                    while (drawingReader.Read())
                    {
                        if (drawingReader.NodeType != XmlNodeType.Element || drawingReader.LocalName != "twoCellAnchor") continue;
                        using var subtree = drawingReader.ReadSubtree();
                        var anchor = XElement.Load(subtree);
                        anchors++;
                        anchor.Element(drawing + "from")!.Element(drawing + "row")!.Value.Should().Be(anchors.ToString());
                        var relationship = anchor.Descendants(art + "blip").Single().Attribute(rel + "embed")!.Value;
                        relationship.Should().StartWith("rId");
                        zip.GetEntry("xl/media/image" + relationship[3..] + ".png").Should().NotBeNull();
                    }
                    totalAnchors += anchors;
                }
                totalAnchors.Should().Be(count);
            }
            string output = Environment.GetEnvironmentVariable("BOX_REPORT_RESULTS") ?? Path.GetTempPath();
            Directory.CreateDirectory(output);
            var manifest = new System.Collections.Generic.List<string>();
            foreach (var entry in zip.Entries.OrderBy(e => e.FullName, StringComparer.Ordinal))
            {
                using var stream = entry.Open();
                manifest.Add(entry.FullName + ":" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)));
            }
            string signature = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", manifest))));
            var repeat = Environment.GetEnvironmentVariable("BOX_REPORT_REPEAT") ?? "1";
            string filename = mode is null ? $"bounded-excel-{count}.csv" : $"bounded-excel-{count}-{mode}-{repeat}.csv";
            File.WriteAllText(Path.Combine(output, filename),
                "count,elapsed_ms,allocated_bytes,file_bytes,rows,unique_strings,retained_chars,shared_refs,inline_refs,strategy,start_working_set_bytes,sampled_peak_working_set_bytes,content_sha256,data_sheets,input_mode\n" +
                FormattableString.Invariant($"{count},{timer.Elapsed.TotalMilliseconds:F3},{allocated},{new FileInfo(filePath).Length},{rows},{values.Length},{values.Sum(s => (long)s.Length)},{shared},{inline},{mode ?? "default"},{startWorkingSet},{peak},{signature},{sheets.Length},{(lazy ? "sequence" : "list")}\n"));
        }
        finally { dir.Delete(true); }
    }
}
