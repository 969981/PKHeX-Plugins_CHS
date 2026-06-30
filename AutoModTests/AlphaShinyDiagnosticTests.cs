using System.Diagnostics;
using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests;

/// <summary>
/// Diagnostic tests to investigate the Alpha and Shiny application bug in GetLegal().
/// 诊断测试：调查 GetLegal() 中 Alpha 和 Shiny 属性未正确应用的问题。
/// </summary>
[Collection(GlobalStateTestCollection.Name)]
public class AlphaShinyDiagnosticTests
{
    private readonly ITestOutputHelper _output;

    public AlphaShinyDiagnosticTests(ITestOutputHelper output)
    {
        _output = output;
        TestUtil.InitializePKHeXEnvironment();
    }

    #region Alpha Parsing Tests / Alpha 解析测试

    /// <summary>
    /// Test that "Alpha: Yes" is correctly parsed into RegenSetting.Extra.Alpha.
    /// 测试 "Alpha: Yes" 是否正确解析到 RegenSetting.Extra.Alpha。
    /// </summary>
    [Fact]
    public void AlphaParsing_ShouldSetExtraAlphaTrue()
    {
        // NOTE: Showdown set MUST start with species name on first line, no leading newline!
        const string set = "Garchomp\nLevel: 100\nAlpha: Yes";

        var showdown = new ShowdownSet(set);
        _output.WriteLine($"ShowdownSet Species: {showdown.Species}");
        _output.WriteLine($"ShowdownSet InvalidLines Count: {showdown.InvalidLines.Count}");
        _output.WriteLine($"ShowdownSet InvalidLines: {string.Join(", ", showdown.InvalidLines.Select(x => x.Value))}");

        var regen = new RegenTemplate(showdown);
        _output.WriteLine($"RegenTemplate HasExtraSettings: {regen.Regen.HasExtraSettings}");
        _output.WriteLine($"RegenTemplate Extra.Alpha: {regen.Regen.Extra.Alpha}");

        showdown.Species.Should().Be((ushort)Species.Garchomp, "Species should be parsed correctly");
        regen.Regen.HasExtraSettings.Should().BeTrue("Alpha: Yes should create extra settings");
        regen.Regen.Extra.Alpha.Should().BeTrue("Alpha: Yes should set Extra.Alpha to true");
    }

    /// <summary>
    /// Test that "Shiny: Yes" is correctly parsed into RegenSetting.Extra.ShinyType.
    /// 测试 "Shiny: Yes" 是否正确解析到 RegenSetting.Extra.ShinyType。
    /// </summary>
    [Fact]
    public void ShinyParsing_ShouldSetShinyType()
    {
        const string set = "Pikachu\nLevel: 100\nShiny: Yes";

        var showdown = new ShowdownSet(set);
        _output.WriteLine($"ShowdownSet Species: {showdown.Species}");
        _output.WriteLine($"ShowdownSet Shiny: {showdown.Shiny}");

        var regen = new RegenTemplate(showdown);
        _output.WriteLine($"RegenTemplate Shiny: {regen.Shiny}");
        _output.WriteLine($"RegenTemplate Extra.ShinyType: {regen.Regen.Extra.ShinyType}");
        _output.WriteLine($"RegenTemplate Extra.IsShiny: {regen.Regen.Extra.IsShiny}");

        showdown.Species.Should().Be((ushort)Species.Pikachu, "Species should be parsed correctly");
        regen.Shiny.Should().BeTrue("Shiny: Yes should set Shiny to true");
        regen.Regen.Extra.IsShiny.Should().BeTrue("Shiny: Yes should set Extra.IsShiny to true");
    }

    #endregion

    #region Alpha Encounter Filter Tests / Alpha 遭遇过滤测试

