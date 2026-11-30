using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using AutoModPlugins.GUI;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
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

    [Fact]
    public void Collector_PA9_SeparatesNativeAndStoredAttributes()
    {
        var pk = new PA9
        {
            Species = 25, Version = GameVersion.ZA, Ability = 9, AbilityNumber = 1,
            IV_HP = 0, HT_HP = true, IsAlpha = true, Scale = 255,
            HeightScalar = 22, WeightScalar = 33, ObedienceLevel = 50,
            Tracker = 12345678901234567890UL,
        };
        pk.CurrentLevel = 50;
        var indexes = ((IPermitPlus)pk.PersonalInfo).PlusMoveIndexes;
        pk.Move1 = indexes[0];
        pk.Move2 = indexes[1];
        pk.SetMovePlusFlag(0);
        pk.SetMovePlusFlag(339);
        pk.SetMovePlusFlag(340); // outside the original used range, not counted
        var entry = new ReportDataCollector(2).CollectPokemonData(pk, CreateBlankSave());
        entry.FieldCapabilities.Ability.Should().BeFalse();
        entry.FieldCapabilities.ModernEV.Should().BeTrue();
        entry.IsAlpha.Should().BeTrue();
        entry.HasScale.Should().BeTrue();
        entry.Scale.Should().Be(255);
        entry.HeightScalar.Should().Be(22);
        entry.WeightScalar.Should().Be(33);
        entry.HomeTracker.Should().Be(12345678901234567890UL);
        var stats = entry.GenerationStats!;
        stats.StoredAbility.Should().Be("9 / 1");
        stats.ObedienceLevel.Should().Be(50);
        stats.PlusMoveCount.Should().Be(2);
        stats.CurrentPlusMoves.Should().Be(GameInfo.GetStrings("en").movelist[indexes[0]]);
        stats.HyperTraining.Should().Be("HP");
        stats.EffectiveIVs.Should().StartWith("31/");
        stats.HiddenPowerType.Should().BeNull();
        entry.IV_HP.Should().Be(0);
    }

    [Fact]
    public void GenerateReport_PA9_ExportsNativeFieldsAcrossFormats()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var pk = new PA9 { Species = 25, Version = GameVersion.ZA,
                Ability = 9, AbilityNumber = 1, ObedienceLevel = 50, IsAlpha = true,
                IV_HP = 0, HT_HP = true, Scale = 255, Tracker = 12345678901234567890UL };
            pk.CurrentLevel = 50;
            pk.Move1 = (int)Move.Thunderbolt;
            pk.Language = 2;
            pk.OriginalTrainerName = "Cindy";
            pk.SetNickname(SpeciesName.GetSpeciesName(pk.Species, 2));
            pk.SetMovePlusFlag(0);
            var options = new BoxReportOptions
            {
                LanguageId = 2, ExportPDF = true, ExportDOCX = true, ExportExcel = true,
                ExportMarkdown = true, ExportPNG = true, IncludeSprite = false,
                IncludeGameSpecific = true, IncludeBasicInfo = true, IncludeSummary = false,
                AdvancedFields = ReportAdvancedFields.Identity,
            };
            var report = new BoxReportGenerator(options, directory.FullName).GenerateReport([pk], CreateBlankSave());
            report.Failures.Should().BeEmpty();
            report.ProcessedCount.Should().Be(1);
            report.GeneratedFiles.Should().HaveCount(5);
            string md = File.ReadAllText(report.GeneratedFiles.Single(p => p.EndsWith(".md")));
            md.Should().Contain("Stored ability (ID / slot): 9 / 1").And.Contain("Plus move records: 1").And.Contain("Obedience level (stored): 50").And.Contain("12345678901234567890");
            md.Should().NotContain("**Ability**");
            using var docx = ZipFile.OpenRead(report.GeneratedFiles.Single(p => p.EndsWith(".docx")));
            using var document = docx.GetEntry("word/document.xml")!.Open();
            XDocument.Load(document).Root!.Value.Should().Contain("Plus move records: 1").And.Contain("12345678901234567890");
            using var xlsx = ZipFile.OpenRead(report.GeneratedFiles.Single(p => p.EndsWith(".xlsx")));
            using var strings = xlsx.GetEntry("xl/sharedStrings.xml")!.Open();
            XDocument.Load(strings).Root!.Value.Should().Contain("Plus move records").And.Contain("9 / 1").And.Contain("12345678901234567890");
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(report.GeneratedFiles.Single(p => p.EndsWith(".pdf")));
            string pdfText = string.Join(" ", pdf.GetPages().Select(page => UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor.ContentOrderTextExtractor.GetText(page)));
            pdfText.Should().Contain("Plus move records: 1").And.Contain("12345678901234567890");
            using var image = Image.FromFile(report.GeneratedFiles.Single(p => p.EndsWith(".png")));
            image.Height.Should().BeLessThanOrEqualTo(BoxReportGenerator.ImageMaxDimension);
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void GenerationStats_HiddenPowerAndHyperTrainingKeepRawValues()
    {
        var gb = new PK2 { Species = 25, DV16 = 0xABCD };
        var hidden = GenerationSpecificStats.FromPokemon(gb)!;
        hidden.HiddenPowerType.Should().Be("Electric");
        hidden.HiddenPowerDamage.Should().Be(69);
        GenerationSpecificStats.FromPokemon(new PK1())!.HiddenPowerType.Should().BeNull();

        var pk = new PK7 { Species = 25, IV_HP = 0, IV_ATK = 1, IV_DEF = 2, IV_SPA = 3, IV_SPD = 4, IV_SPE = 5 };
        ((IHyperTrain)pk).HT_HP = true;
        ((IHyperTrain)pk).HT_SPA = true;
        var stats = GenerationSpecificStats.FromPokemon(pk)!;
        stats.HyperTraining.Should().Be("HP/SPA");
        stats.EffectiveIVs.Should().Be("31/1/2/31/4/5");
        stats.HiddenPowerDamage.Should().Be(60);
        pk.IV_HP.Should().Be(0);
        pk.IV_SPA.Should().Be(3);
        stats.GetDisplayLines(2).Should().Contain("Hyper Training: HP/SPA");
        stats.GetColumnValues().Should().HaveCount(GenerationSpecificStats.ColumnCount);
        GenerationSpecificStats.FromPokemon(new PA8())!.HiddenPowerType.Should().BeNull();
        GenerationSpecificStats.FromPokemon(new PB7())!.HiddenPowerType.Should().BeNull();
    }

    [Fact]
    public void GenerationFieldCapabilities_UsesNativeStorageMechanics()
    {
        foreach (var pk in new PKM[] { new PK1(), new PK2() })
        {
            var caps = GenerationFieldCapabilities.FromPokemon(pk);
            caps.Nature.Should().BeFalse();
            caps.Ability.Should().BeFalse();
            caps.Characteristic.Should().BeFalse();
            caps.ModernIV.Should().BeFalse();
            caps.ModernEV.Should().BeFalse();
        }
        foreach (var pk in new PKM[] { new PB7(), new PA8() })
        {
            var caps = GenerationFieldCapabilities.FromPokemon(pk);
            caps.Nature.Should().BeTrue();
            caps.Ability.Should().BeFalse();
            caps.ModernIV.Should().BeTrue();
            caps.ModernEV.Should().BeFalse();
        }
        var modern = GenerationFieldCapabilities.FromPokemon(new PK9());
        modern.Should().Be(GenerationFieldCapabilities.Modern);
    }

    [Fact]
    public void GenerateReport_Markdown_LegacyDoesNotDisplayModernFields()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var pk = new PK2 { Species = 25, DV16 = 0xABCD };
            pk.CurrentLevel = 50;
            var options = new BoxReportOptions
            {
                LanguageId = 2, ExportPDF = false, ExportMarkdown = true,
                IncludeBasicInfo = true, IncludeGameSpecific = true, IncludeSprite = false,
                IncludeSummary = false, IncludeLegalityReport = false,
            };
            var result = new BoxReportGenerator(options, directory.FullName).GenerateReport([pk], CreateBlankSave());
            result.FailedCount.Should().Be(0);
            var md = File.ReadAllText(result.GeneratedFiles.Single());
            md.Should().Contain("DV (HP/ATK/DEF/SPC/SPE)").And.Contain("5/10/11/13/12");
            md.Should().NotContain("**Nature**").And.NotContain("**Ability**").And.NotContain("**IVs**").And.NotContain("**EVs**");
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void GenerationStats_CollectsLegacyDvsAwakeningAndEffectiveGanbaru()
    {
        var gb = new PK2 { Species = 25, DV16 = 0xABCD, EV_HP = 65535, EV_ATK = 12345, EV_SPC = 45678 };
        var legacy = GenerationSpecificStats.FromPokemon(gb)!;
        legacy.DVs.Should().Be("5/10/11/13/12");
        legacy.StatExperience.Should().Be("65535/12345/0/45678/0");

        var lgpe = new PB7 { Species = 25 };
        var av = (IAwakened)lgpe;
        av.AV_HP = 200; av.AV_ATK = 1; av.AV_DEF = 2; av.AV_SPA = 3; av.AV_SPD = 4; av.AV_SPE = 5;
        ((ICombatPower)lgpe).Stat_CP = 1234;
        var awakened = GenerationSpecificStats.FromPokemon(lgpe)!;
        awakened.Awakening.Should().Be("200/1/2/3/4/5");
        awakened.CombatPower.Should().Be(1234);

        var pla = new PA8 { Species = 25, IV_HP = 31, IV_ATK = 26, IV_DEF = 20, IV_SPA = 19, IV_SPD = 0, IV_SPE = 31 };
        var gv = (IGanbaru)pla;
        gv.GV_HP = 7; gv.GV_ATK = 3; gv.GV_DEF = 2; gv.GV_SPA = 1; gv.GV_SPD = 0; gv.GV_SPE = 1;
        var effort = GenerationSpecificStats.FromPokemon(pla)!;
        effort.GanbaruRaw.Should().Be("7/3/2/1/0/1");
        effort.EffortLevels.Should().Be("10/5/3/1/0/4");
        GenerationSpecificStats.FromPokemon(new PK9()).Should().BeNull();
    }

    [Fact]
    public void Collector_NormalizeReportText_RemovesOnlyInvalidScalars()
    {
        const string valid = "宝可梦 Pokémon ポケモン 🐱";
        ReportDataCollector.NormalizeReportText(valid).Should().BeSameAs(valid);
        ReportDataCollector.NormalizeReportText("A\uFFFF\uFFFE\0\u0001\uD800B\uFDD0" + valid + "\U0001FFFF")
            .Should().Be("AB" + valid);
        ReportDataCollector.NormalizeReportText("\uFFFF\uFFFF").Should().BeEmpty();
        ReportDataCollector.NormalizeReportText("A\tB\nC").Should().Be("A\tB\nC");
    }

    [Fact]
    public void Collector_PreservesNormalStellarAndZeroSizeFields()
    {
        var collector = new ReportDataCollector(2);
        var pk = (PK9)CreateTestPikachu();
        pk.TeraTypeOriginal = MoveType.Normal;
        pk.TeraTypeOverride = (MoveType)TeraTypeUtil.OverrideNone;
        ((IScaledSize3)pk).Scale = 0;
        ((IHomeTrack)pk).Tracker = 12345678901234567890UL;
        var normal = collector.CollectPokemonData(pk, CreateBlankSave());
        normal.HasTeraType.Should().BeTrue();
        normal.TeraTypeCurrent.Should().Be(0);
        normal.TeraTypeCurrentName.Should().Be("Normal");
        normal.HasScale.Should().BeTrue();
        normal.Scale.Should().Be(0);
        normal.HomeTracker.Should().Be(12345678901234567890UL);
        pk.TeraTypeOverride = (MoveType)TeraTypeUtil.Stellar;
        var stellar = collector.CollectPokemonData(pk, CreateBlankSave());
        stellar.TeraTypeCurrent.Should().Be(TeraTypeUtil.Stellar);
        stellar.TeraTypeCurrentName.Should().Be("Stellar");
        stellar.HasTeraTypeOverride.Should().BeTrue();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Collector_GbPersonalTypeUsesModernElectricIndex(int format)
    {
        PKM pk = format == 1 ? new PK1() : new PK2();
        pk.Species = 25;
        pk.CurrentLevel = 50;
        pk.Move1 = (int)Move.Thunderbolt;
        var entry = new ReportDataCollector(2).CollectPokemonData(pk, CreateBlankSave());
        entry.Type1.Should().Be((byte)MoveType.Electric);
        entry.Type1Name.Should().Be("Electric");
        entry.Type2Name.Should().BeEmpty();
        entry.Ability.Should().BeEmpty("the first two generations have no ability mechanic");
        entry.Moves.Should().NotBeNullOrEmpty();
        entry.Moves![0].TypeName.Should().Be("Electric");
    }

    [Fact]
    public void GenerateReport_MixedGenerationsPreservesEntriesAcrossFormats()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            List<PKM> input = [new PK1(), new PK2(), new PK3(), new PK4(), new PK5(),
                new PK6(), new PK7(), new PB7(), new PK8(), new PB8(), new PA8(), new PK9(), new PA9 { Version = GameVersion.ZA }];
            foreach (var pk in input)
            {
                pk.Species = 25;
                pk.CurrentLevel = 50;
                pk.Move1 = (int)Move.Thunderbolt;
                pk.SetNickname(SpeciesName.GetSpeciesName(pk.Species, 2));
                pk.HealPP();
            }
            // Diagnose collection failures with the concrete storage type and full stack.
            var collector = new ReportDataCollector(2);
            foreach (var pk in input)
            {
                try { collector.CollectPokemonData(pk, CreateBlankSave()); }
                catch (Exception ex) { throw new InvalidOperationException($"Collection failed for {pk.GetType().Name}", ex); }
            }
            ((IAwakened)input[7]).AV_HP = 200;
            ((ICombatPower)input[7]).Stat_CP = 1234;
            ((IGanbaru)input[10]).GV_HP = 7;
            var modern = input.OfType<PK9>().Single();
            modern.TeraTypeOriginal = MoveType.Normal;
            modern.TeraTypeOverride = (MoveType)TeraTypeUtil.Stellar;
            ((IScaledSize3)modern).Scale = 0;
            ((IHomeTrack)modern).Tracker = 12345678901234567890UL;
            var options = new BoxReportOptions
            {
                LanguageId = 2, ExportPDF = true, ExportDOCX = true, ExportExcel = true,
                ExportMarkdown = true, ExportPNG = false, IncludeSprite = false,
                IncludeGameSpecific = true, IncludeBasicInfo = true, IncludeSummary = false,
                AdvancedFields = ReportAdvancedFields.Identity,
            };
            var report = new BoxReportGenerator(options, directory.FullName).GenerateReport(input, CreateBlankSave());
            report.Failures.Should().BeEmpty();
            report.ProcessedCount.Should().Be(input.Count);
            report.GeneratedFiles.Should().HaveCount(4);
            var md = File.ReadAllText(report.GeneratedFiles.Single(p => p.EndsWith(".md")));
            md.Should().Contain("Stellar").And.Contain("12345678901234567890");
            md.Should().Contain("DV (HP/ATK/DEF/SPC/SPE)").And.Contain("AV").And.Contain("CP: 1234").And.Contain("GV (raw)").And.Contain("Effort levels");
            md.Should().Contain("Plus move records: 0");
            report.ProcessedCount.Should().Be(13);
            using var zip = ZipFile.OpenRead(report.GeneratedFiles.Single(p => p.EndsWith(".docx")));
            using var document = zip.GetEntry("word/document.xml")!.Open();
            var xml = XDocument.Load(document);
            var text = string.Concat(xml.Descendants().Where(e => e.Name.LocalName == "t").Select(e => e.Value));
            text.Should().Contain("Stellar").And.Contain("12345678901234567890");
            text.Should().Contain("CP: 1234").And.Contain("GV (raw)");
            using var excel = ZipFile.OpenRead(report.GeneratedFiles.Single(p => p.EndsWith(".xlsx")));
            using var strings = excel.GetEntry("xl/sharedStrings.xml")!.Open();
            var shared = XDocument.Load(strings).Root!.Value;
            shared.Should().Contain("Stellar").And.Contain("12345678901234567890");
            shared.Should().Contain("1234").And.Contain("200/0/0/0/0/0").And.Contain("Effort levels");
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(report.GeneratedFiles.Single(p => p.EndsWith(".pdf")));
            var pdfText = string.Join(" ", pdf.GetPages().Select(page => UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor.ContentOrderTextExtractor.GetText(page)));
            pdfText.Should().Contain("Stellar").And.Contain("12345678901234567890");
            pdfText.Should().Contain("CP: 1234").And.Contain("GV (raw)");
        }
        finally { directory.Delete(true); }
    }

    [Theory]
    [InlineData(ImageReportLayout.Grid, false)]
    [InlineData(ImageReportLayout.Grid, true)]
    [InlineData(ImageReportLayout.SingleColumn, false)]
    [InlineData(ImageReportLayout.SingleColumn, true)]
    public void ImagePageCapacity_RespectsLayoutAndAdvancedFields(ImageReportLayout layout, bool advanced)
    {
        var options = new BoxReportOptions { ImageLayout = layout, IncludeSummary = true };
        if (advanced)
            options.AdvancedFields = ReportAdvancedFields.Identity | ReportAdvancedFields.Rng |
                ReportAdvancedFields.Encounter | ReportAdvancedFields.DetailedLegality;
        var generator = new BoxReportGenerator(options, Path.GetTempPath());
        int capacity = generator.GetImagePageCapacity(true);
        int columns = layout == ImageReportLayout.Grid ? 3 : 1;
        int width = columns == 3 ? 1410 : 936;
        int cardHeight = advanced ? 404 : 300;
        int rows = capacity / columns;
        int height = 158 + 36 + cardHeight * rows + 12 * (rows - 1);
        capacity.Should().BePositive();
        (capacity % columns).Should().Be(0);
        height.Should().BeLessThanOrEqualTo(BoxReportGenerator.ImageMaxDimension);
        ((long)width * height * 4).Should().BeLessThanOrEqualTo(BoxReportGenerator.ImageMaxBitmapBytes);
    }

    [Theory]
    [InlineData(ImageReportLayout.Grid, 1)]
    [InlineData(ImageReportLayout.SingleColumn, 3)]
    public void GenerateReport_PNG_GenerationStatsReserveDedicatedSpace(ImageReportLayout layout, int rows)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            List<PKM> input = [new PK2(), new PB7(), new PA8()];
            foreach (var pk in input)
            {
                pk.Species = 25;
                pk.CurrentLevel = 50;
                pk.Move1 = (int)Move.Thunderbolt;
                pk.SetNickname(SpeciesName.GetSpeciesName(pk.Species, 2));
            }
            ((IAwakened)input[1]).AV_HP = 200;
            ((ICombatPower)input[1]).Stat_CP = 1234;
            ((IGanbaru)input[2]).GV_HP = 7;
            var options = new BoxReportOptions
            {
                LanguageId = 2, ExportPDF = false, ExportPNG = true, IncludeSummary = false,
                IncludeSprite = false, IncludeBasicInfo = false, IncludeMoves = false,
                IncludeAdditionalInfo = false, IncludeGameSpecific = true, IncludeRibbons = false,
                ImageLayout = layout,
            };
            var generator = new BoxReportGenerator(options, directory.FullName);
            var collector = new ReportDataCollector(2);
            var entries = input.Select(pk => collector.CollectPokemonData(pk, CreateBlankSave())).ToList();
            int extra = generator.GetGenerationImageHeight(entries);
            extra.Should().Be(124);
            generator.GetImagePageCapacity(false, extra).Should().BeLessThan(generator.GetImagePageCapacity(false));
            var report = generator.GenerateReport(input, CreateBlankSave());
            report.FailedCount.Should().Be(0);
            report.ProcessedCount.Should().Be(3);
            using (var image = new Bitmap(report.GeneratedFiles.Single()))
            {
                image.Height.Should().Be(86 + 36 + (300 + extra) * rows + 12 * (rows - 1));
                // Verify that the reserved area actually contains drawn non-white text pixels.
                int nonWhite = 0;
                for (int yy = 86 + 18 + 300 + 5; yy < 86 + 18 + 300 + extra - 7; yy++)
                    for (int xx = 30; xx < 350; xx++)
                    {
                        var pixel = image.GetPixel(xx, yy);
                        if (pixel.R < 150 && pixel.G < 150 && pixel.B < 150) nonWhite++;
                    }
                nonWhite.Should().BeGreaterThan(0);
            }
            options.IncludeGameSpecific = false;
            generator.GetGenerationImageHeight(entries).Should().Be(0);
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void GenerateReport_PNG_OverCapacityPublishesNumberedBoundedPages()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportPDF = false, ExportPNG = true, IncludeSummary = false,
                IncludeSprite = false, IncludeBasicInfo = false, IncludeMoves = false,
                IncludeAdditionalInfo = false, IncludeGameSpecific = false, IncludeRibbons = false,
                ImageLayout = ImageReportLayout.SingleColumn,
            };
            var generator = new BoxReportGenerator(options, directory.FullName);
            int measured = 0;
            generator.ImagePageMeasured = (draw, encode) =>
            {
                draw.Should().BeGreaterThan(TimeSpan.Zero);
                encode.Should().BeGreaterThan(TimeSpan.Zero);
                measured++;
            };
            int capacity = generator.GetImagePageCapacity(false);
            var input = Enumerable.Range(0, capacity + 1).Select(_ => CreateTestPikachu()).ToList();
            var result = generator.GenerateReport(input, CreateBlankSave());
            result.ProcessedCount.Should().Be(capacity + 1);
            result.FailedCount.Should().Be(0);
            result.GeneratedFiles.Should().HaveCount(2);
            measured.Should().Be(2);
            result.GeneratedFiles[0].Should().EndWith("_part001.png");
            result.GeneratedFiles[1].Should().EndWith("_part002.png");
            using var first = Image.FromFile(result.GeneratedFiles[0]);
            using var second = Image.FromFile(result.GeneratedFiles[1]);
            first.Height.Should().BeLessThanOrEqualTo(BoxReportGenerator.ImageMaxDimension);
            ((long)first.Width * first.Height * 4).Should().BeLessThanOrEqualTo(BoxReportGenerator.ImageMaxBitmapBytes);
            second.Height.Should().Be(86 + 36 + 300);
            second.Width.Should().Be(first.Width);
        }
        finally { directory.Delete(true); }
    }

    private sealed class InlineReportProgress(Action<int> callback) : IProgress<int>
    {
        public void Report(int value) => callback(value);
    }

    [Fact]
    public void MarkdownCancellationBeforePublication_RemovesUnreferencedAssets()
    {
        var directory = Directory.CreateTempSubdirectory();
        using var cancellation = new CancellationTokenSource();
        try
        {
            var options = new BoxReportOptions
            {
                ExportPDF = false, ExportMarkdown = true, IncludeSprite = true,
                IncludeSummary = false,
            };
            var generator = new BoxReportGenerator(options, directory.FullName);
            var progress = new InlineReportProgress(value =>
            {
                if (value >= 40)
                    cancellation.Cancel();
            });
            Action export = () => generator.GenerateReport(
                [CreateTestPikachu(), CreateTestPikachu()], CreateBlankSave(),
                cancellation.Token, progress);
            export.Should().Throw<OperationCanceledException>();
            Directory.GetFileSystemEntries(directory.FullName).Should().BeEmpty();
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void MarkdownPublishedBeforeNextFormatCancellation_RetainsReportAndAssets()
    {
        var directory = Directory.CreateTempSubdirectory();
        using var cancellation = new CancellationTokenSource();
        try
        {
            var options = new BoxReportOptions
            {
                ExportPDF = false, ExportMarkdown = true, ExportExcel = true,
                IncludeSprite = true, IncludeSummary = false,
            };
            var generator = new BoxReportGenerator(options, directory.FullName);
            var progress = new InlineReportProgress(value =>
            {
                if (value >= 90)
                    cancellation.Cancel();
            });
            Action export = () => generator.GenerateReport(
                [CreateTestPikachu()], CreateBlankSave(), cancellation.Token, progress);
            export.Should().Throw<OperationCanceledException>();
            Directory.GetFiles(directory.FullName, "*.md").Should().ContainSingle();
            Directory.GetFiles(directory.FullName, "*.xlsx").Should().BeEmpty();
            var assets = Directory.GetDirectories(directory.FullName).Should().ContainSingle().Which;
            Directory.GetFiles(assets, "*.png").Should().NotBeEmpty();
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void MarkdownProgressFailureBeforePublication_RemovesUnreferencedAssets()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportPDF = false, ExportMarkdown = true, IncludeSprite = true,
                IncludeSummary = false,
            };
            var generator = new BoxReportGenerator(options, directory.FullName);
            var progress = new InlineReportProgress(_ => throw new InvalidOperationException("progress failure"));
            Action export = () => generator.GenerateReport([CreateTestPikachu()], CreateBlankSave(), progress: progress);
            export.Should().Throw<InvalidOperationException>().WithMessage("progress failure");
            Directory.GetFileSystemEntries(directory.FullName).Should().BeEmpty();
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void ReportResourceCache_SeparatesSpriteAndIconKeysAndReusesNullResults()
    {
        using var first = new Bitmap(8, 8);
        using var second = new Bitmap(8, 8);
        var calls = 0;
        var cache = new ReportResourceCache(
            key => { calls++; return key.Id == 999 ? null : first; },
            key => { calls++; return key.Gender == 0 ? first : second; });
        cache.GetIcon(ReportIconKind.Type, 1).Should().BeSameAs(first);
        cache.GetIcon(ReportIconKind.Type, 1).Should().BeSameAs(first);
        cache.GetIcon(ReportIconKind.SmallType, 1).Should().BeSameAs(first);
        cache.GetIcon(ReportIconKind.Item, 999).Should().BeNull();
        cache.GetIcon(ReportIconKind.Item, 999).Should().BeNull();
        var pk = CreateTestPikachu();
        pk.Gender = 0;
        cache.GetSprite(pk).Should().BeSameAs(first);
        cache.GetSprite(pk).Should().BeSameAs(first);
        pk.PID ^= 0x10000;
        // Gender must be part of the sprite identity, as must shiny kind.
        pk.Gender = 1;
        cache.GetSprite(pk).Should().BeSameAs(second);
        calls.Should().Be(5);
        cache.IconCount.Should().Be(3);
        cache.SpriteCount.Should().Be(2);
    }

    [Fact]
    public void ReportResourceCache_SpriteKeyIncludesEveryUpstreamParameter()
    {
        var baseline = new ReportSpriteKey(25, 0, 0, 0, 0, false, Shiny.Never, EntityContext.Gen9);
        var variants = new[]
        {
            baseline with { Species = 26 }, baseline with { Form = 1 },
            baseline with { Gender = 1 }, baseline with { FormArgument = 1 },
            baseline with { Item = 1 }, baseline with { IsEgg = true },
            baseline with { Shiny = Shiny.Always }, baseline with { Context = EntityContext.Gen8 },
        };
        variants.Distinct().Should().HaveCount(8);
        variants.Should().NotContain(baseline);
    }

    [Fact]
    public void WriteReportFile_PublishesCompletedFileAndRemovesTemporaryFile()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "report.xlsx");
            BoxReportGenerator.WriteReportFile(path, temp => File.WriteAllText(temp, "completed"));
            File.ReadAllText(path).Should().Be("completed");
            Directory.GetFiles(directory.FullName).Should().ContainSingle();
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void WriteReportFile_FailedExportDoesNotPublishPartialFile()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "report.pdf");
            Action export = () => BoxReportGenerator.WriteReportFile(path, temp =>
            {
                File.WriteAllText(temp, "partial");
                throw new InvalidOperationException("simulated export failure");
            });
            export.Should().Throw<InvalidOperationException>();
            Directory.GetFiles(directory.FullName).Should().BeEmpty();
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void WriteReportFile_CancelledExportDoesNotPublishPartialFile()
    {
        var directory = Directory.CreateTempSubdirectory();
        using var cancellation = new CancellationTokenSource();
        try
        {
            var path = Path.Combine(directory.FullName, "report.docx");
            Action export = () => BoxReportGenerator.WriteReportFile(path, temp =>
            {
                File.WriteAllText(temp, "partial");
                cancellation.Cancel();
            }, cancellation.Token);
            export.Should().Throw<OperationCanceledException>();
            Directory.GetFiles(directory.FullName).Should().BeEmpty();
        }
        finally { directory.Delete(true); }
    }

    /// <summary>
    /// Creates a blank save file for testing.
    /// 创建用于测试的空白存档。
    /// </summary>
    private static SaveFile CreateBlankSave() => new SAV9SV();

    [Fact]
    public void ReportCollectionPlan_ExcelWithoutImagesSkipsUnusedImageAndAdvancedData()
    {
        var options = new BoxReportOptions
        {
            ExportPDF = false, ExportExcel = true, ExcelIncludeImages = false,
            IncludeSprite = true, VerboseLegalityReport = false,
        };
        var plan = ReportCollectionPlan.ForOptions(options);
        plan.Sprite.Should().BeFalse();
        plan.TypeIcons.Should().BeFalse();
        plan.ItemIcons.Should().BeFalse();
        plan.BallIcons.Should().BeFalse();
        plan.TeraIcons.Should().BeFalse();
        plan.MoveIcons.Should().BeFalse();
        plan.RibbonIcons.Should().BeFalse();
        plan.VerboseLegality.Should().BeFalse();
        plan.Rng.Should().BeFalse();
        plan.Encounter.Should().BeFalse();

        var collector = new ReportDataCollector(2);
        var pk = CreateTestPikachu();
        var sav = CreateBlankSave();
        var full = collector.CollectPokemonData(pk, sav);
        var lean = collector.CollectPokemonData(pk, sav, -1, -1, null, plan);
        lean.IsLegal.Should().Be(full.IsLegal);
        lean.LegalityReportSimple.Should().Be(full.LegalityReportSimple);
        lean.RibbonCount.Should().Be(full.RibbonCount);
        lean.Moves!.Select(m => m.MoveId).Should().Equal(full.Moves!.Select(m => m.MoveId));
        lean.Type1Icon.Should().BeNull();
        lean.BallIcon.Should().BeNull();
        lean.Moves!.Should().OnlyContain(m => m.TypeIcon == null);
        lean.PIDIVMethod.Should().BeEmpty();
        lean.EncounterName.Should().BeEmpty();
    }

    [Fact]
    public void ReportCollectionPlan_DocxDoesNotLoadUnusedHeaderTypeIcons()
    {
        var options = new BoxReportOptions
        {
            ExportPDF = false, ExportPNG = false, ExportDOCX = true, ExportExcel = false,
            ExportMarkdown = false, IncludeBasicInfo = true, IncludeMoves = true,
        };
        var plan = ReportCollectionPlan.ForOptions(options);
        plan.TypeIcons.Should().BeFalse();
        plan.MoveIcons.Should().BeTrue();
        plan.BallIcons.Should().BeTrue();
        options.ExportPDF = true;
        ReportCollectionPlan.ForOptions(options).TypeIcons.Should().BeTrue();
        options.ExportPDF = false;
        options.ExportPNG = true;
        ReportCollectionPlan.ForOptions(options).TypeIcons.Should().BeTrue();
    }

    [Fact]
    public void GenerationStats_DisplayCountMatchesRenderedLinesAndPreservesZero()
    {
        var empty = new GenerationSpecificStats { DVs = "", StoredAbility = null };
        empty.DisplayLineCount.Should().Be(0);
        var stats = new GenerationSpecificStats
        {
            DVs = "0/0/0/0/0", CombatPower = 0, HiddenPowerDamage = 60,
            ObedienceLevel = 0, PlusMoveCount = 0, CurrentPlusMoves = "Thunderbolt",
        };
        stats.DisplayLineCount.Should().Be(6);
        foreach (int language in new[] { 2, 9, 10 })
        {
            stats.GetDisplayLines(language).Should().HaveCount(stats.DisplayLineCount);
            GenerationSpecificStats.GetColumnLabels(language).Should().HaveCount(GenerationSpecificStats.ColumnCount);
        }
        GenerationSpecificStats.GetColumnLabels(2).Should().BeSameAs(GenerationSpecificStats.GetColumnLabels(2));
    }

    [Fact]
    public void ReportCollectionPlan_CombinedFormatsPreserveRequestedFeatures()
    {
        var options = new BoxReportOptions
        {
            ExportPDF = true, ExportDOCX = true, ExportExcel = true,
            IncludeSprite = true, IncludeBasicInfo = true, IncludeMoves = true,
            IncludeRibbons = true, IncludeGameSpecific = true,
            AdvancedFields = ReportAdvancedFields.Rng | ReportAdvancedFields.Encounter |
                ReportAdvancedFields.DetailedLegality,
        };
        var plan = ReportCollectionPlan.ForOptions(options);
        plan.Should().Be(ReportCollectionPlan.Full);
    }

    [Fact]
    public void ReportDataCollector_ReusesLegalityForSummaryAndEntry()
    {
        var pk = CreateTestPikachu();
        var sav = CreateBlankSave();
        var collector = new ReportDataCollector(2);
        List<PKM> input = [pk, pk];
        var original = collector.GenerateSummary(input, sav);
        var optimized = collector.GenerateSummary(input, sav, countLegality: false);
        foreach (var item in input)
        {
            var analysis = ReportDataCollector.AnalyzeLegality(item);
            ReportDataCollector.CountLegality(optimized, analysis);
            var reused = collector.CollectPokemonData(item, sav, -1, -1, analysis);
            var independent = collector.CollectPokemonData(item, sav);
            reused.IsLegal.Should().Be(independent.IsLegal);
            reused.LegalityReportSimple.Should().Be(independent.LegalityReportSimple);
            reused.LegalityReportVerbose.Should().Be(independent.LegalityReportVerbose);
            reused.EncounterName.Should().Be(independent.EncounterName);
            reused.EncounterType.Should().Be(independent.EncounterType);
        }
        optimized.TotalCount.Should().Be(original.TotalCount);
        optimized.LegalCount.Should().Be(original.LegalCount);
        optimized.IllegalCount.Should().Be(original.IllegalCount);
    }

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
    [InlineData(11, "es-419")]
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
        options.IncludeRibbons.Should().BeTrue();
        options.IncludeRelearnMoves.Should().BeFalse();
        options.VerboseLegalityReport.Should().BeFalse();
        options.ExportMarkdown.Should().BeFalse();
        options.ExportPNG.Should().BeFalse();
        options.ExportPDF.Should().BeTrue();
        options.ExportDOCX.Should().BeFalse();
        options.LanguageId.Should().Be(9); // Simplified Chinese
        options.ImageLayout.Should().Be(ImageReportLayout.Grid);
        options.ImageFormat.Should().Be(ImageReportFormat.Png);
        options.AdvancedFields.Should().Be(ReportAdvancedFields.None);
    }

    [Fact]
    public void ReportLanguage_DefaultFollowsSaveLanguage_AndNormalizesUnsupportedValues()
    {
        var sav = CreateBlankSave();

        sav.Language = 2;
        BoxReportGenerator.GetDefaultLanguageId(sav).Should().Be(2);

        sav.Language = 10;
        BoxReportGenerator.GetDefaultLanguageId(sav).Should().Be(10);

        sav.Language = 0;
        BoxReportGenerator.GetDefaultLanguageId(sav).Should().Be(BoxReportOptions.DefaultLanguageId);
        BoxReportGenerator.NormalizeLanguageId(11).Should().Be(11);
        BoxReportGenerator.NormalizeLanguageId(6).Should().Be(BoxReportOptions.DefaultLanguageId);
        BoxReportGenerator.NormalizeLanguageId(99).Should().Be(BoxReportOptions.DefaultLanguageId);
    }

    [Theory]
    [InlineData(1, "ポケモンボックスレポート", "セーブ概要")]
    [InlineData(3, "Rapport de boîte Pokémon", "Résumé de la sauvegarde")]
    [InlineData(10, "寶可夢盒子報告", "存檔摘要")]
    public void GenerateReport_DOCX_UsesSelectedLanguage(int languageId, string expectedTitle, string expectedSummary)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Language_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeSummary = true,
                IncludeBasicInfo = false,
                IncludeLocationInfo = false,
                IncludeMoves = false,
                IncludeSprite = false,
                IncludeAdditionalInfo = false,
                IncludeGameSpecific = false,
                IncludeRibbons = false,
                IncludeLegalityReport = false,
                ExportMarkdown = false,
                ExportPDF = false,
                ExportDOCX = true,
                LanguageId = languageId,
            };

            var result = new BoxReportGenerator(options, tempDir)
                .GenerateReport([CreateTestPikachu()], CreateBlankSave());
            var docxPath = result.GeneratedFiles.Single(path => path.EndsWith(".docx", StringComparison.OrdinalIgnoreCase));
            var documentXml = ReadZipEntryText(docxPath, "word/document.xml");

            documentXml.Should().Contain(expectedTitle);
            documentXml.Should().Contain(expectedSummary);
            if (languageId != BoxReportOptions.DefaultLanguageId)
                documentXml.Should().NotContain("存档摘要");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(8)]
    [InlineData(11)]
    public void GenerateReport_PDF_SupportsSelectedLanguage(int languageId)
    {
        QuestPdfHelper.IsAvailable.Should().BeTrue("QuestPDF must be available for PDF export tests");
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_PdfLanguage_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeSummary = true,
                IncludeBasicInfo = false,
                IncludeLocationInfo = false,
                IncludeMoves = false,
                IncludeSprite = false,
                IncludeAdditionalInfo = false,
                IncludeGameSpecific = false,
                IncludeRibbons = false,
                IncludeLegalityReport = false,
                ExportMarkdown = false,
                ExportPDF = true,
                LanguageId = languageId,
            };

            var result = new BoxReportGenerator(options, tempDir)
                .GenerateReport([CreateTestPikachu()], CreateBlankSave());
            var pdfPath = result.GeneratedFiles.Single(path => path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));

            File.Exists(pdfPath).Should().BeTrue();
            Encoding.ASCII.GetString(File.ReadAllBytes(pdfPath).Take(4).ToArray()).Should().Be("%PDF");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void GenerateReport_Excel_UsesSelectedLanguage()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_ExcelLanguage_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeSummary = true,
                IncludeBasicInfo = false,
                IncludeLocationInfo = false,
                IncludeMoves = false,
                IncludeSprite = false,
                IncludeAdditionalInfo = false,
                IncludeGameSpecific = false,
                IncludeRibbons = false,
                IncludeLegalityReport = false,
                ExportMarkdown = false,
                ExportPDF = false,
                ExportExcel = true,
                LanguageId = 3,
            };

            var result = new BoxReportGenerator(options, tempDir)
                .GenerateReport([CreateTestPikachu()], CreateBlankSave());
            var xlsxPath = result.GeneratedFiles.Single(path => path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase));
            var sharedStrings = ReadZipEntryText(xlsxPath, "xl/sharedStrings.xml");

            sharedStrings.Should().Contain("Résumé de la sauvegarde");
            sharedStrings.Should().Contain("Dresseur");
            sharedStrings.Should().NotContain("存档摘要");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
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
        result.FailedCount.Should().Be(0);
        result.Failures.Should().BeEmpty();
        result.Warnings.Should().NotBeNull();
        result.Warnings.Should().BeEmpty();
        result.GeneratedFiles.Should().NotBeNull();
        result.GeneratedFiles.Should().BeEmpty();
    }

    [Fact]
    public void GenerateReport_RepeatedExports_UseDifferentOutputNames()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeBasicInfo = true,
                IncludeSprite = false,
                IncludeLegalityReport = false,
                ExportMarkdown = true,
                ExportPDF = false,
                LanguageId = 2,
            };
            var pkList = new List<PKM> { CreateTestPikachu() };
            var sav = CreateBlankSave();

            var first = new BoxReportGenerator(options, tempDir).GenerateReport(pkList, sav);
            var second = new BoxReportGenerator(options, tempDir).GenerateReport(pkList, sav);

            first.GeneratedFiles.Should().ContainSingle();
            second.GeneratedFiles.Should().ContainSingle();
            second.GeneratedFiles[0].Should().NotBe(first.GeneratedFiles[0]);
            File.Exists(first.GeneratedFiles[0]).Should().BeTrue();
            File.Exists(second.GeneratedFiles[0]).Should().BeTrue();
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void GenerateReport_PreCancelledRequest_StopsBeforeWriting()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeSprite = false,
                IncludeLegalityReport = false,
                ExportMarkdown = true,
                ExportPDF = false,
            };
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            var action = () => new BoxReportGenerator(options, tempDir)
                .GenerateReport([CreateTestPikachu()], CreateBlankSave(), cancellation.Token);

            action.Should().Throw<OperationCanceledException>();
            Directory.GetFiles(tempDir).Should().BeEmpty();
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void GenerateReport_OfficePackages_ContainRequiredParts()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeSummary = true,
                IncludeBasicInfo = true,
                IncludeMoves = true,
                IncludeSprite = false,
                IncludeLegalityReport = false,
                ExportMarkdown = false,
                ExportPDF = false,
                ExportDOCX = true,
                ExportExcel = true,
            };

            var result = new BoxReportGenerator(options, tempDir)
                .GenerateReport([CreateTestPikachu()], CreateBlankSave());

            var docxPath = result.GeneratedFiles.Single(path => path.EndsWith(".docx", StringComparison.OrdinalIgnoreCase));
            var xlsxPath = result.GeneratedFiles.Single(path => path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase));

            AssertZipContains(docxPath,
                "[Content_Types].xml",
                "_rels/.rels",
                "word/document.xml",
                "word/styles.xml",
                "word/_rels/document.xml.rels");
            AssertZipContains(xlsxPath,
                "[Content_Types].xml",
                "_rels/.rels",
                "xl/workbook.xml",
                "xl/styles.xml",
                "xl/worksheets/sheet1.xml",
                "xl/_rels/workbook.xml.rels");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void GenerateReport_OfficePackages_PassOpenXmlValidation()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeSummary = true,
                IncludeBasicInfo = true,
                IncludeMoves = true,
                IncludeSprite = false,
                IncludeLegalityReport = false,
                ExportMarkdown = false,
                ExportPDF = false,
                ExportDOCX = true,
                ExportExcel = true,
            };
            var result = new BoxReportGenerator(options, tempDir)
                .GenerateReport([CreateTestPikachu()], CreateBlankSave());

            var validator = new OpenXmlValidator(FileFormatVersions.Office2013);
            var docxPath = result.GeneratedFiles.Single(path => path.EndsWith(".docx", StringComparison.OrdinalIgnoreCase));
            var xlsxPath = result.GeneratedFiles.Single(path => path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase));

            using (var document = WordprocessingDocument.Open(docxPath, false))
            {
                var errors = validator.Validate(document).ToArray();
                errors.Should().BeEmpty(FormatOpenXmlErrors("DOCX", errors));
            }

            using (var workbook = SpreadsheetDocument.Open(xlsxPath, false))
            {
                var errors = validator.Validate(workbook).ToArray();
                errors.Should().BeEmpty(FormatOpenXmlErrors("Excel", errors));
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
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
            content.Should().Contain("Pokemon Box Report");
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
                ExportPDF = false,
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
    [InlineData(9, "# 宝可梦盒子报告", "## 存档摘要")]
    [InlineData(2, "# Pokemon Box Report", "## Save Summary")]
    public void GenerateReport_DifferentLanguages_ContainsExpectedText(int langId, string expectedTitle, string expectedSummaryHeader)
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
            content.Should().Contain(expectedTitle);
            content.Should().Contain(expectedSummaryHeader);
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

    [Fact]
    public void GenerateReport_Markdown_HidesAdvancedFieldsByDefault()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeSummary = false,
                IncludeBasicInfo = true,
                IncludeMoves = false,
                IncludeSprite = false,
                IncludeAdditionalInfo = false,
                IncludeGameSpecific = false,
                IncludeRibbons = false,
                IncludeLegalityReport = false,
                ExportMarkdown = true,
                ExportPDF = false,
            };

            var result = new BoxReportGenerator(options, tempDir)
                .GenerateReport([CreateTestPikachu()], CreateBlankSave());
            var content = File.ReadAllText(result.GeneratedFiles.Single(f => f.EndsWith(".md")));

            content.Should().NotContain("**PID**");
            content.Should().NotContain("**EC**");
            content.Should().NotContain("高级信息");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void GenerateReport_Markdown_EmitsSelectedAdvancedIdentityFields()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeSummary = false,
                IncludeBasicInfo = false,
                IncludeMoves = false,
                IncludeSprite = false,
                IncludeAdditionalInfo = false,
                IncludeGameSpecific = false,
                IncludeRibbons = false,
                IncludeLegalityReport = false,
                ExportMarkdown = true,
                ExportPDF = false,
                AdvancedFields = ReportAdvancedFields.Identity,
            };

            var result = new BoxReportGenerator(options, tempDir)
                .GenerateReport([CreateTestPikachu()], CreateBlankSave());
            var content = File.ReadAllText(result.GeneratedFiles.Single(f => f.EndsWith(".md")));

            content.Should().Contain("高级信息");
            content.Should().Contain("**PID**");
            content.Should().Contain("**EC**");
            content.Should().Contain("TID / SID / TSV");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    private static PKM CreateDecoratedTestPikachu()
    {
        var pk = (PK9)CreateTestPikachu();
        pk.HeldItem = 236; // Light Ball
        pk.RibbonMarkPartner = true;
        pk.RibbonChampionPaldea = true;
        return pk;
    }

    private static PKM CreateRibbonHeavyTestPikachu()
    {
        var pk = (PK9)CreateDecoratedTestPikachu();

        foreach (var property in typeof(PK9).GetProperties()
                     .Where(p => p.CanRead && p.CanWrite && p.PropertyType == typeof(bool) && p.Name.StartsWith("Ribbon", StringComparison.Ordinal)))
        {
            property.SetValue(pk, true);
        }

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
                ExportPDF = false,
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

    [Fact]
    public void GenerateReport_PNG_MultipleEntriesUsesSpaciousReportCanvas()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeSummary = true,
                IncludeBasicInfo = true,
                IncludeMoves = true,
                IncludeSprite = false,
                IncludeLegalityReport = true,
                ExportMarkdown = false,
                ExportPNG = true,
                ExportPDF = false,
                LanguageId = 9,
            };

            var generator = new BoxReportGenerator(options, tempDir);
            var result = generator.GenerateReport(
                [CreateTestPikachu(), CreateTestPikachu(), CreateTestPikachu(), CreateTestPikachu()],
                CreateBlankSave());
            var pngPath = result.GeneratedFiles.Single(f => f.EndsWith(".png"));

            using var bitmap = new Bitmap(pngPath);
            bitmap.Width.Should().BeGreaterThan(1200);
            bitmap.Height.Should().BeGreaterThan(700);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void GenerateReport_PNG_SingleColumnLayoutUsesWideCards()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeSummary = false,
                IncludeSprite = false,
                IncludeLegalityReport = false,
                ExportPNG = true,
                ExportPDF = false,
                ImageLayout = ImageReportLayout.SingleColumn,
            };

            var generator = new BoxReportGenerator(options, tempDir);
            var result = generator.GenerateReport([CreateTestPikachu(), CreateTestPikachu()], CreateBlankSave());
            var pngPath = result.GeneratedFiles.Single(f => f.EndsWith(".png"));

            using var bitmap = new Bitmap(pngPath);
            bitmap.Width.Should().BeGreaterThan(850);
            bitmap.Height.Should().BeGreaterThan(600);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void GenerateReport_Image_JpegUsesJpegExtensionAndSignature()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeSummary = false,
                IncludeSprite = false,
                IncludeLegalityReport = false,
                ExportPNG = true,
                ExportPDF = false,
                ImageFormat = ImageReportFormat.Jpeg,
            };

            var generator = new BoxReportGenerator(options, tempDir);
            var result = generator.GenerateReport([CreateTestPikachu()], CreateBlankSave());
            var imagePath = result.GeneratedFiles.Single();
            imagePath.Should().EndWith(".jpg");

            var bytes = File.ReadAllBytes(imagePath);
            bytes.Should().HaveCountGreaterThan(3);
            bytes[0].Should().Be(0xFF);
            bytes[1].Should().Be(0xD8);
            bytes[2].Should().Be(0xFF);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    /// <summary>
    /// Tests DOCX report exports the Pokemon characteristic text.
    /// 测试 DOCX 报告会导出宝可梦个性文本。
    /// </summary>
    [Fact]
    public void GenerateReport_DOCX_IncludesCharacteristicText()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeBasicInfo = true,
                IncludeSprite = false,
                ExportMarkdown = false,
                ExportPDF = false,
                ExportDOCX = true,
                LanguageId = 9
            };

            var generator = new BoxReportGenerator(options, tempDir);
            var pk = CreateTestPikachu();
            var expectedCharacteristic = GetExpectedCharacteristic(pk, options.LanguageId);

            expectedCharacteristic.Should().NotBeNullOrEmpty();

            var result = generator.GenerateReport(new List<PKM> { pk }, CreateBlankSave());
            var docxPath = result.GeneratedFiles.Single(f => f.EndsWith(".docx"));
            var documentXml = ReadZipEntryText(docxPath, "word/document.xml");

            documentXml.Should().Contain("个性");
            documentXml.Should().Contain(expectedCharacteristic);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    /// <summary>
    /// Tests Excel report exports the Pokemon characteristic column and value.
    /// 测试 Excel 报告会导出宝可梦个性列和值。
    /// </summary>
    [Fact]
    public void GenerateReport_Excel_IncludesCharacteristicColumnAndValue()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeBasicInfo = true,
                IncludeSprite = false,
                ExportMarkdown = false,
                ExportPDF = false,
                ExportDOCX = false,
                ExportExcel = true,
                LanguageId = 9
            };

            var generator = new BoxReportGenerator(options, tempDir);
            var pk = CreateTestPikachu();
            var expectedCharacteristic = GetExpectedCharacteristic(pk, options.LanguageId);

            expectedCharacteristic.Should().NotBeNullOrEmpty();

            var result = generator.GenerateReport(new List<PKM> { pk }, CreateBlankSave());
            var xlsxPath = result.GeneratedFiles.Single(f => f.EndsWith(".xlsx"));
            var sharedStringsXml = ReadZipEntryText(xlsxPath, "xl/sharedStrings.xml");

            sharedStringsXml.Should().Contain("个性");
            sharedStringsXml.Should().Contain(expectedCharacteristic);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    /// <summary>
    /// Tests Markdown report exports the Pokemon characteristic text.
    /// 测试 Markdown 报告会导出宝可梦个性文本。
    /// </summary>
    [Fact]
    public void GenerateReport_Markdown_IncludesCharacteristic()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeBasicInfo = true,
                IncludeSprite = false,
                ExportMarkdown = true,
                ExportPNG = false,
                ExportPDF = false,
                LanguageId = 2
            };

            var generator = new BoxReportGenerator(options, tempDir);
            var pk = CreateTestPikachu();
            var expectedCharacteristic = GetExpectedCharacteristic(pk, options.LanguageId);

            expectedCharacteristic.Should().NotBeNullOrEmpty();

            var result = generator.GenerateReport(new List<PKM> { pk }, CreateBlankSave());
            var content = File.ReadAllText(result.GeneratedFiles.Single(f => f.EndsWith(".md")));

            content.Should().Contain("Characteristic");
            content.Should().Contain(expectedCharacteristic);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void GenerateReport_Markdown_IdenticalDuplicatePidReusesSprite()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var pk = CreateTestPikachu();
            var second = CreateTestPikachu();
            second.PID = pk.PID;
            var options = new BoxReportOptions
            {
                ExportPDF = false, ExportMarkdown = true, IncludeSprite = true,
                IncludeSummary = false, IncludeBasicInfo = false, IncludeRibbons = false,
            };
            var report = new BoxReportGenerator(options, dir.FullName).GenerateReport([pk, second], CreateBlankSave());
            report.ProcessedCount.Should().Be(2);
            var markdown = File.ReadAllText(report.GeneratedFiles.Single());
            var assets = Directory.GetDirectories(dir.FullName).Single();
            var first = $"{pk.Species}_{pk.PID:X8}.png";
            File.Exists(Path.Combine(assets, first)).Should().BeTrue();
            Directory.GetFiles(assets, "*.png").Should().ContainSingle();
            System.Text.RegularExpressions.Regex.Matches(markdown, System.Text.RegularExpressions.Regex.Escape($"/{first}"))
                .Count.Should().Be(2);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void GenerateReport_Markdown_UsesContentsAndStructuredEntrySections()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeSummary = true,
                IncludeBasicInfo = true,
                IncludeMoves = true,
                IncludeSprite = false,
                IncludeLegalityReport = false,
                ExportMarkdown = true,
                ExportPDF = false,
                ExportDOCX = false,
                LanguageId = 9,
            };

            var generator = new BoxReportGenerator(options, tempDir);
            var entries = new List<PKM> { CreateTestPikachu(), CreateTestPikachu() };
            var result = generator.GenerateReport(entries, CreateBlankSave());
            var markdown = File.ReadAllText(result.GeneratedFiles.Single(f => f.EndsWith(".md")));

            markdown.Should().Contain("### 目录");
            markdown.Should().Contain("<a id=\"pokemon-25-");
            var anchors = System.Text.RegularExpressions.Regex.Matches(markdown, "id=\"(pokemon-[^\"]+)\"")
                .Select(m => m.Groups[1].Value).ToArray();
            anchors.Should().HaveCount(2);
            anchors.Distinct().Should().HaveCount(2);
            foreach (var anchor in anchors)
                markdown.Should().Contain($"(#{anchor})");
            markdown.Should().Contain("| 宝可梦总数 | 闪光 | 合法 | 非法 |");
            markdown.Should().Contain("### 基础信息");
            markdown.Should().Contain("### 招式");
            markdown.Should().Contain("语言");
            markdown.Should().Contain("来源版本");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    /// <summary>
    /// Tests QuestPDF can export a ribbon-heavy report without layout failure.
    /// 测试 QuestPDF 在大量缎带场景下也能正常导出，不发生布局失败。
    /// </summary>
    [Fact]
    public void GenerateReport_PDF_WithManyRibbons_CreatesFile()
    {
        QuestPdfHelper.IsAvailable.Should().BeTrue("QuestPDF must be available for PDF export tests");

        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeBasicInfo = true,
                IncludeSprite = false,
                IncludeRibbons = true,
                IncludeLegalityReport = false,
                ExportMarkdown = false,
                ExportPNG = false,
                ExportPDF = true,
                ExportDOCX = false,
                LanguageId = 9
            };

            var generator = new BoxReportGenerator(options, tempDir);
            var pk = CreateRibbonHeavyTestPikachu();

            var result = generator.GenerateReport(new List<PKM> { pk }, CreateBlankSave());

            result.GeneratedFiles.Should().ContainSingle(f => f.EndsWith(".pdf"));
            File.Exists(result.GeneratedFiles[0]).Should().BeTrue();
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    /// <summary>
    /// Tests PDF export embeds the Pokemon sprite when sprite export is enabled.
    /// 测试启用精灵图片后，PDF 导出会内嵌宝可梦精灵图。
    /// </summary>
    [Fact]
    public void GenerateReport_PDF_WithSprite_IsLargerThanWithoutSprite()
    {
        QuestPdfHelper.IsAvailable.Should().BeTrue("QuestPDF must be available for PDF export tests");

        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var withSpriteOptions = new BoxReportOptions
            {
                IncludeBasicInfo = true,
                IncludeSprite = true,
                IncludeLegalityReport = false,
                ExportMarkdown = false,
                ExportPNG = false,
                ExportPDF = true,
                ExportDOCX = false,
                LanguageId = 9
            };

            var withoutSpriteOptions = new BoxReportOptions
            {
                IncludeBasicInfo = true,
                IncludeSprite = false,
                IncludeLegalityReport = false,
                ExportMarkdown = false,
                ExportPNG = false,
                ExportPDF = true,
                ExportDOCX = false,
                LanguageId = 9
            };

            var pk = CreateDecoratedTestPikachu();

            var withSpriteGenerator = new BoxReportGenerator(withSpriteOptions, tempDir);
            var withSpriteResult = withSpriteGenerator.GenerateReport(new List<PKM> { pk }, CreateBlankSave());
            var withSpritePdf = withSpriteResult.GeneratedFiles.Single(f => f.EndsWith(".pdf"));
            var withSpriteLength = new FileInfo(withSpritePdf).Length;

            var withoutSpriteGenerator = new BoxReportGenerator(withoutSpriteOptions, tempDir);
            var withoutSpriteResult = withoutSpriteGenerator.GenerateReport(new List<PKM> { pk }, CreateBlankSave());
            var withoutSpritePdf = withoutSpriteResult.GeneratedFiles.Single(f => f.EndsWith(".pdf"));
            var withoutSpriteLength = new FileInfo(withoutSpritePdf).Length;

            withSpriteLength.Should().BeGreaterThan(withoutSpriteLength, "embedding the Pokemon sprite should increase the PDF size");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    /// <summary>
    /// Tests Markdown export writes sprite, item, and ribbon asset files and references them.
    /// 测试 Markdown 导出会写出精灵图、道具图、缎带图资源文件并正确引用。
    /// </summary>
    [Fact]
    public void GenerateReport_Markdown_WithImages_CreatesAssetsAndReferences()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeBasicInfo = true,
                IncludeSprite = true,
                IncludeRibbons = true,
                ExportMarkdown = true,
                ExportPNG = false,
                ExportPDF = false,
                ExportDOCX = false,
                LanguageId = 2
            };

            var generator = new BoxReportGenerator(options, tempDir);
            var pk = CreateDecoratedTestPikachu();
            var result = generator.GenerateReport(new List<PKM> { pk }, CreateBlankSave());

            result.GeneratedFiles.Should().ContainSingle(f => f.EndsWith(".md"));
            var markdownPath = result.GeneratedFiles.Single(f => f.EndsWith(".md"));
            var content = File.ReadAllText(markdownPath);

            var assetsDir = Directory.GetDirectories(tempDir, "report_*_assets").Single();
            Directory.GetFiles(assetsDir, "*.png").Should().NotBeEmpty();

            File.Exists(Path.Combine(assetsDir, $"{pk.Species}_{pk.PID:X8}.png")).Should().BeTrue("sprite should be exported");
            File.Exists(Path.Combine(assetsDir, $"item_{pk.HeldItem}.png")).Should().BeTrue("held item icon should be exported");
            Directory.GetFiles(assetsDir, "ribbon_*.png").Should().NotBeEmpty("ribbon icons should be exported");

            content.Should().Contain($"{Path.GetFileName(assetsDir)}/{pk.Species}_{pk.PID:X8}.png");
            content.Should().Contain($"{Path.GetFileName(assetsDir)}/item_{pk.HeldItem}.png");
            content.Should().Contain("ribbon_");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    /// <summary>
    /// Tests Markdown still exports item and ribbon images even when sprite export is disabled.
    /// 测试即使关闭精灵图导出，Markdown 仍会导出道具图和缎带图。
    /// </summary>
    [Fact]
    public void GenerateReport_Markdown_WithoutSprites_StillExportsItemAndRibbonImages()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeBasicInfo = true,
                IncludeSprite = false,
                IncludeRibbons = true,
                ExportMarkdown = true,
                ExportPNG = false,
                ExportPDF = false,
                ExportDOCX = false,
                LanguageId = 2
            };

            var generator = new BoxReportGenerator(options, tempDir);
            var pk = CreateDecoratedTestPikachu();
            var result = generator.GenerateReport(new List<PKM> { pk }, CreateBlankSave());

            var markdownPath = result.GeneratedFiles.Single(f => f.EndsWith(".md"));
            var content = File.ReadAllText(markdownPath);

            var assetsDir = Directory.GetDirectories(tempDir, "report_*_assets").Single();
            File.Exists(Path.Combine(assetsDir, $"item_{pk.HeldItem}.png")).Should().BeTrue("held item icon should not depend on sprite export");
            Directory.GetFiles(assetsDir, "ribbon_*.png").Should().NotBeEmpty("ribbon icons should not depend on sprite export");
            content.Should().Contain($"{Path.GetFileName(assetsDir)}/item_{pk.HeldItem}.png");
            content.Should().Contain("ribbon_");
            content.Should().NotContain($"{Path.GetFileName(assetsDir)}/{pk.Species}_{pk.PID:X8}.png", "sprite markdown should stay disabled");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    /// <summary>
    /// Tests DOCX export embeds sprite, item, and ribbon image media.
    /// 测试 DOCX 导出会内嵌精灵图、道具图和缎带图媒体资源。
    /// </summary>
    [Fact]
    public void GenerateReport_DOCX_WithImages_EmbedsMediaFiles()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeBasicInfo = true,
                IncludeSprite = true,
                IncludeRibbons = true,
                ExportMarkdown = false,
                ExportDOCX = true,
                LanguageId = 2
            };

            var generator = new BoxReportGenerator(options, tempDir);
            var pk = CreateDecoratedTestPikachu();
            var result = generator.GenerateReport(new List<PKM> { pk }, CreateBlankSave());

            var docxPath = result.GeneratedFiles.Single(f => f.EndsWith(".docx"));
            using var archive = ZipFile.OpenRead(docxPath);
            var mediaEntries = archive.Entries.Where(z => z.FullName.StartsWith("word/media/image", StringComparison.OrdinalIgnoreCase)).ToList();
            mediaEntries.Should().HaveCountGreaterThanOrEqualTo(3, "sprite, held item, and at least one ribbon image should be embedded");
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
            content.Should().Contain("Save Summary");
            content.Should().Contain("Pokemon Count");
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
            content.Should().Contain("Legality:");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void GenerateReport_DOCX_UsesStructuredSummaryAndEntryLayout()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeSummary = true,
                IncludeBasicInfo = true,
                IncludeMoves = true,
                IncludeSprite = false,
                IncludeLegalityReport = false,
                ExportMarkdown = false,
                ExportPDF = false,
                ExportDOCX = true,
                LanguageId = 9,
            };

            var generator = new BoxReportGenerator(options, tempDir);
            var result = generator.GenerateReport([CreateTestPikachu()], CreateBlankSave());
            var docxPath = result.GeneratedFiles.Single(f => f.EndsWith(".docx"));
            var documentXml = ReadZipEntryText(docxPath, "word/document.xml");
            var stylesXml = ReadZipEntryText(docxPath, "word/styles.xml");

            var document = XDocument.Parse(documentXml);
            document.Root.Should().NotBeNull();
            documentXml.Should().Contain("w:tblLayout w:type=\"fixed\"");
            documentXml.Should().Contain("w:pgSz w:w=\"11906\" w:h=\"16838\"");
            documentXml.Should().Contain("Pikachu");
            documentXml.Should().Contain("存档摘要");
            stylesXml.Should().Contain("Microsoft YaHei");
            stylesXml.Should().Contain("Heading2");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void GenerateReport_Excel_UsesFrozenStyledDataSheetAndCompleteFields()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"BoxReport_Test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var options = new BoxReportOptions
            {
                IncludeSummary = true,
                IncludeBasicInfo = true,
                IncludeMoves = true,
                IncludeSprite = false,
                IncludeLegalityReport = true,
                ExportMarkdown = false,
                ExportPDF = false,
                ExportDOCX = false,
                ExportExcel = true,
                AdvancedFields = ReportAdvancedFields.Identity,
                LanguageId = 9,
            };

            var generator = new BoxReportGenerator(options, tempDir);
            var result = generator.GenerateReport([CreateTestPikachu()], CreateBlankSave());
            var xlsxPath = result.GeneratedFiles.Single(f => f.EndsWith(".xlsx"));
            var sheetXml = ReadZipEntryText(xlsxPath, "xl/worksheets/sheet1.xml");
            var summaryXml = ReadZipEntryText(xlsxPath, "xl/worksheets/sheet2.xml");
            var sharedStringsXml = ReadZipEntryText(xlsxPath, "xl/sharedStrings.xml");
            var stylesXml = ReadZipEntryText(xlsxPath, "xl/styles.xml");

            XDocument.Parse(sheetXml).Root.Should().NotBeNull();
            XDocument.Parse(summaryXml).Root.Should().NotBeNull();
            sheetXml.Should().Contain("state=\"frozen\"");
            sheetXml.Should().Contain("<autoFilter");
            sharedStringsXml.Should().Contain("HOME追踪码");
            sharedStringsXml.Should().Contain("回忆技能");
            summaryXml.Should().Contain("A1:D1");
            stylesXml.Should().Contain("FF1F4E78");
            stylesXml.Should().Contain("wrapText=\"1\"");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void GenerateReport_OfficePackages_ReuseImageRelationshipsWithoutReusingDrawingIds()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportPDF = false, ExportDOCX = true, ExportExcel = true,
                ExcelIncludeImages = true, IncludeSprite = true, IncludeSummary = false,
                IncludeBasicInfo = false, IncludeMoves = false, IncludeRibbons = false,
                IncludeGameSpecific = false, IncludeLegalityReport = false,
                LanguageId = 2,
            };
            var result = new BoxReportGenerator(options, directory.FullName)
                .GenerateReport([CreateTestPikachu(), CreateTestPikachu(), CreateTestPikachu()], CreateBlankSave());

            XNamespace rel = "http://schemas.openxmlformats.org/package/2006/relationships";
            XNamespace embed = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            XNamespace drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
            XNamespace word = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
            XNamespace sheet = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";

            foreach (var isWord in new[] { true, false })
            {
                var path = result.GeneratedFiles.Single(f => f.EndsWith(isWord ? ".docx" : ".xlsx", StringComparison.OrdinalIgnoreCase));
                var relPath = isWord ? "word/_rels/document.xml.rels" : "xl/drawings/_rels/drawing1.xml.rels";
                var xmlPath = isWord ? "word/document.xml" : "xl/drawings/drawing1.xml";
                var mediaPrefix = isWord ? "word/media/" : "xl/media/";
                var relations = XDocument.Parse(ReadZipEntryText(path, relPath)).Descendants(rel + "Relationship")
                    .Where(e => ((string?)e.Attribute("Type"))?.EndsWith("/image", StringComparison.Ordinal) == true).ToArray();
                relations.Should().ContainSingle();
                var xml = XDocument.Parse(ReadZipEntryText(path, xmlPath));
                var embeds = xml.Descendants(drawing + "blip").Select(e => (string?)e.Attribute(embed + "embed")).ToArray();
                embeds.Should().HaveCount(3).And.OnlyContain(id => id == (string?)relations[0].Attribute("Id"));
                var drawingIds = xml.Descendants(isWord ? word + "docPr" : sheet + "cNvPr")
                    .Select(e => (string?)e.Attribute("id")).ToArray();
                drawingIds.Should().HaveCount(3).And.OnlyHaveUniqueItems();
                using var archive = ZipFile.OpenRead(path);
                archive.Entries.Count(e => e.FullName.StartsWith(mediaPrefix, StringComparison.Ordinal)).Should().Be(1);
            }
        }
        finally
        {
            directory.Delete(true);
        }
    }

    private static string GetExpectedCharacteristic(PKM pk, int languageId)
    {
        var index = pk.Characteristic;
        if (index < 0)
            return "";

        var strings = GameInfo.GetStrings(BoxReportGenerator.GetLanguageCode(languageId));
        return index < strings.characteristics.Length ? strings.characteristics[index] : "";
    }

    private static string ReadZipEntryText(string archivePath, string entryName)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        var entry = archive.GetEntry(entryName);
        entry.Should().NotBeNull();
        using var reader = new StreamReader(entry!.Open());
        return reader.ReadToEnd();
    }

    private static void AssertZipContains(string archivePath, params string[] entryNames)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        foreach (var entryName in entryNames)
        {
            var entry = archive.GetEntry(entryName);
            entry.Should().NotBeNull($"{archivePath} should contain {entryName}");
            if (entryName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            {
                using var reader = new StreamReader(entry!.Open());
                XDocument.Parse(reader.ReadToEnd()).Root.Should().NotBeNull();
            }
        }
    }

    private static string FormatOpenXmlErrors(string format, IReadOnlyCollection<ValidationErrorInfo> errors) =>
        $"{format} package should pass Open XML validation: {string.Join("; ", errors.Select(error => error.Description))}";
}
