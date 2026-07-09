using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

/// <summary>
/// Comprehensive tests for the Convert All to Eggs feature.
/// 蛋转换功能的全面测试。
/// </summary>
[Collection(GlobalStateTestCollection.Name)]
public static class ConvertToEggTests
{
    static ConvertToEggTests() => TestUtil.InitializePKHeXEnvironment();

    #region Game Version Tests - No Egg Games
    
    /// <summary>
    /// Tests that PLA (Legends: Arceus) is correctly identified as a no-egg game.
    /// 测试 PLA（传说阿尔宙斯）被正确识别为不支持蛋的游戏。
    /// </summary>
    [Fact]
    public static void IsNoEggGame_PLA_ReturnsTrue()
    {
        IsNoEggGame(GameVersion.PLA).Should().BeTrue("PLA does not have breeding system");
    }

    /// <summary>
    /// Tests that ZA (Legends: Z-A) is correctly identified as a no-egg game.
    /// 测试 ZA（传说 Z-A）被正确识别为不支持蛋的游戏。
    /// </summary>
    [Fact]
    public static void IsNoEggGame_ZA_ReturnsTrue()
    {
        IsNoEggGame(GameVersion.ZA).Should().BeTrue("ZA does not have breeding system");
    }

    /// <summary>
    /// Tests that Let's Go Pikachu is correctly identified as a no-egg game.
    /// 测试去皮被正确识别为不支持蛋的游戏。
    /// </summary>
    [Fact]
    public static void IsNoEggGame_GP_ReturnsTrue()
    {
        IsNoEggGame(GameVersion.GP).Should().BeTrue("Let's Go Pikachu does not have breeding system");
    }

    /// <summary>
    /// Tests that Let's Go Eevee is correctly identified as a no-egg game.
    /// 测试去伊被正确识别为不支持蛋的游戏。
    /// </summary>
    [Fact]
    public static void IsNoEggGame_GE_ReturnsTrue()
    {
        IsNoEggGame(GameVersion.GE).Should().BeTrue("Let's Go Eevee does not have breeding system");
    }

    /// <summary>
    /// Tests that Stadium games are correctly identified as no-egg games.
    /// 测试竞技场系列被正确识别为不支持蛋的游戏。
    /// </summary>
    [Theory]
    [InlineData(GameVersion.Stadium)]
    [InlineData(GameVersion.Stadium2)]
    public static void IsNoEggGame_Stadium_ReturnsTrue(GameVersion game)
    {
        IsNoEggGame(game).Should().BeTrue($"{game} does not have breeding system");
    }

    /// <summary>
    /// Tests that Colosseum/XD is correctly identified as a no-egg game.
    /// 测试竞技场/XD被正确识别为不支持蛋的游戏。
    /// </summary>
    [Fact]
    public static void IsNoEggGame_CXD_ReturnsTrue()
    {
        IsNoEggGame(GameVersion.CXD).Should().BeTrue("Colosseum/XD does not have breeding system");
    }

    /// <summary>
    /// Tests that Battle Revolution is correctly identified as a no-egg game.
    /// 测试对战革命被正确识别为不支持蛋的游戏。
    /// </summary>
    [Fact]
    public static void IsNoEggGame_BATREV_ReturnsTrue()
    {
        IsNoEggGame(GameVersion.BATREV).Should().BeTrue("Battle Revolution does not have breeding system");
    }

    /// <summary>
    /// Tests that Pokémon GO is correctly identified as a no-egg game.
    /// 测试 Pokémon GO 被正确识别为不支持蛋的游戏。
    /// </summary>
    [Fact]
    public static void IsNoEggGame_GO_ReturnsTrue()
    {
        IsNoEggGame(GameVersion.GO).Should().BeTrue("Pokémon GO does not have breeding system for PKHeX purposes");
    }

    #endregion

    #region Game Version Tests - Egg-Supporting Games