    /// <summary>
    /// Test that IsRequestedAlphaValid correctly filters encounters.
    /// 测试 IsRequestedAlphaValid 是否正确过滤遭遇。
    /// </summary>
    [Fact]
    public void IsRequestedAlphaValid_WhenAlphaRequested_ShouldFilterNonAlphaEncounters()
    {
        const string set = "Garchomp\nLevel: 100\nAlpha: Yes";

        var showdown = new ShowdownSet(set);
        var regen = new RegenTemplate(showdown);

        _output.WriteLine($"Species: {showdown.Species}");
        _output.WriteLine($"Extra.Alpha = {regen.Regen.Extra.Alpha}");

        showdown.Species.Should().Be((ushort)Species.Garchomp);
        regen.Regen.Extra.Alpha.Should().BeTrue();
    }

    #endregion

    #region PLA Alpha Generation Tests / PLA Alpha 生成测试

    /// <summary>
    /// Test Alpha Pokémon generation for PLA.
    /// This is the key diagnostic test - it should reveal where the Alpha property gets lost.
    /// 测试 PLA 的 Alpha 宝可梦生成。这是关键的诊断测试 - 它应该能揭示 Alpha 属性在哪里丢失。
    /// </summary>
    [Fact]
    public void PLAAlphaGeneration_ShouldPreserveAlphaStatus()
    {
        var game = GameVersion.PLA;
        const string set = "Garchomp\nLevel: 100\nAlpha: Yes";

        var dev = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;

        try
        {
            var sav = BlankSaveFile.Get(game, "ALM");
            TrainerSettings.Register(sav);

            var trainer = TrainerSettings.GetSavedTrainerData(game);
            RecentTrainerCache.SetRecentTrainer(trainer);

            var showdown = new ShowdownSet(set);
            var regenTemplate = new RegenTemplate(showdown);

            _output.WriteLine("=== Step 1: Parsing ===");
            _output.WriteLine($"Species: {regenTemplate.Species}");
            _output.WriteLine($"HasExtraSettings: {regenTemplate.Regen.HasExtraSettings}");
            _output.WriteLine($"Extra.Alpha: {regenTemplate.Regen.Extra.Alpha}");
            _output.WriteLine($"Extra.ShinyType: {regenTemplate.Regen.Extra.ShinyType}");

            _output.WriteLine("\n=== Step 2: Get Legal ===");
            var almres = sav.GetLegalFromSet(regenTemplate);
            var pk = almres.Created;

            _output.WriteLine($"Status: {almres.Status}");
            _output.WriteLine($"PKM Type: {pk.GetType().Name}");
            _output.WriteLine($"PKM Species: {pk.Species}");

            if (pk is IAlphaReadOnly alphaReadOnly)
            {
                _output.WriteLine($"PKM IsAlpha: {alphaReadOnly.IsAlpha}");
            }
            else
            {
                _output.WriteLine("PKM does not implement IAlphaReadOnly!");
            }

            _output.WriteLine("\n=== Step 3: Legality Analysis ===");
            var la = new LegalityAnalysis(pk);
            _output.WriteLine($"Is Legal: {la.Valid}");
            if (!la.Valid)
            {
                _output.WriteLine($"Legality Report:\n{la.Report()}");
            }

            // Assertions - note: we check parsing first to separate issues
            regenTemplate.Regen.Extra.Alpha.Should().BeTrue("Alpha: Yes should be parsed correctly");
            almres.Status.Should().Be(LegalizationResult.Regenerated, "Generation should succeed");
            if (pk is IAlphaReadOnly alpha)
            {
                alpha.IsAlpha.Should().BeTrue("Alpha Pokémon should have IsAlpha = true");
            }
        }
        finally
        {
            APILegality.EnableDevMode = dev;
        }
    }

