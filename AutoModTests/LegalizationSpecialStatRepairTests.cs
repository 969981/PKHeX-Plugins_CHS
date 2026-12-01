using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationSpecialStatRepairTests
{
    [Theory]
    [InlineData(GameVersion.GP)]
    [InlineData(GameVersion.PLA)]
    [InlineData(GameVersion.ZA)]
    public void SpecialStatCorrectionDoesNotRegenerateIdentity(GameVersion game)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        TrainerSettings.Register(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        original.RefreshChecksum();
        Assert.True(new LegalityAnalysis(original).Valid);
        var input = RepairEntityClone.CopyDecoded(original);
        if (game == GameVersion.GP)
            input.SetEVs([255, 255, 255, 255, 255, 255]);
        else
            input.Move1_PP = 255;
        input.RefreshChecksum();
        var before = new LegalityAnalysis(input);
        Assert.False(before.Valid, before.Report());
        var snapshot = RepairSnapshot.Capture(input);
        APILegality.Timeout = 0;
        var direct = IndependentStatRepair.TryRepair(input);
        Assert.True(direct is not null, $"{game}: {before.Report()}");
        var repaired = sav.LegalizeWithTrashAndTerminator(input, before);
        Assert.True(new LegalityAnalysis(repaired).Valid);
        Assert.Equal(original.Data.ToArray(), direct!.Data.ToArray());
        Assert.Equal(original.Data.ToArray(), repaired.Data.ToArray());
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(repaired)).IdentityFields);
    }
}
