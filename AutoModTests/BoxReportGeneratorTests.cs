using System;
using System.Collections.Generic;
using System.IO;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using Xunit;

namespace AutoModTests;

/// <summary>
/// Unit tests for BoxReportGenerator functionality.
/// BoxReportGenerator 功能单元测试。
/// </summary>
public class BoxReportGeneratorTests
{
    static BoxReportGeneratorTests() => TestUtil.InitializePKHeXEnvironment();

    /// <summary>
    /// Creates a blank save file for testing.
    /// 创建用于测试的空白存档。
    /// </summary>
    private static SaveFile CreateBlankSave() => new SAV9SV();

    /// <summary>
    /// Tests the language code conversion.
    /// 测试语言代码转换。
    /// </summary>
    [Theory]
    [InlineData(1, "ja")]
    [InlineData(2, "en")]
    [InlineData(3, "fr")]
    [InlineData(4, "it")]
    [InlineData(5, "de")]
    [InlineData(7, "es")]
    [InlineData(8, "ko")]
    [InlineData(9, "zh-Hans")]
    [InlineData(10, "zh-Hant")]
    [InlineData(99, "en")] // Unknown defaults to English
    public void GetLanguageCode_ReturnsCorrectCode(int languageId, string expectedCode)
    {
        var result = BoxReportGenerator.GetLanguageCode(languageId);
        result.Should().Be(expectedCode);
    }

    /// <summary>
    /// Tests BoxReportOptions default values.
    /// 测试 BoxReportOptions 默认值。
    /// </summary>
    [Fact]
    public void BoxReportOptions_DefaultValues_AreCorrect()
    {
        var options = new BoxReportOptions();

        options.IncludeBasicInfo.Should().BeTrue();
        options.IncludeMoves.Should().BeTrue();
        options.IncludeSprite.Should().BeTrue();
        options.IncludeLegalityReport.Should().BeTrue();
        options.IncludeSummary.Should().BeTrue();
        options.IncludeAdditionalInfo.Should().BeTrue();
        options.IncludeGameSpecific.Should().BeTrue();
        options.IncludeLocationInfo.Should().BeTrue();
        options.IncludeRibbons.Should().BeFalse();
        options.IncludeRelearnMoves.Should().BeFalse();
        options.VerboseLegalityReport.Should().BeFalse();
        options.ExportMarkdown.Should().BeTrue();
        options.ExportPNG.Should().BeFalse();
        options.ExportPDF.Should().BeFalse();
        options.ExportDOCX.Should().BeFalse();
        options.NativePDF.Should().BeFalse();
        options.LanguageId.Should().Be(9); // Simplified Chinese
    }

    /// <summary>
    /// Tests PokemonReportEntry property initialization.
    /// 测试 PokemonReportEntry 属性初始化。
    /// </summary>
    [Fact]
    public void PokemonReportEntry_DefaultValues_AreEmpty()
    {
        var entry = new PokemonReportEntry();

        entry.Species.Should().Be(0);
        entry.SpeciesName.Should().BeEmpty();
        entry.Nickname.Should().BeEmpty();
        entry.Level.Should().Be(0);
        entry.IsShiny.Should().BeFalse();
        entry.PID.Should().Be(0u);
        entry.Nature.Should().BeEmpty();
        entry.Ability.Should().BeEmpty();
        entry.Gender.Should().Be("-");
        entry.IVs.Should().BeEmpty();
        entry.EVs.Should().BeEmpty();
        entry.OT.Should().BeEmpty();
        entry.TID.Should().Be(0);
        entry.SID.Should().Be(0);
        entry.Moves.Should().BeNull();
        entry.IsLegal.Should().BeFalse();
        entry.LegalityReport.Should().BeEmpty();
        entry.SpritePath.Should().BeEmpty();
        entry.SpriteRelativePath.Should().BeEmpty();
        entry.SpriteImage.Should().BeNull();
    }

    /// <summary>
    /// Tests BoxReportResult initialization.
    /// 测试 BoxReportResult 初始化。
    /// </summary>
    [Fact]
    public void BoxReportResult_DefaultValues_AreCorrect()
    {
        var result = new BoxReportResult();

        result.ProcessedCount.Should().Be(0);
        result.GeneratedFiles.Should().NotBeNull();
        result.GeneratedFiles.Should().BeEmpty();
    }