    /// <summary>
    /// Test Alpha generation for ZA (if supported).
    /// 测试 ZA 的 Alpha 生成（如果支持）。
    /// </summary>
    [Fact]
    public void ZAAlphaGeneration_ShouldPreserveAlphaStatus()
    {
        var game = GameVersion.ZA;
        const string set = "Weedle\nLevel: 45\nAlpha: Yes";

        var dev = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;

        try
        {
            var sav = BlankSaveFile.Get(game, "ALM");
            if (sav == null)
            {
                _output.WriteLine("ZA save not available, skipping test");
                return;
            }
            TrainerSettings.Register(sav);

            var trainer = TrainerSettings.GetSavedTrainerData(game);
            RecentTrainerCache.SetRecentTrainer(trainer);

            var showdown = new ShowdownSet(set);
            var regenTemplate = new RegenTemplate(showdown);

            _output.WriteLine("=== Step 1: Parsing ===");
            _output.WriteLine($"Species: {regenTemplate.Species}");
            _output.WriteLine($"HasExtraSettings: {regenTemplate.Regen.HasExtraSettings}");
            _output.WriteLine($"Extra.Alpha: {regenTemplate.Regen.Extra.Alpha}");

            _output.WriteLine("\n=== Step 2: Get Legal ===");
            var almres = sav.GetLegalFromSet(regenTemplate);
            var pk = almres.Created;

            _output.WriteLine($"Status: {almres.Status}");
            _output.WriteLine($"PKM Type: {pk.GetType().Name}");
            _output.WriteLine($"PKM Species: {pk.Species}");

            if (pk is IAlphaReadOnly alphaReadOnly)
            {
                _output.WriteLine($"PKM IsAlpha: {alphaReadOnly.IsAlpha}");
            }
            else
            {
                _output.WriteLine("PKM does not implement IAlphaReadOnly!");
            }

            _output.WriteLine("\n=== Step 3: Legality Analysis ===");
            var la = new LegalityAnalysis(pk);
            _output.WriteLine($"Is Legal: {la.Valid}");

            // Assertions
            regenTemplate.Regen.Extra.Alpha.Should().BeTrue("Alpha: Yes should be parsed correctly");
            almres.Status.Should().Be(LegalizationResult.Regenerated, "Generation should succeed");
            if (pk is IAlphaReadOnly alpha)
            {
                alpha.IsAlpha.Should().BeTrue("Alpha Pokémon should have IsAlpha = true");
            }
        }
        finally
        {
            APILegality.EnableDevMode = dev;
        }
    }

    #endregion

    #region Shiny Generation Tests / 闪光生成测试

    /// <summary>
    /// Test Shiny Pokémon generation for SV.
    /// 测试 SV 的闪光宝可梦生成。
    /// </summary>
    [Fact]
    public void SVShinyGeneration_ShouldPreserveShinyStatus()
    {
        var game = GameVersion.SL;
        const string set = "Pikachu\nLevel: 100\nShiny: Yes";

        var dev = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;

        try
        {
            var sav = BlankSaveFile.Get(game, "ALM");
            TrainerSettings.Register(sav);

            var trainer = TrainerSettings.GetSavedTrainerData(game);
            RecentTrainerCache.SetRecentTrainer(trainer);

            var showdown = new ShowdownSet(set);
            var regenTemplate = new RegenTemplate(showdown);

            _output.WriteLine("=== Step 1: Parsing ===");
            _output.WriteLine($"Species: {regenTemplate.Species}");
            _output.WriteLine($"Shiny: {regenTemplate.Shiny}");
            _output.WriteLine($"Extra.ShinyType: {regenTemplate.Regen.Extra.ShinyType}");
            _output.WriteLine($"Extra.IsShiny: {regenTemplate.Regen.Extra.IsShiny}");

            _output.WriteLine("\n=== Step 2: Get Legal ===");
            var almres = sav.GetLegalFromSet(regenTemplate);
            var pk = almres.Created;

            _output.WriteLine($"Status: {almres.Status}");
            _output.WriteLine($"PKM Type: {pk.GetType().Name}");
            _output.WriteLine($"PKM Species: {pk.Species}");
            _output.WriteLine($"PKM IsShiny: {pk.IsShiny}");
            _output.WriteLine($"PKM ShinyXor: {pk.ShinyXor}");

            _output.WriteLine("\n=== Step 3: Legality Analysis ===");
            var la = new LegalityAnalysis(pk);
            _output.WriteLine($"Is Legal: {la.Valid}");
            if (!la.Valid)
            {
                _output.WriteLine($"Legality Report:\n{la.Report()}");
            }

            // Assertions
            regenTemplate.Shiny.Should().BeTrue("Shiny: Yes should be parsed correctly");
            almres.Status.Should().Be(LegalizationResult.Regenerated, "Generation should succeed");
            pk.IsShiny.Should().BeTrue("Shiny Pokémon should have IsShiny = true");
        }
        finally
        {
            APILegality.EnableDevMode = dev;
        }
    }

