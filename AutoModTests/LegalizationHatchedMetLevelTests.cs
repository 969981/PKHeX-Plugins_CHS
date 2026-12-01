using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationHatchedMetLevelTests
{
    [Theory]
    [InlineData(GameVersion.B)]
    [InlineData(GameVersion.BD)]
    public void PinnedNativeHatchRestoresOnlyDeterministicLevel(GameVersion game)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        TrainerSettings.Register(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        var valid = new LegalityAnalysis(original);
        Assert.True(valid.Valid, valid.Report());
        Assert.IsAssignableFrom<IEncounterEgg>(valid.EncounterOriginal);
        Assert.True(original.WasEgg);
        Assert.Equal(1, (int)original.MetLevel);

        // Historical PB8 fixture carries a zero checksum. Compare against the
        // canonical refreshed control, not stale checksum bytes in the archive.
        original.RefreshChecksum();
        var input = RepairEntityClone.CopyDecoded(original);
        input.MetLevel = 0;
        input.RefreshChecksum();
        var bytes = input.Data.ToArray();
        var before = new LegalityAnalysis(input);
        Assert.False(before.Valid);
        APILegality.Timeout = 0;
        var result = HatchedMetLevelRepair.TryRepair(input, before);
        Assert.NotNull(result);
        Assert.Equal(original.Data.ToArray(), result.Data.ToArray());
        Assert.Equal(bytes, input.Data.ToArray());
        var api = sav.LegalizeWithTrashAndTerminator(input, before);
        Assert.Equal(original.Data.ToArray(), api.Data.ToArray());
        Assert.Equal("NativeHatched", RepairEncounterDiagnostic.Capture(input, before).OriginClass);
    }

    [Theory]
    [InlineData(GameVersion.B)]
    [InlineData(GameVersion.BD)]
    public void UnknownHatchLocationOrFatefulIdentityIsNotGuessed(GameVersion game)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        var input = RepairEntityClone.CopyDecoded(original);
        input.MetLocation = ushort.MaxValue;
        input.RefreshChecksum();
        var bytes = input.Data.ToArray();
        Assert.Null(HatchedMetLevelRepair.TryRepair(input, new LegalityAnalysis(input)));
        Assert.Equal(bytes, input.Data.ToArray());

        var fateful = RepairEntityClone.CopyDecoded(original);
        fateful.FatefulEncounter = true;
        fateful.MetLevel = 0;
        fateful.RefreshChecksum();
        var la = new LegalityAnalysis(fateful);
        Assert.Null(HatchedMetLevelRepair.TryRepair(fateful, la));
        Assert.Equal("GiftOrFateful", RepairEncounterDiagnostic.Capture(fateful, la).OriginClass);
    }
}
