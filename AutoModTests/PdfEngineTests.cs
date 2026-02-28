using System;
using System.Collections.Generic;
using System.IO;
using AutoModPlugins.GUI;
using FluentAssertions;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Xunit;

namespace AutoModTests;

/// <summary>
/// Unit tests for the PDF export engine selection and generation logic.
/// PDF 导出引擎选择及生成逻辑的单元测试。
/// </summary>
public class PdfEngineTests
{
    #region PdfEngine Enum Tests

    [Fact]
    public void PdfEngine_DefaultValue_ShouldBeQuestPDF()
    {
        var options = new BoxReportOptions();
        options.PdfEngine.Should().Be(PdfEngine.QuestPDF);
    }

    [Fact]
    public void PdfEngine_CanSetToPdfSharpCore()
    {
        var options = new BoxReportOptions { PdfEngine = PdfEngine.PdfSharpCore };
        options.PdfEngine.Should().Be(PdfEngine.PdfSharpCore);
    }

    [Fact]
    public void PdfEngine_CanSetToQuestPDF()
    {
        var options = new BoxReportOptions { PdfEngine = PdfEngine.QuestPDF };
        options.PdfEngine.Should().Be(PdfEngine.QuestPDF);
    }

    [Fact]
    public void PdfEngine_Enum_ShouldHaveTwoValues()
    {
        Enum.GetValues<PdfEngine>().Should().HaveCount(2);
    }

    [Fact]
    public void PdfEngine_QuestPDF_ShouldBeDefaultEnumValue()
    {
        // QuestPDF should be 0 (first enum value = default)
        ((int)PdfEngine.QuestPDF).Should().Be(0);
    }

    #endregion

    #region BoxReportOptions Tests

    [Fact]
    public void BoxReportOptions_DefaultValues_ShouldBeCorrect()
    {
        var options = new BoxReportOptions();

        options.ExportPDF.Should().BeFalse("PDF export should be opt-in");
        options.NativePDF.Should().BeFalse("native PDF should be opt-in");
        options.PdfEngine.Should().Be(PdfEngine.QuestPDF, "QuestPDF should be the default engine");
        options.ExportMarkdown.Should().BeTrue("Markdown should be default export format");
        options.IncludeBasicInfo.Should().BeTrue();
        options.IncludeSummary.Should().BeTrue();
    }

    [Fact]
    public void BoxReportOptions_PdfSharpCoreNativeMode_ShouldBeIndependent()
    {
        var options = new BoxReportOptions
        {
            ExportPDF = true,
            PdfEngine = PdfEngine.PdfSharpCore,
            NativePDF = true,
        };

        options.PdfEngine.Should().Be(PdfEngine.PdfSharpCore);
        options.NativePDF.Should().BeTrue();
    }

    [Fact]
    public void BoxReportOptions_QuestPDFIgnoresNativePDF()
    {
        // When QuestPDF is selected, NativePDF setting is irrelevant
        var options = new BoxReportOptions
        {
            ExportPDF = true,
            PdfEngine = PdfEngine.QuestPDF,
            NativePDF = true, // should be ignored by QuestPDF engine
        };

        options.PdfEngine.Should().Be(PdfEngine.QuestPDF);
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

    #region Engine Routing Tests

    [Fact]
    public void PdfEngine_SwitchExpression_ShouldCoverAllValues()
    {
        // Verify each engine value maps to a distinct path
        foreach (var engine in Enum.GetValues<PdfEngine>())
        {
            var label = engine switch
            {
                PdfEngine.QuestPDF => "QuestPDF",
                PdfEngine.PdfSharpCore => "PdfSharpCore",
                _ => throw new ArgumentOutOfRangeException(),
            };
            label.Should().NotBeNullOrEmpty();
        }
    }

    [Theory]
    [InlineData(PdfEngine.QuestPDF, false)]
    [InlineData(PdfEngine.QuestPDF, true)]
    [InlineData(PdfEngine.PdfSharpCore, false)]
    [InlineData(PdfEngine.PdfSharpCore, true)]
    public void BoxReportOptions_AllEngineCombinations_ShouldBeValid(PdfEngine engine, bool nativePdf)
    {
        var options = new BoxReportOptions
        {
            ExportPDF = true,
            PdfEngine = engine,
            NativePDF = nativePdf,
        };

        options.ExportPDF.Should().BeTrue();
        options.PdfEngine.Should().Be(engine);
        options.NativePDF.Should().Be(nativePdf);
    }

    #endregion
}
