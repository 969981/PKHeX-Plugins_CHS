using System;
using System.Linq;
using System.Threading;
using AutoModPlugins;
using PKHeX.Core;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public class CustomToolsBatchCoreTests
{
    static CustomToolsBatchCoreTests() => TestUtil.InitializePKHeXEnvironment();

    private static SAV9SV MakeSave()
    {
        var save = new SAV9SV();
        var pk = EntityBlank.GetBlank(save);
        pk.Species = (ushort)Species.Pikachu;
        pk.RefreshChecksum();
        save.SetBoxSlotAtIndex(pk, 0, 0, EntityImportSettings.None);
        save.SetBoxSlotAtIndex(pk.Clone(), 1, 0, EntityImportSettings.None);
        return save;
    }

    private static PKM Change(PKM source)
    {
        source.IV_HP = (source.IV_HP + 1) % 32;
        source.RefreshChecksum();
        return source;
    }

    [Fact]
    public void ScopeAndCandidateIsolationLeaveOriginalUntouched()
    {
        var save = MakeSave();
        var original = save.GetBoxSlotAtIndex(0).Data.ToArray();
        var snapshot = save.Clone();
        var plan = CustomTools.PrepareCandidateBatch(snapshot, (source, _) => Change(source),
            CancellationToken.None, include: (index, _) => index == 0);
        Assert.Single(plan.Changes);
        Assert.True(snapshot.GetBoxSlotAtIndex(0).Data.SequenceEqual(original));
        Assert.True(save.GetBoxSlotAtIndex(0).Data.SequenceEqual(original));
    }

    [Fact]
    public void SilentWriterFailureTriggersVerifiedSlotRollback()
    {
        var save = MakeSave();
        var original = save.GetBoxSlotAtIndex(0).Data.ToArray();
        var plan = CustomTools.PrepareCandidateBatch(save.Clone(), (source, _) => Change(source),
            CancellationToken.None, include: (index, _) => index == 0);
        Assert.Single(plan.Changes);
        var status = CustomTools.CommitCandidateBatch(save, plan, out _, (_, _, _) => { });
        Assert.Equal(CustomTools.BatchCommitStatus.SlotRollbackVerified, status);
        Assert.True(save.GetBoxSlotAtIndex(0).Data.SequenceEqual(original));
    }

    [Fact]
    public void NormalWriterPassesReadback()
    {
        var save = MakeSave();
        var plan = CustomTools.PrepareCandidateBatch(save.Clone(), (source, _) => Change(source),
            CancellationToken.None, include: (index, _) => index == 0);
        Assert.Single(plan.Changes);
        Assert.Equal(CustomTools.BatchCommitStatus.Applied, CustomTools.CommitCandidateBatch(save, plan, out _));
        Assert.Equal(plan.Changes[0].Candidate.IV_HP, save.GetBoxSlotAtIndex(0).IV_HP);
    }
}
