using AutoModPlugins;
using FluentAssertions;
using PKHeX.Core;
using Xunit;

namespace AutoModTests;

/// <summary>
/// Tests for the utility methods in CustomTools.Util.cs.
/// 测试 CustomTools.Util.cs 中的工具方法。
/// </summary>
public class CustomToolsUtilTests
{
    static CustomToolsUtilTests()
    {
        TestUtil.InitializePKHeXEnvironment();
    }

    // ===================================================================
    // GetVersionPairInfo tests
    // ===================================================================

    [Theory]
    [InlineData(GameVersion.SW, "剑（剑盾版本对）")]
    [InlineData(GameVersion.SH, "盾（剑盾版本对）")]
    [InlineData(GameVersion.SL, "朱（朱紫版本对）")]
    [InlineData(GameVersion.VL, "紫（朱紫版本对）")]
    [InlineData(GameVersion.BD, "晶灿钻石（BDSP版本对）")]
    [InlineData(GameVersion.SP, "明亮珍珠（BDSP版本对）")]
    [InlineData(GameVersion.PLA, "传说 阿尔宙斯（单版本）")]
    [InlineData(GameVersion.GP, "Let's Go 皮卡丘（LGPE版本对）")]
    [InlineData(GameVersion.GE, "Let's Go 伊布（LGPE版本对）")]
    [InlineData(GameVersion.ZA, "传说 Z-A（单版本）")]
    public void GetVersionPairInfo_ReturnsCorrectString(GameVersion version, string expected)
    {
        CustomTools.GetVersionPairInfo(version).Should().Be(expected);
    }

    [Fact]
    public void GetVersionPairInfo_UnknownVersion_ReturnsFallback()
    {
        var result = CustomTools.GetVersionPairInfo(GameVersion.X);
        result.Should().Be("X");
    }

    // ===================================================================
    // GetLanguageName tests
    // ===================================================================

    [Theory]
    [InlineData(1, "日文")]
    [InlineData(2, "英文")]
    [InlineData(3, "法文")]
    [InlineData(4, "意大利文")]
    [InlineData(5, "德文")]
    [InlineData(7, "西班牙文")]
    [InlineData(8, "韩文")]
    [InlineData(9, "简体中文")]
    [InlineData(10, "繁体中文")]
    public void GetLanguageName_ReturnsCorrectName(int langId, string expected)
    {
        CustomTools.GetLanguageName(langId).Should().Be(expected);
    }

    [Fact]
    public void GetLanguageName_Unknown_ReturnsUnknown()
    {
        CustomTools.GetLanguageName(99).Should().Be("未知");
    }

    // ===================================================================
    // GetFileExtensionForGeneration tests
    // ===================================================================

    [Theory]
    [InlineData(GameVersion.SW, "pk8")]
    [InlineData(GameVersion.SH, "pk8")]
    [InlineData(GameVersion.SL, "pk9")]
    [InlineData(GameVersion.VL, "pk9")]
    [InlineData(GameVersion.BD, "pb8")]
    [InlineData(GameVersion.SP, "pb8")]
    [InlineData(GameVersion.PLA, "pa8")]
    [InlineData(GameVersion.GP, "pb7")]
    [InlineData(GameVersion.GE, "pb7")]
    public void GetFileExtensionForGeneration_ReturnsCorrectExtension(GameVersion version, string expectedExt)
    {
        var sav = BlankSaveFile.Get(version, "ALM");
        CustomTools.GetFileExtensionForGeneration(sav).Should().Be(expectedExt);
    }

    // ===================================================================
    // IsSameVersionPair (GameVersion overload) tests
    // ===================================================================

    [Theory]
    [InlineData(GameVersion.SW, GameVersion.SH, true)]
    [InlineData(GameVersion.SH, GameVersion.SW, true)]
    [InlineData(GameVersion.SL, GameVersion.VL, true)]
    [InlineData(GameVersion.BD, GameVersion.SP, true)]
    [InlineData(GameVersion.PLA, GameVersion.PLA, true)]
    [InlineData(GameVersion.GP, GameVersion.GE, true)]
    [InlineData(GameVersion.ZA, GameVersion.ZA, true)]
    [InlineData(GameVersion.SW, GameVersion.SL, false)]
    [InlineData(GameVersion.BD, GameVersion.PLA, false)]
    [InlineData(GameVersion.GP, GameVersion.SW, false)]
    public void IsSameVersionPair_Overload_ReturnsCorrect(GameVersion v1, GameVersion v2, bool expected)
    {
        CustomTools.IsSameVersionPair(v1, v2).Should().Be(expected);
    }

    // ===================================================================
    // IsMatchingSaveTrainer tests
    // ===================================================================

    [Fact]
    public void IsMatchingSaveTrainer_Match_ReturnsTrue()
    {
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var pk = sav.BlankPKM;
        pk.Species = (ushort)Species.Pikachu;
        pk.OriginalTrainerName = sav.OT;
        pk.TID16 = sav.TID16;
        pk.SID16 = sav.SID16;

        CustomTools.IsMatchingSaveTrainer(pk, sav).Should().BeTrue();
    }

