using System;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationMatchedGiftAbilityTests
{
    [Theory]
    [InlineData(GameVersion.X)]
    [InlineData(GameVersion.US)]
    [InlineData(GameVersion.GP)]
    [InlineData(GameVersion.SW)]
    [InlineData(GameVersion.SL)]
    public void PinnedGiftRepairsOnlyAbilityIdAndChecksum(GameVersion game)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        TrainerSettings.Register(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        original.RefreshChecksum();
        var beforeControl = new LegalityAnalysis(original);
        Assert.True(beforeControl.Valid, beforeControl.Report());
        var gift = Assert.IsAssignableFrom<DataMysteryGift>(beforeControl.EncounterOriginal);

        var input = RepairEntityClone.CopyDecoded(original);
        input.Ability = 0;
        input.RefreshChecksum();
        var bytes = input.Data.ToArray();
        var before = new LegalityAnalysis(input);
        Assert.False(before.Valid);
        APILegality.Timeout = 0;

        var result = MatchedGiftAbilityRepair.TryRepair(input, before);
        Assert.True(result is not null, $"Gift repair rejected: {game} {before.Report()}");
        Assert.Equal(original.Data.ToArray(), result!.Data.ToArray());
        Assert.Equal(bytes, input.Data.ToArray());
        var after = new LegalityAnalysis(result);
        Assert.True(after.Valid, after.Report());
        var matched = Assert.IsAssignableFrom<DataMysteryGift>(after.EncounterOriginal);
        Assert.Equal(gift.GetType(), matched.GetType());
        Assert.Equal(gift.Data.ToArray(), matched.Data.ToArray());
        var api = sav.LegalizeWithTrashAndTerminator(input, before);
        Assert.Equal(original.Data.ToArray(), api.Data.ToArray());
    }

    [Fact]
    public void UnmatchedGiftOrUnknownAbilitySlotIsNotInferred()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.SL));
        var input = RepairEntityClone.CopyDecoded(original);
        input.Ability = 0;
        input.AbilityNumber = 0;
        input.RefreshChecksum();
        var bytes = input.Data.ToArray();
        Assert.Null(MatchedGiftAbilityRepair.TryRepair(input, new LegalityAnalysis(input)));
        Assert.Equal(bytes, input.Data.ToArray());

        input = RepairEntityClone.CopyDecoded(original);
        input.Ability = 0;
        input.MetLocation = ushort.MaxValue;
        input.RefreshChecksum();
        bytes = input.Data.ToArray();
        Assert.Null(MatchedGiftAbilityRepair.TryRepair(input, new LegalityAnalysis(input)));
        Assert.Equal(bytes, input.Data.ToArray());
    }
}
