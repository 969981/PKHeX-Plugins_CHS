using System.Linq;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationRepairDeltaTests
{
    [Fact]
    public void InputAndReferenceDeltaDistinguishRepairFromCollateralChange()
    {
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var reference = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.SL));
        reference.RefreshChecksum();
        var input = RepairEntityClone.CopyDecoded(reference);
        input.Ability = 0;
        input.RefreshChecksum();
        var before = RepairSnapshot.Capture(input);
        var control = RepairSnapshot.Capture(reference);
        var repair = before.Diff(control);
        Assert.Contains(repair.Fields, z => z.Name == "Ability");
        Assert.Empty(repair.IdentityFields);
        Assert.NotEmpty(repair.Buffers);
        Assert.Empty(control.Diff(control).Fields);
        Assert.Empty(control.Diff(control).Buffers);
        var modified = RepairEntityClone.CopyDecoded(reference);
        modified.PID ^= 1;
        modified.RefreshChecksum();
        Assert.Contains("PID", before.Diff(RepairSnapshot.Capture(modified)).IdentityFields);
        Assert.Contains("PID", control.Diff(RepairSnapshot.Capture(modified)).IdentityFields);
    }

    [Fact]
    public void CollateralUsesObservedTargetsAndPreservesIdentityAccounting()
    {
        var sav = BlankSaveFile.Get(GameVersion.B, "ALM");
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.B));
        original.RefreshChecksum();
        var input = RepairEntityClone.CopyDecoded(original);
        input.Ball = 0;
        input.RefreshChecksum();
        var reference = RepairSnapshot.Capture(original);
        var damaged = RepairSnapshot.Capture(input);
        var injected = reference.Diff(damaged);
        var clean = RepairCollateral.Compare(injected, damaged.Diff(reference));
        Assert.Equal(new[] { "Ball" }, clean.TargetFields);
        Assert.Empty(clean.NonTargetFields);
        Assert.Empty(clean.NonTargetIdentityFields);
        var changed = RepairEntityClone.CopyDecoded(original);
        changed.PID ^= 1;
        changed.RefreshChecksum();
        var collateral = RepairCollateral.Compare(injected, damaged.Diff(RepairSnapshot.Capture(changed)));
        Assert.Contains("PID", collateral.NonTargetIdentityFields);
        Assert.DoesNotContain("Ball", collateral.NonTargetFields);
    }

    [Theory]
    [InlineData(GameVersion.RD)]
    [InlineData(GameVersion.GD)]
    public void ExternalNameMutationIsDetectedEvenWhenDataDoesNotChange(GameVersion game)
    {
        var sav = BlankSaveFile.Get(game, "ALM");
        var pk = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        var before = RepairSnapshot.Capture(pk);
        pk.OriginalTrainerTrash[0] ^= 1;
        var delta = before.Diff(RepairSnapshot.Capture(pk));
        Assert.Contains(delta.Buffers, z => z.Name == "OriginalTrainerTrash" && z.ChangedOffsets.Contains(0));
        Assert.DoesNotContain(delta.Buffers, z => z.Name == "Data");
    }
}
