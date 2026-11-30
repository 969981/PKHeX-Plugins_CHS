using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using AutoModPlugins.GUI;
using FluentAssertions;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests;

/// <summary>
/// Tests for Excel export, DOCX fixes (trainer language/TSV, legality line breaks,
/// image scaling, held item icon), and the new ExportExcel option.
/// Excel 导出和 DOCX 修复（训练家语言/TSV、合法性换行、图片缩放、携带物图标）的测试。
/// </summary>
public class ExcelAndDocxTests(ITestOutputHelper output)
{
    [Fact]
    public void OfficeExport_DeduplicatesMediaWithoutMergingDistinctSlotImages()
    {
        var dir = Directory.CreateTempSubdirectory();
        using var red = new System.Drawing.Bitmap(16, 16);
        using var redCopy = new System.Drawing.Bitmap(16, 16);
        using var blue = new System.Drawing.Bitmap(16, 16);
        foreach (var bitmap in new[] { red, redCopy, blue })
        {
            using var graphics = System.Drawing.Graphics.FromImage(bitmap);
            graphics.Clear(ReferenceEquals(bitmap, blue) ? System.Drawing.Color.Blue : System.Drawing.Color.Red);
        }
        try
        {
            var entries = CreateTestEntries();
            // Same species/PID across different slots must not collide.
            foreach (var entry in entries)
            {
                entry.Species = 25;
                entry.PID = 123;
            }
            entries[0].SpriteImage = red;
            entries[1].SpriteImage = redCopy;
            entries[2].SpriteImage = blue;

            var options = new BoxReportOptions
            {
                IncludeSprite = true, ExcelIncludeImages = true, IncludeSummary = false,
            };
            var generator = new BoxReportGenerator(options, dir.FullName);
            foreach (var (method, extension, media, rels) in new[]
            {
                ("GenerateDOCX", "docx", "word/media/", "word/_rels/document.xml.rels"),
                ("GenerateExcel", "xlsx", "xl/media/", "xl/drawings/_rels/drawing1.xml.rels"),
            })
            {
                var path = Path.Combine(dir.FullName, $"test.{extension}");
                typeof(BoxReportGenerator).GetMethod(method,
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                    .Invoke(generator, [entries, path, null]);
                using var zip = ZipFile.OpenRead(path);
                var mediaEntries = zip.Entries.Where(e => e.FullName.StartsWith(media)).ToArray();
                mediaEntries.Should().HaveCount(2);
                foreach (var entry in mediaEntries)
                {
                    entry.CompressedLength.Should().Be(entry.Length, "already compressed PNG data should be stored without ZIP recompression");
                    using var png = entry.Open();
                    using var bitmap = new System.Drawing.Bitmap(png);
                    bitmap.Width.Should().Be(16);
                    bitmap.Height.Should().Be(16);
                    var expectedColor = entry.Name == "image1.png" ? System.Drawing.Color.Red : System.Drawing.Color.Blue;
                    bitmap.GetPixel(0, 0).ToArgb().Should().Be(expectedColor.ToArgb());
                }
                var mainXml = zip.GetEntry(extension == "docx" ? "word/document.xml" : "xl/worksheets/sheet1.xml")!;
                mainXml.CompressedLength.Should().BeLessThan(mainXml.Length, "XML should retain Optimal compression");
                using var relStream = zip.GetEntry(rels)!.Open();
                var relationships = XDocument.Load(relStream).Root!.Elements()
                    .Where(e => ((string?)e.Attribute("Type"))?.EndsWith("/image") == true)
                    .ToDictionary(e => (string)e.Attribute("Id")!, e => (string)e.Attribute("Target")!);
                relationships.Should().HaveCount(2);
                relationships.Values.Should().OnlyHaveUniqueItems();
                var drawingPath = extension == "docx" ? "word/document.xml" : "xl/drawings/drawing1.xml";
                using var drawingStream = zip.GetEntry(drawingPath)!.Open();
                XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
                XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
                var embedded = XDocument.Load(drawingStream).Descendants(a + "blip")
                    .Select(e => (string)e.Attribute(r + "embed")!).ToArray();
                embedded.Should().HaveCount(3);
                embedded[0].Should().Be(embedded[1]);
                embedded[2].Should().NotBe(embedded[0]);
                relationships.Keys.Should().BeEquivalentTo(embedded.Distinct());
                var prefix = extension == "docx" ? "media/" : "../media/";
                embedded.Select(id => relationships[id]).Should().Equal(
                    prefix + "image1.png", prefix + "image1.png", prefix + "image2.png");
            }
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void DocxRelationships_OnlyReferenceRenderedImagesAndPreserveSparseRibbons()
    {
        var dir = Directory.CreateTempSubdirectory();
        using var red = new System.Drawing.Bitmap(8, 8);
        using var blue = new System.Drawing.Bitmap(8, 8);
        using var unused = new System.Drawing.Bitmap(8, 8);
        using (var g = System.Drawing.Graphics.FromImage(red)) g.Clear(System.Drawing.Color.Red);
        using (var g = System.Drawing.Graphics.FromImage(blue)) g.Clear(System.Drawing.Color.Blue);
        using (var g = System.Drawing.Graphics.FromImage(unused)) g.Clear(System.Drawing.Color.Green);
        try
        {
            var entries = CreateTestEntries().Take(1).ToList();
            var entry = entries[0];
            entry.SpriteImage = red;
            entry.Type1Icon = unused;
            entry.BallIcon = unused;
            entry.HeldItemIcon = unused;
            entry.TeraTypeOriginalIcon = unused;
            entry.TeraTypeCurrentIcon = unused;
            entry.RibbonInfos = [new() { Name = "First", Icon = red }, new() { Name = "Missing" }, new() { Name = "Third", Icon = blue }];
            entry.Ribbons = ["First", "Missing", "Third"];
            entry.RibbonCount = 3;
            var options = new BoxReportOptions
            {
                IncludeSprite = true, IncludeSummary = false, IncludeBasicInfo = false,
                IncludeMoves = false, IncludeGameSpecific = false, IncludeRibbons = true,
            };
            var generator = new BoxReportGenerator(options, dir.FullName);
            var path = Path.Combine(dir.FullName, "sparse.docx");
            typeof(BoxReportGenerator).GetMethod("GenerateDOCX",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .Invoke(generator, [entries, path, null]);
            using var zip = ZipFile.OpenRead(path);
            using var rels = zip.GetEntry("word/_rels/document.xml.rels")!.Open();
            using var doc = zip.GetEntry("word/document.xml")!.Open();
            XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
            XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            XNamespace wp = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
            var targets = XDocument.Load(rels).Root!.Elements()
                .Where(x => ((string?)x.Attribute("Type"))?.EndsWith("/image") == true)
                .ToDictionary(x => (string)x.Attribute("Id")!, x => (string)x.Attribute("Target")!);
            var xml = XDocument.Load(doc);
            var embedded = xml.Descendants(a + "blip").Select(x => (string)x.Attribute(r + "embed")!).ToArray();
            embedded.Should().HaveCount(3);
            embedded[0].Should().Be(embedded[1]);
            embedded[2].Should().NotBe(embedded[0]);
            targets.Keys.Should().BeEquivalentTo(embedded.Distinct());
            targets.Values.Should().OnlyHaveUniqueItems();
            embedded.Select(id => targets[id]).Should().Equal("media/image1.png", "media/image1.png", "media/image2.png");
            xml.Descendants(wp + "docPr").Select(x => (string)x.Attribute("id")!).Should().OnlyHaveUniqueItems();
            zip.Entries.Count(x => x.FullName.StartsWith("word/media/")).Should().Be(2);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void ExcelDrawing_StreamedSparseRowsPreserveImageRelationships()
    {
        var dir = Directory.CreateTempSubdirectory();
        using var sprite = new System.Drawing.Bitmap(8, 8);
        try
        {
            var entries = CreateTestEntries();
            entries[0].SpriteImage = sprite;
            entries[1].SpriteImage = null;
            entries[2].SpriteImage = sprite;
            var options = new BoxReportOptions { IncludeSprite = true, ExcelIncludeImages = true, IncludeSummary = false };
            var generator = new BoxReportGenerator(options, dir.FullName);
            var path = Path.Combine(dir.FullName, "sparse.xlsx");
            typeof(BoxReportGenerator).GetMethod("GenerateExcel",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .Invoke(generator, [entries, path, null]);
            using var zip = ZipFile.OpenRead(path);
            using var drawing = zip.GetEntry("xl/drawings/drawing1.xml")!.Open();
            using var rels = zip.GetEntry("xl/drawings/_rels/drawing1.xml.rels")!.Open();
            XNamespace xdr = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
            XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
            XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            var anchors = XDocument.Load(drawing).Descendants(xdr + "twoCellAnchor").ToArray();
            anchors.Select(x => (int)x.Element(xdr + "from")!.Element(xdr + "row")!).Should().Equal(1, 3);
            var targets = XDocument.Load(rels).Root!.Elements().ToDictionary(
                x => (string)x.Attribute("Id")!, x => (string)x.Attribute("Target")!);
            var embedded = anchors.Select(x => (string)x.Descendants(a + "blip").Single().Attribute(r + "embed")!).ToArray();
            embedded.Should().HaveCount(2);
            embedded.Distinct().Should().ContainSingle();
            targets.Keys.Should().BeEquivalentTo(embedded.Distinct());
            embedded.Select(id => targets[id]).Should().Equal("../media/image1.png", "../media/image1.png");
            anchors.Select(x => (string)x.Descendants(xdr + "cNvPr").Single().Attribute("id")!)
                .Should().HaveCount(2).And.OnlyHaveUniqueItems();
            zip.Entries.Count(e => e.FullName.StartsWith("xl/media/")).Should().Be(1);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void ReportImageCache_ReusesSameInstanceAndIdenticalPngContent()
    {
        using var first = new System.Drawing.Bitmap(4, 4);
        using var second = new System.Drawing.Bitmap(4, 4);
        var cache = new ReportImageCache();
        cache.GetOrAdd(first).Should().Be(1);
        cache.GetOrAdd(first).Should().Be(1);
        cache.GetOrAdd(second).Should().Be(1);
        cache.EncodingCount.Should().Be(2);
        cache.Media.Should().ContainSingle();
    }

    [Fact]
    public void ExcelExport_NoAvailableSprites_DoesNotCreateDanglingDrawing()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions { IncludeSprite = true, ExcelIncludeImages = true };
            var generator = new BoxReportGenerator(options, dir.FullName);
            var path = Path.Combine(dir.FullName, "empty-images.xlsx");
            typeof(BoxReportGenerator).GetMethod("GenerateExcel",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .Invoke(generator, [CreateTestEntries(), path, null]);
            using var zip = ZipFile.OpenRead(path);
            using var sheetStream = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
            XDocument.Load(sheetStream).Descendants().Where(e => e.Name.LocalName == "drawing").Should().BeEmpty();
            zip.GetEntry("xl/worksheets/_rels/sheet1.xml.rels").Should().BeNull();
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void SharedStringTable_TracksReferenceCountAndPreservesWhitespace()
    {
        var sst = new SharedStringTable();
        sst.GetIndex(" spaced ");
        sst.GetIndex(" spaced ");
        sst.GetIndex("different");
        using var writer = new StringWriter();
        sst.WriteXml(writer);
        var xml = XDocument.Parse(writer.ToString());
        ((string?)xml.Root!.Attribute("count")).Should().Be("3");
        ((string?)xml.Root.Attribute("uniqueCount")).Should().Be("2");
        var first = xml.Descendants().First(e => e.Name.LocalName == "t");
        first.Value.Should().Be(" spaced ");
        ((string?)first.Attribute(XNamespace.Xml + "space")).Should().Be("preserve");
    }

    #region Test Data Helpers

    private static PokemonReportEntry CreateEntry(
        string species, int speciesId, int level, string ability,
        string nature, string gender, string heldItem, int heldItemId,
        string[] moves, string ivs, string evs,
        bool isShiny = false, bool isLegal = true,
        string trainerLang = "简体中文", int trainerLangId = 9, uint tsv = 1234,
        string natureStatModifier = "无变化", int boxIndex = 0, int slotIndex = 0)
    {
        return new PokemonReportEntry
        {
            Species = (ushort)speciesId,
            SpeciesName = species,
            Level = level,
            Ability = ability,
            Nature = nature,
            StatNature = nature,
            NatureStatModifier = natureStatModifier,
            Gender = gender,
            HeldItem = heldItem,
            HeldItemId = heldItemId,
            IsShiny = isShiny,
            IVs = ivs,
            EVs = evs,
            IV_HP = 31, IV_ATK = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31, IV_SPE = 31,
            Moves =
            [
                new MoveInfo { Name = moves.Length > 0 ? moves[0] : "-", MoveId = 1 },
                new MoveInfo { Name = moves.Length > 1 ? moves[1] : "-", MoveId = 2 },
                new MoveInfo { Name = moves.Length > 2 ? moves[2] : "-", MoveId = 3 },
                new MoveInfo { Name = moves.Length > 3 ? moves[3] : "-", MoveId = 4 },
            ],
            OT = "小智",
            TID = 12345,
            SID = 54321,
            TSV = tsv,
            TrainerLanguageId = trainerLangId,
            TrainerLanguageName = trainerLang,
            Ball = "精灵球",
            BallId = 4,
            IsLegal = isLegal,
            LegalityReportSimple = isLegal ? "✅ 合法 (Legal)" : "❌ 不合法 (Illegal)",
            LegalityReportVerbose = isLegal ? "Legal" : "Line 1: Invalid\r\nLine 2: Move not valid\r\nLine 3: Ability mismatch",
            PID = 0xDEADBEEF,
            EncryptionConstant = 0xCAFEBABE,
            AbilityNumber = 1,
            OriginGame = "朱 (Scarlet)",
            Type1Name = "电",
            BoxIndex = boxIndex,
            BoxName = boxIndex >= 0 ? $"Box {boxIndex + 1}" : "",
            SlotIndex = slotIndex,
            OriginalTrainerGender = "♂",
        };
    }

    private static List<PokemonReportEntry> CreateTestEntries()
    {
        return
        [
            CreateEntry("皮卡丘", 25, 50, "静电(1)", "胆小", "♂", "吃剩的东西", 234,
                ["十万伏特", "冲浪", "草结", "替身"], "31/31/31/31/31/31", "0/0/0/252/4/252",
                trainerLang: "简体中文", trainerLangId: 9, tsv: 1234,
                natureStatModifier: "+速度 -攻击", boxIndex: 0, slotIndex: 0),
            CreateEntry("喷火龙", 6, 100, "太阳之力(H)", "内敛", "♂", "生命宝珠", 270,
                ["喷射火焰", "龙之波动", "气合弹", "觉醒力量"], "31/0/31/31/31/31", "0/0/0/252/4/252",
                isShiny: true, trainerLang: "English", trainerLangId: 2, tsv: 567,
                natureStatModifier: "+特攻 -攻击", boxIndex: 0, slotIndex: 1),
            CreateEntry("妙蛙花", 3, 80, "叶绿素(H)", "冷静", "♀", "", 0,
                ["飞叶风暴", "污泥炸弹", "催眠粉", "光合作用"], "31/31/31/31/31/0", "252/0/4/252/0/0",
                isLegal: false, trainerLang: "日本語", trainerLangId: 1, tsv: 890,
                natureStatModifier: "+特攻 -速度", boxIndex: 1, slotIndex: 5),
        ];
    }

    #endregion

    #region BoxReportOptions Excel Tests

    [Fact]
    public void BoxReportOptions_ExportExcel_DefaultFalse()
    {
        var options = new BoxReportOptions();
        options.ExportExcel.Should().BeFalse("ExportExcel should default to false");
    }

    [Fact]
    public void BoxReportOptions_ExportExcel_CanBeEnabled()
    {
        var options = new BoxReportOptions { ExportExcel = true };
        options.ExportExcel.Should().BeTrue();
    }

    [Fact]
    public void BoxReportOptions_ExcelIncludeImages_DefaultFalse()
    {
        var options = new BoxReportOptions();
        options.ExcelIncludeImages.Should().BeFalse("ExcelIncludeImages should default to false");
    }

    [Fact]
    public void BoxReportOptions_ExcelIncludeImages_CanBeEnabled()
    {
        var options = new BoxReportOptions { ExcelIncludeImages = true };
        options.ExcelIncludeImages.Should().BeTrue();
    }

    #endregion

    #region NatureStatModifier Tests

    [Fact]
    public void PokemonReportEntry_NatureStatModifier_DefaultEmpty()
    {
        var entry = new PokemonReportEntry();
        entry.NatureStatModifier.Should().BeEmpty();
    }

    [Fact]
    public void PokemonReportEntry_NatureStatModifier_CanBeSet()
    {
        var entry = new PokemonReportEntry { NatureStatModifier = "+攻击 -速度" };
        entry.NatureStatModifier.Should().Be("+攻击 -速度");
    }

    [Fact]
    public void ExcelExport_ContainsNatureStatModifier()
    {
        var entries = CreateTestEntries();
        var tempDir = Path.Combine(Path.GetTempPath(), $"pkhex_excel_nature_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var xlsxPath = Path.Combine(tempDir, "test.xlsx");
            GenerateTestExcel(entries, xlsxPath, null);

            using var zip = ZipFile.OpenRead(xlsxPath);
            var sharedStrings = ReadSharedStrings(zip);

            // Should contain nature modifier values
            sharedStrings.Should().Contain("+速度 -攻击");
            sharedStrings.Should().Contain("+特攻 -攻击");
            sharedStrings.Should().Contain("+特攻 -速度");
            // Should contain header
            sharedStrings.Should().Contain("性格修正");
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void DocxExport_ContainsNatureStatModifier()
    {
        var entries = CreateTestEntries();
        var tempDir = Path.Combine(Path.GetTempPath(), $"pkhex_docx_nature_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var docxPath = Path.Combine(tempDir, "test.docx");
            GenerateTestDocx(entries, docxPath, null);

            using var zip = ZipFile.OpenRead(docxPath);
            var docEntry = zip.GetEntry("word/document.xml")!;
            using var docStream = docEntry.Open();
            var docXml = new StreamReader(docStream).ReadToEnd();

            // Should contain nature stat modifier info
            docXml.Should().Contain("+速度 -攻击");
            docXml.Should().Contain("+特攻 -攻击");
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    #endregion

    #region Box/Slot Location Tests

    [Fact]
    public void ExcelExport_ContainsBoxAndSlotData()
    {
        var entries = CreateTestEntries();
        var tempDir = Path.Combine(Path.GetTempPath(), $"pkhex_excel_loc_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var xlsxPath = Path.Combine(tempDir, "test.xlsx");
            GenerateTestExcel(entries, xlsxPath, null);

            using var zip = ZipFile.OpenRead(xlsxPath);
            var sharedStrings = ReadSharedStrings(zip);

            // BoxName should be present
            sharedStrings.Should().Contain("Box 1");
            sharedStrings.Should().Contain("Box 2");
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void DocxExport_ContainsBoxAndSlotLocation()
    {
        var entries = CreateTestEntries();
        var tempDir = Path.Combine(Path.GetTempPath(), $"pkhex_docx_loc_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var docxPath = Path.Combine(tempDir, "test.docx");
            GenerateTestDocx(entries, docxPath, null);

            using var zip = ZipFile.OpenRead(docxPath);
            var docEntry = zip.GetEntry("word/document.xml")!;
            using var docStream = docEntry.Open();
            var docXml = new StreamReader(docStream).ReadToEnd();

            // Should contain box/slot location info
            docXml.Should().Contain("Box 1");
            docXml.Should().Contain("槽位 1");
            docXml.Should().Contain("Box 2");
            docXml.Should().Contain("槽位 6");
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    #endregion

    #region Excel SequenceNumber Tests

    [Fact]
    public void ExcelExport_ContainsSequenceNumberColumn()
    {
        var entries = CreateTestEntries();
        var tempDir = Path.Combine(Path.GetTempPath(), $"pkhex_excel_seq_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var xlsxPath = Path.Combine(tempDir, "test.xlsx");
            GenerateTestExcel(entries, xlsxPath, null);

            using var zip = ZipFile.OpenRead(xlsxPath);
            var sharedStrings = ReadSharedStrings(zip);

            // Should contain 序号 header
            sharedStrings.Should().Contain("序号");
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    #endregion

    #region PokemonReportEntry TSV/TrainerLanguage Tests

    [Fact]
    public void PokemonReportEntry_TSV_ShouldBeSettable()
    {
        var entry = new PokemonReportEntry { TSV = 4095 };
        entry.TSV.Should().Be(4095u);
    }

    [Fact]
    public void PokemonReportEntry_TrainerLanguage_ShouldBeSettable()
    {
        var entry = new PokemonReportEntry
        {
            TrainerLanguageId = 9,
            TrainerLanguageName = "简体中文"
        };
        entry.TrainerLanguageId.Should().Be(9);
        entry.TrainerLanguageName.Should().Be("简体中文");
    }

    [Fact]
    public void PokemonReportEntry_TSV_DefaultShouldBeZero()
    {
        var entry = new PokemonReportEntry();
        entry.TSV.Should().Be(0u);
    }

    [Fact]
    public void PokemonReportEntry_TrainerLanguageName_DefaultShouldBeEmpty()
    {
        var entry = new PokemonReportEntry();
        entry.TrainerLanguageName.Should().BeEmpty();
    }

    #endregion

    #region Excel Generation Tests

    [Fact]
    public void ExcelExport_GeneratesValidXlsxFile()
    {
        var entries = CreateTestEntries();
        var tempDir = Path.Combine(Path.GetTempPath(), $"pkhex_excel_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                ExportExcel = true,
                ExportMarkdown = false,
                IncludeBasicInfo = true,
                IncludeMoves = true,
                IncludeSummary = false,
                IncludeSprite = false,
                IncludeLegalityReport = true,
            };

            // Use the generator's GenerateExcel via reflection (it's private)
            // Instead, test the SharedStringTable and output directly
            var xlsxPath = Path.Combine(tempDir, "test.xlsx");
            GenerateTestExcel(entries, xlsxPath, null);

            File.Exists(xlsxPath).Should().BeTrue("XLSX file should be created");
            new FileInfo(xlsxPath).Length.Should().BeGreaterThan(100, "XLSX should not be empty");

            // Verify it's a valid ZIP (XLSX is ZIP)
            using var zip = ZipFile.OpenRead(xlsxPath);
            zip.Entries.Should().Contain(e => e.FullName == "xl/worksheets/sheet1.xml");
            zip.Entries.Should().Contain(e => e.FullName == "xl/sharedStrings.xml");
            zip.Entries.Should().Contain(e => e.FullName == "[Content_Types].xml");

            output.WriteLine($"Excel file size: {new FileInfo(xlsxPath).Length} bytes, {zip.Entries.Count} entries");
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void ExcelExport_ContainsAllPokemonData()
    {
        var entries = CreateTestEntries();
        var tempDir = Path.Combine(Path.GetTempPath(), $"pkhex_excel_data_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var xlsxPath = Path.Combine(tempDir, "test.xlsx");
            GenerateTestExcel(entries, xlsxPath, null);

            using var zip = ZipFile.OpenRead(xlsxPath);

            // Read shared strings
            var sstEntry = zip.GetEntry("xl/sharedStrings.xml")!;
            using var sstStream = sstEntry.Open();
            var sstXml = new StreamReader(sstStream).ReadToEnd();

            // Verify species names are in the shared strings
            sstXml.Should().Contain("皮卡丘");
            sstXml.Should().Contain("喷火龙");
            sstXml.Should().Contain("妙蛙花");

            // Verify trainer language names
            sstXml.Should().Contain("简体中文");
            sstXml.Should().Contain("English");
            sstXml.Should().Contain("日本語");

            // Verify moves
            sstXml.Should().Contain("十万伏特");
            sstXml.Should().Contain("喷射火焰");

            // Verify legality
            sstXml.Should().Contain("✓ 合法");
            sstXml.Should().Contain("✗ 非法");

            output.WriteLine("All Pokemon data found in Excel shared strings");
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void ExcelExport_WithSummary_HasTwoSheets()
    {
        var entries = CreateTestEntries();
        var tempDir = Path.Combine(Path.GetTempPath(), $"pkhex_excel_summary_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var summary = new ReportSummary
            {
                TrainerName = "小智",
                TrainerGender = "♂",
                TID16 = 12345,
                SID16 = 54321,
                GameVersion = "朱 (Scarlet)",
                Language = "简体中文",
                TotalCount = 3,
                MaleCount = 2,
                FemaleCount = 1,
                ShinyCount = 1,
                LegalCount = 2,
                IllegalCount = 1,
                GeneratedAt = DateTime.Now,
                OriginGameCounts = new Dictionary<string, int> { ["朱 (Scarlet)"] = 3 },
            };

            var xlsxPath = Path.Combine(tempDir, "test.xlsx");
            GenerateTestExcel(entries, xlsxPath, summary);

            using var zip = ZipFile.OpenRead(xlsxPath);
            zip.Entries.Should().Contain(e => e.FullName == "xl/worksheets/sheet1.xml", "data sheet");
            zip.Entries.Should().Contain(e => e.FullName == "xl/worksheets/sheet2.xml", "summary sheet");

            // Verify workbook references both sheets
            var wbEntry = zip.GetEntry("xl/workbook.xml")!;
            using var wbStream = wbEntry.Open();
            var wbXml = new StreamReader(wbStream).ReadToEnd();
            wbXml.Should().Contain("宝可梦盒子报告");
            wbXml.Should().Contain("存档摘要");

            output.WriteLine("Two-sheet Excel verified");
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void ExcelExport_DataSheet_HasAutoFilter()
    {
        var entries = CreateTestEntries();
        var tempDir = Path.Combine(Path.GetTempPath(), $"pkhex_excel_filter_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var xlsxPath = Path.Combine(tempDir, "test.xlsx");
            GenerateTestExcel(entries, xlsxPath, null);

            using var zip = ZipFile.OpenRead(xlsxPath);
            var sheetEntry = zip.GetEntry("xl/worksheets/sheet1.xml")!;
            using var sheetStream = sheetEntry.Open();
            var sheetXml = new StreamReader(sheetStream).ReadToEnd();

            sheetXml.Should().Contain("autoFilter", "data sheet should have auto filter");
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void ExcelExport_HeaderRow_ContainsTSVAndTrainerLanguage()
    {
        var entries = CreateTestEntries();
        var tempDir = Path.Combine(Path.GetTempPath(), $"pkhex_excel_header_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var xlsxPath = Path.Combine(tempDir, "test.xlsx");
            GenerateTestExcel(entries, xlsxPath, null);

            using var zip = ZipFile.OpenRead(xlsxPath);
            var sstEntry = zip.GetEntry("xl/sharedStrings.xml")!;
            using var sstStream = sstEntry.Open();
            var sstXml = new StreamReader(sstStream).ReadToEnd();

            sstXml.Should().Contain("TSV", "header should contain TSV column");
            sstXml.Should().Contain("训练家 语言", "header should contain trainer language column");
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    #endregion

    #region DOCX Trainer Language & TSV Tests

    [Fact]
    public void DocxExport_ContainsTrainerLanguageAndTSV()
    {
        var entries = CreateTestEntries();
        var tempDir = Path.Combine(Path.GetTempPath(), $"pkhex_docx_lang_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var docxPath = Path.Combine(tempDir, "test.docx");
            GenerateTestDocx(entries, docxPath, null);

            using var zip = ZipFile.OpenRead(docxPath);
            var docEntry = zip.GetEntry("word/document.xml")!;
            using var docStream = docEntry.Open();
            var docXml = new StreamReader(docStream).ReadToEnd();

            // Each entry should have trainer language
            docXml.Should().Contain("语言: 简体中文");
            docXml.Should().Contain("语言: English");
            docXml.Should().Contain("语言: 日本語");

            // Each entry should have TSV
            docXml.Should().Contain("TSV: 1234");
            docXml.Should().Contain("TSV: 567");
            docXml.Should().Contain("TSV: 890");
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    #endregion

    #region DOCX Legality Line Break Tests

    [Fact]
    public void DocxExport_IllegalEntry_LegalityReportSplitIntoMultipleLines()
    {
        // Create an entry with multi-line verbose legality report
        var entry = CreateEntry("妙蛙种子", 1, 5, "茂盛(1)", "慎重", "♂", "", 0,
            ["撞击"], "31/31/31/31/31/31", "0/0/0/0/0/0",
            isLegal: false);
        entry.LegalityReportVerbose = "Invalid encounter.\r\nInvalid move.\r\nAbility mismatch.";

        var entries = new List<PokemonReportEntry> { entry };
        var tempDir = Path.Combine(Path.GetTempPath(), $"pkhex_docx_legal_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var docxPath = Path.Combine(tempDir, "test.docx");
            GenerateTestDocx(entries, docxPath, null, verboseLegality: true);

            using var zip = ZipFile.OpenRead(docxPath);
            var docEntry = zip.GetEntry("word/document.xml")!;
            using var docStream = docEntry.Open();
            var docXml = new StreamReader(docStream).ReadToEnd();

            // Each line should be in its own paragraph, not one big block
            // Count how many times the legality lines appear
            docXml.Should().Contain("Invalid encounter.");
            docXml.Should().Contain("Invalid move.");
            docXml.Should().Contain("Ability mismatch.");

            // The lines should NOT be concatenated into one paragraph
            // Each line should be preceded by its own <w:p> tag
            var invalidEncIdx = docXml.IndexOf("Invalid encounter.");
            var invalidMoveIdx = docXml.IndexOf("Invalid move.");

            // There should be a </w:p> between the two lines
            var between = docXml[invalidEncIdx..invalidMoveIdx];
            between.Should().Contain("</w:p>", "each legality line should be a separate paragraph");
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    #endregion

    #region SharedStringTable Tests

    [Fact]
    public void SharedStringTable_SameStringReturnsSameIndex()
    {
        var sst = new SharedStringTable();
        var idx1 = sst.GetIndex("hello");
        var idx2 = sst.GetIndex("hello");
        idx1.Should().Be(idx2);
    }

    [Fact]
    public void SharedStringTable_DifferentStringsReturnDifferentIndexes()
    {
        var sst = new SharedStringTable();
        var idx1 = sst.GetIndex("hello");
        var idx2 = sst.GetIndex("world");
        idx1.Should().NotBe(idx2);
    }

    [Fact]
    public void SharedStringTable_ToXml_ContainsAllStrings()
    {
        var sst = new SharedStringTable();
        sst.GetIndex("皮卡丘");
        sst.GetIndex("Pikachu");
        var xml = sst.ToXml();
        xml.Should().Contain("皮卡丘");
        xml.Should().Contain("Pikachu");
        xml.Should().Contain("uniqueCount=\"2\"");
    }

    [Fact]
    public void SharedStringTable_EscapesXmlSpecialChars()
    {
        var sst = new SharedStringTable();
        sst.GetIndex("A<B>C&D");
        var xml = sst.ToXml();
        xml.Should().Contain("A&lt;B&gt;C&amp;D");
    }

    #endregion

    #region Test Helpers (call generators via reflection since they're private)

    private static void GenerateTestExcel(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
    {
        var tempDir = Path.GetDirectoryName(path)!;
        var options = new BoxReportOptions
        {
            ExportExcel = true,
            ExportMarkdown = false,
            IncludeBasicInfo = true,
            IncludeMoves = true,
            IncludeSummary = summary != null,
            IncludeSprite = false,
            IncludeLegalityReport = true,
            AdvancedFields = ReportAdvancedFields.Identity,
        };

        var gen = new BoxReportGenerator(options, tempDir);

        // Call private GenerateExcel via reflection
        var method = typeof(BoxReportGenerator).GetMethod("GenerateExcel",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        method.Invoke(gen, [entries, path, summary]);
    }

    private static void GenerateTestDocx(List<PokemonReportEntry> entries, string path,
        ReportSummary? summary, bool verboseLegality = false)
    {
        var tempDir = Path.GetDirectoryName(path)!;
        var options = new BoxReportOptions
        {
            ExportDOCX = true,
            ExportMarkdown = false,
            IncludeBasicInfo = true,
            IncludeLocationInfo = true,
            IncludeMoves = true,
            IncludeSummary = summary != null,
            IncludeSprite = false,
            IncludeLegalityReport = true,
            VerboseLegalityReport = verboseLegality,
            AdvancedFields = ReportAdvancedFields.Identity,
        };

        var gen = new BoxReportGenerator(options, tempDir);

        var method = typeof(BoxReportGenerator).GetMethod("GenerateDOCX",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        method.Invoke(gen, [entries, path, summary]);
    }

    /// <summary>
    /// Reads all shared strings from an Excel .xlsx file.
    /// </summary>
    private static List<string> ReadSharedStrings(ZipArchive zip)
    {
        var sstEntry = zip.GetEntry("xl/sharedStrings.xml")!;
        using var sstStream = sstEntry.Open();
        var doc = XDocument.Load(sstStream);
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        return doc.Descendants(ns + "t").Select(e => e.Value).ToList();
    }

    #endregion
}
