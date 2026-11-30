using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using AutoModPlugins.GUI;
using FluentAssertions;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Xunit;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using ReadablePdf = UglyToad.PdfPig.PdfDocument;

namespace AutoModTests;

/// <summary>
/// Unit tests for the QuestPDF generation and runtime availability.
/// QuestPDF 生成及运行时可用性的单元测试。
/// </summary>
public class PdfEngineTests
{
    public PdfEngineTests() => QuestPdfHelper.IsAvailable.Should().BeTrue();

    [Fact]
    public void QuestPDF_SharedImages_ReuseDecodedImageForIdenticalContent()
    {
        using var first = new System.Drawing.Bitmap(16, 16);
        using var copy = new System.Drawing.Bitmap(16, 16);
        using var different = new System.Drawing.Bitmap(16, 16);
        different.SetPixel(0, 0, System.Drawing.Color.Red);

        var cache = new QuestPdfImageCache();
        var image = cache.GetOrAdd(first);
        cache.GetOrAdd(first).Should().BeSameAs(image);
        cache.GetOrAdd(copy).Should().BeSameAs(image);
        cache.GetOrAdd(different).Should().NotBeSameAs(image);
        cache.SharedImageCount.Should().Be(2);
        cache.EncodingCount.Should().Be(3);
        cache.RetainedPngPayloadBytes.Should().Be(0);

        var encoding = new ReportImageEncodingCache();
        var office = new ReportImageCache(encoding);
        office.GetOrAdd(first).Should().Be(1);
        var joint = new QuestPdfImageCache(encoding);
        var shared = joint.GetOrAdd(first);
        joint.GetOrAdd(copy).Should().BeSameAs(shared);
        joint.GetOrAdd(different).Should().NotBeSameAs(shared);
        joint.SharedImageCount.Should().Be(2);
        joint.EncodingCount.Should().Be(3);
        joint.RetainedPngPayloadBytes.Should().BeGreaterThan(0);
        encoding.Media.Count.Should().Be(2);
    }

    [Theory]
    [InlineData(299, "Normal")]
    [InlineData(300, "LazyWithCache")]
    [InlineData(6000, "LazyWithCache")]
    [InlineData(6001, "Lazy")]
    public void QuestPDF_AutomaticLayout_UsesMeasuredRange(int count, string expected)
    {
        BoxReportGenerator.SelectQuestPdfLayout(count).ToString().Should().Be(expected);
    }

    [Theory]
    [InlineData(PdfPerformanceStrategy.Automatic, 299, "Normal")]
    [InlineData(PdfPerformanceStrategy.Automatic, 300, "LazyWithCache")]
    [InlineData(PdfPerformanceStrategy.Automatic, 6000, "LazyWithCache")]
    [InlineData(PdfPerformanceStrategy.Automatic, 6001, "Lazy")]
    [InlineData(PdfPerformanceStrategy.Fast, 299, "Normal")]
    [InlineData(PdfPerformanceStrategy.Fast, 300, "LazyWithCache")]
    [InlineData(PdfPerformanceStrategy.Fast, 6001, "LazyWithCache")]
    [InlineData(PdfPerformanceStrategy.LowMemory, 1, "Lazy")]
    [InlineData(PdfPerformanceStrategy.LowMemory, 6001, "Lazy")]
    public void QuestPDF_UserStrategy_ResolvesLayout(PdfPerformanceStrategy strategy, int count, string expected)
    {
        var options = new BoxReportOptions { PdfStrategy = strategy };
        var generator = new BoxReportGenerator(options, Path.GetTempPath());
        generator.ResolveQuestPdfLayout(count).ToString().Should().Be(expected);
        generator.PdfLayoutOverride = QuestPdfLayoutMode.Normal;
        generator.ResolveQuestPdfLayout(count).Should().Be(QuestPdfLayoutMode.Normal);
        new BoxReportOptions().PdfStrategy.Should().Be(PdfPerformanceStrategy.Automatic);
    }