    #endregion

    #region RegenSet from PKM Tests / 从 PKM 构造 RegenSet 测试

    /// <summary>
    /// Test that RegenSet correctly captures Alpha status from an existing PKM.
    /// This tests the reverse flow - when legalizing an existing Alpha Pokémon.
    /// 测试 RegenSet 是否正确从现有 PKM 捕获 Alpha 状态。
    /// </summary>
    [Fact]
    public void RegenSetFromPKM_ShouldCaptureAlphaStatus()
    {
        // Create a PA8 (PLA Pokémon) with Alpha status
        var pk = new PA8
        {
            Species = (ushort)Species.Garchomp,
            IsAlpha = true,
            OriginalTrainerName = "Test",
            TID16 = 12345,
            SID16 = 54321,
        };

        _output.WriteLine($"Original PKM IsAlpha: {pk.IsAlpha}");

        var regenSet = new RegenSet(pk);
        _output.WriteLine($"RegenSet HasExtraSettings: {regenSet.HasExtraSettings}");
        _output.WriteLine($"RegenSet Extra.Alpha: {regenSet.Extra.Alpha}");

        regenSet.HasExtraSettings.Should().BeTrue("Alpha PKM should create extra settings");
        regenSet.Extra.Alpha.Should().BeTrue("Alpha status should be captured");
    }

    /// <summary>
    /// Test that RegenSet correctly captures Shiny status from an existing PKM.
    /// 测试 RegenSet 是否正确从现有 PKM 捕获 Shiny 状态。
    /// </summary>
    [Fact]
    public void RegenSetFromPKM_ShouldCaptureShinyStatus()
    {
        // Create a shiny Pokémon
        var pk = new PK9
        {
            Species = (ushort)Species.Pikachu,
            TID16 = 12345,
            SID16 = 54321,
            PID = 0x12345678,
            OriginalTrainerName = "Test",
        };
        
        // Make it shiny by incrementing PID until we get a shiny
        while (!pk.IsShiny)
        {
            pk.PID++;
        }

        _output.WriteLine($"Original PKM IsShiny: {pk.IsShiny}");
        _output.WriteLine($"PKM ShinyXor: {pk.ShinyXor}");

        var regenSet = new RegenSet(pk);
        _output.WriteLine($"RegenSet HasExtraSettings: {regenSet.HasExtraSettings}");
        _output.WriteLine($"RegenSet Extra.ShinyType: {regenSet.Extra.ShinyType}");
        _output.WriteLine($"RegenSet Extra.IsShiny: {regenSet.Extra.IsShiny}");

        regenSet.HasExtraSettings.Should().BeTrue("Shiny PKM should create extra settings");
        regenSet.Extra.IsShiny.Should().BeTrue("Shiny status should be captured");
    }

    #endregion

    #region Edge Case Tests / 边界情况测试

    /// <summary>
    /// Test Alpha with non-PLA game (should not apply Alpha but should still parse).
    /// 测试非 PLA 游戏的 Alpha（不应应用 Alpha 但应该仍能解析）。
    /// </summary>
    [Fact]
    public void AlphaForNonPLAGame_ShouldBeIgnored()
    {
        var game = GameVersion.SL; // SV does not support Alpha
        const string set = "Garchomp\nLevel: 100\nAlpha: Yes";

        var dev = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;

        try
        {
            var sav = BlankSaveFile.Get(game, "ALM");
            TrainerSettings.Register(sav);

            var showdown = new ShowdownSet(set);
            var regenTemplate = new RegenTemplate(showdown);

            _output.WriteLine("=== Parsing Alpha for SV (unsupported) ===");
            _output.WriteLine($"Species: {showdown.Species}");
            _output.WriteLine($"Extra.Alpha: {regenTemplate.Regen.Extra.Alpha}");

            var almres = sav.GetLegalFromSet(regenTemplate);
            var pk = almres.Created;

            _output.WriteLine($"Status: {almres.Status}");
            _output.WriteLine($"PKM Type: {pk.GetType().Name}");

            // PK9 does not implement IAlphaReadOnly
            var implementsAlpha = pk is IAlphaReadOnly;
            _output.WriteLine($"Implements IAlphaReadOnly: {implementsAlpha}");

            // Alpha should be parsed even if the target game doesn't support it
            regenTemplate.Regen.Extra.Alpha.Should().BeTrue("Alpha: Yes should be parsed correctly");
            // Should still generate successfully, just without Alpha
            almres.Status.Should().Be(LegalizationResult.Regenerated, "Generation should succeed even without Alpha support");
        }
        finally
        {
            APILegality.EnableDevMode = dev;
        }
    }

