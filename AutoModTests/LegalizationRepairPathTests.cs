using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationRepairPathTests
{
    [Fact]
    public void PathReportsActualLocalBranchAndAlreadyLegal()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.B, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.B));
        Assert.True(new LegalityAnalysis(original).Valid);
        Assert.Same(original, sav.LegalizeWithTrashAndTerminator(original, out var control));
        Assert.Equal(RepairPath.AlreadyLegal, control);
        var input = RepairEntityClone.CopyDecoded(original);
        input.Ball = 0;
        input.RefreshChecksum();
        APILegality.Timeout = 0;
        var repaired = sav.LegalizeWithTrashAndTerminator(input, out var path);
        Assert.Equal(RepairPath.FixedBall, path);
        Assert.True(new LegalityAnalysis(repaired).Valid);
    }

    [Fact]
    public void TrainerAuditSeparatesGeneratorChangesFromFinalization()
    {
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.SL));
        var before = RepairTrainerState.Capture(original);
        var generated = RepairEntityClone.CopyDecoded(original);
        generated.OriginalTrainerName = "GEN";
        generated.TID16 ^= 1;
        var intermediate = RepairTrainerState.Capture(generated);
        generated.HandlingTrainerName = "HANDLER";
        var finalized = RepairTrainerState.Capture(generated);
        var delta = RepairTrainerTransition.Compare(before, intermediate, finalized, true);
        Assert.Contains("OT", delta.GenerationChanges);
        Assert.Contains("TrainerID", delta.GenerationChanges);
        Assert.DoesNotContain("HT", delta.GenerationChanges);
        Assert.Contains("HT", delta.FinalizationChanges);
        Assert.DoesNotContain("OT", delta.FinalizationChanges);
        Assert.True(delta.FinalValid);
        Assert.Equal(before, RepairTrainerState.Capture(original));
    }

    [Theory]
    [InlineData(GameVersion.B)]
    [InlineData(GameVersion.SL)]
    public void VersionProbeIsReadOnlyAndIncludesValidControlVersion(GameVersion game)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        Assert.True(new LegalityAnalysis(original).Valid);
        var expected = original.Version;
        Assert.Equal(0, OriginVersionProbe.Inspect(original).Attempted);
        var input = RepairEntityClone.CopyDecoded(original);
        input.Version = GameVersion.Any;
        input.RefreshChecksum();
        var snapshot = RepairSnapshot.Capture(input);
        var probe = OriginVersionProbe.Inspect(input);
        Assert.True(probe.Attempted > 0);
        Assert.Contains(expected.ToString(), probe.CompatibleVersions);
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);
    }
}
