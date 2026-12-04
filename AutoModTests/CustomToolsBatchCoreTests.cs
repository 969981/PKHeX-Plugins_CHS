using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using AutoModPlugins;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public class CustomToolsBatchCoreTests(ITestOutputHelper output)
{
    static CustomToolsBatchCoreTests() => TestUtil.InitializePKHeXEnvironment();

    private delegate void CandidateMoveVerifier(Span<MoveResult> result, PKM pk, IEncounterTemplate enc, EvolutionHistory history);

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
        var snapshot = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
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
        var plan = CustomTools.PrepareCandidateBatch(PKHeXCompatibilityCore.CreateBatchSnapshot(save), (source, _) => Change(source),
            CancellationToken.None, include: (index, _) => index == 0);
        Assert.Single(plan.Changes);
        var status = CustomTools.CommitCandidateBatch(save, plan, out _, (_, _, _) => { });
        Assert.Equal(CustomTools.BatchCommitStatus.SaveRollbackVerified, status);
        Assert.True(save.GetBoxSlotAtIndex(0).Data.SequenceEqual(original));
    }

    [Fact]
    public void NormalWriterPassesReadback()
    {
        var save = MakeSave();
        var plan = CustomTools.PrepareCandidateBatch(PKHeXCompatibilityCore.CreateBatchSnapshot(save), (source, _) => Change(source),
            CancellationToken.None, include: (index, _) => index == 0);
        Assert.Single(plan.Changes);
        Assert.Equal(CustomTools.BatchCommitStatus.Applied, CustomTools.CommitCandidateBatch(save, plan, out _));
        Assert.Equal(plan.Changes[0].Candidate.IV_HP, save.GetBoxSlotAtIndex(0).IV_HP);
    }

    [Fact]
    public void FailedWriteRestoresUnplannedSlotAndEditedStateOnSV()
    {
        var save = MakeSave();
        save.State.Edited = false;
        var original = save.GetBoxSlotAtIndex(save.BoxSlotCount).Data.ToArray();
        var plan = CustomTools.PrepareCandidateBatch(PKHeXCompatibilityCore.CreateBatchSnapshot(save), (source, _) => Change(source),
            CancellationToken.None, include: (index, _) => index == 0);
        Assert.Single(plan.Changes);
        var status = CustomTools.CommitCandidateBatch(save, plan, out _, (active, candidate, index) =>
        {
            active.SetBoxSlotAtIndex(candidate, index, EntityImportSettings.None);
            var extra = active.GetBoxSlotAtIndex(active.BoxSlotCount);
            active.SetBoxSlotAtIndex(Change(extra), active.BoxSlotCount, EntityImportSettings.None);
            active.State.Edited = true;
            throw new InvalidOperationException("Injected after unrelated slot change.");
        });
        Assert.Equal(CustomTools.BatchCommitStatus.SaveRollbackVerified, status);
        Assert.True(save.GetBoxSlotAtIndex(save.BoxSlotCount).Data.SequenceEqual(original));
        Assert.False(save.State.Edited);
    }

    [Fact]
    public void PreviewReportsExplicitIVAndRawByteDifference()
    {
        var source = MakeSave().GetBoxSlotAtIndex(0);
        var candidate = Change(source.Clone());
        var fields = BatchFieldDiff.Describe(source, candidate);
        Assert.Contains(fields, z => z.StartsWith("IV:"));
        Assert.Contains(fields, z => z.StartsWith("原始数据差异："));
    }

    [Fact]
    public void ScopedClearOnlyRemovesSelectedSlotAndPreservesOtherBox()
    {
        var save = MakeSave();
        var scope = new BatchScope(0, 0, save.BoxSlotCount, Species: (int)Species.Pikachu);
        var other = save.GetBoxSlotAtIndex(save.BoxSlotCount).Data.ToArray();
        var plan = CustomTools.PrepareCandidateBatch(PKHeXCompatibilityCore.CreateBatchSnapshot(save),
            (_, context) => CustomTools.GetClearSlotCandidate(context), CancellationToken.None,
            include: scope.Includes, importSettings: EntityImportSettings.None);
        Assert.Single(plan.Changes);
        Assert.Equal(CustomTools.BatchCommitStatus.Applied, CustomTools.CommitCandidateBatch(save, plan, out _));
        Assert.Equal(0, (int)save.GetBoxSlotAtIndex(0).Species);
        Assert.True(save.GetBoxSlotAtIndex(save.BoxSlotCount).Data.SequenceEqual(other));
    }

    [Fact]
    public void ScopeFiltersSpeciesShinyAndEggState()
    {
        var source = MakeSave().GetBoxSlotAtIndex(0);
        var scope = new BatchScope(0, 0, 30, Species: (int)Species.Pikachu, SkipEggs: true);
        Assert.True(scope.Includes(0, source));
        Assert.False(scope.Includes(30, source));
        source.IsEgg = true;
        Assert.False(scope.Includes(0, source));
        source.IsEgg = false;
        source.Species = (ushort)Species.Eevee;
        Assert.False(scope.Includes(0, source));
    }

    [Fact]
    public void HeadlessCoreReportsFilteredAndMissingCandidates()
    {
        var save = MakeSave();
        var plan = BoxBatchCore.PrepareCandidateBatch(PKHeXCompatibilityCore.CreateBatchSnapshot(save), (_, _) => null,
            CancellationToken.None, include: (index, _) => index == 0);
        Assert.Empty(plan.Changes);
        Assert.Contains(plan.Diagnostics, z => z.Index == 0 && z.Reason == BatchSkipReason.NoCandidate);
        Assert.Contains(plan.Diagnostics, z => z.Index == save.BoxSlotCount && z.Reason == BatchSkipReason.OutsideScope);
        Assert.Equal(0, BoxBatchCore.Execute(save, plan).AppliedCount);
    }

    [Fact]
    public void HeadlessCoreDoesNotReturnWrongFormatCandidate()
    {
        var save = MakeSave();
        var plan = BoxBatchCore.PrepareCandidateBatch(PKHeXCompatibilityCore.CreateBatchSnapshot(save), (_, _) => new PK7(),
            CancellationToken.None, include: (index, _) => index == 0);
        Assert.Empty(plan.Changes);
        Assert.Contains(plan.Diagnostics, z => z.Reason == BatchSkipReason.WrongFormat);
    }

    [Fact]
    public void AuditSeparatesPreviewAndCommittedReadback()
    {
        var save = MakeSave();
        var plan = BoxBatchCore.PrepareCandidateBatch(PKHeXCompatibilityCore.CreateBatchSnapshot(save), (source, _) => Change(source),
            CancellationToken.None, include: (index, _) => index == 0,
            importSettings: EntityImportSettings.None);
        var preview = BatchAuditCore.Create("IV test", plan);
        var proposed = Assert.Single(preview.Rows, z => z.Status == "Planned");
        Assert.Null(proposed.ActualHash);
        Assert.Equal(BatchWriteStatus.Applied, BoxBatchCore.Execute(save, plan).Status);
        var audit = BatchAuditCore.Create("IV test", plan, save);
        var actual = Assert.Single(audit.Rows, z => z.Status == "Applied");
        Assert.NotNull(actual.ActualHash);
        Assert.Contains(actual.ActualDiff, z => z.StartsWith("IV:"));
        Assert.Contains("CommittedReadback", BatchAuditCore.ToJson(audit));
        Assert.Contains("actual_sha256", BatchAuditCore.ToCsv(audit));
    }

    [Fact]
    public void CsvEscapesFormulaPrefixAndQuotes()
    {
        var report = new BatchAuditReport("=1+1", "Preview", "SL", DateTimeOffset.UtcNow,
            [new BatchAuditRow(0, 1, 1, 25, "Planned", null, null, null, null,
                ["name: A, B"], [], [])]);
        var csv = BatchAuditCore.ToCsv(report);
        Assert.Contains("'=1+1", csv);
        Assert.Contains("\"name: A, B\"", csv);
    }

    [Fact]
    public void DateMutationGuardRejectsNonTargetIVChange()
    {
        var source = MakeSave().GetBoxSlotAtIndex(0);
        var candidate = source.Clone();
        candidate.MetDate = new DateOnly(2025, 1, 1);
        candidate.RefreshChecksum();
        Assert.True(BatchMutationGuard.Allows(source, candidate, BatchMutationPolicy.MetDatesOnly));
        Change(candidate);
        Assert.False(BatchMutationGuard.Allows(source, candidate, BatchMutationPolicy.MetDatesOnly));
    }

    [Fact]
    public void StrictMutationPolicyRejectsWrongFieldBeforeCommit()
    {
        var save = MakeSave();
        var plan = BoxBatchCore.PrepareCandidateBatch(PKHeXCompatibilityCore.CreateBatchSnapshot(save), (source, _) => Change(source),
            CancellationToken.None, include: (index, _) => index == 0,
            mutationPolicy: BatchMutationPolicy.MetDatesOnly);
        Assert.Empty(plan.Changes);
        Assert.Contains(plan.Diagnostics, z => z.Reason == BatchSkipReason.NonTargetChange);
    }

    [Fact]
    public void MovesPolicyRejectsUnrelatedIVChange()
    {
        var source = MakeSave().GetBoxSlotAtIndex(0);
        var candidate = source.Clone();
        candidate.SetMoves([(ushort)Move.Tackle, 0, 0, 0]);
        candidate.RefreshChecksum();
        Assert.True(BatchMutationGuard.Allows(source, candidate, BatchMutationPolicy.MovesOnly));
        Assert.False(BatchMutationGuard.Allows(source, Change(candidate), BatchMutationPolicy.MovesOnly));
    }

    [Fact]
    public void RelearnPolicyRejectsCurrentMoveChange()
    {
        var source = MakeSave().GetBoxSlotAtIndex(0);
        var candidate = source.Clone();
        candidate.SetRelearnMoves([(ushort)Move.Tackle, 0, 0, 0]);
        candidate.RefreshChecksum();
        Assert.True(BatchMutationGuard.Allows(source, candidate, BatchMutationPolicy.RelearnOnly));
        candidate.SetMoves([(ushort)Move.Tackle, 0, 0, 0]);
        candidate.RefreshChecksum();
        Assert.False(BatchMutationGuard.Allows(source, candidate, BatchMutationPolicy.RelearnOnly));
    }

    [Fact]
    public void SmartStatsPolicyRequiresExplicitIVOptIn()
    {
        var source = MakeSave().GetBoxSlotAtIndex(0);
        var candidate = source.Clone();
        candidate.EV_HP = 252;
        candidate.ResetPartyStats();
        candidate.RefreshChecksum();
        Assert.True(BatchMutationGuard.Allows(source, candidate, BatchMutationPolicy.SmartStats));
        Change(candidate);
        candidate.ResetPartyStats();
        candidate.RefreshChecksum();
        Assert.False(BatchMutationGuard.Allows(source, candidate, BatchMutationPolicy.SmartStats));
        Assert.True(BatchMutationGuard.Allows(source, candidate, BatchMutationPolicy.SmartStatsWithIVs));
        Assert.False(BatchMutationGuard.Allows(source, candidate, BatchMutationPolicy.CachedBuild));
    }

    [Fact]
    public void SnapshotPreservesLiveBattleTeamProtection()
    {
        var save = MakeSave();
        Assert.False(save.IsBoxSlotOverwriteProtected(0));
        save.TeamIndexes.TeamSlots[0] = save.BoxSlotCount;
        save.TeamIndexes.SetIsTeamLocked(0, true);
        var copy = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        Assert.False(copy.IsBoxSlotOverwriteProtected(0));
        Assert.True(copy.IsBoxSlotOverwriteProtected(save.BoxSlotCount));
        Assert.True(PKHeXCompatibilityCore.LiveTeamIndexesMatch(save, copy));
        var plan = BoxBatchCore.PrepareCandidateBatch(copy, (source, _) => Change(source), CancellationToken.None);
        Assert.Single(plan.Changes);
        Assert.Contains(plan.Diagnostics, z => z.Index == save.BoxSlotCount && z.Reason == BatchSkipReason.Protected);
    }

    [Theory]
    [InlineData(GameVersion.FR)]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.R)]
    public void BlankGbaSnapshotDoesNotRequireSerializedSectors(GameVersion version)
    {
        SAV3 save = version switch
        {
            GameVersion.FR => new SAV3FRLG(),
            GameVersion.E => new SAV3E(),
            _ => new SAV3RS()
        };
        save.Version = version;
        save.OT = "ALMUT";
        save.Language = 2;
        var pk = EntityBlank.GetBlank(save);
        pk.Species = (ushort)Species.Pikachu;
        pk.RefreshChecksum();
        save.SetBoxSlotAtIndex(pk, 0, EntityImportSettings.None);
        var copy = Assert.IsAssignableFrom<SAV3>(PKHeXCompatibilityCore.CreateBatchSnapshot(save));
        Assert.Equal(save.Version, copy.Version);
        Assert.Equal(save.OT, copy.OT);
        Assert.True(save.Small.SequenceEqual(copy.Small));
        Assert.True(save.Large.SequenceEqual(copy.Large));
        Assert.True(save.Storage.SequenceEqual(copy.Storage));
        var plan = BoxBatchCore.PrepareCandidateBatch(copy, (source, _) => Change(source),
            CancellationToken.None, importSettings: EntityImportSettings.None);
        Assert.Single(plan.Changes);
        Assert.Equal(BatchWriteStatus.Applied, BoxBatchCore.Execute(save, plan).Status);
    }

    [Theory]
    [InlineData(GameVersion.FR)]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.R)]
    public void BlankGbaFailureRestoresAllLiveBuffers(GameVersion version)
    {
        SAV3 save = version switch
        {
            GameVersion.FR => new SAV3FRLG(),
            GameVersion.E => new SAV3E(),
            _ => new SAV3RS()
        };
        save.Version = version;
        save.OT = "ALMUT";
        save.Language = 2;
        var pk = EntityBlank.GetBlank(save);
        pk.Species = (ushort)Species.Pikachu;
        pk.RefreshChecksum();
        save.SetBoxSlotAtIndex(pk, 0, EntityImportSettings.None);
        save.SetBoxSlotAtIndex(pk.Clone(), 1, EntityImportSettings.None);
        save.State.Edited = false;
        var before = (SAV3)PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        var plan = BoxBatchCore.PrepareCandidateBatch(PKHeXCompatibilityCore.CreateBatchSnapshot(save),
            (source, _) => Change(source), CancellationToken.None,
            include: (index, _) => index == 0, importSettings: EntityImportSettings.None);
        Assert.Single(plan.Changes);
        var status = BoxBatchCore.CommitCandidateBatch(save, plan, out _, (active, candidate, index) =>
        {
            active.SetBoxSlotAtIndex(candidate, index, EntityImportSettings.None);
            active.SetBoxSlotAtIndex(candidate.Clone(), 1, EntityImportSettings.None);
            var gba = (SAV3)active;
            gba.Small[0] ^= 0x40;
            gba.Large[0] ^= 0x40;
            gba.Storage[^1] ^= 0x40;
            gba.Language = 1;
            throw new InvalidOperationException("Injected write failure");
        });
        Assert.Equal(BatchWriteStatus.SaveRollbackVerified, status);
        Assert.True(save.Small.SequenceEqual(before.Small));
        Assert.True(save.Large.SequenceEqual(before.Large));
        Assert.True(save.Storage.SequenceEqual(before.Storage));
        Assert.Equal(before.Language, save.Language);
        Assert.False(save.State.Edited);
    }

    // Synthetic sector-formatted fixtures exercise the actual loaded-save
    // constructors, without distributing a player's save or requiring ROM data.
    [Theory]
    [InlineData(GameVersion.FR, 0x10000)]
    [InlineData(GameVersion.E, 0x20000)]
    [InlineData(GameVersion.R, 0x20000)]
    public void LoadedGbaSnapshotAndRollbackPreserveRawSectorsAndLiveBuffers(GameVersion version, int size)
    {
        var raw = new byte[size];
        for (int slot = 0; slot < size / 0xE000 && slot < 2; slot++)
        {
            for (int sector = 0; sector < 14; sector++)
            {
                int offset = slot * 0xE000 + sector * 0x1000;
                System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(raw.AsSpan(offset + 0xFF4), (short)sector);
            }
            raw[slot * 0xE000 + 6] = 0xFF; // International region.
        }
        SAV3 save = version switch
        {
            GameVersion.FR => new SAV3FRLG(raw),
            GameVersion.E => new SAV3E(raw),
            _ => new SAV3RS(raw)
        };
        Assert.True(save.State.Exportable);
        save.Version = version;
        save.Language = 2;
        save.OT = "ALMUT";
        var pk = EntityBlank.GetBlank(save);
        pk.Species = (ushort)Species.Pikachu;
        pk.RefreshChecksum();
        save.SetBoxSlotAtIndex(pk, 0, EntityImportSettings.None);
        save.State.Edited = false;
        var rawBefore = save.Data.ToArray();
        var smallBefore = save.Small.ToArray();
        var largeBefore = save.Large.ToArray();
        var storageBefore = save.Storage.ToArray();
        var snapshot = (SAV3)PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        Assert.True(save.Data.SequenceEqual(rawBefore));
        Assert.True(snapshot.Data.SequenceEqual(rawBefore));
        Assert.True(snapshot.Small.SequenceEqual(smallBefore));
        Assert.True(snapshot.Large.SequenceEqual(largeBefore));
        Assert.True(snapshot.Storage.SequenceEqual(storageBefore));
        Assert.Equal(version, snapshot.Version);
        var plan = BoxBatchCore.PrepareCandidateBatch(snapshot, (source, _) => Change(source),
            CancellationToken.None, importSettings: EntityImportSettings.None);
        Assert.Single(plan.Changes);
        var result = BoxBatchCore.CommitCandidateBatch(save, plan, out _, (active, candidate, index) =>
        {
            active.SetBoxSlotAtIndex(candidate, index, EntityImportSettings.None);
            var gba = (SAV3)active;
            gba.Data[^1] ^= 0x40;
            gba.Small[0] ^= 0x40;
            gba.Large[0] ^= 0x40;
            gba.Storage[^1] ^= 0x40;
            throw new InvalidOperationException("Injected loaded-save write failure");
        });
        Assert.Equal(BatchWriteStatus.SaveRollbackVerified, result);
        Assert.True(save.Data.SequenceEqual(rawBefore));
        Assert.True(save.Small.SequenceEqual(smallBefore));
        Assert.True(save.Large.SequenceEqual(largeBefore));
        Assert.True(save.Storage.SequenceEqual(storageBefore));
        Assert.False(save.State.Edited);
        Assert.Equal(BatchWriteStatus.Applied, BoxBatchCore.Execute(save, plan).Status);
        Assert.True(save.Data.SequenceEqual(rawBefore));
    }

    [Theory]
    [InlineData(GameVersion.DP, false)]
    [InlineData(GameVersion.Pt, true)]
    [InlineData(GameVersion.HGSS, true)]
    public void LoadedGen4RollbackRestoresBothPartitions(GameVersion version, bool secondary)
    {
        // Synthetic raw fixtures; give one partition the newer counters.
        var raw = new byte[0x80000];
        int generalSize = version switch
        {
            GameVersion.DP => 0xC100,
            GameVersion.Pt => 0xCF2C,
            _ => 0xF628
        };
        int storageStart = version == GameVersion.HGSS ? 0xF700 : generalSize;
        int storageSize = version switch
        {
            GameVersion.DP => 0x121E0,
            GameVersion.Pt => 0x121E4,
            _ => 0x12310
        };
        int generalPartition = secondary ? 0x40000 : 0;
        int storagePartition = secondary ? 0 : 0x40000;
        raw[generalPartition + generalSize - 0x14] = 1;
        raw[storagePartition + storageStart + storageSize - 0x14] = 1;
        SAV4 save = version switch
        {
            GameVersion.DP => new SAV4DP(raw),
            GameVersion.Pt => new SAV4Pt(raw),
            _ => new SAV4HGSS(raw)
        };
        save.Version = version;
        save.OT = "ALMUT";
        save.Language = 2;
        var pk = EntityBlank.GetBlank(save);
        pk.Species = (ushort)Species.Pikachu;
        pk.RefreshChecksum();
        save.SetBoxSlotAtIndex(pk, 0, EntityImportSettings.None);
        save.SetBoxSlotAtIndex(pk.Clone(), 1, EntityImportSettings.None);
        save.State.Edited = false;
        var before = save.Data.ToArray();
        var snapshot = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        Assert.False(save.State.Edited);
        Assert.True(save.Data.SequenceEqual(before));
        Assert.True(snapshot.Data.SequenceEqual(before));
        var plan = BoxBatchCore.PrepareCandidateBatch(snapshot, (source, _) => Change(source),
            CancellationToken.None, include: (index, _) => index == 0,
            importSettings: EntityImportSettings.None);
        Assert.Single(plan.Changes);
        var result = BoxBatchCore.CommitCandidateBatch(save, plan, out _, (active, candidate, index) =>
        {
            active.SetBoxSlotAtIndex(candidate, index, EntityImportSettings.None);
            active.SetBoxSlotAtIndex(candidate.Clone(), 1, EntityImportSettings.None);
            ((SAV4)active).General[0] ^= 0x40;
            active.Data[^1] ^= 0x40;
            throw new InvalidOperationException("Injected partition failure");
        });
        Assert.Equal(BatchWriteStatus.SaveRollbackVerified, result);
        Assert.True(save.Data.SequenceEqual(before));
        Assert.False(save.State.Edited);
        Assert.Equal(BatchWriteStatus.Applied, BoxBatchCore.Execute(save, plan).Status);
    }

    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(false, true, true, false)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, true, true)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, true, false)]
    [InlineData(true, true, false, true)]
    [InlineData(true, false, true, true)]
    public void Gen5SnapshotRollbackPreservesEncryptionState(bool sequel, bool loaded, bool entreeOpen, bool mysteryOpen)
    {
        SAV5 save = sequel
            ? (loaded ? new SAV5B2W2(new byte[0x80000]) : new SAV5B2W2())
            : (loaded ? new SAV5BW(new byte[0x80000]) : new SAV5BW());
        save.Version = sequel ? GameVersion.B2 : GameVersion.B;
        save.OT = "ALMUT";
        save.Language = 2;
        save.EntreeForest.StartAccess();
        save.EntreeForest.Unlock9thArea = true;
        save.Mystery.SetMysteryGiftReceivedFlag(7, true);
        if (!entreeOpen)
            save.EntreeForest.EndAccess();
        if (!mysteryOpen)
            save.Mystery.EndAccess();
        var pk = EntityBlank.GetBlank(save);
        pk.Species = (ushort)Species.Pikachu;
        pk.RefreshChecksum();
        save.SetBoxSlotAtIndex(pk, 0, EntityImportSettings.None);
        save.SetBoxSlotAtIndex(pk.Clone(), 1, EntityImportSettings.None);
        save.State.Edited = false;
        var raw = save.Data.ToArray();
        var state = new Gen5SnapshotCore.AccessState(entreeOpen, mysteryOpen);
        Assert.Equal(state, Gen5SnapshotCore.ReadState(save));
        var snapshot = (SAV5)PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        Assert.Equal(loaded, snapshot.State.Exportable);
        Assert.Equal(state, Gen5SnapshotCore.ReadState(snapshot));
        Assert.True(snapshot.Data.SequenceEqual(raw));
        Assert.True(save.Data.SequenceEqual(raw));
        Assert.False(save.State.Edited);
        // Prove cloned decrypted values are interpreted correctly.
        var probe = Gen5SnapshotCore.Create(snapshot);
        probe.EntreeForest.StartAccess();
        Assert.True(probe.EntreeForest.Unlock9thArea);
        Assert.True(probe.Mystery.GetMysteryGiftReceivedFlag(7));

        var plan = BoxBatchCore.PrepareCandidateBatch(snapshot, (source, _) => Change(source),
            CancellationToken.None, include: (index, _) => index == 0,
            importSettings: EntityImportSettings.None);
        Assert.Single(plan.Changes);
        var result = BoxBatchCore.CommitCandidateBatch(save, plan, out _, (active, candidate, index) =>
        {
            var gen5 = (SAV5)active;
            active.SetBoxSlotAtIndex(candidate, index, EntityImportSettings.None);
            active.SetBoxSlotAtIndex(candidate.Clone(), 1, EntityImportSettings.None);
            gen5.EntreeForest.StartAccess();
            gen5.EntreeForest.Unlock9thArea = false;
            if (entreeOpen)
                gen5.EntreeForest.EndAccess();
            gen5.Mystery.SetMysteryGiftReceivedFlag(7, false);
            if (mysteryOpen)
                gen5.Mystery.EndAccess();
            active.Data[^1] ^= 0x40;
            throw new InvalidOperationException("Injected Gen5 encryption-state failure");
        });
        Assert.Equal(BatchWriteStatus.SaveRollbackVerified, result);
        Assert.True(save.Data.SequenceEqual(raw));
        Assert.Equal(state, Gen5SnapshotCore.ReadState(save));
        Assert.False(save.State.Edited);
        Assert.Equal(BatchWriteStatus.Applied, BoxBatchCore.Execute(save, plan).Status);
        Assert.Equal(state, Gen5SnapshotCore.ReadState(save));
        save.EntreeForest.StartAccess();
        Assert.True(save.EntreeForest.Unlock9thArea);
        Assert.True(save.Mystery.GetMysteryGiftReceivedFlag(7));
    }

    [Theory]
    [InlineData(GameVersion.X, false)]
    [InlineData(GameVersion.X, true)]
    [InlineData(GameVersion.OR, false)]
    [InlineData(GameVersion.OR, true)]
    [InlineData(GameVersion.SN, false)]
    [InlineData(GameVersion.SN, true)]
    [InlineData(GameVersion.US, false)]
    [InlineData(GameVersion.US, true)]
    public void ThreeDSSnapshotRollbackPreservesRawAndLiveTeams(GameVersion version, bool loaded)
    {
        SaveFile blank = version switch
        {
            GameVersion.X => new SAV6XY(),
            GameVersion.OR => new SAV6AO(),
            GameVersion.SN => new SAV7SM(),
            _ => new SAV7USUM()
        };
        if (blank is SAV7 gen7Blank)
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(
                gen7Blank.Data[gen7Blank.AllBlocks[6].Offset..], 0x2F120F17);
        SaveFile save = loaded ? blank.Clone() : blank;
        save.Version = version;
        save.OT = "ALMUT";
        save.Language = 2;
        if (save is SAV7 gen7)
        {
            gen7.BoxLayout.ClearBattleTeams();
            gen7.BoxLayout.TeamSlots[0] = 2;
            gen7.BoxLayout.SetIsTeamLocked(0, true);
            gen7.Data[gen7.AllBlocks[36].Offset + 0x100] = 0xA5;
        }
        var pk = EntityBlank.GetBlank(save);
        pk.Species = (ushort)Species.Pikachu;
        pk.RefreshChecksum();
        save.SetBoxSlotAtIndex(pk, 0, EntityImportSettings.None);
        save.SetBoxSlotAtIndex(pk.Clone(), 1, EntityImportSettings.None);
        save.SetBoxSlotAtIndex(pk.Clone(), 2, EntityImportSettings.None);
        save.State.Edited = false;
        var before = save.Data.ToArray();
        var snapshot = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        Assert.Equal(loaded, snapshot.State.Exportable);
        Assert.True(save.Data.SequenceEqual(before));
        Assert.True(snapshot.Data.SequenceEqual(before));
        Assert.True(ThreeDSSnapshotCore.TeamSlotsMatch(save, snapshot));
        Assert.False(save.State.Edited);
        var plan = BoxBatchCore.PrepareCandidateBatch(snapshot, (source, _) => Change(source),
            CancellationToken.None, include: (index, _) => index != 1,
            importSettings: EntityImportSettings.None);
        if (save is SAV7)
        {
            Assert.Single(plan.Changes);
            Assert.Contains(plan.Diagnostics, z => z.Index == 2 && z.Reason == BatchSkipReason.Protected);
        }
        else
            Assert.Equal(2, plan.Changes.Count);
        var result = BoxBatchCore.CommitCandidateBatch(save, plan, out _, (active, candidate, index) =>
        {
            active.SetBoxSlotAtIndex(candidate, index, EntityImportSettings.None);
            active.SetBoxSlotAtIndex(candidate.Clone(), 1, EntityImportSettings.None);
            if (active is SAV7 s7)
            {
                s7.BoxLayout.TeamSlots[0] = 0;
                s7.BoxLayout.SetIsTeamLocked(0, false);
            }
            active.Data[^1] ^= 0x40;
            throw new InvalidOperationException("Injected 3DS failure");
        });
        Assert.Equal(BatchWriteStatus.SaveRollbackVerified, result);
        Assert.True(save.Data.SequenceEqual(before));
        Assert.True(ThreeDSSnapshotCore.TeamSlotsMatch(save, snapshot));
        Assert.False(save.State.Edited);
        Assert.Equal(BatchWriteStatus.Applied, BoxBatchCore.Execute(save, plan).Status);
    }

    [Theory]
    [InlineData(GameVersion.GP, false)]
    [InlineData(GameVersion.GE, true)]
    [InlineData(GameVersion.BD, false)]
    [InlineData(GameVersion.SP, true)]
    public void SwitchContiguousRollbackPreservesLiveStoragePointers(GameVersion version, bool loaded)
    {
        SaveFile blank = version is GameVersion.GP or GameVersion.GE ? new SAV7b() : new SAV8BS();
        if (blank is SAV7b lgpe)
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(lgpe.Data[0x2A00..], 0x2F120F17);
        SaveFile save = loaded ? blank.Clone() : blank;
        save.Version = version;
        save.OT = "ALMUT";
        save.Language = 2;
        if (save is SAV7b g)
        {
            // Set live pointers independently from serialized header.
            var field = typeof(PokeListHeader).GetField("PokeListInfo",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var pointers = (int[])field.GetValue(g.Storage)!;
            Array.Fill(pointers, 1001);
            pointers[0] = 2;
            g.Storage.PartyCount = 1;
            g.Storage.StarterIndex = 2;
        }
        else if (save is SAV8BS bs)
        {
            bs.BoxLayout.ClearBattleTeams();
            bs.BoxLayout.TeamSlots[0] = 2;
            bs.BoxLayout.LockedTeam = 1;
        }
        var pk = EntityBlank.GetBlank(save);
        pk.Species = (ushort)Species.Pikachu;
        pk.RefreshChecksum();
        save.SetBoxSlotAtIndex(pk, 0, EntityImportSettings.None);
        save.SetBoxSlotAtIndex(pk.Clone(), 1, EntityImportSettings.None);
        save.SetBoxSlotAtIndex(pk.Clone(), 2, EntityImportSettings.None);
        save.State.Edited = false;
        var before = save.Data.ToArray();
        var snapshot = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        Assert.Equal(loaded, snapshot.State.Exportable);
        Assert.True(snapshot.Data.SequenceEqual(before));
        Assert.True(save.Data.SequenceEqual(before));
        Assert.True(SwitchContiguousSnapshotCore.PointersMatch(save, snapshot));
        Assert.False(save.State.Edited);
        Assert.True(snapshot.IsBoxSlotOverwriteProtected(2));
        var plan = BoxBatchCore.PrepareCandidateBatch(snapshot, (source, _) => Change(source),
            CancellationToken.None, include: (index, _) => index != 1,
            importSettings: EntityImportSettings.None);
        Assert.Single(plan.Changes);
        var result = BoxBatchCore.CommitCandidateBatch(save, plan, out _, (active, candidate, index) =>
        {
            active.SetBoxSlotAtIndex(candidate, index, EntityImportSettings.None);
            active.SetBoxSlotAtIndex(candidate.Clone(), 1, EntityImportSettings.None);
            if (active is SAV7b g7)
            {
                g7.Storage.RemoveStarter();
                g7.Storage.PartyCount = 0;
            }
            else if (active is SAV8BS b8)
            {
                b8.BoxLayout.ClearBattleTeams();
            }
            active.Data[^1] ^= 0x40;
            throw new InvalidOperationException("Injected Switch storage failure");
        });
        Assert.Equal(BatchWriteStatus.SaveRollbackVerified, result);
        Assert.True(save.Data.SequenceEqual(before));
        Assert.True(SwitchContiguousSnapshotCore.PointersMatch(save, snapshot));
        Assert.False(save.State.Edited);
        Assert.Equal(BatchWriteStatus.Applied, BoxBatchCore.Execute(save, plan).Status);
    }

    [Theory]
    [InlineData(GameVersion.RB, LanguageID.English, false)]
    [InlineData(GameVersion.YW, LanguageID.Japanese, true)]
    [InlineData(GameVersion.GS, LanguageID.English, true)]
    [InlineData(GameVersion.C, LanguageID.Japanese, false)]
    [InlineData(GameVersion.GS, LanguageID.Korean, false)]
    [InlineData(GameVersion.GS, LanguageID.Korean, true)]
    public void GameBoyRollbackPreservesRawAndUnpackedStorage(GameVersion version, LanguageID language, bool loaded)
    {
        bool gen1 = version is GameVersion.RB or GameVersion.YW;
        SaveFile blank = gen1 ? new SAV1(language, version) : new SAV2(language, version);
        // Serialize only a disposable fixture to make a loaded save.
        SaveFile save = loaded
            ? gen1 ? new SAV1(blank.Write(), language, version) : new SAV2(blank.Write(), language, version)
            : blank;
        save.Language = (int)language;
        save.OT = "ASH";
        var pk = EntityBlank.GetBlank(save);
        pk.Species = (ushort)Species.Pikachu;
        pk.IV_ATK = 5;
        pk.RefreshChecksum();
        save.SetBoxSlotAtIndex(pk, 0, EntityImportSettings.None);
        save.SetBoxSlotAtIndex(pk.Clone(), 1, EntityImportSettings.None);
        save.State.Edited = false;
        var raw = save.Data.ToArray();
        var live = GameBoySnapshotCore.GetReserved(save).ToArray();
        var snapshot = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        Assert.True(GameBoySnapshotCore.Matches(save, snapshot));
        Assert.True(save.Data.SequenceEqual(raw));
        Assert.True(GameBoySnapshotCore.GetReserved(save).Span.SequenceEqual(live));
        Assert.False(save.State.Edited);
        var plan = BoxBatchCore.PrepareCandidateBatch(snapshot, (source, _) =>
        {
            source.IV_ATK = (source.IV_ATK + 1) % 16;
            source.RefreshChecksum();
            return source;
        }, CancellationToken.None, include: (index, _) => index == 0,
            importSettings: EntityImportSettings.None);
        Assert.Single(plan.Changes);
        var result = BoxBatchCore.CommitCandidateBatch(save, plan, out _, (active, candidate, index) =>
        {
            active.SetBoxSlotAtIndex(candidate, index, EntityImportSettings.None);
            active.SetBoxSlotAtIndex(candidate.Clone(), 1, EntityImportSettings.None);
            GameBoySnapshotCore.GetReserved(active).Span[^1] ^= 0x40;
            active.Data[^1] ^= 0x40;
            throw new InvalidOperationException("Injected Game Boy write failure");
        });
        Assert.Equal(BatchWriteStatus.SaveRollbackVerified, result);
        Assert.True(GameBoySnapshotCore.Matches(save, snapshot));
        Assert.False(save.State.Edited);
        Assert.Equal(BatchWriteStatus.Applied, BoxBatchCore.Execute(save, plan).Status);
        Assert.Equal(6, save.GetBoxSlotAtIndex(0).IV_ATK);
    }

    private static BatchPlan HistoryPlan(SaveFile save) => BoxBatchCore.PrepareCandidateBatch(
        PKHeXCompatibilityCore.CreateBatchSnapshot(save), (source, _) => Change(source),
        CancellationToken.None, include: (index, _) => index == 0, importSettings: EntityImportSettings.None);

    [Fact]
    public void HistoryUndoRedoRestoresExactSnapshot()
    {
        var save = MakeSave();
        var history = new UndoRedoCore(save);
        var before = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        Assert.True(history.Execute(save, HistoryPlan(save), "IV").Recorded);
        var after = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        Assert.Equal(1, history.UndoCount);
        Assert.Equal(HistoryStatus.Applied, history.Undo(save).Status);
        Assert.True(SnapshotStateCore.Matches(save, before));
        Assert.True(save.State.Edited);
        Assert.Equal(1, history.RedoCount);
        Assert.Equal(HistoryStatus.Applied, history.Redo(save).Status);
        Assert.True(SnapshotStateCore.Matches(save, after));
    }

    [Fact]
    public void HistoryRejectsExternalEditsAndAnotherSave()
    {
        var save = MakeSave();
        var history = new UndoRedoCore(save);
        Assert.True(history.Execute(save, HistoryPlan(save), "IV").Recorded);
        Assert.Equal(HistoryStatus.WrongSave, history.Undo(MakeSave()).Status);
        save.SetBoxSlotAtIndex(Change(save.GetBoxSlotAtIndex(save.BoxSlotCount)),
            save.BoxSlotCount, EntityImportSettings.None);
        var external = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        Assert.Equal(HistoryStatus.Conflict, history.Undo(save).Status);
        Assert.True(SnapshotStateCore.Matches(save, external));
        Assert.Equal(1, history.UndoCount);
    }

    [Fact]
    public void HistoryEvictsOldEntriesAndInvalidatesRedoOnBranch()
    {
        var save = MakeSave();
        var history = new UndoRedoCore(save, maxEntries: 2);
        for (int i = 0; i < 3; i++)
            Assert.True(history.Execute(save, HistoryPlan(save), "IV").Recorded);
        Assert.Equal(2, history.UndoCount);
        Assert.Equal(HistoryStatus.Applied, history.Undo(save).Status);
        Assert.Equal(1, history.RedoCount);
        Assert.True(history.Execute(save, HistoryPlan(save), "new branch").Recorded);
        Assert.Equal(0, history.RedoCount);
        Assert.Equal("new branch", history.NextUndo!.Operation);
    }

    [Fact]
    public void HistoryBudgetReportsCommittedButNotRecorded()
    {
        var save = MakeSave();
        var history = new UndoRedoCore(save, maxBytes: 1);
        var result = history.Execute(save, HistoryPlan(save), "IV");
        Assert.Equal(BatchWriteStatus.Applied, result.Batch.Status);
        Assert.False(result.Recorded);
        Assert.NotNull(result.HistoryDetail);
        Assert.Equal(0, history.UndoCount);
        Assert.Equal(0, history.EstimatedBytes);
    }

    [Fact]
    public void HistoryRejectsProtectedPointerConflict()
    {
        var save = MakeSave();
        var history = new UndoRedoCore(save);
        Assert.True(history.Execute(save, HistoryPlan(save), "IV").Recorded);
        save.TeamIndexes.TeamSlots[0] = 0;
        save.TeamIndexes.SetIsTeamLocked(0, true);
        Assert.Equal(HistoryStatus.Conflict, history.Undo(save).Status);
        Assert.True(save.IsBoxSlotOverwriteProtected(0));
    }

    [Fact]
    public void HistoryMetadataFollowsUndoRedoOrderAndClear()
    {
        var save = MakeSave();
        var history = new UndoRedoCore(save);
        Assert.True(history.Execute(save, HistoryPlan(save), "first").Recorded);
        Assert.True(history.Execute(save, HistoryPlan(save), "second").Recorded);
        Assert.Equal(new[] { "second", "first" }, history.GetEntries(false).Select(z => z.Operation));
        Assert.Equal(HistoryStatus.Applied, history.Undo(save).Status);
        Assert.Equal("second", Assert.Single(history.GetEntries(true)).Operation);
        Assert.Equal("first", Assert.Single(history.GetEntries(false)).Operation);
        var beforeClear = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        history.Clear();
        Assert.Empty(history.GetEntries(false));
        Assert.Empty(history.GetEntries(true));
        Assert.True(SnapshotStateCore.Matches(save, beforeClear));
    }

    private static PKM ChangeAttack(PKM source)
    {
        source.IV_ATK = (source.IV_ATK + 1) % (source.MaxIV + 1);
        source.RefreshChecksum();
        return source;
    }

    private static SaveFile MakeHistorySave(GameVersion version)
    {
        SaveFile save = version switch
        {
            GameVersion.RB => new SAV1(LanguageID.English, GameVersion.RB),
            GameVersion.C => new SAV2(LanguageID.English, GameVersion.C),
            GameVersion.E => new SAV3E(),
            GameVersion.Pt => new SAV4Pt(new byte[0x80000]),
            GameVersion.B => new SAV5BW(),
            GameVersion.X => new SAV6XY(),
            GameVersion.SN => new SAV7SM(),
            GameVersion.GP => new SAV7b(),
            GameVersion.SW => new SAV8SWSH(),
            GameVersion.BD => new SAV8BS(),
            GameVersion.PLA => new SAV8LA(),
            GameVersion.SL => new SAV9SV(),
            GameVersion.ZA => new SAV9ZA(),
            _ => throw new ArgumentOutOfRangeException(nameof(version))
        };
        save.Version = version;
        save.Language = 2;
        save.OT = "ALMUT";
        return save;
    }

    private static void FillHistorySlots(SaveFile save, int count)
    {
        Assert.InRange(count, 1, save.BoxCount * save.BoxSlotCount);
        var pk = EntityBlank.GetBlank(save);
        pk.Species = (ushort)Species.Pikachu;
        pk.IV_ATK = 5;
        pk.RefreshChecksum();
        for (int i = 0; i < count; i++)
            save.SetBoxSlotAtIndex(pk.Clone(), i, EntityImportSettings.None);
    }

    private static BatchPlan AttackPlan(SaveFile save, int count) => BoxBatchCore.PrepareCandidateBatch(
        PKHeXCompatibilityCore.CreateBatchSnapshot(save), (source, _) => ChangeAttack(source),
        CancellationToken.None, include: (index, _) => index < count,
        importSettings: EntityImportSettings.None);

    [Theory]
    [InlineData(GameVersion.RB)]
    [InlineData(GameVersion.C)]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.B)]
    [InlineData(GameVersion.X)]
    [InlineData(GameVersion.SN)]
    [InlineData(GameVersion.GP)]
    [InlineData(GameVersion.SW)]
    [InlineData(GameVersion.BD)]
    [InlineData(GameVersion.PLA)]
    [InlineData(GameVersion.SL)]
    [InlineData(GameVersion.ZA)]
    public void HistoryTwoStepRoundTripAcrossGenerations(GameVersion version)
    {
        var save = MakeHistorySave(version);
        FillHistorySlots(save, 2);
        var history = new UndoRedoCore(save, maxBytes: 256L * 1024 * 1024);
        var before = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        var first = history.Execute(save, AttackPlan(save, 1), "first");
        Assert.True(first.Recorded, first.HistoryDetail ?? first.Batch.Detail);
        Assert.Equal(1, first.Batch.AppliedCount);
        var middle = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        var second = history.Execute(save, AttackPlan(save, 2), "second");
        Assert.True(second.Recorded, second.HistoryDetail ?? second.Batch.Detail);
        Assert.Equal(2, second.Batch.AppliedCount);
        var after = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        Assert.Equal(2, history.UndoCount);
        Assert.Equal(HistoryStatus.Applied, history.Undo(save).Status);
        Assert.True(SnapshotStateCore.Matches(save, middle));
        Assert.Equal(HistoryStatus.Applied, history.Undo(save).Status);
        Assert.True(SnapshotStateCore.Matches(save, before));
        Assert.Equal(HistoryStatus.Empty, history.Undo(save).Status);
        Assert.Equal(HistoryStatus.Applied, history.Redo(save).Status);
        Assert.True(SnapshotStateCore.Matches(save, middle));
        Assert.Equal(HistoryStatus.Applied, history.Redo(save).Status);
        Assert.True(SnapshotStateCore.Matches(save, after));
        Assert.Equal(HistoryStatus.Empty, history.Redo(save).Status);
        Assert.Equal(7, save.GetBoxSlotAtIndex(0).IV_ATK);
        Assert.Equal(6, save.GetBoxSlotAtIndex(1).IV_ATK);
        output.WriteLine($"CT-027I {version}: two commits, two undo, two redo, estimatedBytes={history.EstimatedBytes}");
    }

    [Theory]
    [InlineData(GameVersion.SL, 960)]
    [InlineData(GameVersion.BD, 1000)]
    public void HistoryLargeBatchReportsTimingAndAllocation(GameVersion version, int count)
    {
        var save = MakeHistorySave(version);
        FillHistorySlots(save, count);
        var history = new UndoRedoCore(save);
        var before = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        long start = GC.GetAllocatedBytesForCurrentThread();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var plan = AttackPlan(save, count);
        long prepareMs = watch.ElapsedMilliseconds;
        watch.Restart();
        var result = history.Execute(save, plan, "large batch");
        long commitMs = watch.ElapsedMilliseconds;
        Assert.Equal(count, result.Batch.AppliedCount);
        Assert.True(result.Recorded, result.HistoryDetail ?? result.Batch.Detail);
        var after = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        Assert.InRange(history.EstimatedBytes, 1L, 64L * 1024 * 1024);
        watch.Restart();
        Assert.Equal(HistoryStatus.Applied, history.Undo(save).Status);
        long undoMs = watch.ElapsedMilliseconds;
        Assert.True(SnapshotStateCore.Matches(save, before));
        watch.Restart();
        Assert.Equal(HistoryStatus.Applied, history.Redo(save).Status);
        long redoMs = watch.ElapsedMilliseconds;
        Assert.True(SnapshotStateCore.Matches(save, after));
        for (int i = 0; i < count; i++)
            Assert.Equal(6, save.GetBoxSlotAtIndex(i).IV_ATK);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        output.WriteLine($"CT-027L {version} count={count} prepareMs={prepareMs} commitMs={commitMs} undoMs={undoMs} redoMs={redoMs} retainedEstimateBytes={history.EstimatedBytes} threadAllocatedBytes={allocated}");
    }

    [Fact]
    public void HistoryNoOpAndStaleCommitPreserveRedo()
    {
        var save = MakeSave();
        var history = new UndoRedoCore(save);
        Assert.True(history.Execute(save, HistoryPlan(save), "first").Recorded);
        var stale = HistoryPlan(save);
        Assert.Equal(HistoryStatus.Applied, history.Undo(save).Status);
        var empty = BoxBatchCore.PrepareCandidateBatch(PKHeXCompatibilityCore.CreateBatchSnapshot(save),
            (source, _) => source, CancellationToken.None);
        var noOp = history.Execute(save, empty, "no op");
        Assert.Equal(BatchWriteStatus.Applied, noOp.Batch.Status);
        Assert.False(noOp.Recorded);
        Assert.Equal(1, history.RedoCount);
        Assert.Equal(BatchWriteStatus.Conflict, history.Execute(save, stale, "stale").Batch.Status);
        Assert.Equal(1, history.RedoCount);
        Assert.Equal(HistoryStatus.Applied, history.Redo(save).Status);
    }

    [Fact]
    public void HistoryRejectsNonBoxSaveChanges()
    {
        var save = MakeSave();
        var history = new UndoRedoCore(save);
        Assert.True(history.Execute(save, HistoryPlan(save), "IV").Recorded);
        // Blank SV fixtures do not initialize the scalar Money block type.
        // OT is an initialized non-box block, also used by the snapshot matrix.
        save.OT = "ALMUT";
        Assert.Equal("ALMUT", save.OT);
        var external = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        Assert.Equal(HistoryStatus.Conflict, history.Undo(save).Status);
        Assert.True(SnapshotStateCore.Matches(save, external));
        Assert.Equal("ALMUT", save.OT);
    }

    [Fact]
    public void RegistryHasStableUniqueIdsAndExplicitPolicies()
    {
        var definitions = BatchOperationRegistry.All;
        Assert.Equal(16, definitions.Count);
        Assert.Equal(definitions.Count, definitions.Select(z => z.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(BatchMutationPolicy.MovesOnly, BatchOperationRegistry.Get(BatchOperationRegistry.RecommendedMoves).MutationPolicy);
        Assert.Equal(BatchMutationPolicy.RelearnOnly, BatchOperationRegistry.Get(BatchOperationRegistry.RelearnMoves).MutationPolicy);
        Assert.Equal(BatchMutationPolicy.MetDatesOnly, BatchOperationRegistry.Get(BatchOperationRegistry.RandomMetDate).MutationPolicy);
        Assert.Throws<System.Collections.Generic.KeyNotFoundException>(() => BatchOperationRegistry.Get("unknown"));
    }

    [Fact]
    public void RegistryRejectsInvalidParametersAndUnsupportedFormats()
    {
        var save = MakeSave();
        var date = BatchOperationRegistry.Get(BatchOperationRegistry.RandomMetDate);
        var moves = BatchOperationRegistry.Get(BatchOperationRegistry.RelearnMoves);
        Assert.True(date.Supports(save));
        Assert.False(date.Supports(new SAV3E()));
        Assert.False(moves.Supports(new SAV3E()));
        Assert.Throws<NotSupportedException>(() => date.Bind(new SAV3E(), new()));
        Assert.Throws<ArgumentException>(() => date.Bind(save, new()));
        Assert.Throws<ArgumentException>(() => date.Bind(save, new(new DateOnly(2026, 1, 2), new DateOnly(2026, 1, 1))));
        Assert.Throws<ArgumentException>(() => date.Bind(save, new(new DateOnly(1999, 1, 1), new DateOnly(2026, 1, 1))));
        Assert.Throws<ArgumentException>(() => moves.Bind(save, new(new DateOnly(2026, 1, 1))));
    }

    [Fact]
    public void RegistryPrepareRetainsScopePolicyAndCancellation()
    {
        var save = MakeSave();
        var snapshot = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        var definition = BatchOperationRegistry.Get(BatchOperationRegistry.RandomMetDate);
        var parameters = new BatchOperationParameters(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1));
        var plan = definition.Prepare(snapshot, parameters, CancellationToken.None, include: (_, _) => false);
        Assert.Empty(plan.Changes);
        Assert.Equal(BatchOperationRegistry.RandomMetDate, plan.OperationId);
        Assert.Equal(BatchMutationPolicy.MetDatesOnly, plan.MutationPolicy);
        Assert.True(SnapshotStateCore.Matches(save, snapshot));
        Assert.Throws<OperationCanceledException>(() => definition.Prepare(snapshot, parameters, new CancellationToken(true)));
    }

    [Fact]
    public void RegistryCapabilityAndMutationPoliciesAreExplicit()
    {
        var tracker = BatchOperationRegistry.Get(BatchOperationRegistry.NativeTracker);
        Assert.False(tracker.Supports(new SAV3E()));
        Assert.True(tracker.Supports(MakeSave()));
        Assert.False(tracker.SupportsEntity(new PK7()));
        Assert.True(tracker.SupportsEntity(new PK9()));
        var trash = BatchOperationRegistry.Get(BatchOperationRegistry.TrainerTrash);
        Assert.True(trash.HasStrictFieldProtection);
        var minimum = BatchOperationRegistry.Get(BatchOperationRegistry.MinimumLevel);
        Assert.False(minimum.HasStrictFieldProtection);
        Assert.Null(minimum.ImportSettings);
    }

    [Fact]
    public void RegisteredOperationIdSurvivesUndoRedo()
    {
        var save = MakeSave();
        var history = new UndoRedoCore(save);
        var parameters = new BatchOperationParameters();
        var plan = HistoryPlan(save) with { OperationId = BatchOperationRegistry.MinimumLevel, OperationParameters = parameters };
        Assert.True(history.Execute(save, plan, "localized label").Recorded);
        Assert.Equal(BatchOperationRegistry.MinimumLevel, history.NextUndo?.OperationId);
        Assert.Equal(HistoryStatus.Applied, history.Undo(save).Status);
        Assert.Equal(BatchOperationRegistry.MinimumLevel, history.NextRedo?.OperationId);
        Assert.Equal(parameters, history.NextRedo?.OperationParameters);
        Assert.Equal(HistoryStatus.Applied, history.Redo(save).Status);
        Assert.Equal(BatchOperationRegistry.MinimumLevel, history.NextUndo?.OperationId);
    }

    [Fact]
    public void TrainerTrashGuardRejectsUnrelatedChanges()
    {
        var source = MakeSave().GetBoxSlotAtIndex(0);
        var expected = source.Clone();
        TrainerEditCore.ClearOTTrash(expected, source.OriginalTrainerName);
        if (expected is IHandlerUpdate)
            TrainerEditCore.ClearHTTrash(expected, source.HandlingTrainerName);
        expected.RefreshChecksum();
        Assert.True(BatchMutationGuard.Allows(source, expected, BatchMutationPolicy.TrainerTrashOnly));
        expected.IV_HP = (expected.IV_HP + 1) % 32;
        expected.RefreshChecksum();
        Assert.False(BatchMutationGuard.Allows(source, expected, BatchMutationPolicy.TrainerTrashOnly));
    }

    [Fact]
    public void AttributeRegistryRejectsMissingAndUnrelatedParameters()
    {
        var save = MakeSave();
        var shiny = BatchOperationRegistry.Get(BatchOperationRegistry.Shiny);
        var nature = BatchOperationRegistry.Get(BatchOperationRegistry.HistoricalNature);
        var ability = BatchOperationRegistry.Get(BatchOperationRegistry.Ability);
        var hyper = BatchOperationRegistry.Get(BatchOperationRegistry.HyperTraining);
        Assert.Throws<ArgumentException>(() => shiny.Bind(save, new()));
        Assert.Throws<ArgumentException>(() => shiny.Bind(save, new(Shiny: false, SearchMode: AttributeSearchMode.FullShinyDomain)));
        Assert.Throws<ArgumentException>(() => shiny.Bind(save, new(Shiny: true, SearchMode: (AttributeSearchMode)99)));
        Assert.Throws<ArgumentException>(() => shiny.Bind(save, new(Shiny: true, AbilityIndex: 1)));
        Assert.Throws<ArgumentException>(() => nature.Bind(new SAV3E(), new(Nature: (Nature)25)));
        Assert.Throws<ArgumentException>(() => ability.Bind(save, new(AbilityIndex: -1)));
        Assert.Throws<ArgumentException>(() => ability.Bind(save, new(AbilityIndex: 3)));
        Assert.Throws<ArgumentException>(() => hyper.Bind(save, new()));
        Assert.Throws<ArgumentException>(() => BatchOperationRegistry.Get(BatchOperationRegistry.RecommendedMoves).Bind(save, new(Shiny: true)));
        Assert.NotNull(shiny.Bind(save, new(Shiny: true)));
        Assert.NotNull(nature.Bind(new SAV3E(), new(Nature: Nature.Adamant)));
        Assert.NotNull(ability.Bind(save, new(AbilityIndex: 2)));
        Assert.NotNull(hyper.Bind(save, new(PreserveLowAttackSpeed: true)));
    }

    [Fact]
    public void AttributeRegistryMatchesExplicitCoreFormatCapabilities()
    {
        var shiny = BatchOperationRegistry.Get(BatchOperationRegistry.Shiny);
        var nature = BatchOperationRegistry.Get(BatchOperationRegistry.HistoricalNature);
        var ability = BatchOperationRegistry.Get(BatchOperationRegistry.Ability);
        var hyper = BatchOperationRegistry.Get(BatchOperationRegistry.HyperTraining);
        Assert.False(shiny.SupportsEntity(new PK2()));
        Assert.True(shiny.SupportsEntity(new PK3()));
        Assert.True(shiny.SupportsEntity(new PK9()));
        Assert.True(nature.SupportsEntity(new PK3()));
        Assert.True(nature.SupportsEntity(new PK5()));
        Assert.False(nature.SupportsEntity(new PK6()));
        Assert.False(ability.SupportsEntity(new PK4()));
        Assert.True(ability.SupportsEntity(new PK5()));
        Assert.True(ability.SupportsEntity(new PB8()));
        Assert.False(ability.Supports(new SAV8LA()));
        Assert.False(shiny.Supports(new SAV9ZA()));
        Assert.False(hyper.SupportsEntity(new PK6()));
        Assert.True(hyper.SupportsEntity(new PK9()));
    }

    [Fact]
    public void RegisteredAttributePlanIsIsolatedAndRetainsIdentity()
    {
        var save = MakeSave();
        var snapshot = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        var definition = BatchOperationRegistry.Get(BatchOperationRegistry.Shiny);
        var parameters = new BatchOperationParameters(Shiny: true, SearchMode: AttributeSearchMode.Exact);
        var plan = definition.Prepare(snapshot, parameters, CancellationToken.None, include: (_, _) => false);
        Assert.Empty(plan.Changes);
        Assert.Equal(BatchOperationRegistry.Shiny, plan.OperationId);
        Assert.Equal(parameters, plan.OperationParameters);
        Assert.Equal(EntityImportSettings.None, plan.ImportSettings);
        Assert.Equal(BatchMutationPolicy.ModernShinyOnly, plan.MutationPolicy);
        Assert.True(SnapshotStateCore.Matches(save, snapshot));
        Assert.Throws<OperationCanceledException>(() => definition.Prepare(snapshot, parameters, new CancellationToken(true)));
    }

    [Fact]
    public void SmartStatRegistryPreservesDistinctMutationPolicies()
    {
        var ordinary = BatchOperationRegistry.Get(BatchOperationRegistry.SmartStats);
        var withIVs = BatchOperationRegistry.Get(BatchOperationRegistry.SmartStatsWithIVs);
        Assert.Equal(BatchMutationPolicy.SmartStats, ordinary.MutationPolicy);
        Assert.Equal(BatchMutationPolicy.SmartStatsWithIVs, withIVs.MutationPolicy);
        Assert.True(ordinary.SupportsEntity(new PK3()));
        Assert.True(withIVs.SupportsEntity(new PK9()));
        Assert.False(ordinary.SupportsEntity(new PK2()));
        Assert.False(ordinary.Supports(new SAV8LA()));
        Assert.False(ordinary.Supports(new SAV9ZA()));
        Assert.False(ordinary.SupportsEntity(new PB7()));
        Assert.Null(BatchOperationRegistry.Get(BatchOperationRegistry.Legalize).ImportSettings);
    }

    [Fact]
    public void PresetJsonRoundTripAndStrictValidation()
    {
        var preset = new BatchPreset(1, "推荐构筑", BatchOperationRegistry.SmartStatsWithIVs,
            new(), new(0, 1, BatchShinyFilter.Shiny, 25, true, BatchLegalityFilter.Valid));
        string json = BatchPresetCore.Serialize(preset);
        Assert.Equal(preset, BatchPresetCore.Deserialize(json));
        Assert.Throws<NotSupportedException>(() => BatchPresetCore.Serialize(preset with { SchemaVersion = 2 }));
        Assert.Throws<System.Collections.Generic.KeyNotFoundException>(() =>
            BatchPresetCore.Serialize(preset with { OperationId = "unknown" }));
        Assert.Throws<ArgumentException>(() => BatchPresetCore.Serialize(preset with { Parameters = new(Shiny: true) }));
        Assert.Throws<ArgumentException>(() => BatchPresetCore.Serialize(preset with { Scope = new(2, 1) }));
        Assert.Throws<ArgumentException>(() => BatchPresetCore.Serialize(preset with { Scope = new(0) }));
        Assert.Throws<System.Text.Json.JsonException>(() => BatchPresetCore.Deserialize("{\"schemaVersion\":1,\"schemaVersion\":2}"));
        Assert.Throws<System.Text.Json.JsonException>(() => BatchPresetCore.Deserialize(json.Insert(1, "\"unknown\": true,")));
        Assert.Throws<ArgumentException>(() => BatchPresetCore.Deserialize(new string(' ', BatchPresetCore.MaxJsonLength + 1)));
    }

    [Fact]
    public void PresetPrepareIsPreviewOnlyAndUsesTargetBoxGeometry()
    {
        var save = MakeSave();
        var snapshot = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        var preset = new BatchPreset(1, "date", BatchOperationRegistry.RandomMetDate,
            new(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1)), new(Species: 1));
        var scope = BatchPresetCore.ResolveScope(preset.Scope, snapshot);
        Assert.Equal(snapshot.BoxCount - 1, scope.LastBox);
        Assert.Equal(snapshot.BoxSlotCount, scope.SlotsPerBox);
        var plan = BatchPresetCore.Prepare(preset, snapshot, CancellationToken.None);
        Assert.Empty(plan.Changes);
        Assert.Equal(preset.OperationId, plan.OperationId);
        Assert.Equal(preset.Parameters, plan.OperationParameters);
        Assert.True(SnapshotStateCore.Matches(save, snapshot));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BatchPresetCore.Prepare(preset with { Scope = new(0, snapshot.BoxCount) }, snapshot, CancellationToken.None));
        Assert.Throws<OperationCanceledException>(() => BatchPresetCore.Prepare(preset, snapshot, new CancellationToken(true)));
    }

    [Fact]
    public void PresetTemplatesCoverEveryRegisteredOperation()
    {
        foreach (var operation in BatchOperationRegistry.All)
        {
            if (operation.RequiresExplicitPreset)
            {
                Assert.Throws<ArgumentException>(() => BatchPresetCore.CreateDefault(operation, new DateOnly(2026, 12, 2)));
                continue;
            }
            var preset = BatchPresetCore.CreateDefault(operation, new DateOnly(2026, 12, 2));
            Assert.Equal(operation.Id, BatchPresetCore.Validate(preset).Id);
            Assert.Equal(preset, BatchPresetCore.Deserialize(BatchPresetCore.Serialize(preset)));
            Assert.Null(preset.Scope.FirstBox);
            Assert.Null(preset.Scope.LastBox);
            if (operation.AttributeParameters is AttributeParameterKind.Shiny or AttributeParameterKind.HistoricalNature)
                Assert.Equal(AttributeSearchMode.Exact, preset.Parameters.SearchMode);
        }
        Assert.Equal(5, BatchPresetCore.BuiltIn.Count);
        foreach (var preset in BatchPresetCore.BuiltIn)
            Assert.Equal(preset, BatchPresetCore.Deserialize(BatchPresetCore.Serialize(preset)));
    }

    [Fact]
    public void OfflineSmogonRegistryRetainsStrictPoliciesAndRejectsUnknownFormats()
    {
        var stats = BatchOperationRegistry.Get(BatchOperationRegistry.CachedSmogon);
        var moves = BatchOperationRegistry.Get(BatchOperationRegistry.CachedSmogonWithMoves);
        Assert.Equal(BatchMutationPolicy.CachedBuild, stats.MutationPolicy);
        Assert.Equal(BatchMutationPolicy.CachedBuildWithMoves, moves.MutationPolicy);
        Assert.True(stats.HasStrictFieldProtection);
        Assert.True(moves.HasStrictFieldProtection);
        Assert.False(stats.SupportsEntity(new PB7()));
        Assert.False(stats.Supports(new SAV8LA()));
        stats.ValidateParameters(new(SmogonFormat: "VGC"));
        moves.ValidateParameters(new());
        Assert.Throws<ArgumentException>(() => stats.ValidateParameters(new(SmogonFormat: "unknown")));
        Assert.Throws<ArgumentException>(() => BatchOperationRegistry.Get(BatchOperationRegistry.RecommendedMoves)
            .ValidateParameters(new(SmogonFormat: "OU")));
        var save = MakeSave();
        var snapshot = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        var plan = moves.Prepare(snapshot, new(SmogonFormat: "OU"), CancellationToken.None, include: (_, _) => false);
        Assert.Empty(plan.Changes);
        Assert.Equal(BatchOperationRegistry.CachedSmogonWithMoves, plan.OperationId);
        Assert.Equal("OU", plan.OperationParameters?.SmogonFormat);
        Assert.True(SnapshotStateCore.Matches(save, snapshot));
    }

    private static BatchWorkflow EmptyWorkflow() => new("workflow test",
        new BatchPreset[]
        {
            new(1, "moves", BatchOperationRegistry.RecommendedMoves, new(), new(Species: 1)),
            new(1, "stats", BatchOperationRegistry.SmartStats, new(), new(Species: 1)),
        });

    [Fact]
    public void WorkflowPreviewIsIsolatedAndValidatesAllSteps()
    {
        var save = MakeSave();
        var snapshot = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        var workflow = EmptyWorkflow();
        var plan = BatchWorkflowCore.Prepare(workflow, snapshot, CancellationToken.None);
        Assert.Empty(plan.Changes);
        Assert.Equal(2, plan.WorkflowSteps.Count);
        Assert.Equal(BatchWorkflowCore.OperationId, plan.OperationId);
        Assert.NotNull(plan.ExpectedFinalSnapshot);
        Assert.True(SnapshotStateCore.Matches(save, snapshot));
        Assert.Equal(BatchWriteStatus.Applied, BoxBatchCore.Execute(save, plan).Status);
        Assert.Throws<OperationCanceledException>(() =>
            BatchWorkflowCore.Prepare(workflow, snapshot, new CancellationToken(true)));
        Assert.Throws<ArgumentException>(() =>
            BatchWorkflowCore.Prepare(workflow with { Steps = [] }, snapshot, CancellationToken.None));
        Assert.Throws<NotSupportedException>(() => BatchWorkflowCore.Prepare(workflow with
        {
            Steps = [workflow.Steps[0], new(1, "nature", BatchOperationRegistry.HistoricalNature,
                new(Nature: Nature.Adamant), new())]
        }, snapshot, CancellationToken.None));
        Assert.True(SnapshotStateCore.Matches(save, snapshot));
    }

    private static BatchPlan FullStateTestPlan(SaveFile save)
    {
        // Test transaction machinery independently of encounter availability.
        var plan = HistoryPlan(save);
        var expected = PKHeXCompatibilityCore.CreateBatchSnapshot(plan.Snapshot);
        foreach (var change in plan.Changes)
            expected.SetBoxSlotAtIndex(change.Candidate.Clone(), change.Index, EntityImportSettings.None);
        return plan with
        {
            OperationId = BatchWorkflowCore.OperationId,
            ExpectedFinalSnapshot = expected,
            WorkflowSteps = [new("test.step1", 1, 0), new("test.step2", 1, 0)],
        };
    }

    [Fact]
    public void WorkflowTransactionRejectsUnrelatedSaveChangesBeforeCommit()
    {
        var save = MakeSave();
        var plan = FullStateTestPlan(save);
        save.OT = "ALMUT";
        var external = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        Assert.Equal(BatchWriteStatus.Conflict, BoxBatchCore.Execute(save, plan).Status);
        Assert.True(SnapshotStateCore.Matches(save, external));
    }

    [Fact]
    public void WorkflowTransactionDetectsSilentNonBoxSideEffectsAndRollsBack()
    {
        var save = MakeSave();
        var plan = FullStateTestPlan(save);
        var before = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        var status = BoxBatchCore.CommitCandidateBatch(save, plan, out _, (active, candidate, index) =>
        {
            active.SetBoxSlotAtIndex(candidate, index, EntityImportSettings.None);
            active.OT = "ALMUT";
        });
        Assert.Equal(BatchWriteStatus.SaveRollbackVerified, status);
        Assert.True(SnapshotStateCore.Matches(save, before));
    }

    [Fact]
    public void WorkflowTransactionCreatesOneUndoRedoEntry()
    {
        var save = MakeSave();
        var before = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        var plan = FullStateTestPlan(save);
        var history = new UndoRedoCore(save);
        Assert.True(history.Execute(save, plan, "workflow").Recorded);
        Assert.Equal(1, history.UndoCount);
        Assert.Equal(BatchWorkflowCore.OperationId, history.NextUndo?.OperationId);
        Assert.Equal(2, history.NextUndo?.WorkflowSteps?.Count);
        var after = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        Assert.Equal(HistoryStatus.Applied, history.Undo(save).Status);
        Assert.True(SnapshotStateCore.Matches(save, before));
        Assert.Equal(HistoryStatus.Applied, history.Redo(save).Status);
        Assert.True(SnapshotStateCore.Matches(save, after));
    }

    [Fact]
    public void TrainerRegistryRequiresExplicitIdentityAndRetainsStrictDefault()
    {
        var operation = BatchOperationRegistry.Get(BatchOperationRegistry.TrainerReplace);
        Assert.True(operation.RequiresExplicitPreset);
        Assert.Throws<ArgumentException>(() => operation.ValidateParameters(new()));
        Assert.Throws<ArgumentException>(() => operation.ValidateParameters(new(Trainer: new(" ", 1, 2, 0, 2))));
        Assert.Throws<ArgumentException>(() => operation.ValidateParameters(new(Trainer: new("Test", 1, 2, 2, 2))));
        Assert.Throws<ArgumentException>(() => operation.ValidateParameters(new(Trainer: new("Test", 1, 2, 0, 6))));
        var parameters = new BatchOperationParameters(Trainer: new("Test", 123, 456, 0, 2));
        operation.ValidateParameters(parameters);
        Assert.Null(parameters.AllowClosestIV);
        Assert.Throws<ArgumentException>(() => BatchOperationRegistry.Get(BatchOperationRegistry.RecommendedMoves)
            .ValidateParameters(parameters));
        var preset = new BatchPreset(1, "OT", operation.Id, parameters, new());
        Assert.Equal(preset, BatchPresetCore.Deserialize(BatchPresetCore.Serialize(preset)));
        var save = MakeSave();
        var snapshot = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        var plan = operation.Prepare(snapshot, parameters, CancellationToken.None, include: (_, _) => false);
        Assert.Empty(plan.Changes);
        Assert.Equal(parameters, plan.OperationParameters);
        Assert.True(SnapshotStateCore.Matches(save, snapshot));
    }

    [Fact]
    public void WorkflowJsonPreservesStepOrderAndRejectsInvalidDocuments()
    {
        var workflow = EmptyWorkflow();
        string json = BatchWorkflowCodec.Serialize(workflow);
        var restored = BatchWorkflowCodec.Deserialize(json);
        Assert.Equal(workflow.Name, restored.Name);
        Assert.Equal(workflow.SchemaVersion, restored.SchemaVersion);
        Assert.Equal(workflow.Steps.ToArray(), restored.Steps.ToArray());
        Assert.Throws<NotSupportedException>(() => BatchWorkflowCodec.Serialize(workflow with { SchemaVersion = 2 }));
        Assert.Throws<ArgumentException>(() => BatchWorkflowCodec.Serialize(workflow with { Steps = [] }));
        Assert.Throws<ArgumentException>(() => BatchWorkflowCodec.Serialize(workflow with
        {
            Steps = Enumerable.Repeat(workflow.Steps[0], BatchWorkflowCore.MaxSteps + 1).ToArray()
        }));
        Assert.Throws<System.Text.Json.JsonException>(() => BatchWorkflowCodec.Deserialize("{\"name\":\"x\",\"steps\":[]}"));
        Assert.Throws<System.Text.Json.JsonException>(() => BatchWorkflowCodec.Deserialize(json.Insert(1, "\"schemaVersion\":1,")));
        Assert.Throws<System.Text.Json.JsonException>(() => BatchWorkflowCodec.Deserialize(json.Insert(1, "\"unknown\":true,")));
        Assert.Throws<ArgumentException>(() => BatchWorkflowCodec.Deserialize(new string(' ', BatchWorkflowCodec.MaxJsonLength + 1)));
    }

    [Fact]
    public void WorkflowHistoryBudgetRejectsCommitWithoutChangingSave()
    {
        var save = MakeSave();
        var history = new UndoRedoCore(save, maxBytes: 1);
        var plan = FullStateTestPlan(save);
        var before = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        var result = history.Execute(save, plan, "workflow");
        Assert.Equal(BatchWriteStatus.PreflightFailed, result.Batch.Status);
        Assert.False(result.Recorded);
        Assert.Equal(0, history.UndoCount);
        Assert.True(SnapshotStateCore.Matches(save, before));
    }

    // Generate a legal fixture once using the same proven encounter path as
    // HistoricalIdentityXorAuditTests, then clone it for reproducible load.
    [Theory]
    [InlineData(GameVersion.SW, 8)]
    [InlineData(GameVersion.BD, 1000)]
    [InlineData(GameVersion.SL, 960)]
    public void LegalWorkflowTwoNonEmptyStepsAndExactHistory(GameVersion version, int count)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        APILegality.UseTrainerData = false;
        var save = BlankSaveFile.Get(version, "ALM");
        RecentTrainerCache.SetRecentTrainer(save);
        TrainerSettings.Register(save);
        var generated = save.GetLegalFromSet(new ShowdownSet(
            "Pikachu\nAbility: Static\nLevel: 100\nIVs: 20 HP / 0 Atk / 20 Def / 20 SpA / 20 SpD / 0 Spe"));
        Assert.Equal(LegalizationResult.Regenerated, generated.Status);
        var source = generated.Created;
        Assert.IsAssignableFrom<IHyperTrain>(source).HyperTrainFlags = 0;
        source.CurrentLevel = 100;
        source.SetEVs([0, 0, 0, 0, 0, 0]);
        source.ResetPartyStats();
        source.RefreshChecksum();
        var sourceAnalysis = new LegalityAnalysis(source);
        Assert.True(sourceAnalysis.Valid, sourceAnalysis.Report());
        Assert.InRange(count, 1, save.BoxCount * save.BoxSlotCount);
        for (int i = 0; i < count; i++)
            save.SetBoxSlotAtIndex(source.Clone(), i, EntityImportSettings.None);
        var baseline = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        var stored = baseline.GetBoxSlotAtIndex(0);
        var storedAnalysis = new LegalityAnalysis(stored);
        Assert.True(storedAnalysis.Valid, storedAnalysis.Report());
        var scope = new BatchPresetScope(SkipEggs: true, Legality: BatchLegalityFilter.Valid);
        var workflow = new BatchWorkflow("legal build", [
            new(1, "stats", BatchOperationRegistry.SmartStats, new(), scope),
            new(1, "hyper training", BatchOperationRegistry.HyperTraining, new(PreserveLowAttackSpeed: true), scope)
        ]);

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var plan = BatchWorkflowCore.Prepare(workflow, baseline, CancellationToken.None);
        long prepareMs = watch.ElapsedMilliseconds;
        Assert.Equal(count, plan.Changes.Count);
        Assert.Equal(EntityImportSettings.None, plan.ImportSettings);
        Assert.Equal(baseline.GetCaught(stored.Species), plan.ExpectedFinalSnapshot!.GetCaught(stored.Species));
        Assert.Equal(baseline.GetSeen(stored.Species), plan.ExpectedFinalSnapshot!.GetSeen(stored.Species));
        Assert.Equal(2, plan.WorkflowSteps.Count);
        Assert.All(plan.WorkflowSteps, step => Assert.Equal(count, step.ChangedSlots));
        Assert.True(SnapshotStateCore.Matches(save, baseline));

        var history = new UndoRedoCore(save);
        watch.Restart();
        var result = history.Execute(save, plan, workflow.Name);
        long commitMs = watch.ElapsedMilliseconds;
        Assert.Equal(BatchWriteStatus.Applied, result.Batch.Status);
        Assert.True(result.Recorded, result.HistoryDetail ?? result.Batch.Detail);
        Assert.Equal(count, result.Batch.AppliedCount);
        Assert.Equal(1, history.UndoCount);
        Assert.InRange(history.EstimatedBytes, 1L, 64L * 1024 * 1024);
        Assert.True(SnapshotStateCore.Matches(save, plan.ExpectedFinalSnapshot!));
        for (int i = 0; i < count; i++)
        {
            var actual = save.GetBoxSlotAtIndex(i);
            var analysis = new LegalityAnalysis(actual);
            Assert.True(analysis.Valid, analysis.Report());
            Assert.Equal(storedAnalysis.EncounterOriginal, analysis.EncounterOriginal);
            Assert.Equal(stored.PID, actual.PID);
            Assert.Equal(stored.EncryptionConstant, actual.EncryptionConstant);
            Assert.Equal(stored.ID32, actual.ID32);
            Assert.Equal(508, actual.EV_HP + actual.EV_ATK + actual.EV_DEF + actual.EV_SPE + actual.EV_SPA + actual.EV_SPD);
            Assert.Equal(0, actual.IV_ATK);
            Assert.Equal(0, actual.IV_SPE);
            var ht = Assert.IsAssignableFrom<IHyperTrain>(actual);
            Assert.False(ht.IsHyperTrained(1));
            Assert.False(ht.IsHyperTrained(3));
            Assert.True(ht.IsHyperTrained(0));
        }
        watch.Restart();
        Assert.Equal(HistoryStatus.Applied, history.Undo(save).Status);
        long undoMs = watch.ElapsedMilliseconds;
        Assert.True(SnapshotStateCore.Matches(save, baseline));
        watch.Restart();
        Assert.Equal(HistoryStatus.Applied, history.Redo(save).Status);
        long redoMs = watch.ElapsedMilliseconds;
        Assert.True(SnapshotStateCore.Matches(save, plan.ExpectedFinalSnapshot!));
        output.WriteLine($"CT-035K/L {version} count={count} steps=2 prepareMs={prepareMs} commitMs={commitMs} undoMs={undoMs} redoMs={redoMs} retainedEstimateBytes={history.EstimatedBytes} threadAllocatedBytes={GC.GetAllocatedBytesForCurrentThread() - allocatedBefore}");
    }

    [Fact]
    public void WorkflowAuditIncludesOrderedStepSummariesAndOperationId()
    {
        var save = MakeSave();
        var plan = FullStateTestPlan(save) with
        {
            WorkflowSteps = [new("test.first", 1, 0, 12), new("test.second", 1, 0, 34)]
        };
        var preview = BatchAuditCore.Create("workflow", plan);
        Assert.Equal(BatchWorkflowCore.OperationId, preview.OperationId);
        Assert.Equal(2, preview.WorkflowSteps?.Count);
        Assert.Equal("test.first", preview.WorkflowSteps![0].OperationId);
        Assert.Equal(34L, preview.WorkflowSteps[1].ElapsedMilliseconds);
        Assert.Contains("workflow_steps_json", BatchAuditCore.ToCsv(preview));
        Assert.Contains("test.second", BatchAuditCore.ToCsv(preview));
        Assert.Equal(BatchWriteStatus.Applied, BoxBatchCore.Execute(save, plan).Status);
        var actual = BatchAuditCore.Create("workflow", plan, save);
        Assert.Equal("CommittedReadback", actual.Stage);
        Assert.True(Assert.Single(actual.Rows, z => z.Status == "Applied").CandidateMatchesActual);
        Assert.Contains("test.first", BatchAuditCore.ToJson(actual));
    }

    [Theory]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.SW)]
    [InlineData(GameVersion.BD)]
    [InlineData(GameVersion.SL)]
    public void RecommendedWorkflowUsesOnlySupportedOperations(GameVersion version)
    {
        var save = MakeHistorySave(version);
        var workflow = BatchWorkflowCore.CreateRecommendedBuild(save);
        Assert.NotEmpty(workflow.Steps);
        Assert.All(workflow.Steps, step =>
        {
            Assert.True(BatchOperationRegistry.Get(step.OperationId).Supports(save));
            Assert.True(step.Scope.SkipEggs);
            Assert.Equal(BatchLegalityFilter.Valid, step.Scope.Legality);
            Assert.Null(step.Parameters.Trainer);
        });
        Assert.DoesNotContain(workflow.Steps, z => z.OperationId == BatchOperationRegistry.SmartStatsWithIVs);
        Assert.DoesNotContain(workflow.Steps, z => z.OperationId == BatchOperationRegistry.NativeTracker);
        var roundtrip = BatchWorkflowCodec.Deserialize(BatchWorkflowCodec.Serialize(workflow));
        Assert.Equal(workflow.Steps.ToArray(), roundtrip.Steps.ToArray());
    }

    [Fact]
    public void HyperTrainingPolicyRejectsUnrelatedBytesAndFlagRemoval()
    {
        var source = MakeSave().GetBoxSlotAtIndex(0);
        source.IV_HP = 20;
        source.IV_ATK = 31;
        Assert.IsAssignableFrom<IHyperTrain>(source).HyperTrainFlags = 0;
        source.ResetPartyStats();
        source.RefreshChecksum();
        var candidate = source.Clone();
        Assert.IsAssignableFrom<IHyperTrain>(candidate).HyperTrainInvert(0);
        candidate.ResetPartyStats();
        candidate.RefreshChecksum();
        var policy = BatchMutationPolicy.HyperTrainingOnly;
        Assert.True(BatchMutationGuard.Allows(source, candidate, policy));
        Assert.False(BatchMutationGuard.Allows(candidate, source, policy));
        var unrelated = candidate.Clone();
        unrelated.IV_DEF = (unrelated.IV_DEF + 1) % 32;
        unrelated.ResetPartyStats();
        unrelated.RefreshChecksum();
        Assert.False(BatchMutationGuard.Allows(source, unrelated, policy));
        var perfect = candidate.Clone();
        Assert.IsAssignableFrom<IHyperTrain>(perfect).HyperTrainInvert(1);
        perfect.ResetPartyStats();
        perfect.RefreshChecksum();
        Assert.False(BatchMutationGuard.Allows(source, perfect, policy));
        var definition = BatchOperationRegistry.Get(BatchOperationRegistry.HyperTraining);
        Assert.Equal(policy, definition.MutationPolicy);
        Assert.Equal(EntityImportSettings.None, definition.ImportSettings);
    }

    [Fact]
    public void AttributePolicyResolutionRetainsHistoricalSolverCompatibility()
    {
        var shiny = BatchOperationRegistry.Get(BatchOperationRegistry.Shiny);
        var nature = BatchOperationRegistry.Get(BatchOperationRegistry.HistoricalNature);
        var ability = BatchOperationRegistry.Get(BatchOperationRegistry.Ability);
        Assert.Equal(BatchMutationPolicy.HistoricalExactShiny, shiny.ResolveMutationPolicy(MakeHistorySave(GameVersion.E)));
        Assert.Equal(BatchMutationPolicy.Unrestricted, shiny.ResolveMutationPolicy(MakeHistorySave(GameVersion.E), new(Shiny: true, SearchMode: AttributeSearchMode.FullShinyDomain)));
        Assert.Equal(BatchMutationPolicy.HistoricalExactNature, nature.ResolveMutationPolicy(MakeHistorySave(GameVersion.Pt)));
        Assert.Equal(BatchMutationPolicy.Unrestricted, nature.ResolveMutationPolicy(MakeHistorySave(GameVersion.Pt), new(Nature: Nature.Adamant, SearchMode: AttributeSearchMode.NearestSingleIV)));
        Assert.Equal(BatchMutationPolicy.Gen5HistoricalNatureOnly, nature.ResolveMutationPolicy(MakeHistorySave(GameVersion.B)));
        Assert.Equal(BatchMutationPolicy.ModernShinyOnly, shiny.ResolveMutationPolicy(MakeHistorySave(GameVersion.B)));
        Assert.Equal(BatchMutationPolicy.ModernShinyOnly, shiny.ResolveMutationPolicy(MakeHistorySave(GameVersion.SL)));
        Assert.Equal(BatchMutationPolicy.AbilityOnly, ability.ResolveMutationPolicy(MakeHistorySave(GameVersion.B)));
        Assert.Equal(BatchMutationPolicy.AbilityOnly, ability.ResolveMutationPolicy(MakeHistorySave(GameVersion.SL)));
        Assert.Equal(EntityImportSettings.None, ability.ImportSettings);
        var snapshot = PKHeXCompatibilityCore.CreateBatchSnapshot(MakeSave());
        var plan = shiny.Prepare(snapshot, new(Shiny: true), CancellationToken.None, include: (_, _) => false);
        Assert.Equal(BatchMutationPolicy.ModernShinyOnly, plan.MutationPolicy);
        Assert.Equal(EntityImportSettings.None, plan.ImportSettings);
    }

    [Fact]
    public void CollectionScanSeparatesExactDuplicatesFromRepeatedVariants()
    {
        var save = MakeSave();
        var source = save.GetBoxSlotAtIndex(0);
        var variant = Change(source.Clone());
        save.SetBoxSlotAtIndex(variant, 1, EntityImportSettings.None);
        // MakeSave already has an exact duplicate in box 2, slot 1.
        var before = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        var index = CollectionCore.Scan(save, false, CancellationToken.None);
        Assert.Equal(3, index.Occupied);
        Assert.Equal(save.BoxCount * save.BoxSlotCount, index.Capacity);
        Assert.Equal(1, index.UniqueVariants);
        Assert.Equal(1, index.UniqueSpecies);
        Assert.Equal(1, index.UniqueForms);
        Assert.All(index.Entries, z => Assert.Equal(CollectionLegality.NotChecked, z.Legality));
        Assert.Equal(new[] { 0, save.BoxSlotCount }, Assert.Single(CollectionCore.ExactDuplicates(index)).Indices.ToArray());
        Assert.Equal(new[] { 0, 1, save.BoxSlotCount }, Assert.Single(CollectionCore.RepeatedVariants(index)).Indices.ToArray());
        Assert.Equal(1, index.Entries[0].Box);
        Assert.Equal(1, index.Entries[0].Slot);
        Assert.True(SnapshotStateCore.Matches(save, before));
        Assert.Throws<OperationCanceledException>(() => CollectionCore.Scan(save, false, new CancellationToken(true)));
    }

    [Fact]
    public void CollectionCoverageSeparatesFormsShinyAndLegalOnly()
    {
        var ordinary = new CollectionKey(25, 0, false);
        var shiny = ordinary with { Shiny = true };
        var form = ordinary with { Form = 1 };
        var trainer = new CollectionTrainer("ALM", 1, 2, 0, 2);
        var index = new CollectionIndex("SL", 30, Array.AsReadOnly(new CollectionEntry[]
        {
            new(0, 1, 1, ordinary, trainer, GameVersion.SL, false, false, CollectionLegality.Valid, "A"),
            new(1, 1, 2, shiny, trainer, GameVersion.SL, true, false, CollectionLegality.Valid, "B"),
            new(2, 1, 3, form, trainer, GameVersion.SL, false, true, CollectionLegality.NotChecked, "C"),
            new(3, 1, 4, shiny, trainer, GameVersion.SL, false, false, CollectionLegality.BadChecksum, "D"),
        }));
        var target = new[] { ordinary, ordinary, shiny, form };
        var legal = CollectionCore.Coverage(index, target);
        Assert.Equal(3, legal.ExpectedCount);
        Assert.Equal(1, legal.PresentCount);
        Assert.Equal(2, legal.Missing.Count);
        var uncheckedCoverage = CollectionCore.Coverage(index, target, false);
        Assert.Equal(2, uncheckedCoverage.PresentCount);
        Assert.Equal(shiny, Assert.Single(uncheckedCoverage.Missing));
        Assert.Equal(1, index.Eggs);
        Assert.Equal(1, index.Protected);
        Assert.Equal(1, index.BadChecksum);
        Assert.Equal(2, index.UniqueForms);
        Assert.Throws<ArgumentException>(() => CollectionCore.Coverage(index, [new(0, 0, false)]));
    }

    [Theory]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.B)]
    [InlineData(GameVersion.SW)]
    [InlineData(GameVersion.BD)]
    [InlineData(GameVersion.PLA)]
    [InlineData(GameVersion.SL)]
    [InlineData(GameVersion.ZA)]
    public void CollectionIndexDoesNotAlterCrossGenerationSave(GameVersion version)
    {
        var save = MakeHistorySave(version);
        FillHistorySlots(save, 3);
        var snapshot = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        bool edited = save.State.Edited;
        var result = CollectionCore.Scan(save, false, CancellationToken.None);
        Assert.Equal(3, result.Occupied);
        Assert.Equal(1, result.UniqueSpecies);
        Assert.Equal(edited, save.State.Edited);
        Assert.True(SnapshotStateCore.Matches(save, snapshot));
    }

    [Fact]
    public void CollectionLibraryPreservesSourceSlotIdentityAndStorageFormat()
    {
        var a = MakeSave();
        var b = MakeSave();
        var first = CollectionCore.Scan(a, false, CancellationToken.None);
        var second = CollectionCore.Scan(b, false, CancellationToken.None);
        Assert.Equal("PK9", first.StorageFormat);
        var library = CollectionLibraryCore.Build([
            new("a", "Save A", first),
            new("b", "Save B", second),
            new("c", "Different format", second with { StorageFormat = "PK8" }),
        ], CancellationToken.None);
        Assert.Equal(6, library.Occupied);
        Assert.Equal(3L * first.Capacity, library.Capacity);
        Assert.Equal(1, library.UniqueVariants);
        Assert.Equal(6, library.NotChecked);
        Assert.Equal(2, CollectionLibraryCore.ExactDuplicates(library).Count);
        Assert.Equal(6, Assert.Single(CollectionLibraryCore.RepeatedVariants(library)).Locations.Count);
        Assert.Equal(6, library.Entries.Select(z => (z.Location.SourceId, z.Location.Index)).Distinct().Count());
        Assert.Throws<ArgumentException>(() => CollectionLibraryCore.Build([
            new("a", "One", first), new("a", "Two", second)
        ], CancellationToken.None));
        var malformed = first with { Entries = [first.Entries[0], first.Entries[0]] };
        Assert.Throws<ArgumentException>(() => CollectionLibraryCore.Build([new("a", "One", malformed)], CancellationToken.None));
        Assert.Throws<OperationCanceledException>(() => CollectionLibraryCore.Build([], new CancellationToken(true)));
        var target = new[] { first.Entries[0].Key };
        Assert.Equal(0, CollectionLibraryCore.Coverage(library, target).PresentCount);
        Assert.Equal(1, CollectionLibraryCore.Coverage(library, target, false).PresentCount);
    }

    [Fact]
    public void CollectionTargetRequiresExplicitKeysAndNormalizesDuplicates()
    {
        var normal = new CollectionKey(25, 0, false);
        var shiny = normal with { Shiny = true };
        var target = new CollectionTarget(1, "Living Dex", "User-defined test catalog", [shiny, normal, normal]);
        string json = CollectionTargetCore.Serialize(target);
        var restored = CollectionTargetCore.Deserialize(json);
        Assert.Equal(target.Name, restored.Name);
        Assert.Equal(target.Source, restored.Source);
        Assert.Equal(new[] { normal, shiny }, restored.Entries.ToArray());
        Assert.Throws<NotSupportedException>(() => CollectionTargetCore.Serialize(target with { SchemaVersion = 3 }));
        Assert.Throws<ArgumentException>(() => CollectionTargetCore.Serialize(target with { Entries = [] }));
        Assert.Throws<ArgumentException>(() => CollectionTargetCore.Serialize(target with { Entries = [new(0, 0, false)] }));
        Assert.Throws<System.Text.Json.JsonException>(() => CollectionTargetCore.Deserialize(json.Insert(1, "\"schemaVersion\":1,")));
        Assert.Throws<System.Text.Json.JsonException>(() => CollectionTargetCore.Deserialize(json.Insert(1, "\"unknown\":true,")));
        Assert.Throws<System.Text.Json.JsonException>(() => CollectionTargetCore.Deserialize(
            "{\"schemaVersion\":1,\"name\":\"test\",\"source\":\"user\",\"entries\":[{\"species\":25,\"form\":0}]}"));
    }

    [Fact]
    public void CollectionReportDistinguishesMissingFromUnverifiedLegal()
    {
        var index = CollectionCore.Scan(MakeSave(), false, CancellationToken.None);
        var present = index.Entries[0].Key;
        var missing = new CollectionKey(1, 0, false);
        var target = new CollectionTarget(1, "Audit", "Explicit test keys", [present, missing]);
        var report = CollectionReportCore.WithTarget(CollectionReportCore.Create(index), target);
        Assert.Equal(1, report.InventoryCoverage!.PresentCount);
        Assert.Equal(missing, Assert.Single(report.InventoryCoverage.Missing));
        Assert.Equal(0, report.LegalCoverage!.PresentCount);
        Assert.Equal(2, report.LegalCoverage.Missing.Count);
        using var json = System.Text.Json.JsonDocument.Parse(CollectionReportCore.ToJson(report));
        Assert.Equal("Audit", json.RootElement.GetProperty("target").GetProperty("name").GetString());
        Assert.Equal(1, json.RootElement.GetProperty("inventoryCoverage").GetProperty("presentCount").GetInt32());
        Assert.Equal(0, json.RootElement.GetProperty("legalCoverage").GetProperty("presentCount").GetInt32());
    }

    [Fact]
    public void CollectionFileImportReadsNativeSaveWithoutWritingAndSkipsIdenticalCopies()
    {
        string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CHS-Collection-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(folder);
        try
        {
            string a = System.IO.Path.Combine(folder, "first.sav");
            string b = System.IO.Path.Combine(folder, "copy.sav");
            string invalid = System.IO.Path.Combine(folder, "invalid.sav");
            string missing = System.IO.Path.Combine(folder, "missing.sav");
            // SAV3 blank constructors have no serialized sector backing.
            // Initialize both main sector groups before constructing the fixture.
            var raw = new byte[0x20000];
            for (int group = 0; group < 2; group++)
            for (int sector = 0; sector < 14; sector++)
                System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(
                    raw.AsSpan((group * 14 + sector) * 0x1000 + 0xFF4), (ushort)sector);
            var save = new SAV3E(raw);
            save.OT = "ALM";
            save.Language = 2;
            // Emerald detection requires a nonzero encryption key and data past RS small block.
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(save.Small[0xAC..], 0x12345678);
            save.Small[0x890] = 1;
            var pk = EntityBlank.GetBlank(save);
            pk.Species = (ushort)Species.Pikachu;
            pk.RefreshChecksum();
            save.SetBoxSlotAtIndex(pk, 0, EntityImportSettings.None);
            save.WriteBothSaveSlots(save.Data);
            byte[] bytes = save.Write().ToArray();
            Assert.IsType<SAV3E>(SaveUtil.GetSaveFile(bytes.ToArray().AsMemory()));
            System.IO.File.WriteAllBytes(a, bytes);
            System.IO.File.WriteAllBytes(b, bytes);
            System.IO.File.WriteAllBytes(invalid, [1, 2, 3]);
            var result = CollectionFileCore.Import([a, b, invalid, missing], false, CancellationToken.None);
            Assert.Equal(4, result.Files.Count);
            Assert.Equal(CollectionFileStatus.Imported, result.Files[0].Status);
            Assert.Equal(CollectionFileStatus.DuplicateFile, result.Files[1].Status);
            Assert.Equal(result.Files[0].SourceId, result.Files[1].SourceId);
            Assert.Equal(CollectionFileStatus.InvalidSave, result.Files[2].Status);
            Assert.Equal(CollectionFileStatus.ReadFailed, result.Files[3].Status);
            Assert.Single(result.Library.Sources);
            Assert.Equal(1, result.Library.Occupied);
            Assert.Equal("PK3", result.Library.Entries[0].StorageFormat);
            Assert.Equal(bytes, System.IO.File.ReadAllBytes(a));
            Assert.Equal(bytes, System.IO.File.ReadAllBytes(b));
            Assert.Throws<OperationCanceledException>(() => CollectionFileCore.Import([a], false, new CancellationToken(true)));
            Assert.Throws<ArgumentException>(() => CollectionFileCore.Import(
                Enumerable.Repeat(a, CollectionFileCore.MaxFiles + 1).ToArray(), false, CancellationToken.None));
            var target = new CollectionTarget(1, "Test", "Explicit keys", [result.Library.Entries[0].Entry.Key]);
            var report = CollectionLibraryReportCore.Create(result, target);
            Assert.Equal(1, report.InventoryCoverage!.PresentCount);
            Assert.Equal(0, report.LegalCoverage!.PresentCount);
            string json = CollectionLibraryReportCore.ToJson(report);
            Assert.Contains("DuplicateFile", json);
            Assert.DoesNotContain(folder, json);
        }
        finally
        {
            System.IO.Directory.Delete(folder, true);
        }
    }

    [Theory]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.B)]
    [InlineData(GameVersion.SW)]
    [InlineData(GameVersion.SL)]
    public void StructuralCollectionCatalogUsesGeneratorPolicyWithoutMutatingSave(GameVersion version)
    {
        var save = MakeHistorySave(version);
        var snapshot = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        var normal = CollectionCatalogCore.Build(save, CollectionCatalogMode.NonShiny, CancellationToken.None);
        var shiny = CollectionCatalogCore.Build(save, CollectionCatalogMode.ShinyPolicyEligible, CancellationToken.None);
        var mixed = CollectionCatalogCore.Build(save, CollectionCatalogMode.ShinyWithLockedNonShinyFallback, CancellationToken.None);
        Assert.NotEmpty(normal.StructuralTargets);
        Assert.Equal(normal.StructuralTargets.ToArray(), shiny.StructuralTargets.ToArray());
        Assert.Equal(normal.StructuralTargets.ToArray(), mixed.StructuralTargets.ToArray());
        Assert.All(normal.ProjectedTarget.Entries, z => Assert.False(z.Shiny));
        Assert.All(shiny.ProjectedTarget.Entries, z => Assert.True(z.Shiny));
        Assert.Equal(normal.ProjectedTarget.Entries.Count, mixed.ProjectedTarget.Entries.Count);
        Assert.Equal(normal.StructuralTargets.Count, normal.ProjectedTarget.Entries.Count + normal.DecorationVariantsCollapsed);
        foreach (var row in normal.StructuralTargets.Where(z => z.ShinyPolicyLocked))
        {
            Assert.DoesNotContain(new CollectionKey(row.Species, row.Form, true, row.Species == (ushort)Species.Alcremie ? row.FormArgument : null), shiny.ProjectedTarget.Entries);
            Assert.Contains(new CollectionKey(row.Species, row.Form, false, row.Species == (ushort)Species.Alcremie ? row.FormArgument : null), mixed.ProjectedTarget.Entries);
        }
        if (version == GameVersion.SW)
        {
            Assert.True(normal.StructuralTargets.Count(z => z.Species == (ushort)Species.Alcremie && z.Form == 0) > 1);
            Assert.Equal(0, normal.DecorationVariantsCollapsed);
            Assert.Equal(normal.StructuralTargets.Count, normal.ProjectedTarget.Entries.Count);
        }
        Assert.True(SnapshotStateCore.Matches(save, snapshot));
        Assert.Throws<OperationCanceledException>(() => CollectionCatalogCore.Build(save, CollectionCatalogMode.NonShiny, new CancellationToken(true)));
    }

    [Fact]
    public void PreciseCollectionKeysDistinguishDecorationsAndAlphaWithoutBreakingLegacyTargets()
    {
        ushort species = (ushort)Species.Alcremie;
        var ordinary = new CollectionKey(species, 0, false);
        var strawberry = ordinary with { FormArgument = 0, Alpha = false };
        var ribbon = strawberry with { FormArgument = (uint)AlcremieDecoration.Ribbon };
        var alpha = strawberry with { Alpha = true };
        var trainer = new CollectionTrainer("ALM", 1, 2, 0, 2);
        var index = new CollectionIndex("Test", 30, [
            new(0, 1, 1, strawberry, trainer, GameVersion.SW, false, false, CollectionLegality.Valid, "A"),
            new(1, 1, 2, ribbon, trainer, GameVersion.SW, false, false, CollectionLegality.Valid, "B"),
            new(2, 1, 3, alpha, trainer, GameVersion.SW, false, false, CollectionLegality.Valid, "C")
        ]);
        Assert.Equal(3, index.UniqueVariants);
        Assert.Empty(CollectionCore.RepeatedVariants(index));
        Assert.Equal(1, CollectionCore.Coverage(index, [ordinary]).PresentCount);
        Assert.Equal(3, CollectionCore.Coverage(index, [strawberry, ribbon, alpha]).PresentCount);
        var absent = ribbon with { Alpha = true };
        Assert.Equal(absent, Assert.Single(CollectionCore.Coverage(index, [absent]).Missing));
        var unknown = index with { Entries = [index.Entries[0] with { Key = ordinary }] };
        Assert.Equal(0, CollectionCore.Coverage(unknown, [alpha]).PresentCount);
        var target = new CollectionTarget(2, "Precise", "Test", [strawberry, ribbon, alpha]);
        Assert.Equal(3, CollectionTargetCore.Deserialize(CollectionTargetCore.Serialize(target)).Entries.Count);
        Assert.Throws<ArgumentException>(() => CollectionTargetCore.Normalize(target with { SchemaVersion = 1 }));
        Assert.Equal(ordinary, Assert.Single(CollectionTargetCore.Normalize(
            new(1, "Legacy", "Test", [ordinary])).Entries));
        var pk = new PK8 { Species = species };
        ((IFormArgument)pk).FormArgument = (uint)AlcremieDecoration.Ribbon;
        Assert.Equal((uint)AlcremieDecoration.Ribbon, CollectionCore.GetKey(pk).FormArgument);
        var pa = new PA8 { Species = (ushort)Species.Pikachu, IsAlpha = true };
        Assert.True(CollectionCore.GetKey(pa).Alpha);
    }

    [Fact]
    public void CollectionEncounterEvidenceRequiresCheckedLegalNonEggSample()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        APILegality.UseTrainerData = false;
        var save = BlankSaveFile.Get(GameVersion.SL, "ALM");
        RecentTrainerCache.SetRecentTrainer(save);
        TrainerSettings.Register(save);
        var generated = save.GetLegalFromSet(new ShowdownSet("Pikachu\nAbility: Static"));
        Assert.Equal(LegalizationResult.Regenerated, generated.Status);
        var pk = generated.Created;
        var analysis = new LegalityAnalysis(pk);
        Assert.True(analysis.Valid, analysis.Report());
        save.SetBoxSlotAtIndex(pk, 0, EntityImportSettings.None);
        var before = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        var uncheckedIndex = CollectionCore.Scan(save, false, CancellationToken.None);
        Assert.Null(Assert.Single(uncheckedIndex.Entries).EncounterEvidence);
        var index = CollectionCore.Scan(save, true, CancellationToken.None);
        var entry = Assert.Single(index.Entries);
        var evidence = Assert.IsType<CollectionEncounterEvidence>(entry.EncounterEvidence);
        Assert.Equal(analysis.EncounterOriginal.GetType().Name, evidence.EncounterType);
        Assert.Equal(analysis.EncounterOriginal.Species, evidence.Species);
        Assert.Equal(analysis.EncounterOriginal.Form, evidence.Form);
        Assert.Equal(CollectionLegality.Valid, entry.Legality);
        var target = new CollectionTarget(2, "Test", "Explicit sample key", [entry.Key]);
        Assert.Equal(0, CollectionEvidenceCore.Audit(uncheckedIndex, target).Verified);
        var audit = CollectionEvidenceCore.Audit(index, target);
        Assert.Equal(1, audit.Verified);
        Assert.Equal(entry.DataHash, Assert.Single(audit.Rows).Witness!.DataHash);
        Assert.Equal(0, CollectionEvidenceCore.Audit(index with { Entries = [entry with { IsEgg = true }] }, target).Verified);
        Assert.Equal(0, CollectionEvidenceCore.Audit(index with { Entries = [entry with { Legality = CollectionLegality.Invalid }] }, target).Verified);
        Assert.True(SnapshotStateCore.Matches(save, before));
        var report = CollectionReportCore.WithTarget(CollectionReportCore.Create(index), target);
        Assert.Equal(1, report.EvidenceAudit!.Verified);
        Assert.Contains(evidence.EncounterType, CollectionReportCore.ToJson(report));
    }

    [Fact]
    public void CollectionEvidenceAuditKeepsPolicyAndWitnessIndependent()
    {
        // Synthetic index tests classification only; not encounter availability.
        var key = new CollectionKey(25, 0, true, Alpha: true);
        var other = new CollectionKey(1, 0, true);
        var trainer = new CollectionTrainer("ALM", 1, 2, 0, 2);
        var evidence = new CollectionEncounterEvidence("SyntheticFixture", 25, 0, GameVersion.PLA, false, true, true);
        var entry = new CollectionEntry(0, 1, 1, key, trainer, GameVersion.PLA, false, false, CollectionLegality.Valid, "A", evidence);
        var source = new CollectionIndex("PLA", 30, [entry], "PA8");
        var library = CollectionLibraryCore.Build([new("source1", "Fixture", source)], CancellationToken.None);
        var target = new CollectionTarget(2, "Audit", "Synthetic fixture", [key, other]);
        var policy = new CollectionCatalog("PLA", [
            new ModLogic.LivingDexStructuralTarget(25, 0, 0, true),
            new ModLogic.LivingDexStructuralTarget(1, 0, 0, false)
        ], target, 0, 1);
        var audit = CollectionEvidenceCore.Audit(library, target, policy);
        Assert.Equal(1, audit.Verified);
        Assert.Equal(1, audit.Unverified);
        Assert.Equal(1, audit.PolicyLocked);
        Assert.Equal(1, audit.PolicyLockedWithSample);
        var match = Assert.Single(audit.Rows, z => z.Target == key);
        Assert.True(match.ShinyPolicyLocked);
        Assert.Equal("source1", match.Witness!.Location.SourceId);
        Assert.Equal(1, CollectionEvidenceCore.Audit(library, target with { Entries = [key with { Alpha = null }] }).Verified);
        Assert.Equal(0, CollectionEvidenceCore.Audit(library, target with { Entries = [key with { Alpha = false }] }).Verified);
        Assert.Equal(key, Assert.Single(CollectionEvidenceCore.CreateObservedTarget(library, "Observed").Entries));
        Assert.Throws<OperationCanceledException>(() => CollectionEvidenceCore.Audit(library, target, token: new CancellationToken(true)));
    }

    [Theory]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.SW)]
    [InlineData(GameVersion.SL)]
    public void EncounterCatalogEnumeratesNativeCandidatesAndRestoresPriority(GameVersion version)
    {
        var save = MakeHistorySave(version);
        var before = PKHeXCompatibilityCore.CreateBatchSnapshot(save);
        var previous = EncounterMovesetGenerator.PriorityList;
        try
        {
            var restricted = new[] { EncounterTypeGroup.Trade };
            EncounterMovesetGenerator.PriorityList = restricted;
            var target = new CollectionKey((ushort)Species.Pikachu, 0, false);
            var result = EncounterCatalogCore.Query(save, target, CancellationToken.None);
            Assert.NotEmpty(result.Candidates);
            Assert.Contains(result.Candidates, z => z.Group == EncounterTypeGroup.Slot);
            Assert.All(result.Candidates, z => Assert.Equal(result.QueryVersion, z.QueryVersion));
            Assert.Same(restricted, EncounterMovesetGenerator.PriorityList);
            var bounded = EncounterCatalogCore.Query(save, target, CancellationToken.None, 1);
            Assert.Single(bounded.Candidates);
            Assert.Equal(result.Count > 1 || result.Truncated, bounded.Truncated);
            Assert.Same(restricted, EncounterMovesetGenerator.PriorityList);
            Assert.Throws<OperationCanceledException>(() => EncounterCatalogCore.Query(save, target, new CancellationToken(true)));
            Assert.Throws<ArgumentException>(() => EncounterCatalogCore.Query(save, new(0, 0, false), CancellationToken.None));
            Assert.Same(restricted, EncounterMovesetGenerator.PriorityList);
            Assert.True(SnapshotStateCore.Matches(save, before));
            output.WriteLine($"CT-038N3 {version} candidates={result.Count} groups={string.Join(",", result.Candidates.GroupBy(z => z.Group).Select(g => $"{g.Key}:{g.Count()}"))}");
        }
        finally
        {
            EncounterMovesetGenerator.PriorityList = previous;
        }
    }

    [Fact]
    public void EventGiftCatalogIndexesEmbeddedPayloadsWithoutChangingTemplates()
    {
        var first = EventGiftCatalogCore.Build(false, CancellationToken.None);
        var second = EventGiftCatalogCore.Build(false, CancellationToken.None);
        Assert.NotEmpty(first.Rows);
        Assert.Equal(first.Rows.ToArray(), second.Rows.ToArray());
        Assert.Equal(first.Count, first.Rows.Select(z => z.TemplateId).Distinct().Count());
        Assert.All(first.Rows, row =>
        {
            Assert.True(row.Embedded);
            Assert.False(row.External);
            Assert.NotEqual(0, row.Species);
            Assert.Equal(64, row.PayloadSha256.Length);
            Assert.Equal(row.TemplateType + ":" + row.PayloadSha256, row.TemplateId);
        });
        Assert.True(first.FixedTrainerCount > 0);
        var included = EventGiftCatalogCore.Build(true, CancellationToken.None);
        var ids = included.Rows.Select(z => z.TemplateId).ToHashSet();
        Assert.All(first.Rows, row => Assert.Contains(row.TemplateId, ids));
        Assert.Throws<OperationCanceledException>(() => EventGiftCatalogCore.Build(false, new CancellationToken(true)));
        output.WriteLine($"CT-038N4/N5/N9 embedded={first.Count} fixedTrainer={first.FixedTrainerCount} generations={string.Join(",", first.Rows.GroupBy(z => z.Generation).Select(g => $"{g.Key}:{g.Count()}"))}");
    }

    [Fact]
    public void EncounterBatchCatalogSeparatesVersionsAndAccountsForBudgets()
    {
        var emerald = MakeHistorySave(GameVersion.E);
        var scarlet = MakeHistorySave(GameVersion.SL);
        var beforeE = PKHeXCompatibilityCore.CreateBatchSnapshot(emerald);
        var beforeSL = PKHeXCompatibilityCore.CreateBatchSnapshot(scarlet);
        var target = new CollectionTarget(2, "Batch", "Test", [
            new((ushort)Species.Pikachu, 0, false),
            new((ushort)Species.Pikachu, 0, true),
            new((ushort)Species.Sprigatito, 0, false),
        ]);
        var result = EncounterBatchCatalogCore.Build([emerald, scarlet], target, CancellationToken.None);
        Assert.Equal(4, result.RequestedQueries);
        Assert.Equal(1, result.UnsupportedQueries);
        Assert.Equal(0, result.UnprocessedQueries);
        Assert.Equal(3, result.Results.Count);
        Assert.Contains(result.Results, z => z.QueryVersion == GameVersion.E);
        Assert.Equal(2, result.Results.Count(z => z.QueryVersion == GameVersion.SL));
        Assert.All(result.Results, z => Assert.NotEmpty(z.Candidates));
        var limited = EncounterBatchCatalogCore.Build([emerald, scarlet], target, CancellationToken.None, 1);
        Assert.Equal(1, limited.CandidateCount);
        Assert.Equal(2, limited.UnprocessedQueries);
        Assert.False(limited.Complete);
        Assert.Throws<ArgumentException>(() => EncounterBatchCatalogCore.Build([emerald, emerald], target, CancellationToken.None));
        Assert.Throws<OperationCanceledException>(() => EncounterBatchCatalogCore.Build([scarlet], target, new CancellationToken(true)));
        Assert.True(SnapshotStateCore.Matches(emerald, beforeE));
        Assert.True(SnapshotStateCore.Matches(scarlet, beforeSL));
        output.WriteLine($"CT-038N6/N7 requested={result.RequestedQueries} unsupported={result.UnsupportedQueries} candidates={result.CandidateCount}");
    }

    [Fact]
    public void EventGiftTrainerPolicyUsesCardRulesRatherThanInterfaceOnly()
    {
        var gift = new WC6(new byte[WC6.Size]);
        gift.IsEgg = false;
        gift.OriginalTrainerName = "ALM";
        gift.OTGender = 0;
        Assert.Equal((true, true), EventGiftCatalogCore.GetTrainerPolicy(gift));
        Assert.True(EventGiftCatalogCore.GetFixedTrainer(gift));
        gift.OTGender = 3;
        Assert.Equal((true, false), EventGiftCatalogCore.GetTrainerPolicy(gift));
        Assert.False(EventGiftCatalogCore.GetFixedTrainer(gift));
        gift.IsEgg = true;
        Assert.Null(EventGiftCatalogCore.GetFixedTrainer(gift));
    }

    [Fact]
    public void LegacyGiftTrainerPolicyMatchesPinnedNonEggConversionRules()
    {
        var gen4 = EncounterEvent.MGDB_G4.OfType<PCD>()
            .Where(z => z.IsEntity && !z.IsEgg && !z.Gift.PK.IsEgg).ToArray();
        var gen5 = EncounterEvent.MGDB_G5.OfType<PGF>()
            .Where(z => z.IsEntity && !z.IsEgg).ToArray();
        Assert.NotEmpty(gen4);
        Assert.NotEmpty(gen5);
        Assert.All(gen4, z =>
        {
            Assert.Equal((true, true), EventGiftCatalogCore.GetTrainerPolicy(z));
            Assert.True(EventGiftCatalogCore.GetFixedTrainer(z));
        });
        Assert.All(gen5, z =>
        {
            Assert.Equal((true, true), EventGiftCatalogCore.GetTrainerPolicy(z));
            Assert.True(EventGiftCatalogCore.GetFixedTrainer(z));
        });
        var variableGender = gen5[0].Clone();
        variableGender.OTGender = 3;
        Assert.Equal((true, true), EventGiftCatalogCore.GetTrainerPolicy(variableGender));
        variableGender.IsEgg = true;
        Assert.Equal((null, null), EventGiftCatalogCore.GetTrainerPolicy(variableGender));
        Assert.Null(EventGiftCatalogCore.GetFixedTrainer(variableGender));
        output.WriteLine($"CT-038N19/N20 non-egg PCD={gen4.Length} PGF={gen5.Length}");
    }

    [Fact]
    public void DiamondPearlSharedSaveRetainsExplicitQueryVersion()
    {
        var save = BlankSaveFile.Get(GameVersion.D, "ALM");
        Assert.Equal(GameVersion.DP, save.Version);
        var target = new CollectionTarget(2, "DP", "Version audit", [
            new((ushort)Species.Stunky, 0, false),
            new((ushort)Species.Glameow, 0, false),
        ]);
        var diamond = EncounterBatchCatalogCore.Build([save], target, CancellationToken.None, queryVersion: GameVersion.D);
        var pearl = EncounterBatchCatalogCore.Build([save], target, CancellationToken.None, queryVersion: GameVersion.P);
        Assert.Equal(new[] { GameVersion.D }, diamond.Games.ToArray());
        Assert.Equal(new[] { GameVersion.P }, pearl.Games.ToArray());
        Assert.All(diamond.Results, z => Assert.Equal(GameVersion.D, z.QueryVersion));
        Assert.All(pearl.Results, z => Assert.Equal(GameVersion.P, z.QueryVersion));
        Assert.Contains(diamond.Results.SelectMany(z => z.Candidates), z => z.Group == EncounterTypeGroup.Slot && z.Species == (ushort)Species.Stunky);
        Assert.Contains(pearl.Results.SelectMany(z => z.Candidates), z => z.Group == EncounterTypeGroup.Slot && z.Species == (ushort)Species.Glameow);
        Assert.DoesNotContain(diamond.Results.SelectMany(z => z.Candidates), z => z.Group == EncounterTypeGroup.Slot && z.Species == (ushort)Species.Glameow);
        Assert.DoesNotContain(pearl.Results.SelectMany(z => z.Candidates), z => z.Group == EncounterTypeGroup.Slot && z.Species == (ushort)Species.Stunky);
        Assert.Throws<ArgumentException>(() => EncounterCatalogCore.ResolveQueryVersion(save, GameVersion.E));
        Assert.Equal(GameVersion.DP, save.Version);
    }

    // Source-array identities are scoped to the pinned Core revision, not to
    // the shared PKM origin code CXD. Reflection stays in the offline audit.
    [Fact]
    public void ExportGameCubeNativeCatalog()
    {
        string? directory = Environment.GetEnvironmentVariable("CHS_NGC_CATALOG_EXPORT");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        string revision = Environment.GetEnvironmentVariable("CHS_PINNED_CORE_SHA")
            ?? throw new InvalidOperationException("Missing pinned Core revision.");
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static |
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        var rows = new List<object>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var summaries = new List<object>();
        int teamCount = 0, npcCount = 0, eReaderCount = 0;
        foreach (var (game, type, member) in new[] {
            ("COLO", "Encounters3Colo", "Starters"),
            ("COLO", "Encounters3Colo", "Gifts"),
            ("COLO", "Encounters3Colo", "Shadow"),
            ("COLO", "Encounters3Colo", "EReader"),
            ("XD", "Encounters3XD", "Gifts"),
            ("XD", "Encounters3XD", "Trades"),
            ("XD", "Encounters3XD", "Shadow"),
            ("XD", "Encounters3XD", "Slots"),
        })
        {
            var owner = typeof(PKM).Assembly.GetType("PKHeX.Core." + type, throwOnError: true)!;
            var source = Assert.IsAssignableFrom<Array>(owner.GetField(member, flags)?.GetValue(null));
            Assert.NotEmpty(source);
            int count = 0;
            var shadowIndices = new HashSet<int>();
            for (int i = 0; i < source.Length; i++)
            {
                var entry = source.GetValue(i)!;
                if (member != "Slots")
                    Add(Assert.IsAssignableFrom<IEncounterable>(entry), i, null);
                else
                {
                    var slots = Assert.IsAssignableFrom<Array>(entry.GetType().GetProperty("Slots",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public |
                        System.Reflection.BindingFlags.NonPublic)?.GetValue(entry));
                    Assert.NotEmpty(slots);
                    for (int j = 0; j < slots.Length; j++)
                        Add(Assert.IsAssignableFrom<IEncounterable>(slots.GetValue(j)), i, j);
                }
            }
            Assert.True(count > 0);
            summaries.Add(new { game, source = type + "." + member, entries = source.Length,
                templates = count, distinctShadowIndices = shadowIndices.Count });
            output.WriteLine($"CT-038N33 {game} {member} entries={source.Length} templates={count} shadowIndices={shadowIndices.Count}");

            void Add(IEncounterable enc, int index, int? slot)
            {
                string id = $"{revision}:{type}.{member}:{index}" + (slot is int j ? $":{j}" : "");
                Assert.True(ids.Add(id));
                Assert.InRange(enc.Species, (ushort)1, (ushort)386);
                int? shadowIndex = null;
                int? gauge = null;
                bool? eReader = null;
                if (enc is EncounterShadow3Colo colo)
                {
                    Assert.Equal("COLO", game);
                    Assert.Equal(Shiny.Random, colo.Shiny);
                    Assert.Equal(member == "EReader", colo.IsEReader);
                    shadowIndex = colo.Index; gauge = colo.Gauge; eReader = colo.IsEReader;
                }
                else if (enc is EncounterShadow3XD xd)
                {
                    Assert.Equal("XD", game);
                    Assert.Equal(Shiny.Never, xd.Shiny);
                    shadowIndex = xd.Index; gauge = xd.Gauge; eReader = false;
                }
                if (shadowIndex is int si)
                    shadowIndices.Add(si);
                var teams = new List<object>();
                object? fixedAttributes = null;
                if (enc is IShadow3 shadow)
                {
                    var prior = shadow.PartyPrior.Span;
                    for (int t = 0; t < prior.Length; t++)
                    {
                        var team = prior[t];
                        var locks = new List<object>();
                        for (int n = 0; n < team.Locks.Length; n++)
                        {
                            var npc = team.Locks[n];
                            var (nature, gender) = npc.GetLock;
                            var species = ReadNpcField<ushort>(npc, "Species");
                            var ratio = ReadNpcField<byte>(npc, "Ratio");
                            var state = ReadNpcField<byte>(npc, "State");
                            Assert.InRange(species, (ushort)1, (ushort)386);
                            Assert.InRange(state, (byte)0, (byte)2);
                            Assert.Equal(state != 0, npc.Shadow);
                            Assert.Equal(state == 2, npc.Seen);
                            Assert.Equal(npc.Seen ? 5 : 7, npc.FramesConsumed);
                            locks.Add(new { ordinal = n, species, nature = (int)nature, gender,
                                ratio, state, npc.Shadow, npc.Seen, npc.FramesConsumed,
                                unconstrainedPid = npc.Shadow && (int)nature == 0 });
                            npcCount++;
                        }
                        teams.Add(new { ordinal = t, team.Species, condition = team.Comment.ToString(),
                            conditionCode = (int)team.Comment, locks });
                        teamCount++;
                    }
                    if (eReader == true)
                    {
                        Assert.True(prior.Length > 0);
                        Assert.NotEmpty(prior[0].Locks);
                        var self = prior[0].Locks[^1];
                        Assert.Equal(enc.Species, ReadNpcField<ushort>(self, "Species"));
                        var (nature, gender) = self.GetLock;
                        fixedAttributes = new { ivs = new int[6], nature = (int)nature, gender,
                            language = (int)LanguageID.Japanese };
                        eReaderCount++;
                    }
                }
                count++;
                rows.Add(new { id, game, source = type + "." + member, ordinal = index, slot,
                    originVersion = "CXD", templateVersion = enc.Version.ToString(),
                    encounterType = enc.GetType().Name, enc.Species, enc.Form, enc.LevelMin, enc.LevelMax,
                    enc.Location, enc.EggLocation, enc.IsEgg, shinyPolicy = enc.Shiny,
                    enc.FixedBall, shadowIndex, gauge, eReader, teams, fixedAttributes,
                    moves = enc is IMoveset m ? new ushort[] { m.Moves.Move1, m.Moves.Move2, m.Moves.Move3, m.Moves.Move4 } : null });
            }
        }
        Assert.Equal(8, summaries.Count);
        Assert.Equal(rows.Count, ids.Count);
        Assert.True(teamCount > 0 && npcCount > 0);
        Assert.Equal(3, eReaderCount);
        output.WriteLine($"CT-038N39 teams={teamCount} npcLocks={npcCount} eReader={eReaderCount}");
        System.IO.Directory.CreateDirectory(directory);
        using var stream = System.IO.File.Create(System.IO.Path.Combine(directory, "gamecube-native.json"));
        System.Text.Json.JsonSerializer.Serialize(stream, new { schemaVersion = 1, coreRevision = revision,
            coreAssembly = typeof(PKM).Assembly.FullName, sourceCommit = Environment.GetEnvironmentVariable("GITHUB_SHA"),
            scope = "Pinned Core source-array projections and ordered NPC locks; not verified PKM or full RNG constraints.",
            count = rows.Count, teamCount, npcCount, eReaderCount, groups = summaries, rows }, BatchPresetCore.Options);

        static T ReadNpcField<T>(NPCLock npc, string name) => (T)(typeof(NPCLock)
            .GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?.GetValue(npc) ?? throw new InvalidOperationException("Missing NPCLock field: " + name));
    }

    [Fact]
    public void ExportGen3WishmkrLegalityWitnesses()
    {
        string? directory = Environment.GetEnvironmentVariable("CHS_GEN3_GIFT_EXPORT");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        string revision = Environment.GetEnvironmentVariable("CHS_PINNED_CORE_SHA")
            ?? throw new InvalidOperationException("Missing pinned Core revision.");
        var owner = typeof(PKM).Assembly.GetType("PKHeX.Core.EncountersWC3", throwOnError: true)!;
        var gifts = Assert.IsAssignableFrom<EncounterGift3[]>(owner.GetField("Encounter_WC3",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Public)?.GetValue(null));
        var template = Assert.Single(gifts.Where(z => z.Species == 385 && z.OriginalTrainerName == "WISHMKR"));
        int ordinal = Array.IndexOf(gifts, template);
        string templateId = $"{revision}:EncountersWC3.Encounter_WC3:{ordinal}";
        var save = BlankSaveFile.Get(GameVersion.R, "ALM");
        var rows = new List<object>();
        var validCount = 0;
        var negativeCount = 0;
        foreach (var seed in Wishmkr.All9)
        {
            var pk = template.ConvertToPKM(save);
            EncounterGift3.GenerateWishmkr(pk, seed);
            pk.RefreshAbility((int)(pk.PID & 1));
            pk.RefreshChecksum();
            Assert.True(pk.IsShiny);
            var analysis = new LegalityAnalysis(pk);
            bool exact = IsWishmkr(analysis.EncounterOriginal);
            if (analysis.Valid && exact)
                validCount++;
            // Change one identity field, without changing the PID/IV seed.
            var altered = (PK3)pk.Clone();
            altered.OriginalTrainerName = "ALM";
            altered.RefreshChecksum();
            var negative = new LegalityAnalysis(altered);
            bool negativeAccepted = negative.Valid && IsWishmkr(negative.EncounterOriginal);
            if (!negativeAccepted)
                negativeCount++;
            rows.Add(new { templateId, seed, pk.PID, pk.IV32, nature = (int)pk.Nature,
                pk.HeldItem, pk.Species, pk.TID16, pk.SID16, pk.OriginalTrainerName,
                valid = analysis.Valid, exactTemplate = exact,
                actualEncounter = analysis.EncounterOriginal.GetType().Name,
                report = analysis.Report(), negativeAccepted, negativeReport = negative.Report() });
            output.WriteLine($"CT-038N11 WISHMKR seed={seed:X4} valid={analysis.Valid} exact={exact} negativeAccepted={negativeAccepted}");
        }
        Assert.Equal(9, rows.Count);
        System.IO.Directory.CreateDirectory(directory);
        using (var stream = System.IO.File.Create(System.IO.Path.Combine(directory, "gen3-wishmkr-witnesses.json")))
            System.Text.Json.JsonSerializer.Serialize(stream, new { schemaVersion = 1, coreRevision = revision,
                sourceCommit = Environment.GetEnvironmentVariable("GITHUB_SHA"), templateId,
                scope = "Generated Gen3 specimens checked by pinned Core LegalityAnalysis; not transfer or HOME verification.",
                count = rows.Count, validCount, negativeCount, rows }, BatchPresetCore.Options);
        Assert.Equal(9, validCount);
        Assert.Equal(9, negativeCount);

        bool IsWishmkr(IEncounterable encounter) => encounter is EncounterGift3 gift &&
            gift.Species == template.Species && gift.OriginalTrainerName == template.OriginalTrainerName &&
            gift.TID16 == template.TID16 && gift.Method == template.Method && gift.Version == template.Version;
    }

    [Fact]
    public void ExportGen3MystryLegalityWitnesses()
    {
        string? directory = Environment.GetEnvironmentVariable("CHS_MYSTRY_WITNESS_EXPORT");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        string revision = Environment.GetEnvironmentVariable("CHS_PINNED_CORE_SHA")
            ?? throw new InvalidOperationException("Missing pinned Core revision.");
        var owner = typeof(PKM).Assembly.GetType("PKHeX.Core.EncountersWC3", throwOnError: true)!;
        var gifts = Assert.IsAssignableFrom<EncounterGift3[]>(owner.GetField("Encounter_WC3",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Public)?.GetValue(null));
        var template = Assert.Single(gifts.Where(z => z.Species == 151 && z.OriginalTrainerName == "MYSTRY"));
        Assert.Equal(PIDType.BACD_M, template.Method);
        Assert.Equal(GiftGender3.RandD3, template.OriginalTrainerGender);
        int ordinal = Array.IndexOf(gifts, template);
        string templateId = $"{revision}:EncountersWC3.Encounter_WC3:{ordinal}";
        var save = BlankSaveFile.Get(GameVersion.R, "ALM");
        var baseline = template.ConvertToPKM(save);
        var rows = new List<object>();
        int acceptedPositions = 0, excludedPositions = 0, positivePass = 0, negativePass = 0;
        for (int i = 0; i <= ushort.MaxValue; i++)
        {
            uint root = (uint)i;
            var info = MystryMew.GetSeedIndexes(root);
            if (info.Index < 0)
                continue;
            uint seed = root;
            for (int sibling = 0; sibling < 5; sibling++)
            {
                var reverse = MystryMew.GetSeedIndexes(seed);
                bool expected = reverse.Index == info.Index && reverse.SubIndex == sibling &&
                    MystryMew.IsValidSeed(root, sibling);
                if (expected) acceptedPositions++; else excludedPositions++;
                var pk = (PK3)baseline.Clone();
                Assert.True(template.GenerateSeed32(pk, seed));
                pk.OriginalTrainerGender = (byte)CommonEvent3.GetGenderBit0(LCRNG.Next5(seed) >> 16);
                pk.RefreshAbility((int)(pk.PID & 1));
                pk.RefreshChecksum();
                var observed = MethodFinder.Analyze(pk);
                var originalObserved = observed;
                var correlation = template.IsCompatibleReviseReset(ref observed, pk);
                var analysis = new LegalityAnalysis(pk);
                bool exact = analysis.EncounterOriginal is EncounterGift3 gift &&
                    gift.Species == template.Species && gift.OriginalTrainerName == template.OriginalTrainerName &&
                    gift.TID16 == template.TID16 && gift.Method == template.Method && gift.Version == template.Version;
                bool accepted = analysis.Valid && exact && correlation == RandomCorrelationRating.Match && !pk.IsShiny;
                if (expected && accepted) positivePass++;
                if (!expected && !accepted && correlation != RandomCorrelationRating.Match) negativePass++;
                rows.Add(new { templateId, root, rootIndex = info.Index, sibling, seed, expected,
                    pid = pk.PID, iv32 = pk.IV32, nature = (int)pk.Nature, otGender = pk.OriginalTrainerGender,
                    shiny = pk.IsShiny, observedMethod = originalObserved.Type.ToString(),
                    observedSeed = originalObserved.OriginSeed, correlation = correlation.ToString(),
                    valid = analysis.Valid, exactTemplate = exact, accepted,
                    actualEncounter = analysis.EncounterOriginal.GetType().Name, report = analysis.Report() });
                if (expected != accepted || (!expected && correlation == RandomCorrelationRating.Match))
                    output.WriteLine($"CT-038N11B MYSTRY mismatch root={root:X4} sibling={sibling} seed={seed:X8} expected={expected} valid={analysis.Valid} exact={exact} correlation={correlation}: {analysis.Report()}");
                seed = LCRNG.Next5(seed);
            }
        }
        output.WriteLine($"CT-038N11B MYSTRY positions={rows.Count} positive={positivePass}/{acceptedPositions} negative={negativePass}/{excludedPositions}");
        System.IO.Directory.CreateDirectory(directory);
        using (var stream = System.IO.File.Create(System.IO.Path.Combine(directory, "gen3-mystry-witnesses.json")))
            System.Text.Json.JsonSerializer.Serialize(stream, new { schemaVersion = 1, coreRevision = revision,
                sourceCommit = Environment.GetEnvironmentVariable("GITHUB_SHA"), templateId,
                scope = "Pinned Gen3 PK3 legality and native correlation; not transfer or HOME verification.",
                count = rows.Count, acceptedPositions, excludedPositions, positivePass, negativePass, rows }, BatchPresetCore.Options);
        Assert.Equal(430, rows.Count);
        Assert.Equal(426, acceptedPositions);
        Assert.Equal(4, excludedPositions);
        Assert.Equal(acceptedPositions, positivePass);
        Assert.Equal(excludedPositions, negativePass);
    }

    [Fact]
    public void ExportGen3ChannelLegalityWitnesses()
    {
        string? directory = Environment.GetEnvironmentVariable("CHS_CHANNEL_WITNESS_EXPORT");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        string revision = Environment.GetEnvironmentVariable("CHS_PINNED_CORE_SHA")
            ?? throw new InvalidOperationException("Missing pinned Core revision.");
        var owner = typeof(PKM).Assembly.GetType("PKHeX.Core.EncountersWC3", throwOnError: true)!;
        var gifts = Assert.IsAssignableFrom<EncounterGift3[]>(owner.GetField("Encounter_WC3",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Public)?.GetValue(null));
        var template = Assert.Single(gifts.Where(z => z.Species == 385 && z.OriginalTrainerName == "CHANNEL"));
        Assert.Equal(PIDType.Channel, template.Method);
        int ordinal = Array.IndexOf(gifts, template);
        string templateId = $"{revision}:EncountersWC3.Encounter_WC3:{ordinal}";
        var baseline = template.ConvertToPKM(BlankSaveFile.Get(GameVersion.R, "ALM"));
        var rows = new List<object>();
        var transferRows = new List<object>();
        var projectionRows = new List<object>();
        var destinations = new[] { HomeGameDataFormat.PB7, HomeGameDataFormat.PK8, HomeGameDataFormat.PB8,
            HomeGameDataFormat.PA8, HomeGameDataFormat.PK9, HomeGameDataFormat.PA9 };
        RecentTrainerCache.SetRecentTrainer(BlankSaveFile.Get(GameVersion.US, "ALM"));
        var counts = new Dictionary<(ChannelJirachiRandomResult Pattern, bool Shiny), int>();
        var seeds = new HashSet<uint>();
        int positivePass = 0, negativePass = 0, scanned = 0;
        const int perBucket = 4, maxOrigins = 1048576;
        for (int i = 0; i < maxOrigins && rows.Count < 6 * perBucket; i++)
        {
            scanned++;
            // Odd multiplier: deterministic distinct starting values in the 32-bit domain.
            uint origin = unchecked((uint)i * 0x9E3779B9u + 0x12345678u);
            uint seed = ChannelJirachi.SkipToPIDIV(origin);
            if (!seeds.Add(seed))
                continue;
            var reverse = ChannelJirachi.GetPossible(seed);
            Assert.NotEqual(ChannelJirachiRandomResult.None, reverse.Pattern);
            Assert.Equal(seed, ChannelJirachi.SkipToPIDIV(reverse.Seed));
            var pk = (PK3)baseline.Clone();
            EncounterGift3.SetValuesFromSeedChannel(pk, seed);
            pk.RefreshAbility((int)(pk.PID & 1));
            pk.RefreshChecksum();
            var key = (reverse.Pattern, pk.IsShiny);
            if (counts.GetValueOrDefault(key) >= perBucket)
                continue;
            counts[key] = counts.GetValueOrDefault(key) + 1;
            var observed = MethodFinder.Analyze(pk);
            var originalObserved = observed;
            var correlation = template.IsCompatibleReviseReset(ref observed, pk);
            var analysis = new LegalityAnalysis(pk);
            bool exact = IsChannel(analysis.EncounterOriginal);
            bool accepted = analysis.Valid && exact && correlation == RandomCorrelationRating.Match;
            if (accepted)
            {
                positivePass++;
                AuditTransfer(pk, seed, reverse.Pattern.ToString());
            }
            var altered = (PK3)pk.Clone();
            altered.OriginalTrainerName = "ALM";
            altered.RefreshChecksum();
            var negative = new LegalityAnalysis(altered);
            bool negativeAccepted = negative.Valid && IsChannel(negative.EncounterOriginal);
            if (!negativeAccepted) negativePass++;
            rows.Add(new { templateId, origin, seed, recoveredOrigin = reverse.Seed, pattern = reverse.Pattern.ToString(),
                shiny = pk.IsShiny, pid = pk.PID, iv32 = pk.IV32, nature = (int)pk.Nature,
                tid16 = pk.TID16, sid16 = pk.SID16, otGender = pk.OriginalTrainerGender,
                version = pk.Version.ToString(), heldItem = pk.HeldItem,
                observedMethod = originalObserved.Type.ToString(), observedSeed = originalObserved.OriginSeed,
                correlation = correlation.ToString(), valid = analysis.Valid, exactTemplate = exact, accepted,
                report = analysis.Report(), negativeAccepted, negativeReport = negative.Report() });
            if (!accepted || negativeAccepted)
                output.WriteLine($"CT-038N11C CHANNEL mismatch seed={seed:X8} pattern={reverse.Pattern} shiny={pk.IsShiny} correlation={correlation}: {analysis.Report()}");
        }
        var invalidSeeds = new List<object>();
        for (uint seed = 0; seed < 65536 && invalidSeeds.Count < 16; seed++)
        {
            if (ChannelJirachi.IsPossible(seed))
                continue;
            var pk = (PK3)baseline.Clone();
            EncounterGift3.SetValuesFromSeedChannel(pk, seed);
            pk.RefreshAbility((int)(pk.PID & 1));
            pk.RefreshChecksum();
            var observed = MethodFinder.Analyze(pk);
            var analysis = new LegalityAnalysis(pk);
            // A different reverse candidate may be possible; retain observed evidence
            // rather than assume that invalid seed alone proves specimen illegality.
            invalidSeeds.Add(new { seed, possible = false, observedMethod = observed.Type.ToString(),
                observedSeed = observed.OriginSeed, valid = analysis.Valid,
                exactTemplate = IsChannel(analysis.EncounterOriginal), report = analysis.Report() });
        }
        output.WriteLine($"CT-038N11C CHANNEL scanned={scanned} positive={positivePass}/{rows.Count} negativeOT={negativePass}/{rows.Count} buckets={counts.Count} invalidSeedControls={invalidSeeds.Count}");
        System.IO.Directory.CreateDirectory(directory);
        using (var stream = System.IO.File.Create(System.IO.Path.Combine(directory, "gen3-channel-witnesses.json")))
            System.Text.Json.JsonSerializer.Serialize(stream, new { schemaVersion = 1, coreRevision = revision,
                sourceCommit = Environment.GetEnvironmentVariable("GITHUB_SHA"), templateId,
                scope = "Bounded deterministic Gen3 PK3 specimens; six reverse-pattern/shiny buckets; not an exhaustive 32-bit domain or HOME verification.",
                scanned, maxOrigins, perBucket, count = rows.Count, positivePass, negativePass,
                buckets = counts.OrderBy(z => z.Key.Pattern).ThenBy(z => z.Key.Shiny)
                    .Select(z => new { pattern = z.Key.Pattern.ToString(), z.Key.Shiny, count = z.Value }).ToArray(),
                invalidSeeds, rows }, BatchPresetCore.Options);
        Assert.Equal(6, counts.Count);
        Assert.All(counts.Values, n => Assert.Equal(perBucket, n));
        Assert.Equal(6 * perBucket, positivePass);
        Assert.Equal(6 * perBucket, negativePass);
        Assert.Equal(16, invalidSeeds.Count);
        Assert.Equal(24 * 5, transferRows.Count);
        Assert.Equal(24 * destinations.Length, projectionRows.Count);
        using (var stream = System.IO.File.Create(System.IO.Path.Combine(directory, "gen3-channel-transfer-audit.json")))
            System.Text.Json.JsonSerializer.Serialize(stream, new { schemaVersion = 1, coreRevision = revision,
                sourceCommit = Environment.GetEnvironmentVariable("GITHUB_SHA"), templateId,
                scope = "Offline Core conversion diagnostics for the 24 verified CHANNEL source witnesses; not retail hardware, Bank or HOME acceptance.",
                sourceCount = positivePass, transferCount = transferRows.Count, projectionCount = projectionRows.Count,
                transferRows, projectionRows }, BatchPresetCore.Options);
        output.WriteLine($"CT-038N11E7 CHANNEL transfer states={transferRows.Count} modern attempts={projectionRows.Count}");

        void AuditTransfer(PK3 source, uint seed, string pattern)
        {
            var pk4 = source.ConvertToPK4();
            var pk5 = pk4.ConvertToPK5();
            var pk6 = pk5.ConvertToPK6();
            var pk7 = pk6.ConvertToPK7();
            foreach (PKM state in new PKM[] { source, pk4, pk5, pk6, pk7 })
            {
                uint expectedPid = state.Format >= 6 ? PK5.GetTransferPID(source.PID, source.ID32, out _) : source.PID;
                bool coreIdentity = state.PID == expectedPid && state.ID32 == source.ID32 &&
                    state.Species == source.Species && state.IsShiny == source.IsShiny &&
                    state.Nature == source.Nature && SameIVs(source, state) &&
                    (state.Format < 6 || state.EncryptionConstant == source.PID);
                var analysis = new LegalityAnalysis(state);
                bool exact = IsChannel(analysis.EncounterOriginal);
                transferRows.Add(new { seed, pattern, format = state.Format, coreIdentity,
                    valid = analysis.Valid, exactTemplate = exact, accepted = analysis.Valid && exact && coreIdentity,
                    pid = state.PID, ec = state.EncryptionConstant, tid16 = state.TID16, sid16 = state.SID16,
                    shiny = state.IsShiny, nature = (int)state.Nature, ot = state.OriginalTrainerName,
                    otGender = state.OriginalTrainerGender, version = state.Version.ToString(), state.MetLocation,
                    state.MetLevel, state.HeldItem, observedMethod = analysis.Info.PIDIV.Type.ToString(),
                    derivedMethod = analysis.Info.PIDIV.GetDerivedType().ToString(), report = analysis.Report() });
            }
            foreach (var target in destinations)
            {
                var home = PKH.ConvertFromPKM((PK7)pk7.Clone());
                Assert.Equal(0UL, home.Tracker);
                var projected = home.ConvertToPKM(target);
                if (projected is null)
                {
                    projectionRows.Add(new { seed, pattern, destination = target.ToString(),
                        converted = false, status = "NoNativeProjection" });
                    continue;
                }
                var analysis = new LegalityAnalysis(projected);
                bool exact = IsChannel(analysis.EncounterOriginal);
                bool coreIdentity = projected.PID == pk7.PID && projected.EncryptionConstant == pk7.EncryptionConstant &&
                    projected.ID32 == pk7.ID32 && projected.Species == pk7.Species && projected.Form == pk7.Form &&
                    projected.IsShiny == pk7.IsShiny && projected.Nature == pk7.Nature && SameIVs(pk7, projected);
                var tracker = projected is IHomeTrack tracked ? tracked.Tracker : (ulong?)null;
                projectionRows.Add(new { seed, pattern, destination = target.ToString(),
                    converted = true, status = "OfflineProjection", coreIdentity,
                    valid = analysis.Valid, exactTemplate = exact, tracker,
                    pid = projected.PID, ec = projected.EncryptionConstant, tid16 = projected.TID16, sid16 = projected.SID16,
                    shiny = projected.IsShiny, nature = (int)projected.Nature, ot = projected.OriginalTrainerName,
                    otGender = projected.OriginalTrainerGender, version = projected.Version.ToString(),
                    projected.MetLocation, projected.MetLevel, projected.HeldItem,
                    observedMethod = analysis.Info.PIDIV.Type.ToString(),
                    derivedMethod = analysis.Info.PIDIV.GetDerivedType().ToString(), report = analysis.Report() });
            }
        }

        static bool SameIVs(PKM a, PKM b) => a.IV_HP == b.IV_HP && a.IV_ATK == b.IV_ATK &&
            a.IV_DEF == b.IV_DEF && a.IV_SPE == b.IV_SPE && a.IV_SPA == b.IV_SPA && a.IV_SPD == b.IV_SPD;

        bool IsChannel(IEncounterable encounter) => encounter is EncounterGift3 gift &&
            gift.Species == template.Species && gift.OriginalTrainerName == template.OriginalTrainerName &&
            gift.TID16 == template.TID16 && gift.Method == template.Method && gift.Version == template.Version;
    }

    [Fact]
    public void ExportGen3Pcjp5EggLegalityWitnesses()
    {
        string? directory = Environment.GetEnvironmentVariable("CHS_PCJP5_WITNESS_EXPORT");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        string revision = Environment.GetEnvironmentVariable("CHS_PINNED_CORE_SHA")
            ?? throw new InvalidOperationException("Missing pinned Core revision.");
        var owner = typeof(PKM).Assembly.GetType("PKHeX.Core.EncountersWC3", throwOnError: true)!;
        var gifts = Assert.IsAssignableFrom<EncounterGift3[]>(owner.GetField("Encounter_WC3",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Public)?.GetValue(null));
        var templates = gifts.Where(z => z.IsEgg && z.Method is PIDType.BACD_TA or PIDType.BACD_TS).ToArray();
        Assert.Equal(10, templates.Length);
        var eggTrainer = BlankSaveFile.Get(GameVersion.R, "ALM", LanguageID.Japanese);
        var hatchTrainer = BlankSaveFile.Get(GameVersion.Pt, "ALM", LanguageID.English);
        var rows = new List<object>();
        var summaries = new List<object>();
        var keys = new HashSet<(ushort Species, bool Wish, bool Shiny)>();
        const int perTemplate = 4;
        int eggPass = 0, hatchPass = 0, eggCorrelationPass = 0, hatchCorrelationPass = 0, restoredEggFlags = 0;
        foreach (var template in templates)
        {
            bool wish = template.Moves.Contains((ushort)Move.Wish);
            bool shiny = template.Method == PIDType.BACD_TS;
            Assert.True(keys.Add((template.Species, wish, shiny)));
            int ordinal = Array.IndexOf(gifts, template);
            string templateId = $"{revision}:EncountersWC3.Encounter_WC3:{ordinal}";
            var eggBaseline = template.ConvertToPKM(eggTrainer);
            var hatchBaseline = template.ConvertToPKM(hatchTrainer);
            Assert.True(eggBaseline.IsEgg);
            Assert.False(hatchBaseline.IsEgg);
            int selected = 0, eggValid = 0, hatchValid = 0, eggCorrelated = 0, hatchCorrelated = 0;
            for (int i = 0; i <= ushort.MaxValue && selected < perTemplate; i++)
            {
                ushort tableSeed = (ushort)i;
                if (!PCJPFifthAnniversary.IsMatch(template.Species, shiny, wish, tableSeed))
                    continue;
                uint pidivSeed = LCRNG.Next2(tableSeed);
                var egg = (PK3)eggBaseline.Clone();
                var hatched = (PK3)hatchBaseline.Clone();
                Assert.True(template.GenerateSeed32(egg, pidivSeed));
                Assert.True(template.GenerateSeed32(hatched, pidivSeed));
                // GenerateSeed32 assigns all of IV32, including the PK3 egg bit (30).
                // Restore the actual baseline egg state before checking the specimen.
                bool eggFlagAfterRng = egg.IsEgg;
                if (!eggFlagAfterRng)
                    restoredEggFlags++;
                egg.IsEgg = true;
                Assert.True(egg.IsEgg && egg.FlagIsEgg);
                Assert.False(hatched.IsEgg || hatched.FlagIsEgg);
                if (egg.IsShiny != shiny || hatched.IsShiny != shiny)
                    continue;
                selected++;
                Audit(egg, "Unhatched", ref eggValid, ref eggCorrelated);
                Audit(hatched, "NativeHatchedProjection", ref hatchValid, ref hatchCorrelated);

                void Audit(PK3 pk, string stage, ref int valid, ref int correlated)
                {
                    pk.RefreshAbility((int)(pk.PID & 1));
                    Assert.Equal(stage == "Unhatched", pk.IsEgg);
                    Assert.Equal(pk.IsEgg, pk.FlagIsEgg);
                    pk.RefreshChecksum();
                    var observed = MethodFinder.Analyze(pk);
                    var originalObserved = observed;
                    var correlation = template.IsCompatibleReviseReset(ref observed, pk);
                    var analysis = new LegalityAnalysis(pk);
                    bool exact = analysis.EncounterOriginal is EncounterGift3 gift && gift == template;
                    bool accepted = analysis.Valid && exact && correlation == RandomCorrelationRating.Match;
                    if (accepted) valid++;
                    if (correlation == RandomCorrelationRating.Match) correlated++;
                    rows.Add(new { templateId, tableSeed, pidivSeed, stage, pk.Species, wish, shiny,
                        actualShiny = pk.IsShiny, pk.IsEgg, pk.FlagIsEgg,
                        eggFlagAfterRng = stage == "Unhatched" ? (bool?)eggFlagAfterRng : null,
                        pid = pk.PID, iv32 = pk.IV32, nature = (int)pk.Nature,
                        tid16 = pk.TID16, sid16 = pk.SID16, ot = pk.OriginalTrainerName,
                        otGender = pk.OriginalTrainerGender, pk.Language, pk.MetLocation, pk.MetLevel,
                        moves = new ushort[] { pk.Move1, pk.Move2, pk.Move3, pk.Move4 },
                        observedMethod = originalObserved.Type.ToString(), observedSeed = originalObserved.OriginSeed,
                        correlation = correlation.ToString(), valid = analysis.Valid, exactTemplate = exact,
                        accepted, actualEncounter = analysis.EncounterOriginal.GetType().Name,
                        actualTemplate = analysis.EncounterOriginal.ToString(), report = analysis.Report() });
                }
            }
            Assert.Equal(perTemplate, selected);
            eggPass += eggValid; hatchPass += hatchValid;
            eggCorrelationPass += eggCorrelated; hatchCorrelationPass += hatchCorrelated;
            summaries.Add(new { templateId, template.Species, wish, shiny, selected, eggValid, hatchValid, eggCorrelated, hatchCorrelated });
            output.WriteLine($"CT-038N11D PCJP5 species={template.Species} wish={wish} shiny={shiny} egg={eggValid}/{selected} hatch={hatchValid}/{selected} eggCorrelation={eggCorrelated}/{selected} hatchCorrelation={hatchCorrelated}/{selected}");
        }
        Assert.Equal(10, keys.Count);
        Assert.Equal(80, rows.Count);
        System.IO.Directory.CreateDirectory(directory);
        using (var stream = System.IO.File.Create(System.IO.Path.Combine(directory, "gen3-pcjp5-egg-witnesses.json")))
            System.Text.Json.JsonSerializer.Serialize(stream, new { schemaVersion = 1, coreRevision = revision,
                sourceCommit = Environment.GetEnvironmentVariable("GITHUB_SHA"),
                scope = "Four deterministic table seeds per template; unhatched PK3 and independent native hatched PK3 projections, not a recorded in-game hatch or transfer. Full legality disagreements are diagnostic, not silently accepted.",
                count = rows.Count, perTemplate, eggPass, hatchPass, eggCorrelationPass, hatchCorrelationPass, restoredEggFlags, summaries, rows }, BatchPresetCore.Options);
        output.WriteLine($"CT-038N11D PCJP5 rows={rows.Count} egg={eggPass}/40 hatch={hatchPass}/40 eggCorrelation={eggCorrelationPass}/40 hatchCorrelation={hatchCorrelationPass}/40");
        output.WriteLine($"CT-038N11D PCJP5 restoredEggFlags={restoredEggFlags}");
        Assert.Equal(40, eggCorrelationPass);
        Assert.Equal(40, hatchCorrelationPass);
        Assert.Equal(40, hatchPass);
        // Preserve diagnostic output if native full egg legality still disagrees.
        Assert.Equal(40, eggPass);
    }

    [Fact]
    public void ExportGen3TransferLegalityWitnesses()
    {
        string? directory = Environment.GetEnvironmentVariable("CHS_GEN3_TRANSFER_EXPORT");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        string revision = Environment.GetEnvironmentVariable("CHS_PINNED_CORE_SHA")
            ?? throw new InvalidOperationException("Missing pinned Core revision.");
        var owner = typeof(PKM).Assembly.GetType("PKHeX.Core.EncountersWC3", throwOnError: true)!;
        var gifts = Assert.IsAssignableFrom<EncounterGift3[]>(owner.GetField("Encounter_WC3",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Public)?.GetValue(null));
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var ruby = BlankSaveFile.Get(GameVersion.R, "ALM");
        var modern = BlankSaveFile.Get(GameVersion.US, "ALM");
        RecentTrainerCache.SetRecentTrainer(modern);
        var rows = new List<object>();
        var templates = new List<object>();
        var modernRows = new List<object>();
        var ribbonRows = new List<object>();
        var pcjpMoveRows = new List<object>();
        var memoryRows = new List<object>();
        var supplementalMemoryRows = new List<object>();
        var supplementalTargets = new HashSet<HomeGameDataFormat>();
        var ribbonFamilies = new HashSet<string>(StringComparer.Ordinal);
        var destinations = new[] { HomeGameDataFormat.PB7, HomeGameDataFormat.PK8, HomeGameDataFormat.PB8,
            HomeGameDataFormat.PA8, HomeGameDataFormat.PK9, HomeGameDataFormat.PA9 };
        int cases = 0, pass = 0, modernConverted = 0, modernValid = 0, modernIdentity = 0;
        var wishmkr = Assert.Single(gifts.Where(z => z.Species == 385 && z.OriginalTrainerName == "WISHMKR"));
        foreach (ushort seed in Wishmkr.All9)
        {
            var pk = wishmkr.ConvertToPKM(ruby);
            EncounterGift3.GenerateWishmkr(pk, seed);
            Audit(wishmkr, pk, seed, "WISHMKR");
        }
        var mystry = Assert.Single(gifts.Where(z => z.Species == 151 && z.OriginalTrainerName == "MYSTRY"));
        for (int i = 0; i < 86; i++)
        {
            uint root = MystryMew.GetSeed(i);
            uint seed = root;
            for (int sibling = 0; sibling < 5; sibling++)
            {
                if (MystryMew.IsValidSeed(root, sibling))
                {
                    var pk = (PK3)mystry.ConvertToPKM(ruby);
                    Assert.True(mystry.GenerateSeed32(pk, seed));
                    pk.OriginalTrainerGender = (byte)CommonEvent3.GetGenderBit0(LCRNG.Next5(seed) >> 16);
                    Audit(mystry, pk, seed, "MYSTRY");
                    break; // one released position per root
                }
                seed = LCRNG.Next5(seed);
            }
        }
        var pcjp = gifts.Where(z => z.IsEgg && z.Method is PIDType.BACD_TA or PIDType.BACD_TS).ToArray();
        Assert.Equal(10, pcjp.Length);
        foreach (var template in pcjp)
        {
            bool wish = template.Moves.Contains((ushort)Move.Wish);
            bool shiny = template.Method == PIDType.BACD_TS;
            var pk = (PK3)template.ConvertToPKM(BlankSaveFile.Get(GameVersion.Pt, "ALM", LanguageID.English));
            for (int i = 0; i <= ushort.MaxValue; i++)
            {
                if (!PCJPFifthAnniversary.IsMatch(template.Species, shiny, wish, (ushort)i))
                    continue;
                var seed = LCRNG.Next2((uint)i);
                Assert.True(template.GenerateSeed32(pk, seed));
                Audit(template, pk, seed, "PCJP5HatchedProjection");
                break;
            }
        }
        Assert.Equal(105, cases);
        Assert.Equal(525, rows.Count);
        Assert.Equal(76, memoryRows.Count);
        Assert.Equal(3, supplementalTargets.Count);
        Assert.Equal(228, supplementalMemoryRows.Count);
        System.IO.Directory.CreateDirectory(directory);
        using (var stream = System.IO.File.Create(System.IO.Path.Combine(directory, "gen3-transfer-witnesses.json")))
            System.Text.Json.JsonSerializer.Serialize(stream, new { schemaVersion = 1, coreRevision = revision,
                sourceCommit = Environment.GetEnvironmentVariable("GITHUB_SHA"),
                scope = "Offline native Core PK3->PK4->PK5->PK6->PK7 conversion, not real hardware, Bank or HOME transfer.",
                cases, count = rows.Count, pass, templates, rows }, BatchPresetCore.Options);
        output.WriteLine($"CT-038N11E cases={cases} states={rows.Count} accepted={pass}/{rows.Count}");
        Assert.Equal(cases * destinations.Length, modernRows.Count);
        using (var stream = System.IO.File.Create(System.IO.Path.Combine(directory, "gen3-modern-projection-audit.json")))
            System.Text.Json.JsonSerializer.Serialize(stream, new { schemaVersion = 1, coreRevision = revision,
                sourceCommit = Environment.GetEnvironmentVariable("GITHUB_SHA"),
                scope = "Offline PK7 -> PKH -> target projection diagnostics. Fresh local HOME objects; no server-issued tracker, no real HOME transfer; null and illegal results retained.",
                cases, attempted = modernRows.Count, converted = modernConverted,
                validAndExact = modernValid, identityPreserved = modernIdentity, rows = modernRows }, BatchPresetCore.Options);
        output.WriteLine($"CT-038N11E8 modern attempts={modernRows.Count} converted={modernConverted} validExact={modernValid} identity={modernIdentity}");
        using (var stream = System.IO.File.Create(System.IO.Path.Combine(directory, "gen3-ribbon-projection-audit.json")))
            System.Text.Json.JsonSerializer.Serialize(stream, new { schemaVersion = 1, coreRevision = revision,
                sourceCommit = Environment.GetEnvironmentVariable("GITHUB_SHA"),
                scope = "Synthetic earned-ribbon controls on cloned native gifts, checked by offline Core; not acquired retail specimens or HOME evidence.",
                families = ribbonFamilies.OrderBy(z => z).ToArray(), count = ribbonRows.Count, rows = ribbonRows }, BatchPresetCore.Options);
        using (var stream = System.IO.File.Create(System.IO.Path.Combine(directory, "gen3-pcjp-modern-move-diagnostic.json")))
            System.Text.Json.JsonSerializer.Serialize(stream, new { schemaVersion = 1, coreRevision = revision,
                sourceCommit = Environment.GetEnvironmentVariable("GITHUB_SHA"),
                scope = "Counterfactual original moves on disposable clones; not a repair, not exportable legality evidence.",
                count = pcjpMoveRows.Count, rows = pcjpMoveRows }, BatchPresetCore.Options);
        using (var stream = System.IO.File.Create(System.IO.Path.Combine(directory, "gen3-memory-ribbon-structural-audit.json")))
            System.Text.Json.JsonSerializer.Serialize(stream, new { schemaVersion = 1, coreRevision = revision,
                sourceCommit = Environment.GetEnvironmentVariable("GITHUB_SHA"),
                scope = "Synthetic field-level conversion controls; not gameplay-acquired ribbons, legality or HOME acceptance evidence.",
                count = memoryRows.Count, rows = memoryRows,
                supplementalCount = supplementalMemoryRows.Count, supplementalRows = supplementalMemoryRows }, BatchPresetCore.Options);
        output.WriteLine($"CT-038N11E12D/E memory ribbon structural cases={memoryRows.Count}");
        output.WriteLine($"CT-038N11E12J supplemental memory ribbon cases={supplementalMemoryRows.Count} targets={supplementalTargets.Count}");
        output.WriteLine($"CT-038N11E12 ribbon control families={ribbonFamilies.Count} observations={ribbonRows.Count}");
        output.WriteLine($"CT-038N11E14 PCJP counterfactual observations={pcjpMoveRows.Count}");

        void Audit(EncounterGift3 template, PK3 source, uint seed, string family)
        {
            source.RefreshAbility((int)(source.PID & 1));
            source.RefreshChecksum();
            Assert.False(source.IsEgg);
            string templateId = $"{revision}:EncountersWC3.Encounter_WC3:{Array.IndexOf(gifts, template)}";
            int caseId = cases++;
            var pk4 = source.ConvertToPK4();
            var pk5 = pk4.ConvertToPK5();
            var pk6 = pk5.ConvertToPK6();
            var pk7 = pk6.ConvertToPK7();
            foreach (PKM pk in new PKM[] { source, pk4, pk5, pk6, pk7 })
            {
                var analysis = new LegalityAnalysis(pk);
                bool exact = analysis.EncounterOriginal is EncounterGift3 gift && gift == template;
                uint expectedPid = pk.Format >= 6 ? PK5.GetTransferPID(source.PID, source.ID32, out _) : source.PID;
                Assert.Equal(expectedPid, pk.PID);
                Assert.Equal(source.ID32, pk.ID32);
                Assert.Equal(source.Species, pk.Species);
                Assert.Equal(source.IsShiny, pk.IsShiny);
                Assert.Equal(source.Nature, pk.Nature);
                Assert.Equal(source.IV_HP, pk.IV_HP);
                Assert.Equal(source.IV_ATK, pk.IV_ATK);
                Assert.Equal(source.IV_DEF, pk.IV_DEF);
                Assert.Equal(source.IV_SPE, pk.IV_SPE);
                Assert.Equal(source.IV_SPA, pk.IV_SPA);
                Assert.Equal(source.IV_SPD, pk.IV_SPD);
                if (pk.Format >= 6)
                    Assert.Equal(source.PID, pk.EncryptionConstant);
                bool accepted = analysis.Valid && exact;
                if (accepted) pass++;
                rows.Add(new { caseId, family, templateId, seed, format = pk.Format, pk.Species,
                    pid = pk.PID, ec = pk.EncryptionConstant, tid16 = pk.TID16, sid16 = pk.SID16,
                    ot = pk.OriginalTrainerName, otGender = pk.OriginalTrainerGender, pk.Language,
                    shiny = pk.IsShiny, nature = (int)pk.Nature, pk.MetLocation, pk.MetLevel, pk.HeldItem,
                    ivs = new int[] { pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPE, pk.IV_SPA, pk.IV_SPD },
                    moves = new ushort[] { pk.Move1, pk.Move2, pk.Move3, pk.Move4 },
                    valid = analysis.Valid, exactTemplate = exact, accepted, report = analysis.Report() });
                if (!accepted)
                    output.WriteLine($"CT-038N11E mismatch family={family} seed={seed:X8} format={pk.Format} valid={analysis.Valid} exact={exact}: {analysis.Report()}");
            }

            if (caseId == 0)
                AuditMemoryRibbonStructure(source, pk5, caseId);
            AuditRibbonControl(source, template, family, caseId, templateId);
            foreach (var target in destinations)
            {
                // Each route starts from the same PK7 without reusing mutable side data.
                var home = PKH.ConvertFromPKM((PK7)pk7.Clone());
                Assert.Equal(0UL, home.Tracker);
                var projected = home.ConvertToPKM(target);
                if (projected is null)
                {
                    modernRows.Add(new { caseId, family, templateId, seed, destination = target.ToString(),
                        species = pk7.Species, converted = false, status = "NoNativeProjection" });
                    continue;
                }

                if (target is HomeGameDataFormat.PB7 or HomeGameDataFormat.PA8 or HomeGameDataFormat.PA9 &&
                    projected is IRibbonSetMemory6 && supplementalTargets.Add(target))
                    AuditMemoryRibbonStructure(source, pk5, caseId, target);
                modernConverted++;
                var analysis = new LegalityAnalysis(projected);
                bool exact = analysis.EncounterOriginal is EncounterGift3 gift && gift == template;
                bool identity = projected.Species == pk7.Species && projected.Form == pk7.Form &&
                    projected.ID32 == pk7.ID32 && projected.PID == pk7.PID &&
                    projected.EncryptionConstant == pk7.EncryptionConstant && projected.IsShiny == pk7.IsShiny &&
                    projected.Nature == pk7.Nature && projected.IV_HP == pk7.IV_HP &&
                    projected.IV_ATK == pk7.IV_ATK && projected.IV_DEF == pk7.IV_DEF &&
                    projected.IV_SPE == pk7.IV_SPE && projected.IV_SPA == pk7.IV_SPA &&
                    projected.IV_SPD == pk7.IV_SPD;
                if (identity) modernIdentity++;
                if (analysis.Valid && exact) modernValid++;
                if (family == "PCJP5HatchedProjection" && !exact)
                {
                    var probe = projected.Clone();
                    probe.Move1 = pk7.Move1;
                    probe.Move2 = pk7.Move2;
                    probe.Move3 = pk7.Move3;
                    probe.Move4 = pk7.Move4;
                    probe.RefreshChecksum();
                    var counterfactual = new LegalityAnalysis(probe);
                    bool probeExact = counterfactual.EncounterOriginal is EncounterGift3 candidate && candidate == template;
                    pcjpMoveRows.Add(new { caseId, templateId, seed, destination = target.ToString(),
                        originalMoves = new ushort[] { pk7.Move1, pk7.Move2, pk7.Move3, pk7.Move4 },
                        projectedMoves = new ushort[] { projected.Move1, projected.Move2, projected.Move3, projected.Move4 },
                        originalValid = analysis.Valid, originalExact = exact,
                        originalMatch = analysis.EncounterOriginal.ToString(),
                        probeValid = counterfactual.Valid, probeExact,
                        probeMatch = counterfactual.EncounterOriginal.ToString(),
                        probeReport = counterfactual.Report(),
                        sourceMetadata = CaptureTransferMetadata(pk7),
                        targetMetadata = CaptureTransferMetadata(projected),
                        sourceSelection = CaptureSelection(pk7, template),
                        targetSelection = CaptureSelection(projected, template) });
                }
                var tracker = projected is IHomeTrack tracked ? tracked.Tracker : (ulong?)null;
                modernRows.Add(new { caseId, family, templateId, seed, destination = target.ToString(),
                    species = pk7.Species, converted = true, status = "OfflineProjection",
                    actualType = projected.GetType().Name, identity,
                    valid = analysis.Valid, exactTemplate = exact,
                    tracker, pid = projected.PID, ec = projected.EncryptionConstant,
                    tid16 = projected.TID16, sid16 = projected.SID16,
                    shiny = projected.IsShiny, nature = (int)projected.Nature,
                    movesBefore = new ushort[] { pk7.Move1, pk7.Move2, pk7.Move3, pk7.Move4 },
                    movesAfter = new ushort[] { projected.Move1, projected.Move2, projected.Move3, projected.Move4 },
                    heldItemBefore = pk7.HeldItem, heldItemAfter = projected.HeldItem,
                    metBefore = pk7.MetLocation, metAfter = projected.MetLocation,
                    ribbonsBefore = GetRibbonSnapshot(pk7), ribbonsAfter = GetRibbonSnapshot(projected),
                    report = analysis.Report() });
            }
        }

        object CaptureSelection(PKM entity, EncounterGift3 expected)
        {
            // Analyze an independent clone; candidate enumeration changes LegalInfo,
            // so never reuse it for the baseline legality outcome.
            var clone = entity.Clone();
            var selected = new LegalityAnalysis(clone);
            var pidiv = selected.Info.PIDIV;
            var match = DescribeEncounterTuple(selected.EncounterOriginal, expected);
            var selectedSummary = new { match.type, match.giftOrdinal, match.exact, match.method, match.description };
            string manualFlag = selected.Info.ManualFlag.ToString();
            // Independent template correlation checks start from a fresh MethodFinder result.
            // The revised PIDIV is analysis state, never a write to the specimen.
            var raw = MethodFinder.Analyze(clone);
            var revised = raw;
            var rating = expected.IsCompatibleReviseReset(ref revised, clone);
            var expectedCorrelation = new { rawType = raw.Type.ToString(), rawOriginSeed = raw.OriginSeed,
                rating = rating.ToString(), derivedType = revised.GetDerivedType().ToString(),
                revisedOriginSeed = revised.OriginSeed, revisedEncounterSeed = revised.EncounterSeed };
            var enumeration = new LegalityAnalysis(clone);
            var candidates = EncounterGenerator3.Instance.GetEncounters(clone, enumeration.Info)
                .Select(enc => {
                    var z = DescribeEncounterTuple(enc, expected);
                    var atYield = enumeration.Info.PIDIV;
                    var independent = MethodFinder.Analyze(clone);
                    string independentRating = enc is IRandomCorrelationEvent3 event3
                        ? event3.IsCompatibleReviseReset(ref independent, clone).ToString() : "NotEvent3";
                    return new { z.type, z.giftOrdinal, z.exact, z.method, z.description,
                        yieldPidType = atYield.Type.ToString(), yieldDerivedType = atYield.GetDerivedType().ToString(),
                        yieldFlag = enumeration.Info.ManualFlag.ToString(),
                        independentRating, independentDerivedType = independent.GetDerivedType().ToString() };
                }).ToArray();
            // Use the same dispatcher as EncounterFinder, with a fresh LegalInfo.
            // Per-candidate results are independent observations, not a replay of
            // lazy iterator rejection or a substitute for full legality.
            var dispatchInfo = new LegalInfo(clone, new List<CheckResult>());
            var secondary = EncounterGenerator.GetEncounters(clone, dispatchInfo)
                .Select((enc, ordinal) => CaptureCandidateChecks(clone, enc, expected, ordinal,
                    Equals(enc, selected.EncounterOriginal))).ToArray();
            return new { selected.Valid, selected = selectedSummary, pidType = pidiv.Type.ToString(),
                derivedPidType = pidiv.GetDerivedType().ToString(), manualFlag,
                expectedCorrelation, expectedOrdinal = Array.FindIndex(candidates, z => z.exact),
                candidateCount = candidates.Length, expectedCandidatePresent = candidates.Any(z => z.exact),
                candidates, secondary };
        }

        object CaptureCandidateChecks(PKM entity, IEncounterable enc, EncounterGift3 expected, int ordinal, bool selected)
        {
            var clone = entity.Clone();
            var info = new LegalInfo(clone, new List<CheckResult>()) { EncounterMatch = enc };
            var basic = EncounterVerifier.GetEncounterVerifierMethod(enc.Generation)(clone, enc);
            LearnVerifierRelearn.Verify(info.Relearn, enc, clone);
            // LearnVerifier is internal in the pinned Core. Bind its existing
            // Span-based public method on that type, without altering Core code.
            var method = typeof(PKM).Assembly.GetType("PKHeX.Core.LearnVerifier", throwOnError: true)!
                .GetMethod("Verify", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                ?? throw new InvalidOperationException("Missing pinned LearnVerifier.Verify");
            var verifyMoves = (CandidateMoveVerifier)method.CreateDelegate(typeof(CandidateMoveVerifier));
            verifyMoves(info.Moves, clone, enc, info.EvoChainsAllGens);
            var evolution = EvolutionVerifier.VerifyEvolution(clone, info);
            bool? otMemoryValid = null, htMemoryValid = null;
            if (clone is ITrainerMemories memories)
            {
                if (clone is IMemoryOT ot && MemoryPermissions.IsMemoryOfKnownMove(ot.OriginalTrainerMemory))
                    otMemoryValid = MemoryPermissions.CanKnowMove(clone, MemoryVariableSet.Read(memories, 0), enc.Context, info);
                if (clone is IMemoryHT ht && MemoryPermissions.IsMemoryOfKnownMove(ht.HandlingTrainerMemory) &&
                    !clone.HasMove(ht.HandlingTrainerMemoryVariable))
                {
                    var sources = MemoryRules.ReviseSourcesHandler(clone, MemoryRules.GetPossibleSources(info.EvoChainsAllGens), enc);
                    var mem = MemoryVariableSet.Read(memories, 1);
                    htMemoryValid = (sources.HasFlag(MemorySource.Gen6) && MemoryPermissions.CanKnowMove(clone, mem, EntityContext.Gen6, info)) ||
                        (sources.HasFlag(MemorySource.Gen8) && MemoryPermissions.CanKnowMove(clone, mem, EntityContext.Gen8, info));
                }
            }
            var match = DescribeEncounterTuple(enc, expected);
            return new { ordinal, selected, match.type, match.giftOrdinal, match.exact, match.description,
                basicValid = basic.Valid, basicCode = basic.Result.ToString(),
                relearnValid = MoveResult.AllValid(info.Relearn),
                relearnSlots = info.Relearn.Select(r => r.Valid).ToArray(),
                movesValid = MoveResult.AllValid(info.Moves),
                moveSlots = info.Moves.Select(r => r.Valid).ToArray(),
                evolutionValid = evolution.Valid, evolutionCode = evolution.Result.ToString(),
                otMemoryValid, htMemoryValid,
                matchRating = enc is IEncounterMatch mx ? mx.GetMatchRating(clone).ToString() : "NotApplicable" };
        }

        (string type, int? giftOrdinal, bool exact, string method, string description) DescribeEncounterTuple(IEncounterable enc, EncounterGift3 expected)
        {
            bool exact = enc is EncounterGift3 matched && matched == expected;
            int ordinal = enc is EncounterGift3 gift ? Array.IndexOf(gifts, gift) : -1;
            return (enc.GetType().Name, ordinal < 0 ? (int?)null : ordinal, exact,
                enc is IRandomCorrelation correlation ? correlation.GetSuggestedCorrelation().ToString() : "", enc.ToString() ?? "");
        }

        // Anonymous objects serialize named properties, unlike ValueTuple fields.
        object CaptureTransferMetadata(PKM pk)
        {
            var fields = new[] { "Version", "MetLocation", "EggLocation", "MetLevel", "CurrentLevel",
                "Ball", "FatefulEncounter", "IsEgg", "Language", "OriginalTrainerGender",
                "OriginalTrainerName", "HandlingTrainerName", "CurrentHandler", "Ability", "AbilityNumber",
                "Move1", "Move2", "Move3", "Move4", "RelearnMove1", "RelearnMove2", "RelearnMove3", "RelearnMove4",
                "OriginalTrainerFriendship", "HandlingTrainerFriendship", "BattleVersion" };
            var snapshot = new Dictionary<string, object>();
            foreach (var name in fields)
            {
                var property = pk.GetType().GetProperty(name);
                if (property?.GetValue(pk) is { } value)
                    snapshot[name] = value.GetType().IsEnum ? value.ToString()! : value;
            }
            return snapshot;
        }

        void AuditMemoryRibbonStructure(PK3 source, PK5 baseline, int sourceCaseId, HomeGameDataFormat? onlyTarget = null)
        {
            var categories = new[] { "Cool", "Beauty", "Cute", "Smart", "Tough" };
            var g3 = categories.SelectMany(c => new[] { "", "Super", "Hyper", "Master" }
                .Select(rank => "RibbonG3" + c + rank)).ToArray();
            var g4 = categories.SelectMany(c => new[] { "", "Great", "Ultra", "Master" }
                .Select(rank => "RibbonG4" + c + rank)).ToArray();
            var contest = g3.Concat(g4).ToArray();
            var battle = new[] { "RibbonWinning", "RibbonVictory", "RibbonAbility", "RibbonAbilityGreat",
                "RibbonAbilityDouble", "RibbonAbilityMulti", "RibbonAbilityPair", "RibbonAbilityWorld" };
            var fields = contest.Concat(battle).ToArray();
            static void SetBit(PKM pk, string name, bool value)
            {
                var p = pk.GetType().GetProperty(name);
                Assert.NotNull(p);
                Assert.Equal(typeof(bool), p!.PropertyType);
                Assert.True(p.CanWrite);
                p.SetValue(pk, value);
            }
            static int CountBits(PKM pk, string[] names) => names.Count(name =>
                (bool)(pk.GetType().GetProperty(name)?.GetValue(pk)
                    ?? throw new InvalidOperationException("Missing ribbon field " + name)));
            void Check(PK5 state, string scenario, string field, int expectedContest, int expectedBattle)
            {
                Assert.Equal(expectedContest, CountBits(state, contest));
                Assert.Equal(expectedBattle, CountBits(state, battle));
                state.RefreshChecksum();
                var p6 = state.ConvertToPK6();
                var p7 = p6.ConvertToPK7();
                Assert.Equal(expectedContest, (int)p6.RibbonCountMemoryContest);
                Assert.Equal(expectedBattle, (int)p6.RibbonCountMemoryBattle);
                Assert.Equal(expectedContest, (int)p7.RibbonCountMemoryContest);
                Assert.Equal(expectedBattle, (int)p7.RibbonCountMemoryBattle);
                var projections = new List<object>();
                foreach (var target in onlyTarget.HasValue ? new[] { onlyTarget.Value } : destinations)
                {
                    var home = PKH.ConvertFromPKM((PK7)p7.Clone());
                    Assert.Equal(0UL, home.Tracker);
                    Assert.Equal(expectedContest, (int)home.Core.RibbonCountMemoryContest);
                    Assert.Equal(expectedBattle, (int)home.Core.RibbonCountMemoryBattle);
                    var projected = home.ConvertToPKM(target);
                    if (projected is null)
                    {
                        projections.Add(new { destination = target.ToString(), converted = false, status = "NoNativeProjection" });
                        continue;
                    }
                    if (projected is not IRibbonSetMemory6 memory)
                    {
                        projections.Add(new { destination = target.ToString(), converted = true, status = "Unmapped" });
                        continue;
                    }
                    bool countsPreserved = memory.RibbonCountMemoryContest == expectedContest &&
                        memory.RibbonCountMemoryBattle == expectedBattle;
                    bool flagsConsistent = memory.HasContestMemoryRibbon == (expectedContest != 0) &&
                        memory.HasBattleMemoryRibbon == (expectedBattle != 0);
                    projections.Add(new { destination = target.ToString(), converted = true,
                        status = countsPreserved ? "CountsPreserved" : "CountsChanged",
                        contest = memory.RibbonCountMemoryContest, battle = memory.RibbonCountMemoryBattle,
                        contestFlag = memory.HasContestMemoryRibbon, battleFlag = memory.HasBattleMemoryRibbon,
                        flagsConsistent, countsPreserved });
                }
                var outputRows = onlyTarget.HasValue ? supplementalMemoryRows : memoryRows;
                outputRows.Add(new { sourceCaseId, sourceSpecies = source.Species, scenario, field, expectedContest, expectedBattle,
                    pk5ContestFields = contest.Where(name => CountBits(state, new[] { name }) == 1).ToArray(),
                    pk5BattleFields = battle.Where(name => CountBits(state, new[] { name }) == 1).ToArray(),
                    pk6Contest = p6.RibbonCountMemoryContest, pk6Battle = p6.RibbonCountMemoryBattle,
                    pk7Contest = p7.RibbonCountMemoryContest, pk7Battle = p7.RibbonCountMemoryBattle,
                    projections });
            }
            PK5 Fresh()
            {
                var p = (PK5)baseline.Clone();
                foreach (var field in fields)
                    SetBit(p, field, false);
                return p;
            }
            foreach (var category in categories)
            {
                for (byte count = 0; count <= 4; count++)
                {
                    var p3 = (PK3)source.Clone();
                    foreach (var c in categories)
                    {
                        var property = p3.GetType().GetProperty("RibbonCountG3" + c)!;
                        property.SetValue(p3, c == category ? count : (byte)0);
                    }
                    p3.RibbonWinning = false;
                    p3.RibbonVictory = false;
                    p3.RefreshChecksum();
                    var p4 = p3.ConvertToPK4();
                    Assert.Equal((int)count, CountBits(p4, g3));
                    Check(p4.ConvertToPK5(), "Gen3CountExpansion", category + ":" + count, count, 0);
                }
            }
            foreach (var field in fields)
            {
                var p = Fresh();
                SetBit(p, field, true);
                Check(p, "SingleBit", field, contest.Contains(field) ? 1 : 0, battle.Contains(field) ? 1 : 0);
            }
            Check(Fresh(), "Boundary", "Empty", 0, 0);
            var all = Fresh();
            foreach (var field in fields) SetBit(all, field, true);
            Check(all, "Boundary", "All", 40, 8);
            var mixed = Fresh();
            foreach (var field in g3.Concat(g4.Take(7)).Concat(battle.Take(3))) SetBit(mixed, field, true);
            Check(mixed, "Mixed", "Gen3+Gen4", 27, 3);
        }

        void AuditRibbonControl(PK3 source, EncounterGift3 template, string family, int caseId, string templateId)
        {
            if (ribbonFamilies.Contains(family))
                return;
            var control = (PK3)source.Clone();
            // The Gen3 champion ribbon is earned in normal gameplay. Discover the
            // native field by name, never set a distribution-exclusive ribbon.
            var property = new[] { "RibbonChampionG3", "RibbonChampion" }
                .Select(name => control.GetType().GetProperty(name))
                .FirstOrDefault(p => p is { CanWrite: true } && p.PropertyType == typeof(bool));
            if (property is null)
                return;
            property.SetValue(control, true);
            control.RefreshChecksum();
            var native = new LegalityAnalysis(control);
            bool nativeExact = native.EncounterOriginal is EncounterGift3 gift && gift == template;
            if (!native.Valid || !nativeExact)
                return;
            ribbonFamilies.Add(family);
            var p4 = control.ConvertToPK4();
            var p5 = p4.ConvertToPK5();
            var p6 = p5.ConvertToPK6();
            var p7 = p6.ConvertToPK7();
            foreach (PKM state in new PKM[] { control, p4, p5, p6, p7 })
            {
                var legality = new LegalityAnalysis(state);
                ribbonRows.Add(new { caseId, family, templateId, sourceField = property.Name,
                    destination = state.GetType().Name, converted = true,
                    valid = legality.Valid, exactTemplate = legality.EncounterOriginal is EncounterGift3 matched && matched == template,
                    ribbons = GetRibbonSnapshot(state), report = legality.Report() });
            }
            foreach (var target in destinations)
            {
                var home = PKH.ConvertFromPKM((PK7)p7.Clone());
                Assert.Equal(0UL, home.Tracker);
                var state = home.ConvertToPKM(target);
                if (state is null)
                {
                    ribbonRows.Add(new { caseId, family, templateId, destination = target.ToString(), converted = false });
                    continue;
                }
                var legality = new LegalityAnalysis(state);
                ribbonRows.Add(new { caseId, family, templateId, destination = target.ToString(), converted = true,
                    valid = legality.Valid, exactTemplate = legality.EncounterOriginal is EncounterGift3 matched && matched == template,
                    ribbons = GetRibbonSnapshot(state), report = legality.Report() });
            }
        }

        static Dictionary<string, object> GetRibbonSnapshot(PKM pk)
        {
            var result = new Dictionary<string, object>();
            foreach (var p in pk.GetType().GetProperties())
            {
                if (!p.Name.StartsWith("Ribbon", StringComparison.Ordinal) || p.GetIndexParameters().Length != 0)
                    continue;
                if (p.PropertyType == typeof(bool) || p.PropertyType == typeof(byte) || p.PropertyType == typeof(int))
                    if (p.GetValue(pk) is { } value)
                        result[p.Name] = value;
            }
            return result;
        }
    }

    [Fact]
    public void ExportGen3HistoricalGiftCatalog()
    {
        string? directory = Environment.GetEnvironmentVariable("CHS_GEN3_GIFT_EXPORT");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        string revision = Environment.GetEnvironmentVariable("CHS_PINNED_CORE_SHA")
            ?? throw new InvalidOperationException("Missing pinned Core revision.");
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static |
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        var rows = new List<object>();
        var groups = new List<object>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (ownerName, member) in new[] {
            ("Encounters3RSE", "ColoGiftsR"), ("Encounters3RSE", "ColoGiftsS"),
            ("EncountersWC3", "Encounter_WC3"), ("EncountersWC3", "PCNY"),
            ("EncountersWC3", "PCJP"),
        })
        {
            var owner = typeof(PKM).Assembly.GetType("PKHeX.Core." + ownerName, throwOnError: true)!;
            var source = Assert.IsAssignableFrom<Array>(owner.GetField(member, flags)?.GetValue(null));
            Assert.NotEmpty(source);
            string sourceName = ownerName + "." + member;
            for (int i = 0; i < source.Length; i++)
            {
                var enc = Assert.IsAssignableFrom<IEncounterable>(source.GetValue(i));
                Assert.Equal((byte)3, enc.Generation);
                string id = $"{revision}:{sourceName}:{i}";
                Assert.True(ids.Add(id));
                Assert.InRange(enc.Species, (ushort)1, (ushort)386);
                object identity = enc switch
                {
                    EncounterGift3 e => new { kind = "ExplicitGift", ot = e.OriginalTrainerName,
                        tid16 = e.TID16 == ushort.MaxValue ? (ushort?)null : e.TID16,
                        sid16 = e.SID16 == ushort.MaxValue ? (ushort?)null : e.SID16,
                        rawTid16 = e.TID16, rawSid16 = e.SID16,
                        otGenderRule = e.OriginalTrainerGender.ToString(), languageCode = e.Language,
                        fatefulEncounter = e.FatefulEncounter, ribbonNational = e.RibbonNational,
                        metLevel = e.MetLevel, hatchedIdentityMayDiffer = e.IsEgg },
                    EncounterGift3NY e => new { kind = "PCNYDistribution", distribution = e.Distribution.ToString(),
                        distributionCode = Convert.ToInt32(e.Distribution), sid16 = 0,
                        generationLanguage = (int)LanguageID.English, otGenderRule = "Recipient" },
                    EncounterGift3JPN e => new { kind = "PCJPDistribution", distribution = e.Distribution.ToString(),
                        distributionCode = Convert.ToInt32(e.Distribution), sid16 = 0,
                        generationLanguage = (int)LanguageID.Japanese, otGenderRule = "Algorithm" },
                    EncounterGift3Colo e => new { kind = "ColosseumGift", tid16 = e.TID16, sid16 = 0,
                        otGender = e.OriginalTrainerGender, japaneseBonusDisk = e.IsJapaneseBonusDisk,
                        trainerNames = ((ReadOnlyMemory<string>)(typeof(EncounterGift3Colo)
                            .GetField("TrainerNames", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                            ?.GetValue(e) ?? throw new InvalidOperationException("Missing TrainerNames"))).ToArray() },
                    _ => throw new InvalidOperationException("Unexpected Gen3 gift type: " + enc.GetType().Name),
                };
                var method = enc is IRandomCorrelation correlation ? correlation.GetSuggestedCorrelation().ToString() : null;
                Assert.NotNull(method);
                rows.Add(new { id, source = sourceName, ordinal = i, encounterType = enc.GetType().Name,
                    enc.Species, enc.Form, enc.Version, enc.LevelMin, enc.LevelMax, enc.Location, enc.EggLocation,
                    enc.IsEgg, shinyPolicy = enc.Shiny, enc.FixedBall, method, identity,
                    moves = enc is IMoveset m ? new ushort[] { m.Moves.Move1, m.Moves.Move2, m.Moves.Move3, m.Moves.Move4 } : null });
            }
            groups.Add(new { source = sourceName, count = source.Length });
            output.WriteLine($"CT-038N10 {sourceName} count={source.Length}");
        }
        Assert.Equal(5, groups.Count);
        Assert.Equal(rows.Count, ids.Count);
        var distributionRules = new List<object>();
        var nyNames = new[] { "PCNYa", "PCNYb", "PCNYc", "PCNYd" };
        foreach (var dist in Enum.GetValues<Distribution3NY>())
        {
            // Exhaustively verify the complete 16-bit TID domain using native validation.
            var validIds = Enumerable.Range(0, 65536).Where(i => dist.IsValidTrainerID((ushort)i)).ToArray();
            Assert.Equal(Enumerable.Range(1, 2999).ToArray(), validIds);
            var accepted = nyNames.Where(n => dist.IsValidTrainerName(n.AsSpan())).ToArray();
            var generated = new[] { dist.GetTrainerName(false), dist.GetTrainerName(true) }.Distinct().OrderBy(n => n, StringComparer.Ordinal).ToArray();
            Assert.NotEmpty(accepted);
            Assert.DoesNotContain("PCNYa", accepted);
            Assert.All(generated, n => Assert.Contains(n, accepted));
            distributionRules.Add(new { kind = "PCNYDistribution", code = (int)dist, name = dist.ToString(),
                tidMin = validIds[0], tidMax = validIds[^1], sid16 = 0, acceptedNames = accepted,
                generatedNames = generated, tidRule = "InclusiveRange" });
            output.WriteLine($"CT-038N10D NY {dist} accepted={accepted.Length} generated={generated.Length} tids={validIds.Length}");
        }
        var jpNames = new[] { "トウキョー", "ヨコハマ", "ナゴヤ", "オーサカ", "フクオカ", "サッポロ" };
        foreach (var dist in Enum.GetValues<Distribution3JPN>())
        {
            var accepted = jpNames.Where(n => dist.IsTrainerNameValid(n.AsSpan())).ToArray();
            var generated = Enumerable.Range(0, 65536).Select(i => dist.GetTrainerName((ushort)i))
                .Distinct().OrderBy(n => n, StringComparer.Ordinal).ToArray();
            Assert.Equal(dist == Distribution3JPN.Sixth ? 5 : 6, accepted.Length);
            Assert.Equal(accepted.OrderBy(n => n, StringComparer.Ordinal).ToArray(), generated);
            var tid = dist.GetTrainerID();
            distributionRules.Add(new { kind = "PCJPDistribution", code = (int)dist, name = dist.ToString(),
                tidMin = (int)tid, tidMax = (int)tid, sid16 = 0, acceptedNames = accepted,
                generatedNames = generated, tidRule = "Fixed" });
            output.WriteLine($"CT-038N10D JP {dist} tid={tid} accepted={accepted.Length} generated={generated.Length}");
        }
        Assert.Equal(18, distributionRules.Count);
        var specialRng = new List<object>();

        // The complete 16-bit WISHMKR domain, using the pinned Core generator.
        var wishmkrShiny = new List<object>();
        var shinySeeds = new List<ushort>();
        int natureLookupMismatches = 0;
        var pk = new PK3 { Species = 385, TID16 = Wishmkr.TrainerID, SID16 = 0 };
        for (int i = 0; i <= ushort.MaxValue; i++)
        {
            var seed = (ushort)i;
            EncounterGift3.GenerateWishmkr(pk, seed);
            if (!pk.IsShiny)
                continue;
            Assert.True(Wishmkr.TryGetSeed(pk.Nature, out var expectedSeed));
            bool lookupMatches = seed == expectedSeed;
            if (!lookupMatches)
            {
                Assert.True((seed == 0x3D60 && expectedSeed == 0x7360 && (int)pk.Nature == 10) ||
                    (seed == 0x7360 && expectedSeed == 0x3D60 && (int)pk.Nature == 12),
                    $"Unexpected WISHMKR lookup discrepancy {seed:X4}/{expectedSeed:X4} nature={pk.Nature}");
                natureLookupMismatches++;
                output.WriteLine($"CT-038N10L WISHMKR lookupMismatch seed={seed:X4} nature={pk.Nature} lookup={expectedSeed:X4}");
            }
            Assert.Equal((ushort)Wishmkr.GetHeldItemFromSeed(seed), pk.HeldItem);
            shinySeeds.Add(seed);
            wishmkrShiny.Add(new { seed, pid = pk.PID, iv32 = pk.IV32,
                nature = (int)pk.Nature, heldItem = pk.HeldItem, nativeLookupSeed = expectedSeed, lookupMatches });
        }
        Assert.Equal(Wishmkr.All9.ToArray().OrderBy(z => z).ToArray(), shinySeeds.ToArray());
        Assert.Equal(9, shinySeeds.Count);
        Assert.Equal(2, natureLookupMismatches);
        specialRng.Add(new { name = "WISHMKR", scope = "Full 16-bit seed domain; actual PID nature and native lookup recorded separately",
            checkedSeeds = 65536, shinySeeds = wishmkrShiny, natureLookupMismatches });
        output.WriteLine($"CT-038N10L WISHMKR checked=65536 shiny={shinySeeds.Count}");

        // Read roots through the native reverse index and preserve all five positions,
        // including positions explicitly excluded by the release rule.
        var mystry = new List<object>();
        int roots = 0, acceptedMystry = 0;
        for (int i = 0; i <= ushort.MaxValue; i++)
        {
            var root = (uint)i;
            var rootInfo = MystryMew.GetSeedIndexes(root);
            if (rootInfo.Index < 0)
                continue;
            Assert.Equal(0, rootInfo.SubIndex);
            Assert.Equal(root, MystryMew.GetSeed(rootInfo.Index));
            roots++;
            uint seed = root;
            for (int sibling = 0; sibling < 5; sibling++)
            {
                var info = MystryMew.GetSeedIndexes(seed);
                bool released = !MystryMew.IsUnreleased(root, sibling);
                bool reverseMatches = info.Index == rootInfo.Index && info.SubIndex == sibling;
                bool accepted = reverseMatches && MystryMew.IsValidSeed(root, sibling);
                if (accepted)
                    acceptedMystry++;
                mystry.Add(new { root, rootIndex = rootInfo.Index, sibling, seed, released,
                    reverseMatches, accepted });
                seed = LCRNG.Next5(seed);
            }
        }
        Assert.Equal(86, roots);
        Assert.Equal(roots * 5, mystry.Count);
        specialRng.Add(new { name = "MYSTRY", scope = "Full 16-bit root domain and five positions per known root",
            checkedRoots = 65536, roots, positions = mystry, accepted = acceptedMystry });
        output.WriteLine($"CT-038N10L MYSTRY roots={roots} positions={mystry.Count} accepted={acceptedMystry}");

        // Recover the complete finite PCJP fifth-anniversary weighted-table domain.
        var speciesByIndex = new ushort[] { 172, 371, 359, 280 };
        var buckets = new Dictionary<(uint Index, bool Wish, bool Shiny), int>();
        for (int i = 0; i <= ushort.MaxValue; i++)
        {
            var seed = (ushort)i;
            var result = PCJPFifthAnniversary.GetResult(seed);
            Assert.InRange(result.Index, 0u, 3u);
            var species = speciesByIndex[(int)result.Index];
            Assert.True(PCJPFifthAnniversary.IsMatch(species, result.Shiny, result.Wish, seed));
            Assert.True(!result.Shiny || result.Index == 0);
            buckets[result] = buckets.GetValueOrDefault(result) + 1;
        }
        Assert.Equal(10, buckets.Count);
        Assert.Equal(65536, buckets.Values.Sum());
        specialRng.Add(new { name = "PCJP5", scope = "Full 16-bit table seed domain", checkedSeeds = 65536,
            buckets = buckets.OrderBy(z => z.Key.Index).ThenBy(z => z.Key.Wish).ThenBy(z => z.Key.Shiny)
                .Select(z => new { species = speciesByIndex[(int)z.Key.Index], z.Key.Wish,
                    z.Key.Shiny, count = z.Value }).ToArray() });
        output.WriteLine($"CT-038N10L PCJP5 checked=65536 buckets={buckets.Count}");

        // Channel has a 32-bit domain: explicitly bounded deterministic sample, not exhaustive.
        var channelPatterns = new Dictionary<string, int>(StringComparer.Ordinal);
        for (uint origin = 0; origin < 65536; origin++)
        {
            var seed = ChannelJirachi.SkipToPIDIV(origin);
            var reverse = ChannelJirachi.GetPossible(seed);
            Assert.NotEqual(ChannelJirachiRandomResult.None, reverse.Pattern);
            Assert.Equal(seed, ChannelJirachi.SkipToPIDIV(reverse.Seed));
            string pattern = reverse.Pattern.ToString();
            channelPatterns[pattern] = channelPatterns.GetValueOrDefault(pattern) + 1;
        }
        Assert.Equal(65536, channelPatterns.Values.Sum());
        specialRng.Add(new { name = "CHANNEL", scope = "Deterministic sample of origins 0..65535; not full 32-bit domain",
            checkedOrigins = 65536, patterns = channelPatterns });
        output.WriteLine($"CT-038N10L CHANNEL checked=65536 patterns={channelPatterns.Count}");
        System.IO.Directory.CreateDirectory(directory);
        using var stream = System.IO.File.Create(System.IO.Path.Combine(directory, "gen3-historical-gifts.json"));
        System.Text.Json.JsonSerializer.Serialize(stream, new { schemaVersion = 1, coreRevision = revision,
            coreAssembly = typeof(PKM).Assembly.FullName, sourceCommit = Environment.GetEnvironmentVariable("GITHUB_SHA"),
            scope = "Pinned Core historical gift templates; distribution rules are not single fixed trainer identities; no raw wonder card, dates or verified specimen guarantee.",
            count = rows.Count, groups, rows, distributionRules, specialRng }, BatchPresetCore.Options);
    }

    [Fact]
    public void ExportCollectionDatabaseArtifacts()
    {
        string? directory = Environment.GetEnvironmentVariable("CHS_COLLECTION_CATALOG_EXPORT");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        System.IO.Directory.CreateDirectory(directory);
        var gifts = EventGiftCatalogCore.Build(false, CancellationToken.None);
        Assert.NotEmpty(gifts.Rows);
        Assert.True(gifts.FixedTrainerCount > 0);
        Write("event-gifts.json", gifts);
        var summaries = new List<object>();
        var versions = new[] {
            GameVersion.RD, GameVersion.GN, GameVersion.BU, GameVersion.YW,
            GameVersion.GD, GameVersion.SI, GameVersion.C,
            GameVersion.R, GameVersion.S, GameVersion.E, GameVersion.FR, GameVersion.LG,
            GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS,
            GameVersion.B, GameVersion.W, GameVersion.B2, GameVersion.W2,
            GameVersion.X, GameVersion.Y, GameVersion.OR, GameVersion.AS,
            GameVersion.SN, GameVersion.MN, GameVersion.US, GameVersion.UM,
            GameVersion.GP, GameVersion.GE,
            GameVersion.SW, GameVersion.SH, GameVersion.BD, GameVersion.SP, GameVersion.PLA,
            GameVersion.SL, GameVersion.VL, GameVersion.ZA,
        };
        Assert.Equal(39, versions.Length);
        Assert.Equal(versions.Length, versions.Distinct().Count());
        foreach (var version in versions)
        {
            var language = version == GameVersion.BU ? LanguageID.Japanese : LanguageID.English;
            var save = BlankSaveFile.Get(version, "ALM", language);
            Assert.Equal(version, EncounterCatalogCore.ResolveQueryVersion(save, version));
            var previousCartMode = ParseSettings.AllowGBEraEvents;
            EncounterBatchCatalog catalog;
            try
            {
                if (save.Generation <= 2)
                    ParseSettings.AllowEraCartGB = true;
                catalog = EncounterBatchCatalogCore.Build([save], null, CancellationToken.None,
                    EncounterBatchCatalogCore.MaxExportTotalCandidates, offlineExport: true, queryVersion: version);
            }
            finally
            {
                ParseSettings.AllowEraCartGB = previousCartMode;
            }
            Assert.Equal(new[] { version }, catalog.Games.ToArray());
            Assert.True(catalog.RequestedQueries > 0);
            Assert.True(catalog.CandidateCount > 0);
            Assert.True(catalog.Complete, $"Incomplete export {version}: unprocessed={catalog.UnprocessedQueries}, truncated={catalog.TruncatedQueries}");
            Assert.Equal(catalog.RequestedQueries, catalog.UnsupportedQueries + catalog.UnprocessedQueries + catalog.Results.Count);
            Write($"encounters-{version}.json", catalog);
            summaries.Add(new { game = version.ToString(), catalog.RequestedQueries, catalog.UnsupportedQueries,
                catalog.UnprocessedQueries, catalog.TruncatedQueries, catalog.CandidateCount, catalog.Complete });
            output.WriteLine($"CT-038N12 {version} queries={catalog.RequestedQueries} candidates={catalog.CandidateCount} unprocessed={catalog.UnprocessedQueries} truncated={catalog.TruncatedQueries}");
        }
        Write("summary.json", new { schemaVersion = 1, coreAssembly = typeof(PKM).Assembly.FullName,
            sourceCommit = Environment.GetEnvironmentVariable("GITHUB_SHA"),
            coreMode = Environment.GetEnvironmentVariable("CHS_CORE_MODE"),
            scope = "Thirty-nine concrete Gen1-Gen9 mainline and Legends version IDs; Gen1/2 use GB cartridge-era event mode, BU Japanese and other versions English save contexts; GN represents shared Green/International Blue ID; not a region-complete or VC event catalog; excludes GameCube and transfer-only origins; weak-match templates; no truncated or unprocessed queries; no HOME or availability guarantee.",
            gbEventMode = "Cartridge",
            eventGifts = gifts.Count, fixedTrainer = gifts.FixedTrainerCount, games = summaries });

        void Write<T>(string name, T value)
        {
            using var stream = System.IO.File.Create(System.IO.Path.Combine(directory, name));
            System.Text.Json.JsonSerializer.Serialize(stream, value, BatchPresetCore.Options);
        }
    }
}
