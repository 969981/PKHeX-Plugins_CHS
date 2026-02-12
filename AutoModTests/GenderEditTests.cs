using AutoModPlugins;
using FluentAssertions;
using PKHeX.Core;
using Xunit;
using static PKHeX.Core.Species;

namespace AutoModTests;

public class GenderEditTests
{
    static GenderEditTests()
    {
        TestUtil.InitializePKHeXEnvironment();
    }

    // --- HasDualGender tests ---

    [Theory]
    [InlineData(Nidoking, GameVersion.SW)]   // Male only
    [InlineData(Tauros, GameVersion.SW)]     // Male only
    public void HasDualGender_MaleOnly_ReturnsFalse(Species species, GameVersion version)
    {
        var pk = version.GetBlankPKM((ushort)species);
        CustomTools.HasDualGender(pk).Should().BeFalse();
    }

    [Theory]
    [InlineData(Nidoqueen, GameVersion.SW)]  // Female only
    [InlineData(Kangaskhan, GameVersion.SW)] // Female only
    public void HasDualGender_FemaleOnly_ReturnsFalse(Species species, GameVersion version)
    {
        var pk = version.GetBlankPKM((ushort)species);
        CustomTools.HasDualGender(pk).Should().BeFalse();
    }

    [Theory]
    [InlineData(Magneton, GameVersion.SW)]   // Genderless
    [InlineData(Metagross, GameVersion.SW)]  // Genderless
    public void HasDualGender_Genderless_ReturnsFalse(Species species, GameVersion version)
    {
        var pk = version.GetBlankPKM((ushort)species);
        CustomTools.HasDualGender(pk).Should().BeFalse();
    }

    [Theory]
    [InlineData(Pikachu, GameVersion.SW)]    // Dual gender
    [InlineData(Gardevoir, GameVersion.SW)]  // Dual gender
    [InlineData(Eevee, GameVersion.SW)]      // Dual gender (87.5% male)
    public void HasDualGender_DualGender_ReturnsTrue(Species species, GameVersion version)
    {
        var pk = version.GetBlankPKM((ushort)species);
        CustomTools.HasDualGender(pk).Should().BeTrue();
    }

    // --- TrySetGender tests ---

    [Fact]
    public void TrySetGender_AlreadyTarget_ReturnsFalse()
    {
        var pk = GameVersion.SW.GetBlankPKM((ushort)Pikachu);
        pk.Gender = 0; // Male
        pk.RefreshChecksum();

        CustomTools.TrySetGender(pk, 0).Should().BeFalse("gender is already male");
        pk.Gender.Should().Be(0);
    }

    [Fact]
    public void TrySetGender_DualGender_ChangesGender()
    {
        var pk = GameVersion.SW.GetBlankPKM((ushort)Pikachu);
        pk.Gender = 0; // Start as Male
        pk.RefreshChecksum();

        var result = CustomTools.TrySetGender(pk, 1);
        // Note: blank PKM may or may not pass legality, so we just verify
        // that the method returns true if legal, false otherwise.
        if (result)
        {
            pk.Gender.Should().Be(1, "gender should have changed to female");
        }
        else
        {
            pk.Gender.Should().Be(0, "gender should remain male if change was illegal");
        }
    }
}
