using System.Linq;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationPlaMetadataTests
{
    [Fact]
    public void PinnedPlaEvRepairLeavesGanbaruAndIdentityUnchanged()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.PLA, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = Assert.IsType<PA8>(FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.PLA)));
        Assert.True(new LegalityAnalysis(original).Valid);
        var input = original.Clone();
        input.SetEVs([255, 255, 255, 255, 255, 255]);
        input.RefreshChecksum();
        var bytes = input.Data.ToArray();
        Assert.False(new LegalityAnalysis(input).Valid);
        APILegality.Timeout = 0;
        var result = Assert.IsType<PA8>(IndependentStatRepair.TryRepair(input));
        Assert.True(new LegalityAnalysis(result).Valid);
        Assert.Equal(510, result.EVTotal);
        Assert.Equal(bytes, input.Data.ToArray());
        Assert.Equal(original.Data.Slice(0xA4, 6).ToArray(), result.Data.Slice(0xA4, 6).ToArray());
        Assert.Equal(original.PID, result.PID);
        Assert.Equal(original.EncryptionConstant, result.EncryptionConstant);
        Assert.Equal(original.ID32, result.ID32);
        Assert.Equal(original.Version, result.Version);
        Assert.Equal(original.Moves, result.Moves);
    }
}
