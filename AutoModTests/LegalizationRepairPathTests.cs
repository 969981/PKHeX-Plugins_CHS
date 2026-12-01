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

    [Fact]
    public void Gen3RepairTemplateRetainsSourceLanguageWithoutChangingOrdinaryConstructor()
    {
        var pk = new PK3
        {
            Species = (ushort)Species.Zigzagoon, Version = GameVersion.E,
            Language = (int)LanguageID.Japanese, OriginalTrainerName = "ＡＢ",
            TID16 = 12345, SID16 = 54321, OriginalTrainerGender = 1,
            MetLocation = 16, MetLevel = 3
        };
        var original = RepairSnapshot.Capture(pk);
        var ordinary = new RegenSet(pk);
        var repair = new RegenSet(pk, preserveMetData: false, preserveNativeTrainerLanguage: true);
        Assert.Null(ordinary.Extra.Language);
        Assert.Equal((int)LanguageID.English, ordinary.Trainer!.Language);
        Assert.Equal(LanguageID.Japanese, repair.Extra.Language);
        Assert.Equal(pk.Language, repair.Trainer!.Language);
        Assert.Equal(pk.OriginalTrainerName, repair.Trainer.OT);
        Assert.Equal(pk.ID32, repair.Trainer.ID32);
        Assert.Equal(pk.OriginalTrainerGender, repair.Trainer.Gender);
        Assert.False(repair.TryGetBatchValue("MetLocation", out _));
        Assert.Empty(original.Diff(RepairSnapshot.Capture(pk)).Buffers);
        pk.FatefulEncounter = true;
        Assert.Null(new RegenSet(pk, false, true).Extra.Language);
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