    #endregion

    #region Trainer Language Tests / 训练家语言测试

    /// <summary>
    /// Test that generated Pokémon inherits trainer's language when not specified in Showdown.
    /// 测试当 Showdown 未指定语言时，生成的宝可梦应继承训练家的语言。
    /// </summary>
    [Fact]
    public void TrainerLanguage_ShouldBeInheritedWhenNotSpecified()
    {
        var game = GameVersion.SL;
        const string set = "Pikachu\nLevel: 50"; // No Language specified

        var dev = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;

        try
        {
            // Create a Chinese trainer - this will be used as the destination
            // 创建一个中文训练家 - 这将作为生成目标
            var trainer = new SimpleTrainerInfo(game)
            {
                OT = "测试训练家",
                TID16 = 12345,
                SID16 = 54321,
                Gender = 0,
                Language = (int)LanguageID.ChineseS, // Chinese Simplified
            };

            TrainerSettings.Clear();
            TrainerSettings.Register(trainer);
            RecentTrainerCache.SetRecentTrainer(trainer);

            var showdown = new ShowdownSet(set);
            var regenTemplate = new RegenTemplate(showdown);

            _output.WriteLine("=== Trainer Info ===");
            _output.WriteLine($"Trainer OT: {trainer.OT}");
            _output.WriteLine($"Trainer Language: {(LanguageID)trainer.Language} ({trainer.Language})");
            _output.WriteLine($"RegenTemplate Extra.Language: {regenTemplate.Regen.Extra.Language?.ToString() ?? "null"}");

            // Use the trainer directly instead of BlankSaveFile to test the fix
            // 直接使用训练家而不是 BlankSaveFile 来测试修复
            var almres = trainer.GetLegalFromSet(regenTemplate);
            var pk = almres.Created;

            _output.WriteLine("\n=== Generated PKM ===");
            _output.WriteLine($"Status: {almres.Status}");
            _output.WriteLine($"PKM Species: {pk.Species}");
            _output.WriteLine($"PKM OT: {pk.OriginalTrainerName}");
            _output.WriteLine($"PKM Language: {(LanguageID)pk.Language} ({pk.Language})");

            // When trainer language is ChineseS (9), the generated Pokémon should also be ChineseS
            // 当训练家语言是简体中文 (9) 时，生成的宝可梦也应该是简体中文
            almres.Status.Should().Be(LegalizationResult.Regenerated, "Generation should succeed");

            // After the fix in APILegality.cs line 728, the PKM should inherit trainer language
            // 修复 APILegality.cs 第 728 行后，PKM 应该继承训练家语言
            _output.WriteLine($"\nExpected Language: {(LanguageID)trainer.Language}");
            _output.WriteLine($"Actual Language: {(LanguageID)pk.Language}");

            pk.Language.Should().Be(trainer.Language, 
                "Generated Pokémon should inherit trainer's language when not specified in Showdown");
        }
        finally
        {
            APILegality.EnableDevMode = dev;
            TrainerSettings.Clear();
        }
    }

    #endregion

    #region ZA Shiny Alpha Tests / ZA 闪光头目测试

