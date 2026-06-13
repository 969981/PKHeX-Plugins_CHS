using AutoModPlugins;
using FluentAssertions;
using PKHeX.Core;
using Xunit;

namespace AutoModTests;

public class RibbonBatchTests
{
    static RibbonBatchTests()
    {
        TestUtil.InitializePKHeXEnvironment();
    }

    [Fact]
    public void ApplyMaxFriendshipAffection_SetsGen6ValuesToMax()
    {
        var pk = GameVersion.X.GetBlankPKM((ushort)Species.Pikachu);

        CustomTools.ApplyMaxFriendshipAffection(pk);

        pk.OriginalTrainerFriendship.Should().Be(byte.MaxValue);
        pk.HandlingTrainerFriendship.Should().Be(byte.MaxValue);
        pk.Should().BeAssignableTo<IAffection>();

        var affection = (IAffection)pk;
        affection.OriginalTrainerAffection.Should().Be(byte.MaxValue);
        affection.HandlingTrainerAffection.Should().Be(byte.MaxValue);
    }

    [Fact]
    public void ApplyMaxContestStats_SetsContestStatsToMax()
    {
        var pk = GameVersion.OR.GetBlankPKM((ushort)Species.Gardevoir);

        CustomTools.ApplyMaxContestStats(pk);

        pk.Should().BeAssignableTo<IContestStats>();

        var contest = (IContestStats)pk;
        contest.ContestCool.Should().Be(byte.MaxValue);
        contest.ContestBeauty.Should().Be(byte.MaxValue);
        contest.ContestCute.Should().Be(byte.MaxValue);
        contest.ContestSmart.Should().Be(byte.MaxValue);
        contest.ContestTough.Should().Be(byte.MaxValue);
        contest.ContestSheen.Should().Be(byte.MaxValue);
    }

    [Fact]
    public void ApplyMaxSuperTraining_SetsAllMainRegimensAndSupremeFlags()
    {
        var pk = GameVersion.X.GetBlankPKM((ushort)Species.Lucario);

        CustomTools.ApplyMaxSuperTraining(pk);

        pk.Should().BeAssignableTo<ISuperTrain>();
        pk.Should().BeAssignableTo<ISuperTrainRegimen>();

        var train = (ISuperTrain)pk;
        train.SuperTrainSupremelyTrained.Should().BeTrue();
        train.SecretSuperTrainingUnlocked.Should().BeTrue();
        RibbonRules.IsSuperTrainSupremelyTrained(train.SuperTrainBitFlags).Should().BeTrue();

        var regimen = (ISuperTrainRegimen)pk;
        regimen.SuperTrain1_HP.Should().BeTrue();
        regimen.SuperTrain3_SPE.Should().BeTrue();
        regimen.SuperTrain5_4.Should().BeTrue();
        regimen.SuperTrain8_1.Should().BeTrue();
    }

    [Theory]
    [InlineData(GameVersion.SW, GameVersion.SW)]
    [InlineData(GameVersion.SH, GameVersion.SH)]
    [InlineData(GameVersion.SWSH, GameVersion.SW)]
    public void GetTargetBattleVersion_ReturnsExpectedVersion(GameVersion saveVersion, GameVersion expected)
    {
        CustomTools.GetTargetBattleVersion(saveVersion).Should().Be(expected);
    }

    [Fact]
    public void GetRibbonBatchOptionsFromSettings_UsesSavedSwordShieldDefaults()
    {
        var settings = new PluginSettings
        {
            RibbonBatchUseSavedDefaults = true,
            RibbonBatchMaximizePrerequisitesByDefault = false,
            RibbonBatchSetBattleVersionForSWSHByDefault = true,
            RibbonBatchResetMovesForBattleVersionByDefault = true,
        };
        var sav = BlankSaveFile.Get(GameVersion.SW, "ALM");

        var options = CustomTools.GetRibbonBatchOptionsFromSettings(settings, sav, forcePrerequisites: false);

        options.MaximizeRibbonPrerequisites.Should().BeFalse();
        options.SetBattleVersionForSWSH.Should().BeTrue();
        options.ResetCurrentMovesForBattleVersion.Should().BeTrue();
    }

    [Fact]
    public void GetRibbonBatchOptionsFromSettings_ForcePrerequisitesOverridesSavedDefault()
    {
        var settings = new PluginSettings
        {
            RibbonBatchUseSavedDefaults = true,
            RibbonBatchMaximizePrerequisitesByDefault = false,
            RibbonBatchSetBattleVersionForSWSHByDefault = false,
            RibbonBatchResetMovesForBattleVersionByDefault = true,
        };
        var sav = BlankSaveFile.Get(GameVersion.SH, "ALM");

        var options = CustomTools.GetRibbonBatchOptionsFromSettings(settings, sav, forcePrerequisites: true);

        options.MaximizeRibbonPrerequisites.Should().BeTrue();
        options.SetBattleVersionForSWSH.Should().BeFalse();
        options.ResetCurrentMovesForBattleVersion.Should().BeFalse();
    }

    [Fact]
    public void GetRibbonBatchOptionsFromSettings_DisablesBattleVersionOutsideSwordShield()
    {
        var settings = new PluginSettings
        {
            RibbonBatchUseSavedDefaults = true,
            RibbonBatchMaximizePrerequisitesByDefault = true,
            RibbonBatchSetBattleVersionForSWSHByDefault = true,
            RibbonBatchResetMovesForBattleVersionByDefault = true,
        };
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");

        var options = CustomTools.GetRibbonBatchOptionsFromSettings(settings, sav, forcePrerequisites: false);

        options.MaximizeRibbonPrerequisites.Should().BeTrue();
        options.SetBattleVersionForSWSH.Should().BeFalse();
        options.ResetCurrentMovesForBattleVersion.Should().BeFalse();
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public void ShouldUseSavedRibbonBatchDefaults_RespectsShiftOverride(bool enabled, bool shiftPressed, bool expected)
    {
        var settings = new PluginSettings { RibbonBatchUseSavedDefaults = enabled };

        CustomTools.ShouldUseSavedRibbonBatchDefaults(settings, shiftPressed).Should().Be(expected);
    }
}
