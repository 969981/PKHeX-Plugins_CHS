using System;
using System.Linq;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationIndependentStatRepairTests
{
    [Theory]
    [InlineData("EV")]
    [InlineData("PP")]
    [InlineData("EV+PP")]
    public void CorrectsBoundsWithoutRegeneratingIdentity(string fault)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        APILegality.UseTrainerData = false;
        APILegality.MatchRequestedBuild = false;
        APILegality.GameVersionPriority = GameVersionPriorityType.NativeOnly;
        APILegality.Timeout = 30;
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        TrainerSettings.Register(sav);
        var generated = sav.GetLegalFromSet(new RegenTemplate(new ShowdownSet("Pikachu"), sav.Generation) { Level = 100 });
        Assert.Equal(LegalizationResult.Regenerated, generated.Status);
        var pk = generated.Created;
        Assert.True(new LegalityAnalysis(pk).Valid);
        var input = pk.Clone();
        if (fault.Contains("EV", StringComparison.Ordinal))
            input.SetEVs([255, 255, 255, 255, 255, 255]);
        if (fault.Contains("PP", StringComparison.Ordinal))
            input.Move1_PP = 255;
        input.RefreshChecksum();
        Assert.False(new LegalityAnalysis(input).Valid);
        var before = input.Data.ToArray();
        APILegality.Timeout = 0; // local repair must not rely on RNG search
        var repaired = sav.LegalizeWithTrashAndTerminator(input);
        Assert.True(new LegalityAnalysis(repaired).Valid, new LegalityAnalysis(repaired).Report());
        Assert.Equal(before, input.Data.ToArray());
        Assert.Equal(input.PID, repaired.PID);
        Assert.Equal(input.EncryptionConstant, repaired.EncryptionConstant);
        Assert.Equal(input.ID32, repaired.ID32);
        Assert.Equal(input.Version, repaired.Version);
        Assert.Equal(input.MetLocation, repaired.MetLocation);
        Assert.Equal(input.MetLevel, repaired.MetLevel);
        Assert.Equal(input.OriginalTrainerName, repaired.OriginalTrainerName);
        Assert.Equal(input.Moves, repaired.Moves);
        Assert.Equal(input.IV_HP, repaired.IV_HP);
        Assert.Equal(input.IV_ATK, repaired.IV_ATK);
        Assert.Equal(input.IV_DEF, repaired.IV_DEF);
        Assert.Equal(input.IV_SPE, repaired.IV_SPE);
        Assert.Equal(input.IV_SPA, repaired.IV_SPA);
        Assert.Equal(input.IV_SPD, repaired.IV_SPD);
        if (fault.Contains("EV", StringComparison.Ordinal))
            Assert.Equal(510, repaired.EV_HP + repaired.EV_ATK + repaired.EV_DEF +
                repaired.EV_SPE + repaired.EV_SPA + repaired.EV_SPD);
        if (fault.Contains("PP", StringComparison.Ordinal))
            Assert.Equal(repaired.GetMovePP(repaired.Move1, repaired.Move1_PPUps), repaired.Move1_PP);
        Assert.Same(pk, sav.LegalizeWithTrashAndTerminator(pk));
    }
}