    [Theory]
    [InlineData(299, "Automatic")]
    [InlineData(300, "Automatic")]
    [InlineData(300, "Normal")]
    [InlineData(300, "Lazy")]
    [InlineData(300, "LazyWithCache")]
    public void QuestPDF_BoxReport_SharedImagesAndLazyBoundaryGeneratePdf(int count, string layout)
    {
        var directory = Directory.CreateTempSubdirectory();
        using var sprite = new System.Drawing.Bitmap(16, 16);
        sprite.SetPixel(0, 0, System.Drawing.Color.Red);
        try
        {
            var entries = new List<PokemonReportEntry>(count);
            for (var i = 0; i < count; i++)
                entries.Add(new PokemonReportEntry
                {
                    Species = 25, SpeciesName = $"Pikachu {i:D4}", Level = 50,
                    Type1Name = "Electric", SpriteImage = sprite,
                });
            var options = new BoxReportOptions
            {
                LanguageId = 2, IncludeSprite = true, IncludeBasicInfo = false,
                IncludeMoves = false, IncludeAdditionalInfo = false,
                IncludeGameSpecific = false, IncludeRibbons = false,
                IncludeLegalityReport = false, IncludeSummary = false,
                IncludeLocationInfo = false,
            };
            var generator = new BoxReportGenerator(options, directory.FullName);
            var path = Path.Combine(directory.FullName, "large.pdf");
            generator.GenerateQuestPdfWithLayout(entries, path, null, Enum.Parse<QuestPdfLayoutMode>(layout));
            using var stream = File.OpenRead(path);
            var header = new byte[4];
            stream.ReadExactly(header);
            System.Text.Encoding.ASCII.GetString(header).Should().Be("%PDF");
            stream.Length.Should().BeGreaterThan(1000);

            // Validate the content layer, not merely the file signature.
            using var pdf = ReadablePdf.Open(path);
            pdf.NumberOfPages.Should().BeGreaterThan(1);
            var extracted = string.Join("\n", pdf.GetPages().Select(page => ContentOrderTextExtractor.GetText(page)));
            var normalized = System.Text.RegularExpressions.Regex.Replace(extracted, @"\s+", "");
            var ids = System.Text.RegularExpressions.Regex.Matches(normalized, @"Pikachu([0-9]{4})")
                .Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))
                .ToArray();
            ids.Should().Equal(Enumerable.Range(0, count), "every entry must appear exactly once and in order across pages");
        }
        finally { directory.Delete(true); }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    public void QuestPDF_MixedScriptsAndSymbols_RenderWithStrictGlyphValidation(int languageId)
    {
        var families = QuestPdfHelper.GetFontFamilies(languageId);
        families.Should().NotBeEmpty();
        QuestPDF.Settings.ThrowOnMissingFontFamilies.Should().BeTrue();
        QuestPDF.Settings.ThrowOnMissingTextGlyphs.Should().BeTrue();
        var pdf = Document.Create(container => container.Page(page =>
        {
            page.DefaultTextStyle(style => style.FontFamily(families));
            page.Content().Text("Pokémon / 宝可梦 / 寶可夢 / ポケモン / 포켓몬 / ♂ ♀ ★ ✓");
        })).GeneratePdf();
        pdf.Should().NotBeEmpty();
        using var parsed = ReadablePdf.Open(pdf);
        parsed.NumberOfPages.Should().Be(1);
        var extracted = ContentOrderTextExtractor.GetText(parsed.GetPage(1));
        var normalized = System.Text.RegularExpressions.Regex.Replace(extracted, @"\s+", "");
        normalized.Should().Be("Pokémon/宝可梦/寶可夢/ポケモン/포켓몬/♂♀★✓",
            "the embedded Unicode mapping must round-trip without OCR or replacement characters");
    }

    #region BoxReportOptions Tests

    [Fact]
    public void BoxReportOptions_DefaultValues_ShouldBeCorrect()
    {
        var options = new BoxReportOptions();

        options.ExportPDF.Should().BeTrue("PDF should be the default export format");
        options.ExportMarkdown.Should().BeFalse("Markdown should no longer be the default export format");
        options.IncludeBasicInfo.Should().BeTrue();
        options.IncludeSummary.Should().BeTrue();
        options.IncludeRibbons.Should().BeTrue("ribbons should be enabled by default");
    }

    #endregion

    #region QuestPDF License / Availability Tests

    [Fact]
    public void QuestPDF_CommunityLicense_ShouldBeAccessible()
    {
        // Verify QuestPDF community license enum is available at compile-time
        var license = LicenseType.Community;
        license.Should().Be(LicenseType.Community);
    }

    [Fact]
    public void QuestPdfHelper_IsAvailable_ShouldReturnBoolWithoutThrowing()
    {
        // In test environment, QuestPDF should be available (native libs present)
        // This must never throw, regardless of whether QuestPDF works
        var act = () => QuestPdfHelper.IsAvailable;
        act.Should().NotThrow("IsAvailable must never propagate TypeInitializationException");
    }

    [Fact]
    public void QuestPdfHelper_IsAvailable_ShouldBeCached()
    {
        // Calling IsAvailable twice should return the same result (cached)
        var first = QuestPdfHelper.IsAvailable;
        var second = QuestPdfHelper.IsAvailable;
        first.Should().Be(second);
    }

    [Fact]
    public void QuestPdfHelper_WhenAvailable_UnavailableReasonShouldBeNull()
    {
        if (QuestPdfHelper.IsAvailable)
            QuestPdfHelper.UnavailableReason.Should().BeNull();
    }

    [Fact]
    public void QuestPdfHelper_WhenUnavailable_UnavailableReasonShouldBeSet()
    {
        if (!QuestPdfHelper.IsAvailable)
            QuestPdfHelper.UnavailableReason.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void questpdf_skia_NativeLibrary_ShouldBeLoadable()
    {
        // Verify the critical native library can be found by the runtime
        var loaded = NativeLibrary.TryLoad("questpdf_skia", typeof(QuestPDF.Settings).Assembly, null, out var handle);
        if (loaded)
            NativeLibrary.Free(handle);

        // If QuestPDF is available, the native lib must be loadable
        if (QuestPdfHelper.IsAvailable)
            loaded.Should().BeTrue("questpdf_skia native library should be loadable when QuestPDF is available");
    }

    [Fact]
    public void QuestPdfHelper_NativeRuntimesDirectory_ShouldExist()
    {
        // The test build output should contain runtimes/win-x64/native/
        var testDir = Path.GetDirectoryName(typeof(PdfEngineTests).Assembly.Location)!;
        var rid = RuntimeInformation.ProcessArchitecture switch { Architecture.X64 => "win-x64", Architecture.Arm64 => "win-arm64", _ => "win-x86" };
        var nativeDir = Path.Combine(testDir, "runtimes", rid, "native");

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            Directory.Exists(nativeDir).Should().BeTrue(
                $"native runtime directory should exist at {nativeDir}");
            Directory.GetFiles(nativeDir, "questpdf_skia*").Should().NotBeEmpty(
                "questpdf_skia native library should be deployed");
        }
    }

    #endregion

    #region PokemonReportEntry Model Tests

    [Fact]
    public void PokemonReportEntry_CanBeCreatedWithMinimalData()
    {
        var entry = new PokemonReportEntry
        {
            Species = 25,
            SpeciesName = "Pikachu",
            Level = 50,
            IsShiny = true,
            PID = 0x12345678,
            EncryptionConstant = 0xABCDEF00,
            Gender = "♂",
            Nature = "Timid",
            Ability = "Static",
            OT = "Ash",
            TID = 12345,
            SID = 54321,
            IsLegal = true,
        };

        entry.Species.Should().Be(25);
        entry.SpeciesName.Should().Be("Pikachu");
        entry.IsShiny.Should().BeTrue();
        entry.Level.Should().Be(50);
    }

    [Fact]
    public void PokemonReportEntry_StatsTableData_ShouldBeComplete()
    {
        var entry = new PokemonReportEntry
        {
            IV_HP = 31, IV_ATK = 0, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31, IV_SPE = 31,
            EV_HP = 252, EV_ATK = 0, EV_DEF = 0, EV_SPA = 252, EV_SPD = 4, EV_SPE = 0,
            BaseStats = new StatSet { HP = 35, ATK = 55, DEF = 40, SPA = 50, SPD = 50, SPE = 90 },
            ActualStats = new StatSet { HP = 142, ATK = 76, DEF = 96, SPA = 134, SPD = 117, SPE = 126 },
        };

        entry.IV_HP.Should().Be(31);
        entry.EV_HP.Should().Be(252);
        entry.BaseStats.Should().NotBeNull();
        entry.ActualStats.Should().NotBeNull();
        entry.BaseStats!.HP.Should().Be(35);
        entry.ActualStats!.HP.Should().Be(142);
    }

    #endregion

    #region ReportSummary Tests

    [Fact]
    public void ReportSummary_CanTrackOriginGameCounts()
    {
        var summary = new ReportSummary
        {
            TrainerName = "Red",
            TotalCount = 10,
            ShinyCount = 2,
            LegalCount = 9,
            IllegalCount = 1,
            OriginGameCounts = new Dictionary<string, int>
            {
                ["Scarlet"] = 5,
                ["Violet"] = 3,
                ["Sword"] = 2,
            },
        };

        summary.OriginGameCounts.Should().HaveCount(3);
        summary.TotalCount.Should().Be(10);
        summary.ShinyCount.Should().Be(2);
    }

    #endregion

    #region PDF File Generation Integration Tests

    [Fact]
    public void QuestPDF_GenerateMinimalPdf_ShouldCreateFile()
    {
        // Integration test: generate a minimal QuestPDF document to verify library works
        QuestPDF.Settings.License = LicenseType.Community;

        var tempPath = Path.Combine(Path.GetTempPath(), $"pkhex_test_quest_{Guid.NewGuid():N}.pdf");
        try
        {
            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(40);
                    page.Content().Text("QuestPDF Test - PKHeX Box Report").FontSize(14);
                });
            });

            document.GeneratePdf(tempPath);

            File.Exists(tempPath).Should().BeTrue("QuestPDF should create the PDF file");
            new FileInfo(tempPath).Length.Should().BeGreaterThan(0, "PDF file should not be empty");
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    [Fact]
    public void QuestPDF_GenerateDocumentWithTable_ShouldNotThrow()
    {
        // Verify stats table rendering logic won't throw
        QuestPDF.Settings.License = LicenseType.Community;

        var tempPath = Path.Combine(Path.GetTempPath(), $"pkhex_test_table_{Guid.NewGuid():N}.pdf");
        try
        {
            var act = () =>
            {
                var document = Document.Create(container =>
                {
                    container.Page(page =>
                    {
                        page.Size(PageSizes.A4);
                        page.Margin(40);
                        page.DefaultTextStyle(x => x.FontFamily(QuestPdfHelper.GetFontFamilies(9)));
                        page.Content().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(55);
                                for (int i = 0; i < 6; i++)
                                    columns.RelativeColumn();
                            });

                            table.Cell().Row(1).Column(1).Text("种族值:").FontSize(7);
                            table.Cell().Row(1).Column(2).AlignCenter().Text("35").FontSize(7);
                            table.Cell().Row(1).Column(3).AlignCenter().Text("55").FontSize(7);
                            table.Cell().Row(1).Column(4).AlignCenter().Text("40").FontSize(7);
                            table.Cell().Row(1).Column(5).AlignCenter().Text("50").FontSize(7);
                            table.Cell().Row(1).Column(6).AlignCenter().Text("50").FontSize(7);
                            table.Cell().Row(1).Column(7).AlignCenter().Text("90").FontSize(7);
                        });
                    });
                });
                document.GeneratePdf(tempPath);
            };

            act.Should().NotThrow("stats table generation should succeed");
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    [Fact]
    public void QuestPDF_GenerateMultiPageDocument_ShouldSucceed()
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var tempPath = Path.Combine(Path.GetTempPath(), $"pkhex_test_multi_{Guid.NewGuid():N}.pdf");
        try
        {
            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(40);
                    page.Content().Column(col =>
                    {
                        // Generate enough entries to force multiple pages
                        for (int i = 0; i < 100; i++)
                        {
                            col.Item().Text($"Pokemon #{i:D3} - Pikachu (Lv.{i + 1})").FontSize(12);
                            col.Item().Text($"PID: {i:X8} | Nature: Timid | Ability: Static").FontSize(8);
                            col.Item().Text($"IVs: 31/31/31/31/31/31 | EVs: 252/0/0/252/4/0").FontSize(8);
                            col.Item().LineHorizontal(0.5f);
                        }
                    });
                    page.Footer().AlignCenter().Text(t =>
                    {
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            });

            document.GeneratePdf(tempPath);

            File.Exists(tempPath).Should().BeTrue();
            new FileInfo(tempPath).Length.Should().BeGreaterThan(1000, "multi-page PDF should have substantial size");
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    #endregion

    #region Fallback Behavior Tests

    [Fact]
    public void QuestPdfHelper_IsAvailable_InTestEnv_ShouldBeTrue()
    {
        // In the test project, QuestPDF native libs should be resolvable
        QuestPdfHelper.IsAvailable.Should().BeTrue(
            "QuestPDF should work in the test environment where native libs are deployed");
    }

    [Fact]
    public void QuestPDF_AfterHelperProbe_CanGeneratePdf()
    {
        // After QuestPdfHelper.IsAvailable returns true, generation should work
        if (!QuestPdfHelper.IsAvailable)
            return; // skip if not available

        var tempPath = Path.Combine(Path.GetTempPath(), $"pkhex_test_helper_{Guid.NewGuid():N}.pdf");
        try
        {
            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(40);
                    page.Content().Text("Post-helper probe test").FontSize(14);
                });
            });

            document.GeneratePdf(tempPath);
            File.Exists(tempPath).Should().BeTrue();
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    [Fact]
    public void QuestPDF_FullReportSimulation_ShouldGenerateValidPdf()
    {
        // End-to-end test: simulate the actual report generation with CJK text
        if (!QuestPdfHelper.IsAvailable)
        {
            QuestPdfHelper.UnavailableReason.Should().BeNull(
                "QuestPDF should be available in the test environment");
            return;
        }

        var tempPath = Path.Combine(Path.GetTempPath(), $"pkhex_report_sim_{Guid.NewGuid():N}.pdf");
        try
        {
            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.MarginHorizontal(40);
                    page.MarginVertical(30);
                    page.DefaultTextStyle(x => x.FontSize(10).FontFamily(QuestPdfHelper.GetFontFamilies(9)));

                    page.Header().Text("宝可梦盒子报告 (Pokémon Box Report)")
                        .FontSize(18).Bold();

                    page.Content().Column(col =>
                    {
                        col.Spacing(8);

                        // Simulate a Pokemon entry with Chinese text
                        col.Item().Text("皮卡丘 (Pikachu) ♂ Lv.50").FontSize(12).Bold();
                        col.Item().Text("特性: 静电(1) | 性格: 胆小").FontSize(9);
                        col.Item().Text("携带物: 吃剩的东西 | 精灵球: 精灵球").FontSize(9);
                        col.Item().Text("个体值: 31/31/31/31/31/31").FontSize(9);
                        col.Item().Text("努力值: 252/0/0/252/4/0").FontSize(9);
                        col.Item().Text("招式: 十万伏特 / 冲浪 / 觉醒力量 / 替身").FontSize(9);
                        col.Item().LineHorizontal(0.5f);

                        // Second entry
                        col.Item().Text("喷火龙 (Charizard) ♂ Lv.100 ★").FontSize(12).Bold();
                        col.Item().Text("特性: 太阳之力(H) | 性格: 内敛").FontSize(9);
                        col.Item().Text("携带物: 超级石Y | 精灵球: 豪华球").FontSize(9);
                        col.Item().LineHorizontal(0.5f);
                    });

                    page.Footer().AlignCenter().Text(t =>
                    {
                        t.Span("第 ").FontSize(8);
                        t.CurrentPageNumber().FontSize(8);
                        t.Span(" / ").FontSize(8);
                        t.TotalPages().FontSize(8);
                        t.Span(" 页").FontSize(8);
                    });
                });
            });

            document.GeneratePdf(tempPath);

            File.Exists(tempPath).Should().BeTrue("PDF file should be created");
            new FileInfo(tempPath).Length.Should().BeGreaterThan(500,
                "PDF with CJK content should have substantial size");
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    [Fact]
    public void NativeLibraryPreload_AllPluginNativeLibs_ShouldBeLoadable()
    {
        // Verify that ALL native libraries QuestPDF needs can be loaded
        var testDir = Path.GetDirectoryName(typeof(PdfEngineTests).Assembly.Location)!;
        var rid = RuntimeInformation.ProcessArchitecture switch { Architecture.X64 => "win-x64", Architecture.Arm64 => "win-arm64", _ => "win-x86" };
        var nativeDir = Path.Combine(testDir, "runtimes", rid, "native");

        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || !Directory.Exists(nativeDir))
            return;

        var criticalLibs = new[] { "questpdf_skia.dll", "questpdf_qpdf.dll" };
        foreach (var lib in criticalLibs)
        {
            var libPath = Path.Combine(nativeDir, lib);
            File.Exists(libPath).Should().BeTrue($"{lib} should exist in native runtime dir");

            var loaded = NativeLibrary.TryLoad(libPath, out var handle);
            loaded.Should().BeTrue($"{lib} should be loadable from absolute path");
            if (loaded)
                NativeLibrary.Free(handle);
        }
    }

    #endregion

    #region QuestPDF Pokemon Report Integration Tests

    /// <summary>
    /// Creates a realistic PokemonReportEntry for testing.
    /// </summary>
    private static PokemonReportEntry CreateTestEntry(
        string species, int speciesId, int level, string ability,
        string nature, string gender, string heldItem, int heldItemId,
        string[] moves, string ivs, string evs, bool isShiny = false)
    {
        return new PokemonReportEntry
        {
            Species = (ushort)speciesId,
            SpeciesName = species,
            Level = (byte)level,
            Ability = ability,
            Nature = nature,
            StatNature = nature,
            Gender = gender,
            HeldItem = heldItem,
            HeldItemId = heldItemId,
            IsShiny = isShiny,
            IVs = ivs,
            EVs = evs,
            Moves = [
                new MoveInfo { Name = moves.Length > 0 ? moves[0] : "-" },
                new MoveInfo { Name = moves.Length > 1 ? moves[1] : "-" },
                new MoveInfo { Name = moves.Length > 2 ? moves[2] : "-" },
                new MoveInfo { Name = moves.Length > 3 ? moves[3] : "-" },
            ],
            OT = "Ash",
            TID = 12345,
            Ball = "精灵球",
            BallId = 4,
            IsLegal = true,
            LegalityReportSimple = "✅ 合法 (Legal)",
            PID = 0xDEADBEEF,
            EncryptionConstant = 0xCAFEBABE,
            AbilityNumber = 1,
        };
    }

    [Fact]
    public void QuestPDF_GeneratePokemonReport_WithMultipleEntries()
    {
        QuestPdfHelper.IsAvailable.Should().BeTrue("QuestPDF must be available for this test");

        var entries = new List<PokemonReportEntry>
        {
            CreateTestEntry("皮卡丘", 25, 50, "静电(1)", "胆小", "♂", "吃剩的东西", 234,
                ["十万伏特", "冲浪", "草结", "替身"], "31/31/31/31/31/31", "0/0/0/252/4/252"),
            CreateTestEntry("喷火龙", 6, 100, "太阳之力(H)", "内敛", "♂", "生命宝珠", 270,
                ["喷射火焰", "龙之波动", "气合弹", "觉醒力量"], "31/0/31/31/31/31", "0/0/0/252/4/252", isShiny: true),
            CreateTestEntry("妙蛙花", 3, 80, "叶绿素(H)", "冷静", "♀", "黑色淤泥", 281,
                ["飞叶风暴", "污泥炸弹", "催眠粉", "光合作用"], "31/31/31/31/31/0", "252/0/4/252/0/0"),
        };

        var tempPath = Path.Combine(Path.GetTempPath(), $"pkhex_pokemon_report_{Guid.NewGuid():N}.pdf");
        try
        {
            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.MarginHorizontal(40);
                    page.MarginVertical(30);
                    page.DefaultTextStyle(x => x.FontSize(10).FontFamily(QuestPdfHelper.GetFontFamilies(9)));

                    page.Header().Text("宝可梦盒子报告 (Pokémon Box Report)")
                        .FontSize(18).Bold();

                    page.Content().Column(col =>
                    {
                        col.Spacing(8);
                        foreach (var entry in entries)
                        {
                            col.Item().Column(inner =>
                            {
                                var nameDisplay = entry.IsShiny ? $"{entry.SpeciesName} ★" : entry.SpeciesName;
                                inner.Item().Text($"{nameDisplay} {entry.Gender} Lv.{entry.Level}")
                                    .FontSize(12).Bold();
                                inner.Item().Text($"特性: {entry.Ability} | 性格: {entry.Nature}")
                                    .FontSize(9);
                                inner.Item().Text($"携带物: {entry.HeldItem} | 精灵球: {entry.Ball}")
                                    .FontSize(9);
                                inner.Item().Text($"个体值: {entry.IVs}").FontSize(9);
                                inner.Item().Text($"努力值: {entry.EVs}").FontSize(9);
                                var moveText = entry.Moves is { Length: > 0 } moves
                                    ? string.Join(" / ", moves.Select(m => m.Name))
                                    : "-";
                                inner.Item().Text($"招式: {moveText}")
                                    .FontSize(9);
                                inner.Item().Text($"合法性: {entry.LegalityReportSimple}").FontSize(8);
                            });
                            col.Item().LineHorizontal(0.5f);
                        }
                    });

                    page.Footer().AlignCenter().Text(t =>
                    {
                        t.Span("第 ").FontSize(8);
                        t.CurrentPageNumber().FontSize(8);
                        t.Span(" / ").FontSize(8);
                        t.TotalPages().FontSize(8);
                        t.Span(" 页").FontSize(8);
                    });
                });
            });

            document.GeneratePdf(tempPath);

            File.Exists(tempPath).Should().BeTrue("Pokemon report PDF should be created");
            var fileSize = new FileInfo(tempPath).Length;
            fileSize.Should().BeGreaterThan(1000, "Pokemon report PDF should have substantial content");
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    [Fact]
    public void QuestPDF_GeneratePokemonReport_WithStatsTable()
    {
        QuestPdfHelper.IsAvailable.Should().BeTrue("QuestPDF must be available");

        var entry = CreateTestEntry("路卡利欧", 448, 75, "精神力(2)", "固执", "♂", "讲究头带", 297,
            ["近身战", "子弹拳", "冰冻拳", "神速"], "31/31/31/5/31/31", "0/252/4/0/0/252");
        entry.BaseStats = new StatSet { HP = 70, ATK = 110, DEF = 70, SPA = 115, SPD = 70, SPE = 90 };
        entry.BST = 525;

        var tempPath = Path.Combine(Path.GetTempPath(), $"pkhex_stats_{Guid.NewGuid():N}.pdf");
        try
        {
            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(40);
                    page.DefaultTextStyle(x => x.FontSize(10).FontFamily(QuestPdfHelper.GetFontFamilies(9)));

                    page.Content().Column(col =>
                    {
                        col.Item().Text($"{entry.SpeciesName} {entry.Gender} Lv.{entry.Level}")
                            .FontSize(14).Bold();

                        // Stats table
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(60);
                                c.RelativeColumn();
                                c.RelativeColumn();
                                c.RelativeColumn();
                            });

                            table.Header(header =>
                            {
                                header.Cell().Text("能力").Bold();
                                header.Cell().Text("种族值").Bold();
                                header.Cell().Text("个体值").Bold();
                                header.Cell().Text("努力值").Bold();
                            });

                            var bs = entry.BaseStats!;
                            var ivParts = entry.IVs.Split('/');
                            var evParts = entry.EVs.Split('/');
                            string[] statNames = ["HP", "ATK", "DEF", "SPA", "SPD", "SPE"];
                            int[] baseVals = [bs.HP, bs.ATK, bs.DEF, bs.SPA, bs.SPD, bs.SPE];

                            for (int i = 0; i < 6; i++)
                            {
                                table.Cell().Text(statNames[i]);
                                table.Cell().Text(baseVals[i].ToString());
                                table.Cell().Text(ivParts[i]);
                                table.Cell().Text(evParts[i]);
                            }
                        });

                        col.Item().Text($"种族值合计: {entry.BST}").FontSize(9);
                        col.Item().Text($"特性: {entry.Ability} | 性格: {entry.Nature}").FontSize(9);
                    });
                });
            });

            document.GeneratePdf(tempPath);
            File.Exists(tempPath).Should().BeTrue();
            new FileInfo(tempPath).Length.Should().BeGreaterThan(1000);
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    #endregion
}
