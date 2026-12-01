using System.Linq;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationCombinedLocalRepairTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RepairsMultipleFaultsWithoutEncounterRegeneration(bool corruptString)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var original = NativeRepairFixture.Create(sav);
        var input = original.Clone();
        input.Ability = 0;
        input.SetEVs([255, 255, 255, 255, 255, 255]);
        input.Move1_PP = 255;
        if (corruptString)
        {
            input.OriginalTrainerTrash[^2] = 0x12;
            input.OriginalTrainerTrash[^1] = 0x34;
        }
        input.RefreshChecksum();
        var bytes = input.Data.ToArray();
        var before = new LegalityAnalysis(input);
        Assert.False(before.Valid);
        APILegality.Timeout = 0;

        var direct = CombinedLocalRepair.TryRepair(input);
        Assert.NotNull(direct);
        Assert.True(new LegalityAnalysis(direct).Valid);
        var repaired = sav.LegalizeWithTrashAndTerminator(input, before);
        Assert.True(new LegalityAnalysis(repaired).Valid, new LegalityAnalysis(repaired).Report());
        Assert.Equal(bytes, input.Data.ToArray());
        Assert.Equal(original.Ability, repaired.Ability);
        Assert.Equal(original.AbilityNumber, repaired.AbilityNumber);
        Assert.Equal(original.PID, repaired.PID);
        Assert.Equal(original.EncryptionConstant, repaired.EncryptionConstant);
        Assert.Equal(original.ID32, repaired.ID32);
        Assert.Equal(original.Version, repaired.Version);
        Assert.Equal(original.MetLocation, repaired.MetLocation);
        Assert.Equal(original.MetLevel, repaired.MetLevel);
        Assert.Equal(original.Moves, repaired.Moves);
        Assert.Equal(original.OriginalTrainerName, repaired.OriginalTrainerName);
        Assert.Equal(510, repaired.EV_HP + repaired.EV_ATK + repaired.EV_DEF +
            repaired.EV_SPE + repaired.EV_SPA + repaired.EV_SPD);
        Assert.Equal(repaired.GetMovePP(repaired.Move1, repaired.Move1_PPUps), repaired.Move1_PP);
    }

    [Fact]
    public void RejectsIncompleteTransactionWithoutMutatingInput()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var input = NativeRepairFixture.Create(sav);
        input.Ability = 0;
        input.SetEVs([255, 255, 255, 255, 255, 255]);
        input.Ball = 0;
        input.RefreshChecksum();
        var bytes = input.Data.ToArray();
        Assert.Null(CombinedLocalRepair.TryRepair(input));
        Assert.Equal(bytes, input.Data.ToArray());
    }
}
