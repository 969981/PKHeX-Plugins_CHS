using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationCorrelatedAbilityTests
{
    [Theory]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.B)]
    [InlineData(GameVersion.ZA)]
    public void NativeAbilityIdUsesExistingSlotWithoutRegeneration(GameVersion game)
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
        input.Ability = 0;
        input.RefreshChecksum();
        var before = new LegalityAnalysis(input);
        Assert.False(before.Valid);
        var snapshot = RepairSnapshot.Capture(input);
        APILegality.Timeout = 0;
        var direct = NativeCorrelatedAbilityRepair.TryRepair(input, before);
        Assert.True(direct is not null, $"{game}: {before.Report()}");
        var repaired = sav.LegalizeWithTrashAndTerminator(input, before);
        Assert.Equal(original.Data.ToArray(), direct!.Data.ToArray());
        Assert.Equal(original.Data.ToArray(), repaired.Data.ToArray());
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(repaired)).IdentityFields);
        Assert.Equal(input.AbilityNumber, repaired.AbilityNumber);
    }

    [Fact]
    public void DoesNotGuessMissingSlotOrUnmatchedOrigin()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.ZA, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var input = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.ZA));
        input.Ability = 0;
        input.AbilityNumber = 0;
        input.RefreshChecksum();
        var snapshot = RepairSnapshot.Capture(input);
        Assert.Null(NativeCorrelatedAbilityRepair.TryRepair(input, new LegalityAnalysis(input)));
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);
    }

    [Fact]
    public void ZaProbeDoesNotInventEncounterLocation()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.ZA, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var input = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.ZA));
        input.Ability = 0;
        input.MetLocation = ushort.MaxValue;
        input.RefreshChecksum();
        var snapshot = RepairSnapshot.Capture(input);
        Assert.Null(NativeCorrelatedAbilityRepair.TryRepair(input, new LegalityAnalysis(input)));
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);
    }
}