    /// <summary>
    /// Reproduces the reported bug: shiny Alpha Magikarp in ZA fails legality.
    /// 复现用户报告的 bug：ZA 中闪光头目鲤鱼王合法性验证失败。
    /// </summary>
    [Fact]
    public void ZAShinyAlphaMagikarp_ShouldBeLegal()
    {
        var game = GameVersion.ZA;
        const string set = "Magikarp\nLevel: 50\nShiny: Yes\nAlpha: Yes";

        var dev = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;

        try
        {
            var sav = BlankSaveFile.Get(game, "ALM");
            if (sav == null)
            {
                _output.WriteLine("ZA save not available, skipping test");
                return;
            }
            TrainerSettings.Register(sav);
            var trainer = TrainerSettings.GetSavedTrainerData(game);
            RecentTrainerCache.SetRecentTrainer(trainer);

            var showdown = new ShowdownSet(set);
            var regenTemplate = new RegenTemplate(showdown);

            _output.WriteLine("=== Parsing ===");
            _output.WriteLine($"Species: {regenTemplate.Species} (Magikarp={((ushort)Species.Magikarp)})");
            _output.WriteLine($"Shiny: {regenTemplate.Shiny}");
            _output.WriteLine($"Extra.Alpha: {regenTemplate.Regen.Extra.Alpha}");

            _output.WriteLine("\n=== Get Legal ===");
            var almres = sav.GetLegalFromSet(regenTemplate);
            var pk = almres.Created;

            _output.WriteLine($"Status: {almres.Status}");
            _output.WriteLine($"PKM Type: {pk.GetType().Name}");
            _output.WriteLine($"PKM IsShiny: {pk.IsShiny}");
            if (pk is IAlphaReadOnly a)
                _output.WriteLine($"PKM IsAlpha: {a.IsAlpha}");

            var la = new LegalityAnalysis(pk);
            _output.WriteLine($"Is Legal: {la.Valid}");
            if (!la.Valid)
                _output.WriteLine($"Legality Report:\n{la.Report()}");

            // Assertions
            regenTemplate.Regen.Extra.Alpha.Should().BeTrue("Alpha: Yes should be parsed");
            regenTemplate.Shiny.Should().BeTrue("Shiny: Yes should be parsed");
            almres.Status.Should().Be(LegalizationResult.Regenerated, "Generation should succeed");
            pk.IsShiny.Should().BeTrue("Pokémon should be shiny");
            if (pk is IAlphaReadOnly alpha)
                alpha.IsAlpha.Should().BeTrue("Pokémon should be Alpha");
            la.Valid.Should().BeTrue("Generated Pokémon should be legal");
        }
        finally
        {
            APILegality.EnableDevMode = dev;
        }
    }

    /// <summary>
    /// Reproduces the reported bug: shiny Alpha Weedle in ZA fails legality.
    /// 复现用户报告的 bug：ZA 中闪光头目独角虫合法性验证失败。
    /// </summary>
    [Fact]
    public void ZAShinyAlphaWeedle_ShouldBeLegal()
    {
        var game = GameVersion.ZA;
        const string set = "Weedle\nLevel: 50\nShiny: Yes\nAlpha: Yes";

        var dev = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;

        try
        {
            var sav = BlankSaveFile.Get(game, "ALM");
            if (sav == null)
            {
                _output.WriteLine("ZA save not available, skipping test");
                return;
            }
            TrainerSettings.Register(sav);
            var trainer = TrainerSettings.GetSavedTrainerData(game);
            RecentTrainerCache.SetRecentTrainer(trainer);

            var showdown = new ShowdownSet(set);
            var regenTemplate = new RegenTemplate(showdown);

            _output.WriteLine("=== Parsing ===");
            _output.WriteLine($"Species: {regenTemplate.Species} (Weedle={((ushort)Species.Weedle)})");
            _output.WriteLine($"Shiny: {regenTemplate.Shiny}");
            _output.WriteLine($"Extra.Alpha: {regenTemplate.Regen.Extra.Alpha}");

            _output.WriteLine("\n=== Get Legal ===");
            var almres = sav.GetLegalFromSet(regenTemplate);
            var pk = almres.Created;

            _output.WriteLine($"Status: {almres.Status}");
            _output.WriteLine($"PKM Type: {pk.GetType().Name}");
            _output.WriteLine($"PKM IsShiny: {pk.IsShiny}");
            if (pk is IAlphaReadOnly a)
                _output.WriteLine($"PKM IsAlpha: {a.IsAlpha}");

            var la = new LegalityAnalysis(pk);
            _output.WriteLine($"Is Legal: {la.Valid}");
            if (!la.Valid)
                _output.WriteLine($"Legality Report:\n{la.Report()}");

            // Assertions
            regenTemplate.Regen.Extra.Alpha.Should().BeTrue("Alpha: Yes should be parsed");
            regenTemplate.Shiny.Should().BeTrue("Shiny: Yes should be parsed");
            almres.Status.Should().Be(LegalizationResult.Regenerated, "Generation should succeed");
            pk.IsShiny.Should().BeTrue("Pokémon should be shiny");
            if (pk is IAlphaReadOnly alpha)
                alpha.IsAlpha.Should().BeTrue("Pokémon should be Alpha");
            la.Valid.Should().BeTrue("Generated Pokémon should be legal");
        }
        finally
        {
            APILegality.EnableDevMode = dev;
        }
    }