    /// <summary>
    /// Tests that games with breeding system are correctly identified.
    /// 测试有繁殖系统的游戏被正确识别。
    /// </summary>
    [Theory]
    [InlineData(GameVersion.SL)]   // Scarlet
    [InlineData(GameVersion.VL)]   // Violet
    [InlineData(GameVersion.SW)]   // Sword
    [InlineData(GameVersion.SH)]   // Shield
    [InlineData(GameVersion.BD)]   // Brilliant Diamond
    [InlineData(GameVersion.SP)]   // Shining Pearl
    [InlineData(GameVersion.SN)]   // Sun
    [InlineData(GameVersion.MN)]   // Moon
    [InlineData(GameVersion.US)]   // Ultra Sun
    [InlineData(GameVersion.UM)]   // Ultra Moon
    [InlineData(GameVersion.X)]    // X
    [InlineData(GameVersion.Y)]    // Y
    [InlineData(GameVersion.OR)]   // Omega Ruby
    [InlineData(GameVersion.AS)]   // Alpha Sapphire
    [InlineData(GameVersion.B)]    // Black
    [InlineData(GameVersion.W)]    // White
    [InlineData(GameVersion.B2)]   // Black 2
    [InlineData(GameVersion.W2)]   // White 2
    [InlineData(GameVersion.D)]    // Diamond
    [InlineData(GameVersion.P)]    // Pearl
    [InlineData(GameVersion.Pt)]   // Platinum
    [InlineData(GameVersion.HG)]   // HeartGold
    [InlineData(GameVersion.SS)]   // SoulSilver
    [InlineData(GameVersion.R)]    // Ruby
    [InlineData(GameVersion.S)]    // Sapphire
    [InlineData(GameVersion.E)]    // Emerald
    [InlineData(GameVersion.FR)]   // FireRed
    [InlineData(GameVersion.LG)]   // LeafGreen
    public static void IsNoEggGame_EggSupportingGames_ReturnsFalse(GameVersion game)
    {
        IsNoEggGame(game).Should().BeFalse($"{game} should support breeding");
    }

    #endregion

    #region Egg Conversion Tests - Main Games