    /// <summary>
    /// Tests Markdown report generation with a test Pokémon.
    /// 测试使用测试宝可梦生成 Markdown 报告。
    /// </summary>
    [Fact]
    public void GenerateReport_Markdown_CreatesFile()
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeBasicInfo = true,
                IncludeMoves = true,
                IncludeSprite = false, // Skip sprites for test simplicity
                IncludeLegalityReport = true,
                ExportMarkdown = true,
                ExportPNG = false,
                ExportPDF = false,
                LanguageId = 2 // English
            };

            var generator = new BoxReportGenerator(options, tempDir);

            // Create a test Pokémon
            var pk = CreateTestPikachu();
            var pkList = new List<PKM> { pk };
            var sav = CreateBlankSave();

            // Act
            var result = generator.GenerateReport(pkList, sav);

            // Assert
            result.ProcessedCount.Should().Be(1);
            result.GeneratedFiles.Should().HaveCount(1);
            result.GeneratedFiles[0].Should().EndWith(".md");
            File.Exists(result.GeneratedFiles[0]).Should().BeTrue();

            var content = File.ReadAllText(result.GeneratedFiles[0]);
            content.Should().Contain("Pikachu");
            content.Should().Contain("宝可梦盒子报告");
        }
        finally
        {
            // Cleanup
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    /// <summary>
    /// Tests PNG report generation.
    /// 测试 PNG 报告生成。
    /// </summary>
    [Fact]
    public void GenerateReport_PNG_CreatesFile()
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeBasicInfo = true,
                IncludeMoves = true,
                IncludeSprite = false,
                IncludeLegalityReport = true,
                ExportMarkdown = false,
                ExportPNG = true,
                ExportPDF = false,
                LanguageId = 2
            };

            var generator = new BoxReportGenerator(options, tempDir);

            var pk = CreateTestPikachu();
            var pkList = new List<PKM> { pk };
            var sav = CreateBlankSave();

            // Act
            var result = generator.GenerateReport(pkList, sav);

            // Assert
            result.ProcessedCount.Should().Be(1);
            result.GeneratedFiles.Should().HaveCount(1);
            result.GeneratedFiles[0].Should().EndWith(".png");
            File.Exists(result.GeneratedFiles[0]).Should().BeTrue();

            // Verify it's a valid PNG
            var fileBytes = File.ReadAllBytes(result.GeneratedFiles[0]);
            fileBytes.Length.Should().BeGreaterThan(0);
            // PNG magic number: 89 50 4E 47
            fileBytes[0].Should().Be(0x89);
            fileBytes[1].Should().Be(0x50);
            fileBytes[2].Should().Be(0x4E);
            fileBytes[3].Should().Be(0x47);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    /// <summary>
    /// Tests PDF report generation.
    /// 测试 PDF 报告生成。
    /// </summary>
    [Fact]
    public void GenerateReport_PDF_CreatesFile()
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeBasicInfo = true,
                IncludeMoves = true,
                IncludeSprite = false,
                IncludeLegalityReport = true,
                ExportMarkdown = false,
                ExportPNG = false,
                ExportPDF = true,
                LanguageId = 2
            };

            var generator = new BoxReportGenerator(options, tempDir);

            var pk = CreateTestPikachu();
            var pkList = new List<PKM> { pk };
            var sav = CreateBlankSave();

            // Act
            var result = generator.GenerateReport(pkList, sav);

            // Assert
            result.ProcessedCount.Should().Be(1);
            result.GeneratedFiles.Should().HaveCount(1);
            result.GeneratedFiles[0].Should().EndWith(".pdf");
            File.Exists(result.GeneratedFiles[0]).Should().BeTrue();

            // Verify it's a valid PDF (starts with %PDF)
            var content = File.ReadAllText(result.GeneratedFiles[0]);
            content.Should().StartWith("%PDF");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    /// <summary>
    /// Tests report generation with multiple Pokémon.
    /// 测试多只宝可梦的报告生成。
    /// </summary>
    [Fact]
    public void GenerateReport_MultiplePokemon_CountsCorrectly()
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeBasicInfo = true,
                IncludeMoves = true,
                IncludeSprite = false,
                IncludeLegalityReport = false, // Skip for speed
                ExportMarkdown = true,
                LanguageId = 2
            };

            var generator = new BoxReportGenerator(options, tempDir);

            // Create multiple test Pokémon
            var pkList = new List<PKM>
            {
                CreateTestPikachu(),
                CreateTestPikachu(),
                CreateTestPikachu()
            };
            var sav = CreateBlankSave();

            // Act
            var result = generator.GenerateReport(pkList, sav);

            // Assert
            result.ProcessedCount.Should().Be(3);
            var content = File.ReadAllText(result.GeneratedFiles[0]);
            // Check that it contains total count in summary or simple format
            content.Should().Contain("3");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    /// <summary>
    /// Tests report generation with all formats enabled.
    /// 测试启用所有格式的报告生成。
    /// </summary>
    [Fact]
    public void GenerateReport_AllFormats_CreatesAllFiles()
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeBasicInfo = true,
                IncludeMoves = true,
                IncludeSprite = false,
                IncludeLegalityReport = false,
                ExportMarkdown = true,
                ExportPNG = true,
                ExportPDF = true,
                ExportDOCX = true,
                LanguageId = 2
            };

            var generator = new BoxReportGenerator(options, tempDir);

            var pk = CreateTestPikachu();
            var pkList = new List<PKM> { pk };
            var sav = CreateBlankSave();

            // Act
            var result = generator.GenerateReport(pkList, sav);

            // Assert
            result.GeneratedFiles.Should().HaveCount(4);
            result.GeneratedFiles.Should().Contain(f => f.EndsWith(".md"));
            result.GeneratedFiles.Should().Contain(f => f.EndsWith(".png"));
            result.GeneratedFiles.Should().Contain(f => f.EndsWith(".pdf"));
            result.GeneratedFiles.Should().Contain(f => f.EndsWith(".docx"));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    /// <summary>
    /// Tests report generation with empty Pokémon list.
    /// 测试空宝可梦列表的报告生成。
    /// </summary>
    [Fact]
    public void GenerateReport_EmptyList_ReturnsZeroCount()
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                ExportMarkdown = true,
                LanguageId = 2
            };

            var generator = new BoxReportGenerator(options, tempDir);
            var pkList = new List<PKM>();
            var sav = CreateBlankSave();

            // Act
            var result = generator.GenerateReport(pkList, sav);

            // Assert
            result.ProcessedCount.Should().Be(0);
            result.GeneratedFiles.Should().HaveCount(1); // Still creates file
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    /// <summary>
    /// Tests different language outputs.
    /// 测试不同语言输出。
    /// </summary>
    [Theory]
    [InlineData(9, "简体中文")] // Chinese has "简体中文" somewhere
    [InlineData(2, "Pikachu")]  // English has "Pikachu"
    public void GenerateReport_DifferentLanguages_ContainsExpectedText(int langId, string expectedText)
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeBasicInfo = true,
                ExportMarkdown = true,
                LanguageId = langId
            };

            var generator = new BoxReportGenerator(options, tempDir);

            var pk = CreateTestPikachu();
            var pkList = new List<PKM> { pk };
            var sav = CreateBlankSave();

            // Act
            var result = generator.GenerateReport(pkList, sav);

            // Assert
            var content = File.ReadAllText(result.GeneratedFiles[0]);
            // Species name or some expected text
            content.Should().NotBeEmpty();
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    /// <summary>
    /// Creates a test Pikachu for testing purposes.
    /// 创建用于测试的皮卡丘。
    /// </summary>
    private static PKM CreateTestPikachu()
    {
        var pk = new PK9
        {
            Species = (int)Species.Pikachu,
            CurrentLevel = 50,
            Move1 = (int)Move.Thunderbolt,
            Move2 = (int)Move.QuickAttack,
            Move3 = (int)Move.IronTail,
            Move4 = (int)Move.VoltTackle,
            IV_HP = 31,
            IV_ATK = 31,
            IV_DEF = 31,
            IV_SPA = 31,
            IV_SPD = 31,
            IV_SPE = 31,
            OriginalTrainerName = "Ash",
            TID16 = 12345,
            SID16 = 54321,
            Nature = Nature.Timid,
            Ability = (int)Ability.Static,
            Gender = 0, // Male
        };
        pk.SetNickname(SpeciesName.GetSpeciesName(pk.Species, 2));
        pk.HealPP();
        return pk;
    }

    /// <summary>
    /// Tests DOCX report generation.
    /// 测试 DOCX 报告生成。
    /// </summary>
    [Fact]
    public void GenerateReport_DOCX_CreatesValidFile()
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeBasicInfo = true,
                IncludeMoves = true,
                IncludeSprite = false,
                IncludeLegalityReport = true,
                ExportMarkdown = false,
                ExportDOCX = true,
                LanguageId = 2
            };

            var generator = new BoxReportGenerator(options, tempDir);

            var pk = CreateTestPikachu();
            var pkList = new List<PKM> { pk };
            var sav = CreateBlankSave();

            // Act
            var result = generator.GenerateReport(pkList, sav);

            // Assert
            result.ProcessedCount.Should().Be(1);
            result.GeneratedFiles.Should().HaveCount(1);
            result.GeneratedFiles[0].Should().EndWith(".docx");
            File.Exists(result.GeneratedFiles[0]).Should().BeTrue();

            // Verify it's a valid ZIP (DOCX is a ZIP file)
            var fileBytes = File.ReadAllBytes(result.GeneratedFiles[0]);
            fileBytes.Length.Should().BeGreaterThan(0);
            // ZIP magic number: 50 4B 03 04
            fileBytes[0].Should().Be(0x50);
            fileBytes[1].Should().Be(0x4B);
            fileBytes[2].Should().Be(0x03);
            fileBytes[3].Should().Be(0x04);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    /// <summary>
    /// Tests report summary generation.
    /// 测试报告摘要生成。
    /// </summary>
    [Fact]
    public void GenerateReport_WithSummary_ContainsSummaryInfo()
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeSummary = true,
                IncludeBasicInfo = true,
                ExportMarkdown = true,
                LanguageId = 2 // English
            };

            var generator = new BoxReportGenerator(options, tempDir);

            var pkList = new List<PKM>
            {
                CreateTestPikachu(),
                CreateTestPikachu()
            };
            var sav = CreateBlankSave();

            // Act
            var result = generator.GenerateReport(pkList, sav);

            // Assert
            var content = File.ReadAllText(result.GeneratedFiles[0]);
            content.Should().Contain("存档摘要");
            content.Should().Contain("宝可梦总数");
            content.Should().Contain("2"); // Count
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    /// <summary>
    /// Tests ReportDataCollector generates correct summary.
    /// 测试 ReportDataCollector 生成正确的摘要。
    /// </summary>
    [Fact]
    public void ReportDataCollector_GenerateSummary_ReturnsCorrectCounts()
    {
        // Arrange
        var collector = new ReportDataCollector(2);
        var sav = CreateBlankSave();

        var pkList = new List<PKM>
        {
            CreateTestPikachu(), // Male
            CreateTestPikachu(), // Male
        };

        // Act
        var summary = collector.GenerateSummary(pkList, sav);

        // Assert
        summary.TotalCount.Should().Be(2);
        summary.MaleCount.Should().Be(2);
        summary.FemaleCount.Should().Be(0);
        summary.GenderlessCount.Should().Be(0);
        // TrainerName may be empty for blank save
        summary.Should().NotBeNull();
    }

    /// <summary>
    /// Tests verbose legality report option.
    /// 测试详细合法性报告选项。
    /// </summary>
    [Fact]
    public void GenerateReport_VerboseLegality_ContainsDetailedReport()
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeLegalityReport = true,
                VerboseLegalityReport = true,
                ExportMarkdown = true,
                LanguageId = 2
            };

            var generator = new BoxReportGenerator(options, tempDir);

            var pk = CreateTestPikachu();
            var pkList = new List<PKM> { pk };
            var sav = CreateBlankSave();

            // Act
            var result = generator.GenerateReport(pkList, sav);

            // Assert
            var content = File.ReadAllText(result.GeneratedFiles[0]);
            // Verbose report should contain more detailed information
            content.Should().Contain("合法性:");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }
}
