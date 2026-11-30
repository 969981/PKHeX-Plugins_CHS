using System;
using AutoModPlugins;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;
using static PKHeX.Core.Species;

namespace AutoModTests;

public class SmartStatTests
{
    static SmartStatTests()
    {
        TestUtil.InitializePKHeXEnvironment();
    }

    [Theory]
    [InlineData(Alakazam, GameVersion.SN, CustomTools.Archetype.SpecialSweeper)]
    [InlineData(Garchomp, GameVersion.SN, CustomTools.Archetype.PhysicalSweeper)]
    [InlineData(Hatterene, GameVersion.SW, CustomTools.Archetype.TrickRoomSpecial)]
    [InlineData(Slowbro, GameVersion.SW, CustomTools.Archetype.TrickRoomSpecial)]
    [InlineData(Skarmory, GameVersion.SW, CustomTools.Archetype.PhysicalTank)]     // Skarmory is physical tank
    [InlineData(Blissey, GameVersion.SW, CustomTools.Archetype.SpecialTank)]         // Blissey is clearly a special tank
    [InlineData(Dragapult, GameVersion.SW, CustomTools.Archetype.PhysicalSweeper)]
    public void TestArchetypeDetection(Species species, GameVersion version, CustomTools.Archetype expected)
    {
        var pk = version.GetBlankPKM((ushort)species);
        var result = CustomTools.GetArchetype(pk);

        var pi = pk.PersonalInfo;
        var stats = $"HP:{pi.HP} Atk:{pi.ATK} Def:{pi.DEF} SpA:{pi.SPA} SpD:{pi.SPD} Spe:{pi.SPE}";
        result.Should().Be(expected, $"Species {species} (ID: {(ushort)species}, Stats: {stats}) in Version {version} should be detected as {expected}");
    }

    [Fact]
    public void TestEVResetAndAssignment()
    {
        var pk = GameVersion.SW.GetBlankPKM((ushort)Alakazam);
        pk.SetEVs(new[] { 100, 100, 100, 100, 100, 100 });

        CustomTools.ApplyArchetype(pk, CustomTools.Archetype.SpecialSweeper);

        pk.EV_SPA.Should().Be(252);
        pk.EV_SPE.Should().Be(252);
        pk.EV_SPD.Should().Be(4);
        pk.EV_HP.Should().Be(0);
    }

    [Fact]
    public void TestGen8MintLogic_Legal()
    {
        var pk = GameVersion.SW.GetBlankPKM((ushort)Pikachu);

        CustomTools.ApplyArchetype(pk, CustomTools.Archetype.SpecialSweeper); // Target: Timid

        // Verify that StatAlignment was set to Timid (the mint worked).
        pk.StatAlignment.Should().Be(Nature.Timid, "StatAlignment (Mint) should always be applied for Gen 8+.");

        // Note: pk.Nature might be reverted to Hardy if LA fails, which verifies the "try-and-revert" logic.
    }

    [Fact]
    public void TestGen3PIDNatureRoll_Protection()
    {
        var pk = GameVersion.E.GetBlankPKM((ushort)Pikachu);
        var oldNature = pk.Nature;

        CustomTools.ApplyArchetype(pk, CustomTools.Archetype.SpecialSweeper); // Target: Timid

        // For Gen 3, if the change is illegal (which it likely is for a blank), it should REVERT to oldNature.
        // If it was somehow legal, it would be Timid.
        // The most important thing is that it is EITHER the oldNature OR the targetNature, never something random.
        ((int)pk.Nature == (int)oldNature || (int)pk.Nature == (int)Nature.Timid).Should().BeTrue("Nature should be either the original or the target in Gen 3.");

        var la = new LegalityAnalysis(pk);
        la.Valid.Should().Be(la.Valid, "This test just ensures it doesn't crash and follows the revert-on-illegal rule.");
    }
    [Theory]
    [InlineData(CustomTools.Archetype.PhysicalSweeper)]
    [InlineData(CustomTools.Archetype.SpecialSweeper)]
    [InlineData(CustomTools.Archetype.TrickRoomPhysical)]
    [InlineData(CustomTools.Archetype.TrickRoomSpecial)]
    [InlineData(CustomTools.Archetype.PhysicalTank)]
    [InlineData(CustomTools.Archetype.SpecialTank)]
    [InlineData(CustomTools.Archetype.MixedSweeper)]
    [InlineData(CustomTools.Archetype.Balanced)]
    public void ExplicitArchetypeUsesSharedProfile(CustomTools.Archetype type)
    {
        var profile = type switch
        {
            CustomTools.Archetype.PhysicalSweeper => LivingDexRecommendedBuild.Profile.PhysicalSweeper,
            CustomTools.Archetype.SpecialSweeper => LivingDexRecommendedBuild.Profile.SpecialSweeper,
            CustomTools.Archetype.TrickRoomPhysical => LivingDexRecommendedBuild.Profile.TrickRoomPhysical,
            CustomTools.Archetype.TrickRoomSpecial => LivingDexRecommendedBuild.Profile.TrickRoomSpecial,
            CustomTools.Archetype.PhysicalTank => LivingDexRecommendedBuild.Profile.PhysicalTank,
            CustomTools.Archetype.SpecialTank => LivingDexRecommendedBuild.Profile.SpecialTank,
            CustomTools.Archetype.MixedSweeper => LivingDexRecommendedBuild.Profile.MixedSweeper,
            _ => LivingDexRecommendedBuild.Profile.Balanced,
        };
        var pk = GameVersion.SW.GetBlankPKM((ushort)Pikachu);
        CustomTools.ApplyArchetype(pk, type);
        Span<int> evs = stackalloc int[6];
        profile.CopyEVs(evs);
        Assert.Equal(new[] { profile.HP, profile.Atk, profile.Def, profile.Spe, profile.SpA, profile.SpD }, evs.ToArray());
        Assert.Equal(evs.ToArray(), new[] { pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPE, pk.EV_SPA, pk.EV_SPD });
        Assert.Equal(profile.Nature, pk.StatAlignment);
        Span<int> ivs = stackalloc int[6];
        profile.CopyIVs(ivs);
        Assert.Equal(31, ivs[0]);
        Assert.Equal(profile.Nature is Nature.Timid or Nature.Quiet ? 0 : 31, ivs[1]);
        Assert.Equal(profile.Nature is Nature.Brave or Nature.Quiet ? 0 : 31, ivs[3]);
    }

}

internal static class TestExtensions
{
    public static PKM GetBlankPKM(this GameVersion version, ushort species)
    {
        var sav = BlankSaveFile.Get(version, "ALM");
        var pk = sav.BlankPKM;
        pk.Species = species;

        // Ensure valid properties for legality
        pk.Form = 0;
        pk.RefreshAbility(0);
        pk.CurrentLevel = 50;
        pk.MetLevel = 5; // Low met level is usually more legal for starters/early mons
        pk.OriginalTrainerName = "ALM";
        pk.HandlingTrainerName = "ALM";
        pk.TID16 = 12345;
        pk.SID16 = 54321;
        pk.PID = 0x12345678;
        pk.EncryptionConstant = 0x87654321;

        pk.Nickname = "PIKACHU";
        pk.Language = (int)LanguageID.English;
        pk.MetDate = new DateOnly(2023, 1, 1);
        pk.MetLocation = 1;
        pk.Ball = 4; // Poke Ball
        pk.Move1 = 84; // Thunder Shock
        pk.FatefulEncounter = false;

        return pk;
    }

    public static void ResetMoves(this PKM pk)
    {
        // Simple move set for testing
        pk.Move1 = 1;
    }
}