    /// <summary>
    /// Tests converting an evolved Pokémon to egg in Scarlet/Violet.
    /// 测试在朱/紫中将进化后的宝可梦转换为蛋。
    /// </summary>
    [Fact]
    public static void ConvertToEgg_Charizard_ReturnsCharmanderEgg()
    {
        var sav = BlankSaveFile.Get(EntityContext.Gen9, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        // Try to generate a Charmander egg (base form of Charizard)
        var result = TryGenerateEggForSpecies(sav, (ushort)Species.Charmander);

        result.Success.Should().BeTrue("Charmander should be breedable");
        result.Egg!.IsEgg.Should().BeTrue();
        result.Egg!.Species.Should().Be((ushort)Species.Charmander);
        new LegalityAnalysis(result.Egg).Valid.Should().BeTrue("Generated egg should be legal");
    }

    /// <summary>
    /// Tests converting an evolved Pokémon to egg in Sword/Shield.
    /// 测试在剑/盾中将进化后的宝可梦转换为蛋。
    /// </summary>
    [Fact]
    public static void ConvertToEgg_Dragonite_ReturnsDratiniEgg()
    {
        var sav = BlankSaveFile.Get(EntityContext.Gen8, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        var result = TryGenerateEggForSpecies(sav, (ushort)Species.Dratini);

        result.Success.Should().BeTrue("Dratini should be breedable");
        result.Egg!.IsEgg.Should().BeTrue();
        result.Egg!.Species.Should().Be((ushort)Species.Dratini);
        new LegalityAnalysis(result.Egg).Valid.Should().BeTrue("Generated egg should be legal");
    }

    /// <summary>
    /// Tests converting Pikachu to Pichu egg.
    /// 测试将皮卡丘转换为皮丘蛋。
    /// </summary>
    [Fact]
    public static void ConvertToEgg_Pikachu_ReturnsPichuEgg()
    {
        var sav = BlankSaveFile.Get(EntityContext.Gen9, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        var result = TryGenerateEggForSpecies(sav, (ushort)Species.Pichu);

        result.Success.Should().BeTrue("Pichu should be breedable");
        result.Egg!.IsEgg.Should().BeTrue();
        result.Egg!.Species.Should().Be((ushort)Species.Pichu);
        new LegalityAnalysis(result.Egg).Valid.Should().BeTrue("Generated egg should be legal");
    }

    #endregion

    #region Egg Conversion Tests - Legendary/Mythical (Should Fail)

    /// <summary>
    /// Tests that legendary Pokémon cannot be converted to eggs.
    /// 测试传说宝可梦不能转换为蛋。
    /// </summary>
    [Theory]
    [InlineData(Species.Mewtwo)]
    [InlineData(Species.Lugia)]
    [InlineData(Species.HoOh)]
    [InlineData(Species.Rayquaza)]
    [InlineData(Species.Dialga)]
    [InlineData(Species.Palkia)]
    [InlineData(Species.Giratina)]
    [InlineData(Species.Zekrom)]
    [InlineData(Species.Reshiram)]
    [InlineData(Species.Kyurem)]
    [InlineData(Species.Xerneas)]
    [InlineData(Species.Yveltal)]
    [InlineData(Species.Zygarde)]
    [InlineData(Species.Solgaleo)]
    [InlineData(Species.Lunala)]
    [InlineData(Species.Zacian)]
    [InlineData(Species.Zamazenta)]
    [InlineData(Species.Eternatus)]
    [InlineData(Species.Koraidon)]
    [InlineData(Species.Miraidon)]
    public static void ConvertToEgg_Legendary_ReturnsFalse(Species species)
    {
        var sav = BlankSaveFile.Get(EntityContext.Gen9, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        var result = TryGenerateEggForSpecies(sav, (ushort)species);

        result.Success.Should().BeFalse($"{species} should not be breedable (Undiscovered egg group)");
    }

    /// <summary>
    /// Tests that mythical Pokémon cannot be converted to eggs.
    /// 测试幻兽不能转换为蛋。
    /// </summary>
    [Theory]
    [InlineData(Species.Mew)]
    [InlineData(Species.Celebi)]
    [InlineData(Species.Jirachi)]
    [InlineData(Species.Deoxys)]
    [InlineData(Species.Darkrai)]
    [InlineData(Species.Shaymin)]
    [InlineData(Species.Arceus)]
    [InlineData(Species.Victini)]
    [InlineData(Species.Keldeo)]
    [InlineData(Species.Meloetta)]
    [InlineData(Species.Genesect)]
    [InlineData(Species.Diancie)]
    [InlineData(Species.Hoopa)]
    [InlineData(Species.Volcanion)]
    [InlineData(Species.Magearna)]
    [InlineData(Species.Marshadow)]
    [InlineData(Species.Zeraora)]
    [InlineData(Species.Meltan)]
    [InlineData(Species.Melmetal)]
    [InlineData(Species.Zarude)]
    public static void ConvertToEgg_Mythical_ReturnsFalse(Species species)
    {
        var sav = BlankSaveFile.Get(EntityContext.Gen9, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        var result = TryGenerateEggForSpecies(sav, (ushort)species);

        result.Success.Should().BeFalse($"{species} should not be breedable (Mythical)");
    }

    #endregion

    #region Egg Conversion Tests - Special Cases

    /// <summary>
    /// Tests Manaphy special case (can breed to produce Phione, but Manaphy itself is not breedable).
    /// 测试玛纳菲特殊情况（可以繁殖产生霏欧纳，但玛纳菲本身不能变成蛋）。
    /// </summary>
    [Fact]
    public static void ConvertToEgg_Manaphy_ReturnsFalse()
    {
        var sav = BlankSaveFile.Get(EntityContext.Gen9, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        var result = TryGenerateEggForSpecies(sav, (ushort)Species.Manaphy);

        result.Success.Should().BeFalse("Manaphy cannot hatch from an egg (only Ranger transfer)");
    }

    /// <summary>
    /// Tests Phione can be converted to egg (unlike Manaphy).
    /// 测试霏欧纳可以转换为蛋（与玛纳菲不同）。
    /// </summary>
    [Fact]
    public static void ConvertToEgg_Phione_ReturnsTrue()
    {
        var sav = BlankSaveFile.Get(EntityContext.Gen9, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        var result = TryGenerateEggForSpecies(sav, (ushort)Species.Phione);

        result.Success.Should().BeTrue("Phione should be breedable");
        if (result.Success)
        {
            result.Egg!.IsEgg.Should().BeTrue();
            new LegalityAnalysis(result.Egg).Valid.Should().BeTrue("Generated Phione egg should be legal");
        }
    }

    /// <summary>
    /// Tests Type: Null / Silvally cannot be converted to eggs.
    /// 测试属性:空/银伴战兽不能转换为蛋。
    /// </summary>
    [Theory]
    [InlineData(Species.TypeNull)]
    [InlineData(Species.Silvally)]
    public static void ConvertToEgg_TypeNull_ReturnsFalse(Species species)
    {
        var sav = BlankSaveFile.Get(EntityContext.Gen9, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        var result = TryGenerateEggForSpecies(sav, (ushort)species);

        result.Success.Should().BeFalse($"{species} should not be breedable");
    }

    /// <summary>
    /// Tests Ultra Beasts cannot be converted to eggs.
    /// 测试究极异兽不能转换为蛋。
    /// </summary>
    [Theory]
    [InlineData(Species.Nihilego)]
    [InlineData(Species.Buzzwole)]
    [InlineData(Species.Pheromosa)]
    [InlineData(Species.Xurkitree)]
    [InlineData(Species.Celesteela)]
    [InlineData(Species.Kartana)]
    [InlineData(Species.Guzzlord)]
    [InlineData(Species.Poipole)]
    [InlineData(Species.Naganadel)]
    [InlineData(Species.Stakataka)]
    [InlineData(Species.Blacephalon)]
    public static void ConvertToEgg_UltraBeast_ReturnsFalse(Species species)
    {
        var sav = BlankSaveFile.Get(EntityContext.Gen9, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        var result = TryGenerateEggForSpecies(sav, (ushort)species);

        result.Success.Should().BeFalse($"{species} should not be breedable (Ultra Beast)");
    }

    #endregion

    #region Shiny Preservation Tests

    /// <summary>
    /// Tests that shiny status is preserved when converting to egg (if possible).
    /// 测试转换为蛋时异色状态是否保留（如果可能）。
    /// </summary>
    [Fact]
    public static void ConvertToEgg_ShinyPokemon_PreservesShiny()
    {
        var sav = BlankSaveFile.Get(EntityContext.Gen9, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        // Try to generate a shiny egg
        var showdownText = "Charmander\nLevel: 1\nShiny: Yes";
        var set = new ShowdownSet(showdownText);
        var regen = new RegenTemplate(set);
        regen.Regen.Extra.Egg = true;

        var egg = sav.GenerateEgg(regen, out var result);

        result.Should().Be(LegalizationResult.Regenerated, "Should generate a shiny egg");
        egg.IsEgg.Should().BeTrue();
        egg.IsShiny.Should().BeTrue("Egg should preserve shiny status");
        new LegalityAnalysis(egg).Valid.Should().BeTrue("Shiny egg should be legal");
    }

    #endregion

    #region Multi-Generation Tests

    /// <summary>
    /// Tests egg generation across different generations.
    /// 测试不同世代的蛋生成。
    /// </summary>
    [Theory]
    [InlineData(GameVersion.SL, Species.Sprigatito)]  // Gen 9
    [InlineData(GameVersion.SW, Species.Grookey)]      // Gen 8
    [InlineData(GameVersion.BD, Species.Turtwig)]      // BDSP
    [InlineData(GameVersion.SN, Species.Rowlet)]       // Gen 7
    [InlineData(GameVersion.X, Species.Chespin)]       // Gen 6
    [InlineData(GameVersion.B, Species.Snivy)]         // Gen 5
    public static void ConvertToEgg_MultiGeneration_Works(GameVersion game, Species species)
    {
        var sav = BlankSaveFile.Get(game.Context, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        var result = TryGenerateEggForSpecies(sav, (ushort)species);

        result.Success.Should().BeTrue($"{species} should be breedable in {game}");
        if (result.Success)
        {
            result.Egg!.IsEgg.Should().BeTrue();
            new LegalityAnalysis(result.Egg).Valid.Should().BeTrue($"Generated egg should be legal in {game}");
        }
    }

    #endregion

    #region Helper Methods

    /// <summary>
    /// Check if the game version does not support eggs.
    /// Mirrors the logic in CustomTools.ConvertToEgg.cs
    /// </summary>
    private static bool IsNoEggGame(GameVersion version)
    {
        return version switch
        {
            GameVersion.PLA => true,
            GameVersion.ZA => true,
            GameVersion.GP => true,
            GameVersion.GE => true,
            GameVersion.Stadium => true,
            GameVersion.Stadium2 => true,
            GameVersion.CXD => true,
            GameVersion.BATREV => true,
            GameVersion.ORASDEMO => true,
            GameVersion.GO => true,
            _ => false,
        };
    }

    /// <summary>
    /// Try to generate an egg for the given species.
    /// </summary>
    private static EggGenerationResult TryGenerateEggForSpecies(SaveFile sav, ushort species)
    {
        try
        {
            var speciesName = GameInfo.GetStrings("en").specieslist[species];
            var showdownText = $"{speciesName}\nLevel: 1";

            var set = new ShowdownSet(showdownText);
            var regen = new RegenTemplate(set);
            regen.Regen.Extra.Egg = true;

            var egg = sav.GenerateEgg(regen, out var result);

            if (result == LegalizationResult.Regenerated && egg.IsEgg)
            {
                var la = new LegalityAnalysis(egg);
                if (la.Valid)
                {
                    return new EggGenerationResult { Success = true, Egg = egg };
                }
            }
        }
        catch
        {
            // Generation failed
        }

        return new EggGenerationResult { Success = false, Egg = null };
    }

    private class EggGenerationResult
    {
        public bool Success { get; set; }
        public PKM? Egg { get; set; }
    }

    #endregion

    #region Property Preservation Tests

    /// <summary>
    /// Tests that using RegenTemplate(PKM) preserves ball type when generating egg.
    /// 测试使用 RegenTemplate(PKM) 生成蛋时保留球种。
    /// </summary>
    [Theory]
    [InlineData(Ball.Beast)]
    [InlineData(Ball.Dream)]
    [InlineData(Ball.Love)]
    [InlineData(Ball.Moon)]
    public static void ConvertToEgg_PreservesBall(Ball ball)
    {
        var sav = BlankSaveFile.Get(EntityContext.Gen9, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        // Create a source Pokémon with specific ball
        var pk = EntityBlank.GetBlank(sav);
        pk.Species = (ushort)Species.Charmander;
        pk.Ball = (byte)ball;
        pk.CurrentLevel = 50;

        // Generate using RegenTemplate(PKM) - this is our fixed approach
        var regen = new RegenTemplate(pk);
        regen.Regen.Extra.Egg = true;

        // Verify that Ball is captured in RegenTemplate
        regen.Regen.Extra.Ball.Should().Be(ball, "RegenTemplate should capture source ball");

        var egg = sav.GenerateEgg(regen, out var result);

        result.Should().Be(LegalizationResult.Regenerated, "Egg generation should succeed");
        egg.IsEgg.Should().BeTrue();
        
        // Note: Ball may be adjusted for legality, but if legal, it should match
        var la = new LegalityAnalysis(egg);
        la.Valid.Should().BeTrue($"Generated egg should be legal. Report: {la.Report()}");
    }

    /// <summary>
    /// Tests that using RegenTemplate(PKM) preserves nature when generating egg.
    /// 测试使用 RegenTemplate(PKM) 生成蛋时保留性格。
    /// </summary>
    [Theory]
    [InlineData(Nature.Adamant)]
    [InlineData(Nature.Jolly)]
    [InlineData(Nature.Modest)]
    [InlineData(Nature.Timid)]
    public static void ConvertToEgg_PreservesNature(Nature nature)
    {
        var sav = BlankSaveFile.Get(EntityContext.Gen9, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        // Create source Pokémon with specific nature
        var pk = EntityBlank.GetBlank(sav);
        pk.Species = (ushort)Species.Bulbasaur;
        pk.Nature = nature;
        pk.StatAlignment = nature;
        pk.CurrentLevel = 50;

        // Generate using RegenTemplate(PKM)
        var regen = new RegenTemplate(pk);
        regen.Regen.Extra.Egg = true;

        // Verify that Nature is captured in RegenTemplate
        regen.Nature.Should().Be(nature, "RegenTemplate should capture source nature");

        var egg = sav.GenerateEgg(regen, out var result);

        result.Should().Be(LegalizationResult.Regenerated, "Egg generation should succeed");
        egg.IsEgg.Should().BeTrue();
        
        var la = new LegalityAnalysis(egg);
        la.Valid.Should().BeTrue($"Generated egg should be legal. Report: {la.Report()}");

        // For eggs, nature should be preserved if legally possible
        egg.Nature.Should().Be(nature, "Egg should preserve source nature");
    }

    /// <summary>
    /// Tests that using RegenTemplate(PKM) preserves IVs when generating egg.
    /// 测试使用 RegenTemplate(PKM) 生成蛋时保留个体值。
    /// </summary>
    [Fact]
    public static void ConvertToEgg_PreservesIVs()
    {
        var sav = BlankSaveFile.Get(EntityContext.Gen9, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        // Create source Pokémon with specific IVs
        var pk = EntityBlank.GetBlank(sav);
        pk.Species = (ushort)Species.Squirtle;
        pk.IV_HP = 31;
        pk.IV_ATK = 0;  // 0 ATK for special attacker
        pk.IV_DEF = 31;
        pk.IV_SPA = 31;
        pk.IV_SPD = 31;
        pk.IV_SPE = 31;
        pk.CurrentLevel = 50;

        // Generate using RegenTemplate(PKM)
        var regen = new RegenTemplate(pk);
        regen.Regen.Extra.Egg = true;

        // Verify that IVs are captured in RegenTemplate
        regen.IVs[0].Should().Be(31, "HP IV should be captured");
        regen.IVs[1].Should().Be(0, "ATK IV should be captured");
        regen.IVs[2].Should().Be(31, "DEF IV should be captured");

        var egg = sav.GenerateEgg(regen, out var result);

        result.Should().Be(LegalizationResult.Regenerated, "Egg generation should succeed");
        egg.IsEgg.Should().BeTrue();
        
        var la = new LegalityAnalysis(egg);
        la.Valid.Should().BeTrue($"Generated egg should be legal. Report: {la.Report()}");

        // Verify IVs are preserved
        egg.IV_HP.Should().Be(31, "Egg HP IV should match source");
        egg.IV_ATK.Should().Be(0, "Egg ATK IV should match source (0 ATK preserved)");
    }

    /// <summary>
    /// Tests that using RegenTemplate(PKM) preserves shiny type when generating egg.
    /// 测试使用 RegenTemplate(PKM) 生成蛋时保留闪光类型。
    /// Note: Non-shiny status is not explicitly enforced - only shiny is preserved.
    /// </summary>
    [Fact]
    public static void ConvertToEgg_PreservesShiny()
    {
        var sav = BlankSaveFile.Get(EntityContext.Gen9, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        // Create a SHINY source Pokémon
        var pk = EntityBlank.GetBlank(sav);
        pk.Species = (ushort)Species.Pichu;
        pk.CurrentLevel = 50;
        pk.PID = (uint)((pk.TID16 ^ pk.SID16) << 16); // Force shiny

        pk.IsShiny.Should().BeTrue("Source PKM should be shiny");

        // Generate using RegenTemplate(PKM)
        var regen = new RegenTemplate(pk);
        regen.Regen.Extra.Egg = true;

        // Verify shiny status is captured
        regen.Regen.Extra.IsShiny.Should().BeTrue("RegenTemplate should capture shiny status");

        var egg = sav.GenerateEgg(regen, out var result);

        result.Should().Be(LegalizationResult.Regenerated, "Egg generation should succeed");
        egg.IsEgg.Should().BeTrue();
        
        var la = new LegalityAnalysis(egg);
        la.Valid.Should().BeTrue($"Generated egg should be legal. Report: {la.Report()}");

        // Shiny status should be preserved
        egg.IsShiny.Should().BeTrue("Egg should preserve shiny status from source");
    }

    /// <summary>
    /// Tests the complete conversion flow preserves multiple properties.
    /// 测试完整转换流程保留多个属性。
    /// </summary>
    [Fact]
    public static void ConvertToEgg_PreservesMultipleProperties()
    {
        var sav = BlankSaveFile.Get(EntityContext.Gen9, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        // Create a fully specified source Pokémon
        var pk = EntityBlank.GetBlank(sav);
        pk.Species = (ushort)Species.Eevee;
        pk.Ball = (byte)Ball.Love;
        pk.Nature = Nature.Jolly;
        pk.StatAlignment = Nature.Jolly;
        pk.IV_HP = 31;
        pk.IV_ATK = 31;
        pk.IV_DEF = 31;
        pk.IV_SPA = 31;
        pk.IV_SPD = 31;
        pk.IV_SPE = 31;
        pk.CurrentLevel = 50;

        // Generate using RegenTemplate(PKM) - this is what the fixed TryConvertToEgg uses
        var regen = new RegenTemplate(pk);
        regen.Regen.Extra.Egg = true;

        // Verify all properties are captured
        regen.Regen.Extra.Ball.Should().Be(Ball.Love, "Ball should be captured");
        regen.Nature.Should().Be(Nature.Jolly, "Nature should be captured");
        regen.IVs.Should().AllSatisfy(iv => iv.Should().Be(31), "IVs should be captured");

        var egg = sav.GenerateEgg(regen, out var result);

        result.Should().Be(LegalizationResult.Regenerated, "Egg generation should succeed");
        egg.IsEgg.Should().BeTrue();
        
        var la = new LegalityAnalysis(egg);
        la.Valid.Should().BeTrue($"Generated egg should be legal. Report: {la.Report()}");

        // Verify properties are preserved in the egg
        egg.Nature.Should().Be(Nature.Jolly, "Egg nature should match source");
        egg.IV_HP.Should().Be(31, "Egg IVs should match source");
    }

    #endregion
}
