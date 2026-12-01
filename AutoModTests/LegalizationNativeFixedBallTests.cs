using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationNativeFixedBallTests
{
    [Theory]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.B)]
    public void PreGen6HatchBallRepairPreservesIdentity(GameVersion game)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        TrainerSettings.Register(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        original.RefreshChecksum();
        var control = new LegalityAnalysis(original);
        Assert.True(control.Valid, control.Report());
        Assert.IsAssignableFrom<IEncounterEgg>(control.EncounterOriginal);
        Assert.Equal((byte)Ball.Poke, original.Ball);
        var input = RepairEntityClone.CopyDecoded(original);
        input.Ball = 0;
        input.RefreshChecksum();
        var before = new LegalityAnalysis(input);
        Assert.False(before.Valid, before.Report());
        var snapshot = RepairSnapshot.Capture(input);
        APILegality.Timeout = 0;
        var direct = NativeFixedBallRepair.TryRepair(input, before);
        Assert.True(direct is not null, before.Report());
        Assert.Equal(original.Data.ToArray(), direct!.Data.ToArray());
        var result = sav.LegalizeWithTrashAndTerminator(input, before);
        Assert.Equal(original.Data.ToArray(), result.Data.ToArray());
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);
        var delta = snapshot.Diff(RepairSnapshot.Capture(result));
        Assert.Equal(new[] { "Ball" }, delta.IdentityFields);
    }

    [Fact]
    public void DoesNotChooseWildBallOrRecoverUnknownGift()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.E, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        var trainer = new SimpleTrainerInfo(GameVersion.E) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
        var enc = new EncounterStatic3((ushort)Species.Rayquaza, 70, GameVersion.RSE) { Location = 85 };
        var input = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted with { Shiny = Shiny.Never });
        Assert.True(new LegalityAnalysis(input).Valid);
        input.Ball = 0;
        input.RefreshChecksum();
        var snapshot = RepairSnapshot.Capture(input);
        Assert.Null(NativeFixedBallRepair.TryRepair(input, new LegalityAnalysis(input)));
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);

        var sv = BlankSaveFile.Get(GameVersion.SL, "ALM");
        RecentTrainerCache.SetRecentTrainer(sv);
        var gift = FixedRepairCorpus.Load(sv, FixedRepairCorpus.Get(GameVersion.SL));
        gift.Ball = 0;
        gift.RefreshChecksum();
        snapshot = RepairSnapshot.Capture(gift);
        Assert.Null(NativeFixedBallRepair.TryRepair(gift, new LegalityAnalysis(gift)));
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(gift)).Buffers);
    }
}
