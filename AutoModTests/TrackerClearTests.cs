using AutoModPlugins;
using FluentAssertions;
using PKHeX.Core;
using Xunit;
using static PKHeX.Core.Species;

namespace AutoModTests;

public class TrackerClearTests
{
    static TrackerClearTests()
    {
        TestUtil.InitializePKHeXEnvironment();
    }

    // --- IsPreSwitchGeneration tests ---

    [Theory]
    [InlineData(GameVersion.SW)]
    [InlineData(GameVersion.SH)]
    [InlineData(GameVersion.SL)]
    [InlineData(GameVersion.VL)]
    [InlineData(GameVersion.BD)]
    [InlineData(GameVersion.SP)]
    [InlineData(GameVersion.PLA)]
    public void IsPreSwitchGeneration_SwitchGames_ReturnsFalse(GameVersion version)
    {
        var sav = BlankSaveFile.Get(version, "ALM");
        CustomTools.IsPreSwitchGeneration(sav).Should().BeFalse();
    }

    [Theory]
    [InlineData(GameVersion.SN)]
    [InlineData(GameVersion.MN)]
    [InlineData(GameVersion.US)]
    [InlineData(GameVersion.UM)]
    public void IsPreSwitchGeneration_3DSGames_ReturnsTrue(GameVersion version)
    {
        var sav = BlankSaveFile.Get(version, "ALM");
        CustomTools.IsPreSwitchGeneration(sav).Should().BeTrue();
    }

    [Theory]
    [InlineData(GameVersion.GP)]
    [InlineData(GameVersion.GE)]
    public void IsPreSwitchGeneration_LetsGoGames_ReturnsFalse(GameVersion version)
    {
        var sav = BlankSaveFile.Get(version, "ALM");
        CustomTools.IsPreSwitchGeneration(sav).Should().BeFalse();
    }

    // --- IsSameVersionPair tests ---

    [Fact]
    public void IsSameVersionPair_SwordAndShield_ReturnsTrue()
    {
        var sav = BlankSaveFile.Get(GameVersion.SW, "ALM");
        var pk = sav.BlankPKM;
        pk.Species = (ushort)Pikachu;
        pk.Version = GameVersion.SH;

        CustomTools.IsSameVersionPair(pk, sav).Should().BeTrue();
    }

    [Fact]
    public void IsSameVersionPair_ScarletAndViolet_ReturnsTrue()
    {
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var pk = sav.BlankPKM;
        pk.Species = (ushort)Pikachu;
        pk.Version = GameVersion.VL;

        CustomTools.IsSameVersionPair(pk, sav).Should().BeTrue();
    }

    [Fact]
    public void IsSameVersionPair_CrossGeneration_ReturnsFalse()
    {
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var pk = sav.BlankPKM;
        pk.Species = (ushort)Pikachu;
        pk.Version = GameVersion.SW;

        CustomTools.IsSameVersionPair(pk, sav).Should().BeFalse();
    }

    [Fact]
    public void IsSameVersionPair_BDSPPair_ReturnsTrue()
    {
        var sav = BlankSaveFile.Get(GameVersion.BD, "ALM");
        var pk = sav.BlankPKM;
        pk.Species = (ushort)Pikachu;
        pk.Version = GameVersion.SP;

        CustomTools.IsSameVersionPair(pk, sav).Should().BeTrue();
    }

    // --- IsHomeSpecialDistribution tests ---

    [Fact]
    public void IsHomeSpecialDistribution_NormalPokemon_ReturnsFalse()
    {
        var pk = GameVersion.SL.GetBlankPKM((ushort)Pikachu);
        // No tracker set, so should return false
        CustomTools.IsHomeSpecialDistribution(pk).Should().BeFalse();
    }

    [Fact]
    public void IsHomeSpecialDistribution_PokemonWithTracker_NotSpecial_ReturnsFalse()
    {
        var pk = GameVersion.SL.GetBlankPKM((ushort)Pikachu);
        if (pk is IHomeTrack ht)
        {
            ht.Tracker = 1234567890UL;
            CustomTools.IsHomeSpecialDistribution(pk).Should().BeFalse();
        }
    }

    [Fact]
    public void IsHomeSpecialDistribution_HomeMagearna_NonSwSh_ReturnsTrue()
    {
        var pk = GameVersion.SL.GetBlankPKM((ushort)Magearna);
        if (pk is IHomeTrack ht)
        {
            ht.Tracker = 1234567890UL;
            pk.MetLocation = 30018;
            CustomTools.IsHomeSpecialDistribution(pk).Should().BeTrue();
        }
    }

    [Fact]
    public void IsHomeSpecialDistribution_HomeMelody40078_ReturnsTrue()
    {
        var pk = GameVersion.SL.GetBlankPKM((ushort)Pikachu);
        if (pk is IHomeTrack ht)
        {
            ht.Tracker = 1234567890UL;
            pk.MetLocation = 40078;
            CustomTools.IsHomeSpecialDistribution(pk).Should().BeTrue();
        }
    }

    [Fact]
    public void IsHomeSpecialDistribution_HomeLocation40086_ReturnsTrue()
    {
        var pk = GameVersion.SL.GetBlankPKM((ushort)Pikachu);
        if (pk is IHomeTrack ht)
        {
            ht.Tracker = 1234567890UL;
            pk.MetLocation = 40086;
            CustomTools.IsHomeSpecialDistribution(pk).Should().BeTrue();
        }
    }

    // --- CanClearHomeTracker tests ---

    [Fact]
    public void CanClearHomeTracker_SameVersionPair_NotSpecial_ReturnsTrue()
    {
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var pk = sav.BlankPKM;
        pk.Species = (ushort)Pikachu;
        pk.Version = GameVersion.SL;

        CustomTools.CanClearHomeTracker(pk, sav).Should().BeTrue();
    }

    [Fact]
    public void CanClearHomeTracker_DifferentVersionPair_ReturnsFalse()
    {
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var pk = sav.BlankPKM;
        pk.Species = (ushort)Pikachu;
        pk.Version = GameVersion.SW;

        CustomTools.CanClearHomeTracker(pk, sav).Should().BeFalse();
    }

    [Fact]
    public void CanClearHomeTracker_HomeMagearna_ReturnsFalse()
    {
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var pk = sav.BlankPKM;
        pk.Species = (ushort)Magearna;
        pk.Version = GameVersion.SL;
        pk.MetLocation = 30018;
        if (pk is IHomeTrack ht)
            ht.Tracker = 1234567890UL;

        CustomTools.CanClearHomeTracker(pk, sav).Should().BeFalse();
    }
}
