using System.Linq;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationZaMoveGapTests
{
    [Fact]
    public void NativeGapCompactsExistingMovesWithoutRegeneration()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        var sav = BlankSaveFile.Get(GameVersion.ZA, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        TrainerSettings.Register(sav);
        var reference = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.ZA));
        Assert.True(new LegalityAnalysis(reference).Valid);
        var input = RepairEntityClone.CopyDecoded(reference);
        input.Move1 = 0;
        input.RefreshChecksum();
        var before = new LegalityAnalysis(input);
        Assert.False(before.Valid, before.Report());
        var snapshot = RepairSnapshot.Capture(input);
        var remaining = new[] { input.Move1, input.Move2, input.Move3, input.Move4 }.Where(z => z != 0).ToArray();
        Assert.NotEmpty(remaining);
        APILegality.Timeout = 0;
        var result = NativeZaMoveGapRepair.TryRepair(input, before);
        Assert.True(result is not null, before.Report());
        Assert.True(new LegalityAnalysis(result!).Valid);
        Assert.Equal(remaining, new[] { result!.Move1, result.Move2, result.Move3, result.Move4 }.Where(z => z != 0).ToArray());
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(result)).IdentityFields);
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);
        var api = sav.LegalizeWithTrashAndTerminator(input, before);
        Assert.Equal(result.Data.ToArray(), api.Data.ToArray());
    }

    [Fact]
    public void AllEmptyMovesAreNotInvented()
    {
        var sav = BlankSaveFile.Get(GameVersion.ZA, "ALM");
        var input = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.ZA));
        input.Move1 = input.Move2 = input.Move3 = input.Move4 = 0;
        input.RefreshChecksum();
        var snapshot = RepairSnapshot.Capture(input);
        Assert.Null(NativeZaMoveGapRepair.TryRepair(input, new LegalityAnalysis(input)));
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);
    }
}