    [Fact]
    public void IsMatchingSaveTrainer_DifferentOT_ReturnsFalse()
    {
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var pk = sav.BlankPKM;
        pk.Species = (ushort)Species.Pikachu;
        pk.OriginalTrainerName = "OTHER";
        pk.TID16 = sav.TID16;
        pk.SID16 = sav.SID16;

        CustomTools.IsMatchingSaveTrainer(pk, sav).Should().BeFalse();
    }

    // ===================================================================
    // ApplyTrainerInfo tests
    // ===================================================================

    [Fact]
    public void ApplyTrainerInfo_SetsAllFields()
    {
        var pk = GameVersion.SL.GetBlankPKM((ushort)Species.Pikachu);
        var td = new CustomTools.TrainerData
        {
            OT = "TestOT",
            TID16 = 11111,
            SID16 = 22222,
            Gender = 1
        };

        CustomTools.ApplyTrainerInfo(pk, td);

        pk.OriginalTrainerName.Should().Be("TestOT");
        pk.TID16.Should().Be(11111);
        pk.SID16.Should().Be(22222);
        pk.OriginalTrainerGender.Should().Be(1);
    }

    // ===================================================================
    // SetPropertyValue / GetPropertyValue tests
    // ===================================================================

    [Fact]
    public void SetPropertyValue_SetsExistingProperty()
    {
        var pk = GameVersion.SL.GetBlankPKM((ushort)Species.Pikachu);
        CustomTools.SetPropertyValue(pk, "CurrentLevel", 100);
        pk.CurrentLevel.Should().Be(100);
    }

    [Fact]
    public void SetPropertyValue_NonExistent_DoesNotThrow()
    {
        var pk = GameVersion.SL.GetBlankPKM((ushort)Species.Pikachu);
        var act = () => CustomTools.SetPropertyValue(pk, "NonExistentProperty", 42);
        act.Should().NotThrow();
    }

    [Fact]
    public void SetPropertyValue_Null_DoesNotThrow()
    {
        var pk = GameVersion.SL.GetBlankPKM((ushort)Species.Pikachu);
        var act = () => CustomTools.SetPropertyValue(pk, null, 42);
        act.Should().NotThrow();
    }

    [Fact]
    public void GetPropertyValue_ReturnsValue()
    {
        var pk = GameVersion.SL.GetBlankPKM((ushort)Species.Pikachu);
        pk.CurrentLevel = 50;
        var val = CustomTools.GetPropertyValue(pk, "CurrentLevel");
        val.Should().Be(50);
    }

    [Fact]
    public void GetPropertyValue_NonExistent_ReturnsNull()
    {
        var pk = GameVersion.SL.GetBlankPKM((ushort)Species.Pikachu);
        var val = CustomTools.GetPropertyValue(pk, "NonExistentProperty");
        val.Should().BeNull();
    }

    // ===================================================================
    // ResetHandlerMemories tests
    // ===================================================================

    [Fact]
    public void ResetHandlerMemories_DoesNotThrow()
    {
        var pk = GameVersion.SL.GetBlankPKM((ushort)Species.Pikachu);
        var act = () => CustomTools.ResetHandlerMemories(pk);
        act.Should().NotThrow();
    }

    // ===================================================================
    // ClearHandlerInfo tests
    // ===================================================================

    [Fact]
    public void ClearHandlerInfo_DoesNotThrow()
    {
        var pk = GameVersion.SL.GetBlankPKM((ushort)Species.Pikachu);
        var act = () => CustomTools.ClearHandlerInfo(pk);
        act.Should().NotThrow();
    }

    // ===================================================================
    // Tracker processing strategy tests
    // ===================================================================

    [Fact]
    public void GetTrackerProcessingModes_UntrackedPokemon_ReturnsKeepOnly()
    {
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var pk = sav.BlankPKM;
        pk.Species = (ushort)Species.Pikachu;

        var modes = CustomTools.GetTrackerProcessingModes(pk, sav);
        modes.Should().Equal(false);
    }

    [Fact]
    public void GetTrackerProcessingModes_TrackedCrossVersionPair_ReturnsKeepOnly()
    {
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var pk = sav.BlankPKM;
        pk.Species = (ushort)Species.Pikachu;
        pk.Version = GameVersion.SW;
        ((IHomeTrack)pk).Tracker = 123456789UL;

        var modes = CustomTools.GetTrackerProcessingModes(pk, sav);
        modes.Should().Equal(false);
    }

    [Fact]
    public void GetTrackerProcessingModes_TrackedSameVersionPair_ReturnsKeepThenClear()
    {
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var pk = sav.BlankPKM;
        pk.Species = (ushort)Species.Pikachu;
        pk.Version = GameVersion.VL;
        ((IHomeTrack)pk).Tracker = 123456789UL;

        var modes = CustomTools.GetTrackerProcessingModes(pk, sav);
        modes.Should().Equal(false, true);
    }
}