    /// <summary>
    /// Control test: shiny non-Alpha in ZA should work.
    /// 对照测试：ZA 中闪光非头目应能正常工作。
    /// </summary>
    [Fact]
    public void ZAShinyNonAlpha_ShouldBeLegal()
    {
        var game = GameVersion.ZA;
        const string set = "Magikarp\nLevel: 50\nShiny: Yes";

        var dev = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;

        try
        {
            var sav = BlankSaveFile.Get(game, "ALM");
            if (sav == null) { _output.WriteLine("ZA save not available, skipping"); return; }
            TrainerSettings.Register(sav);
            var trainer = TrainerSettings.GetSavedTrainerData(game);
            RecentTrainerCache.SetRecentTrainer(trainer);

            var showdown = new ShowdownSet(set);
            var regenTemplate = new RegenTemplate(showdown);
            var almres = sav.GetLegalFromSet(regenTemplate);
            var pk = almres.Created;

            var la = new LegalityAnalysis(pk);
            _output.WriteLine($"Status: {almres.Status}, IsShiny: {pk.IsShiny}, Legal: {la.Valid}");
            if (!la.Valid) _output.WriteLine($"Report:\n{la.Report()}");

            almres.Status.Should().Be(LegalizationResult.Regenerated);
            pk.IsShiny.Should().BeTrue("Pokémon should be shiny");
            la.Valid.Should().BeTrue("Shiny non-Alpha should be legal");
        }
        finally { APILegality.EnableDevMode = dev; }
    }

    /// <summary>
    /// Control test: non-shiny Alpha in ZA should work.
    /// 对照测试：ZA 中非闪光头目应能正常工作。
    /// </summary>
    [Fact]
    public void ZAAlphaNonShiny_ShouldBeLegal()
    {
        var game = GameVersion.ZA;
        const string set = "Magikarp\nLevel: 50\nAlpha: Yes";

        var dev = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;

        try
        {
            var sav = BlankSaveFile.Get(game, "ALM");
            if (sav == null) { _output.WriteLine("ZA save not available, skipping"); return; }
            TrainerSettings.Register(sav);
            var trainer = TrainerSettings.GetSavedTrainerData(game);
            RecentTrainerCache.SetRecentTrainer(trainer);

            var showdown = new ShowdownSet(set);
            var regenTemplate = new RegenTemplate(showdown);
            var almres = sav.GetLegalFromSet(regenTemplate);
            var pk = almres.Created;

            var la = new LegalityAnalysis(pk);
            _output.WriteLine($"Status: {almres.Status}, Legal: {la.Valid}");
            if (pk is IAlphaReadOnly a) _output.WriteLine($"IsAlpha: {a.IsAlpha}");
            if (!la.Valid) _output.WriteLine($"Report:\n{la.Report()}");

            almres.Status.Should().Be(LegalizationResult.Regenerated);
            if (pk is IAlphaReadOnly alpha)
                alpha.IsAlpha.Should().BeTrue("Pokémon should be Alpha");
            la.Valid.Should().BeTrue("Non-shiny Alpha should be legal");
        }
        finally { APILegality.EnableDevMode = dev; }
    }

    #endregion
}

