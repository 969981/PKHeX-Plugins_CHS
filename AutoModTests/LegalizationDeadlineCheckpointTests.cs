using System;
using System.Threading;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationDeadlineCheckpointTests
{
    [Fact]
    public void AcceptedSnapshotIsIsolatedAndCancellationWins()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var original = NativeRepairFixture.Create(sav);
        var source = original.Clone();
        source.Ability = 0;
        source.RefreshChecksum();
        var checkpoint = new RepairCandidateCheckpoint(source);
        Assert.Null(checkpoint.TryGet(CancellationToken.None));
        checkpoint.Capture(source);
        Assert.Null(checkpoint.TryGet(CancellationToken.None));
        var accepted = original.Clone();
        checkpoint.Capture(accepted);
        var bytes = original.Data.ToArray();
        accepted.Ability = 0;
        accepted.RefreshChecksum();
        var result = checkpoint.TryGet(CancellationToken.None);
        Assert.NotNull(result);
        Assert.Equal(bytes, result.Data.ToArray());
        result.Ability = 0;
        Assert.Equal(bytes, checkpoint.TryGet(CancellationToken.None)!.Data.ToArray());
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => checkpoint.TryGet(cts.Token));
    }

    [Fact]
    public void ZeroBudgetRepairSearchDoesNotPromoteAnInputTemplate()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var original = NativeRepairFixture.Create(sav);
        var set = new RegenTemplate(original, original.Format);
        APILegality.Timeout = 0;
        var result = sav.GetLegalFromTemplateRepairTimeout(original, set, CancellationToken.None);
        Assert.Equal(LegalizationResult.Timeout, result.Status);
        Assert.Equal("DeadlineExceeded", result.Failure?.Code);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() =>
            sav.GetLegalFromTemplateRepairTimeout(original, set, cts.Token));
    }
}
