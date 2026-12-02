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
    public void BatchReportCountsCommittedRepairAndPreservesControl()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.B, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.B));
        Assert.True(new LegalityAnalysis(original).Valid);
        var damaged = RepairEntityClone.CopyDecoded(original);
        damaged.Ball = 0;
        damaged.RefreshChecksum();
        sav.SetBoxSlotAtIndex(original, 0, 0);
        sav.SetBoxSlotAtIndex(damaged, 0, 1);
        APILegality.Timeout = 0;
        var report = sav.LegalizeBoxWithReport(0, RepairRegenerationPolicy.LocalOnly);
        Assert.Equal(1, report.WriteCount);
        Assert.Equal(1, report.Repaired);
        Assert.Equal(1, report.AlreadyLegal);
        Assert.Equal(0, report.Failed);
        Assert.Equal(0, report.PIDChanged);
        Assert.Equal(0, report.ECChanged);
        Assert.Equal(sav.BoxSlotCount, report.Entries.Length);
        Assert.Equal(RepairPath.FixedBall, report.Entries[1].Path);
        Assert.Contains(report.Entries[1].Changes!.Fields, z => z.Field == "Ball");
        Assert.True(new LegalityAnalysis(sav.GetBoxData(0)[1]).Valid);
        Assert.Contains("\"FixedBall\"", report.ToJson());
        Assert.Equal(0, sav.LegalizeBoxWithReport(0, RepairRegenerationPolicy.LocalOnly).Repaired);
        Assert.False(sav.LegalizeBoxWithReport(-1, RepairRegenerationPolicy.LocalOnly).ValidScope);
    }

    [Fact]
    public void BatchCollectorNeverSelectsAnAmbiguousCandidate()
    {
        var sav = BlankSaveFile.Get(GameVersion.B, "ALM");
        var source = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.B));
        source.Version = GameVersion.Any;
        source.RefreshChecksum();
        var before = RepairSnapshot.Capture(source);
        var collector = new RepairBatchCollector(RepairRegenerationPolicy.LocalOnly);
        collector.Add(0, 0, source, RepairBatchOutcome.Unrepaired);
        var report = collector.Finish(0);
        Assert.Equal(1, report.Failed);
        Assert.Equal(0, report.Repaired);
        Assert.Null(report.Entries[0].Changes);
        Assert.Contains(report.Entries[0].Diagnostics, z => z.Field == RepairDiagnosticField.OriginVersion);
        Assert.Empty(before.Diff(RepairSnapshot.Capture(source)).Buffers);
    }

    [Fact]
    public void BatchSelectionStagesAndCommitsOnlyExplicitChoices()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.B, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.B));
        original.RefreshChecksum();
        var damaged = RepairEntityClone.CopyDecoded(original);
        damaged.Version = GameVersion.Any;
        damaged.RefreshChecksum();
        sav.SetBoxSlotAtIndex(damaged, 0, 0, EntityImportSettings.None);
        sav.SetBoxSlotAtIndex(damaged, 0, 1, EntityImportSettings.None);
        var before = RepairSnapshot.Capture(sav.GetBoxData(0)[0]);
        var report = sav.LegalizeBoxWithReport(0, RepairRegenerationPolicy.PreferIdentity);
        Assert.Equal(2, report.PendingSelection);
        Assert.Equal(0, report.Repaired);
        var session = new RepairBatchSelectionSession(sav, report);
        Assert.False(session.TryStage(0, 0, RepairDiagnosticField.OriginVersion, -1, out _));
        Assert.True(session.TryStage(0, 0, RepairDiagnosticField.OriginVersion, (int)original.Version, out var delta));
        Assert.Contains(delta!.Fields, z => z.Field == "Version");
        Assert.Empty(before.Diff(RepairSnapshot.Capture(sav.GetBoxData(0)[0])).Buffers);
        Assert.True(session.TryStage(0, 1, RepairDiagnosticField.OriginVersion, (int)original.Version, out _));
        session.Unstage(0, 1);
        var result = session.Commit(sav);
        Assert.True(result.Complete, result.Error);
        Assert.Equal(1, result.Written);
        Assert.Single(result.Entries);
        Assert.Equal("Verified", result.Entries[0].Status);
        Assert.Equal(0, result.Entries[0].Slot);
        var finalReport = report with { SelectionResult = result };
        Assert.Equal(7, finalReport.SchemaVersion);
        Assert.Equal(1, finalReport.TotalVerifiedWrites);
        Assert.Contains("\"Verified\"", finalReport.ToJson());
        Assert.DoesNotContain("PendingSource", finalReport.ToJson());
        Assert.True(new LegalityAnalysis(sav.GetBoxData(0)[0]).Valid);
        Assert.Equal(original.PID, sav.GetBoxData(0)[0].PID);
        Assert.Equal(original.EncryptionConstant, sav.GetBoxData(0)[0].EncryptionConstant);
        Assert.Empty(before.Diff(RepairSnapshot.Capture(sav.GetBoxData(0)[1])).Buffers);
        Assert.False(session.Commit(sav).Complete);
    }

    [Fact]
    public void BatchSelectionPreflightRejectsStaleSlotBeforeAnyWrite()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.B, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.B));
        var damaged = RepairEntityClone.CopyDecoded(original);
        damaged.Version = GameVersion.Any;
        damaged.RefreshChecksum();
        sav.SetBoxSlotAtIndex(damaged, 0, 0, EntityImportSettings.None);
        sav.SetBoxSlotAtIndex(damaged, 0, 1, EntityImportSettings.None);
        var report = sav.LegalizeBoxWithReport(0, RepairRegenerationPolicy.PreferIdentity);
        var session = new RepairBatchSelectionSession(sav, report);
        Assert.True(session.TryStage(0, 0, RepairDiagnosticField.OriginVersion, (int)original.Version, out _));
        Assert.True(session.TryStage(0, 1, RepairDiagnosticField.OriginVersion, (int)original.Version, out _));
        var before = RepairSnapshot.Capture(sav.GetBoxData(0)[0]);
        var other = BlankSaveFile.Get(GameVersion.B, "ALM");
        Assert.False(session.Commit(other).Complete);
        Assert.Throws<System.ArgumentException>(() => new RepairBatchSelectionSession(other, report));
        sav.SetBoxSlotAtIndex(original, 0, 1, EntityImportSettings.None);
        var result = session.Commit(sav);
        Assert.False(result.Complete);
        Assert.Equal(0, result.Written);
        Assert.Equal(1, result.FailedSlot);
        Assert.Equal(2, result.Entries.Length);
        Assert.All(result.Entries, z => Assert.Equal("NotWritten", z.Status));
        Assert.Empty(before.Diff(RepairSnapshot.Capture(sav.GetBoxData(0)[0])).Buffers);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(2, true)]
    public void BatchSelectionCompensatesWriteFailure(int failedSlot, bool afterWrite)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.B, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.B));
        var damaged = RepairEntityClone.CopyDecoded(original);
        damaged.Version = GameVersion.Any;
        damaged.RefreshChecksum();
        for (int slot = 0; slot < 3; slot++)
            sav.SetBoxSlotAtIndex(RepairEntityClone.CopyDecoded(damaged), 0, slot, EntityImportSettings.None);
        var snapshot = RepairSnapshot.Capture(sav.GetBoxSlotAtIndex(0, 0));
        var report = sav.LegalizeBoxWithReport(0, RepairRegenerationPolicy.PreferIdentity);
        bool injected = false;
        var session = new RepairBatchSelectionSession(sav, report, (pk, box, slot) =>
        {
            if (!injected && slot == failedSlot && pk.Version == original.Version)
            {
                injected = true;
                if (afterWrite) sav.SetBoxSlotAtIndex(pk, box, slot, EntityImportSettings.None);
                throw new System.InvalidOperationException("Injected write failure");
            }
            sav.SetBoxSlotAtIndex(pk, box, slot, EntityImportSettings.None);
        });
        for (int slot = 0; slot < 3; slot++)
            Assert.True(session.TryStage(0, slot, RepairDiagnosticField.OriginVersion, (int)original.Version, out _));
        var result = session.Commit(sav);
        Assert.True(injected);
        Assert.False(result.Complete);
        Assert.True(result.RollbackComplete);
        Assert.Equal(0, result.Written);
        Assert.Equal(failedSlot + 1, result.RolledBack);
        Assert.Equal(0, result.Uncertain);
        Assert.Equal(failedSlot, result.FailedSlot);
        for (int slot = 0; slot < 3; slot++)
            Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(sav.GetBoxSlotAtIndex(0, slot))).Buffers);
        Assert.False(session.Commit(sav).Complete);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BatchSelectionDoesNotOverwriteUnknownBytesOrHideFailedRollback(bool externalChange)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.B, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.B));
        var damaged = RepairEntityClone.CopyDecoded(original);
        damaged.Version = GameVersion.Any;
        damaged.RefreshChecksum();
        for (int slot = 0; slot < 2; slot++)
            sav.SetBoxSlotAtIndex(RepairEntityClone.CopyDecoded(damaged), 0, slot, EntityImportSettings.None);
        var report = sav.LegalizeBoxWithReport(0, RepairRegenerationPolicy.PreferIdentity);
        var external = RepairEntityClone.CopyDecoded(original);
        external.PID ^= 1;
        external.RefreshChecksum();
        var session = new RepairBatchSelectionSession(sav, report, (pk, box, slot) =>
        {
            if (slot == 1)
            {
                if (externalChange)
                    sav.SetBoxSlotAtIndex(RepairEntityClone.CopyDecoded(external), 0, 0, EntityImportSettings.None);
                throw new System.InvalidOperationException("Injected second write failure");
            }
            if (pk.Version == GameVersion.Any)
                throw new System.InvalidOperationException("Injected rollback failure");
            sav.SetBoxSlotAtIndex(pk, box, slot, EntityImportSettings.None);
        });
        for (int slot = 0; slot < 2; slot++)
            Assert.True(session.TryStage(0, slot, RepairDiagnosticField.OriginVersion, (int)original.Version, out _));
        var result = session.Commit(sav);
        Assert.False(result.Complete);
        Assert.True(result.RollbackAttempted);
        Assert.False(result.RollbackComplete);
        Assert.Equal(1, result.RolledBack);
        Assert.Equal(externalChange ? "Uncertain" : "Verified", result.Entries[0].Status);
        Assert.Equal(externalChange ? 1 : 0, result.Uncertain);
        Assert.Equal(externalChange ? 0 : 1, result.Written);
        Assert.Equal(externalChange ? external.PID : original.PID, sav.GetBoxSlotAtIndex(0, 0).PID);
        Assert.Equal(GameVersion.Any, sav.GetBoxSlotAtIndex(0, 1).Version);
    }

    [Theory]
    [InlineData(GameVersion.E, RepairDiagnosticField.OriginVersion)]
    [InlineData(GameVersion.Pt, RepairDiagnosticField.MetLocation)]
    [InlineData(GameVersion.X, RepairDiagnosticField.OriginVersion)]
    [InlineData(GameVersion.BD, RepairDiagnosticField.Ball)]
    [InlineData(GameVersion.SL, RepairDiagnosticField.OriginVersion)]
    [InlineData(GameVersion.ZA, RepairDiagnosticField.Ball)]
    public void BatchSelectionAcrossBoxesPreservesBytesOnFailure(GameVersion game, RepairDiagnosticField field)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        TrainerSettings.Register(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        original.RefreshChecksum();
        var damaged = RepairEntityClone.CopyDecoded(original);
        int expected;
        switch (field)
        {
            case RepairDiagnosticField.Ball:
                expected = original.Ball; damaged.Ball = 0; break;
            case RepairDiagnosticField.OriginVersion:
                expected = (int)original.Version; damaged.Version = GameVersion.Any; break;
            default:
                expected = original.MetLocation; damaged.MetLocation = ushort.MaxValue; break;
        }
        damaged.RefreshChecksum();
        sav.SetBoxSlotAtIndex(RepairEntityClone.CopyDecoded(damaged), 0, 0, EntityImportSettings.None);
        sav.SetBoxSlotAtIndex(RepairEntityClone.CopyDecoded(damaged), 1, 0, EntityImportSettings.None);
        var before0 = RepairSnapshot.Capture(sav.GetBoxSlotAtIndex(0, 0));
        var before1 = RepairSnapshot.Capture(sav.GetBoxSlotAtIndex(1, 0));
        var report = sav.LegalizeBoxesWithReport(RepairRegenerationPolicy.PreferIdentity);
        Assert.Equal(2, report.PendingSelection);
        Assert.Equal(0, report.Repaired);
        bool injected = false;
        var session = new RepairBatchSelectionSession(sav, report, (pk, box, slot) =>
        {
            sav.SetBoxSlotAtIndex(pk, box, slot, EntityImportSettings.None);
            if (box == 1 && !injected)
            {
                injected = true;
                throw new System.InvalidOperationException("Injected second box failure");
            }
        });
        Assert.True(session.TryStage(0, 0, field, expected, out _));
        Assert.True(session.TryStage(1, 0, field, expected, out _));
        var result = session.Commit(sav);
        Assert.True(injected, result.Error);
        Assert.False(result.Complete);
        Assert.True(result.RollbackComplete, result.Error);
        Assert.Equal(2, result.RolledBack);
        Assert.Equal(0, result.Written);
        Assert.Empty(before0.Diff(RepairSnapshot.Capture(sav.GetBoxSlotAtIndex(0, 0))).Buffers);
        Assert.Empty(before1.Diff(RepairSnapshot.Capture(sav.GetBoxSlotAtIndex(1, 0))).Buffers);
        // A new session from a fresh scan should still be able to apply the same choices.
        var fresh = sav.LegalizeBoxesWithReport(RepairRegenerationPolicy.PreferIdentity);
        var retry = new RepairBatchSelectionSession(sav, fresh);
        Assert.True(retry.TryStage(0, 0, field, expected, out _));
        Assert.True(retry.TryStage(1, 0, field, expected, out _));
        var success = retry.Commit(sav);
        Assert.True(success.Complete, success.Error);
        Assert.Equal(2, success.Written);
        Assert.True(new LegalityAnalysis(sav.GetBoxSlotAtIndex(0, 0)).Valid);
        Assert.True(new LegalityAnalysis(sav.GetBoxSlotAtIndex(1, 0)).Valid);
        Assert.Equal(original.PID, sav.GetBoxSlotAtIndex(0, 0).PID);
        Assert.Equal(original.EncryptionConstant, sav.GetBoxSlotAtIndex(1, 0).EncryptionConstant);
    }

    [Fact]
    public void CancellableSingleRepairRejectsPrecancelledInputWithoutMutation()
    {
        var sav = BlankSaveFile.Get(GameVersion.B, "ALM");
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.B));
        var source = RepairEntityClone.CopyDecoded(original);
        source.Ball = 0;
        source.RefreshChecksum();
        var before = RepairSnapshot.Capture(source);
        using var cts = new System.Threading.CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<System.OperationCanceledException>(() =>
            sav.LegalizeWithTrashAndTerminator(source, RepairRegenerationPolicy.PreferIdentity, cts.Token, out _));
        Assert.Throws<System.OperationCanceledException>(() =>
            RepairAmbiguityDiagnostic.Inspect(source, RepairDiagnosticField.Ball, cts.Token));
        Assert.Empty(before.Diff(RepairSnapshot.Capture(source)).Buffers);
    }

    [Fact]
    public void CancellableSingleRepairWithLiveTokenKeepsLocalBehavior()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.B, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.B));
        var source = RepairEntityClone.CopyDecoded(original);
        source.Ball = 0;
        source.RefreshChecksum();
        using var cts = new System.Threading.CancellationTokenSource();
        var repaired = sav.LegalizeWithTrashAndTerminator(source, RepairRegenerationPolicy.PreferIdentity, cts.Token, out var path);
        Assert.Equal(RepairPath.FixedBall, path);
        Assert.True(new LegalityAnalysis(repaired).Valid);
        Assert.Equal(original.PID, repaired.PID);
        Assert.Equal(original.EncryptionConstant, repaired.EncryptionConstant);
    }

    [Fact]
    public void NestedSearchBudgetCannotExtendParentDeadline()
    {
        using var parent = APILegality.EnterSearchBudget(0, System.Threading.CancellationToken.None);
        using var child = APILegality.EnterSearchBudget(60, System.Threading.CancellationToken.None);
        Assert.Throws<APILegality.LegalizationDeadlineException>(() => APILegality.CheckSearchBudget());
    }

    [Fact]
    public void ParentCancellationPropagatesThroughNestedSearchBudget()
    {
        using var cts = new System.Threading.CancellationTokenSource();
        using var parent = APILegality.EnterSearchBudget(60, cts.Token);
        using var child = APILegality.EnterSearchBudget(60, System.Threading.CancellationToken.None);
        cts.Cancel();
        Assert.Throws<System.OperationCanceledException>(() => APILegality.CheckSearchBudget());
    }

    [Fact]
    public void RepairDeadlinePreservesSourceAndDoesNotRegenerate()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.Timeout = 15;
        var sav = BlankSaveFile.Get(GameVersion.B, "ALM");
        var source = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.B));
        source.Ball = 0;
        source.RefreshChecksum();
        var before = RepairSnapshot.Capture(source);
        using (APILegality.EnterSearchBudget(0, System.Threading.CancellationToken.None))
        {
            bool regenerated = false;
            var result = sav.LegalizeWithTrashAndTerminator(source, out var path, null,
                _ => regenerated = true, RepairRegenerationPolicy.ExistingFallback);
            Assert.Same(source, result);
            Assert.Equal(RepairPath.RepairDeadlineExceeded, path);
            Assert.False(regenerated);
        }
        Assert.Empty(before.Diff(RepairSnapshot.Capture(source)).Buffers);
        // Deadline scope must not poison the next independent invocation.
        RecentTrainerCache.SetRecentTrainer(sav);
        APILegality.Timeout = 0;
        var local = sav.LegalizeWithTrashAndTerminator(source, RepairRegenerationPolicy.LocalOnly, out var localPath);
        Assert.Equal(RepairPath.FixedBall, localPath);
        Assert.True(new LegalityAnalysis(local).Valid);
    }

    [Fact]
    public void BatchCancellationBeforeStartDoesNotReadOrWriteSlots()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.B, "ALM");
        var damaged = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.B));
        damaged.Ball = 0;
        damaged.RefreshChecksum();
        sav.SetBoxSlotAtIndex(damaged, 0, 0, EntityImportSettings.None);
        var before = RepairSnapshot.Capture(sav.GetBoxSlotAtIndex(0, 0));
        using var cts = new System.Threading.CancellationTokenSource();
        cts.Cancel();
        var report = sav.LegalizeBoxesWithReport(RepairRegenerationPolicy.PreferIdentity, cts.Token,
            _ => throw new System.InvalidOperationException("No progress expected"));
        Assert.True(report.ValidScope);
        Assert.True(report.Cancelled);
        Assert.Equal(sav.BoxCount * sav.BoxSlotCount, report.TotalSlots);
        Assert.Equal(report.TotalSlots, report.UnprocessedSlots);
        Assert.Empty(report.Entries);
        Assert.Equal(0, report.WriteCount);
        Assert.Equal(0, report.Failed);
        Assert.Empty(before.Diff(RepairSnapshot.Capture(sav.GetBoxSlotAtIndex(0, 0))).Buffers);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BatchCancellationRetainsCompletedWritesAndReportsUnprocessedSlots(bool allBoxes)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.B, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.B));
        var damaged = RepairEntityClone.CopyDecoded(original);
        damaged.Ball = 0;
        damaged.RefreshChecksum();
        sav.SetBoxSlotAtIndex(RepairEntityClone.CopyDecoded(damaged), 0, 0, EntityImportSettings.None);
        int nextBox = allBoxes ? 1 : 0;
        int nextSlot = allBoxes ? 0 : 1;
        sav.SetBoxSlotAtIndex(RepairEntityClone.CopyDecoded(damaged), nextBox, nextSlot, EntityImportSettings.None);
        var before = RepairSnapshot.Capture(sav.GetBoxSlotAtIndex(nextBox, nextSlot));
        using var cts = new System.Threading.CancellationTokenSource();
        var events = new System.Collections.Generic.List<RepairBatchProgress>();
        void Progress(RepairBatchProgress value)
        {
            events.Add(value);
            if (value.ProcessedSlots == (allBoxes ? sav.BoxSlotCount : 1))
                cts.Cancel();
        }
        var report = allBoxes
            ? sav.LegalizeBoxesWithReport(RepairRegenerationPolicy.LocalOnly, cts.Token, Progress)
            : sav.LegalizeBoxWithReport(0, RepairRegenerationPolicy.LocalOnly, cts.Token, Progress);
        Assert.True(report.Cancelled);
        Assert.Equal(allBoxes ? sav.BoxCount * sav.BoxSlotCount : sav.BoxSlotCount, report.TotalSlots);
        Assert.Equal(allBoxes ? sav.BoxSlotCount : 1, report.ProcessedSlots);
        Assert.Equal(report.TotalSlots - report.ProcessedSlots, report.UnprocessedSlots);
        Assert.Equal(report.ProcessedSlots, events.Count);
        Assert.Equal(1, report.WriteCount);
        Assert.Equal(1, report.Repaired);
        Assert.Equal(0, report.Failed);
        Assert.Equal(1, events[0].Written);
        Assert.Equal(RepairBatchOutcome.Repaired, events[0].Outcome);
        for (int i = 0; i < events.Count; i++)
        {
            Assert.Equal(i + 1, events[i].ProcessedSlots);
            Assert.Equal(report.TotalSlots, events[i].TotalSlots);
            Assert.Equal(0, events[i].Box);
            Assert.Equal(i, events[i].Slot);
        }
        Assert.True(new LegalityAnalysis(sav.GetBoxSlotAtIndex(0, 0)).Valid);
        Assert.Empty(before.Diff(RepairSnapshot.Capture(sav.GetBoxSlotAtIndex(nextBox, nextSlot))).Buffers);
    }

    [Fact]
    public void CancelledOrExpiredDiagnosticIsRecordedWithoutCandidateSearch()
    {
        var sav = BlankSaveFile.Get(GameVersion.B, "ALM");
        var source = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.B));
        source.Version = GameVersion.Any;
        source.RefreshChecksum();
        using var cts = new System.Threading.CancellationTokenSource();
        cts.Cancel();
        var collector = new RepairBatchCollector(RepairRegenerationPolicy.PreferIdentity, 3);
        collector.Add(0, 0, source, RepairBatchOutcome.Unrepaired, cancellationToken: cts.Token);
        collector.Add(0, 1, source, RepairBatchOutcome.Unrepaired, RepairPath.RepairDeadlineExceeded);
        var report = collector.Finish(0, true);
        Assert.Equal(2, report.Failed);
        Assert.Equal(2, report.IncompleteDiagnostics);
        Assert.Equal(1, report.DeadlineExceeded);
        Assert.Equal(1, report.UnprocessedSlots);
        Assert.Equal(0, report.PendingSelection);
        Assert.All(report.Entries, z => Assert.Empty(z.Diagnostics));
    }

    // A real single-thread message pump for deterministic owner-context tests.
    private sealed class RepairTestContext : System.Threading.SynchronizationContext
    {
        private readonly System.Collections.Concurrent.BlockingCollection<(System.Threading.SendOrPostCallback Callback, object? State)> queue = new();
        public override void Post(System.Threading.SendOrPostCallback d, object? state) => queue.Add((d, state));
        internal void Run(System.Func<System.Threading.Tasks.Task> action)
        {
            var previous = Current;
            SetSynchronizationContext(this);
            try
            {
                var task = action();
                while (!task.IsCompleted)
                {
                    var item = queue.Take();
                    item.Callback(item.State);
                }
                task.GetAwaiter().GetResult();
            }
            finally { SetSynchronizationContext(previous); queue.Dispose(); }
        }
    }

    [Fact]
    public void AsyncBatchRunsCallbacksOnOwnerAndRetainsPartialWrites()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.B, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.B));
        var damaged = RepairEntityClone.CopyDecoded(original);
        damaged.Ball = 0;
        damaged.RefreshChecksum();
        sav.SetBoxSlotAtIndex(RepairEntityClone.CopyDecoded(damaged), 0, 0, EntityImportSettings.None);
        sav.SetBoxSlotAtIndex(RepairEntityClone.CopyDecoded(damaged), 0, 1, EntityImportSettings.None);
        var before = RepairSnapshot.Capture(sav.GetBoxSlotAtIndex(0, 1));
        using var cts = new System.Threading.CancellationTokenSource();
        int owner = System.Environment.CurrentManagedThreadId;
        new RepairTestContext().Run(async () =>
        {
            var report = await sav.LegalizeBoxesWithReportAsync(0, RepairRegenerationPolicy.LocalOnly, cts.Token,
                () => { Assert.Equal(owner, System.Environment.CurrentManagedThreadId); return true; },
                p => { Assert.Equal(owner, System.Environment.CurrentManagedThreadId); Assert.Equal(1, p.Written); cts.Cancel(); });
            Assert.True(report.Cancelled);
            Assert.Equal(1, report.ProcessedSlots);
            Assert.Equal(1, report.WriteCount);
            Assert.True(new LegalityAnalysis(sav.GetBoxSlotAtIndex(0, 0)).Valid);
            Assert.Empty(before.Diff(RepairSnapshot.Capture(sav.GetBoxSlotAtIndex(0, 1))).Buffers);
        });
    }

    [Fact]
    public void AsyncBatchStopsBeforeWriteWhenSaveChanges()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.B, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var damaged = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.B));
        damaged.Ball = 0;
        damaged.RefreshChecksum();
        sav.SetBoxSlotAtIndex(damaged, 0, 0, EntityImportSettings.None);
        var before = RepairSnapshot.Capture(sav.GetBoxSlotAtIndex(0, 0));
        int checks = 0;
        new RepairTestContext().Run(async () =>
        {
            var report = await sav.LegalizeBoxesWithReportAsync(0, RepairRegenerationPolicy.LocalOnly,
                System.Threading.CancellationToken.None, () => ++checks < 3);
            Assert.NotNull(report.Interruption);
            Assert.Equal(0, report.WriteCount);
            Assert.Equal(0, report.ProcessedSlots);
            Assert.Empty(before.Diff(RepairSnapshot.Capture(sav.GetBoxSlotAtIndex(0, 0))).Buffers);
        });
    }

    [Fact]
    public void ConcurrentInvocationSettingsAndCancellationStayIndependent()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        int initial = APILegality.Timeout;
        using var cts = new System.Threading.CancellationTokenSource();
        System.Threading.Tasks.Task.Run(async () =>
        {
            var gate = new System.Threading.Tasks.TaskCompletionSource<bool>(
                System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
            var first = APILegality.RunWithCapturedSettingsScopeAsync(async () =>
            {
                APILegality.Timeout = 7;
                using var budget = APILegality.EnterSearchBudget(60, cts.Token);
                await gate.Task;
                Assert.Equal(7, APILegality.Timeout);
                Assert.Throws<System.OperationCanceledException>(() => APILegality.CheckSearchBudget());
                return true;
            });
            var second = APILegality.RunWithCapturedSettingsScopeAsync(async () =>
            {
                APILegality.Timeout = 19;
                using var budget = APILegality.EnterSearchBudget(60, System.Threading.CancellationToken.None);
                cts.Cancel();
                gate.SetResult(true);
                await System.Threading.Tasks.Task.Yield();
                APILegality.CheckSearchBudget();
                Assert.Equal(19, APILegality.Timeout);
                return true;
            });
            Assert.All(await System.Threading.Tasks.Task.WhenAll(first, second), z => Assert.True(z));
            Assert.Equal(initial, APILegality.Timeout);
        }).GetAwaiter().GetResult();
        Assert.Equal(initial, APILegality.Timeout);
    }

    [Fact]
    public void TrainerSnapshotRetainsDefaultsAndReturnsDetachedTrainer()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var original = TrainerSettings.DefaultFallback(GameVersion.SL);
        using (TrainerSettings.EnterReadSnapshot())
        {
            TrainerSettings.DefaultOT = "OTHER";
            TrainerSettings.DefaultTID16 ^= 1;
            TrainerSettings.DefaultSID16 ^= 1;
            var first = TrainerSettings.DefaultFallback(GameVersion.SL);
            Assert.Equal(original.OT, first.OT);
            Assert.Equal(original.ID32, first.ID32);
            Assert.NotSame(first, TrainerSettings.DefaultFallback(GameVersion.SL));
            using (TrainerSettings.EnterReadSnapshot())
                Assert.Equal(original.ID32, TrainerSettings.DefaultFallback(GameVersion.SL).ID32);
            Assert.Equal(original.OT, TrainerSettings.DefaultFallback(GameVersion.SL).OT);
        }
        Assert.Equal("OTHER", TrainerSettings.DefaultFallback(GameVersion.SL).OT);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AsyncBatchLargeScopeProgressAndDiagnosticsRemainConsistent(int passes)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.SL));
        original.RefreshChecksum();
        var damaged = RepairEntityClone.CopyDecoded(original);
        damaged.Version = GameVersion.Any;
        damaged.RefreshChecksum();
        Assert.Equal(960, sav.BoxCount * sav.BoxSlotCount);
        for (int box = 0; box < sav.BoxCount; box++)
        {
            sav.SetBoxSlotAtIndex(RepairEntityClone.CopyDecoded(original), box, 0, EntityImportSettings.None);
            sav.SetBoxSlotAtIndex(RepairEntityClone.CopyDecoded(damaged), box, 1, EntityImportSettings.None);
        }
        var snapshot = RepairSnapshot.Capture(sav.GetBoxSlotAtIndex(0, 1));
        int owner = System.Environment.CurrentManagedThreadId;
        int totalProgress = 0;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        new RepairTestContext().Run(async () =>
        {
            for (int pass = 0; pass < passes; pass++)
            {
                int processed = 0;
                var report = await sav.LegalizeBoxesWithReportAsync(null, RepairRegenerationPolicy.LocalOnly,
                    System.Threading.CancellationToken.None, () => true, p =>
                    {
                        Assert.Equal(owner, System.Environment.CurrentManagedThreadId);
                        Assert.Equal(++processed, p.ProcessedSlots);
                        Assert.Equal(960, p.TotalSlots);
                        totalProgress++;
                    });
                Assert.False(report.Cancelled);
                Assert.Null(report.Interruption);
                Assert.Equal(960, report.ProcessedSlots);
                Assert.Equal(0, report.UnprocessedSlots);
                Assert.Equal(sav.BoxCount, report.AlreadyLegal);
                Assert.Equal(sav.BoxCount, report.Failed);
                Assert.Equal(0, report.WriteCount);
                Assert.Equal(960 - 2 * sav.BoxCount, report.Empty);
                Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(sav.GetBoxSlotAtIndex(0, 1))).Buffers);
            }
        });
        Assert.Equal(passes * 960, totalProgress);
        System.Console.WriteLine($"REPAIR_BATCH_STRESS slots={totalProgress} occupied={passes * 2 * sav.BoxCount} elapsed_ms={timer.ElapsedMilliseconds}");
    }

    [Fact]
    public void RepairGateAllowsNestedDiagnosticAndRejectsCancelledWaiter()
    {
        using var cts = new System.Threading.CancellationTokenSource();
        using var started = new System.Threading.ManualResetEventSlim();
        using var gate = RepairCoreGate.Enter();
        // Monitor is reentrant on the same synchronous worker.
        using (RepairCoreGate.Enter()) { }
        var task = System.Threading.Tasks.Task.Run(() =>
        {
            started.Set();
            Assert.Throws<System.OperationCanceledException>(() =>
            {
                using var contender = RepairCoreGate.Enter(cts.Token);
            });
        });
        Assert.True(started.Wait(System.TimeSpan.FromSeconds(10)));
        cts.Cancel();
        Assert.True(task.Wait(System.TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void RepairGateRejectsExpiredParentWithoutLeakingLock()
    {
        using (APILegality.EnterSearchBudget(0, System.Threading.CancellationToken.None))
            Assert.Throws<APILegality.LegalizationDeadlineException>(() =>
            {
                using var gate = RepairCoreGate.Enter();
            });
        using var recovered = RepairCoreGate.Enter();
    }

    [Fact]
    public void AsyncBatchDense960LocalRepairPreservesIdentity()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.SL));
        original.RefreshChecksum();
        Assert.True(new LegalityAnalysis(original).Valid);
        var damaged = RepairEntityClone.CopyDecoded(original);
        damaged.Move1_PP = 255;
        damaged.RefreshChecksum();
        Assert.False(new LegalityAnalysis(damaged).Valid);
        int total = sav.BoxCount * sav.BoxSlotCount;
        Assert.Equal(960, total);
        for (int i = 0; i < total; i++)
            sav.SetBoxSlotAtIndex(RepairEntityClone.CopyDecoded(i % 4 == 0 ? damaged : original),
                i / sav.BoxSlotCount, i % sav.BoxSlotCount, EntityImportSettings.None);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        int events = 0;
        new RepairTestContext().Run(async () =>
        {
            var report = await sav.LegalizeBoxesWithReportAsync(null, RepairRegenerationPolicy.LocalOnly,
                System.Threading.CancellationToken.None, () => true, p => Assert.Equal(++events, p.ProcessedSlots));
            Assert.False(report.Cancelled);
            Assert.Null(report.Interruption);
            Assert.Equal(total, report.ProcessedSlots);
            Assert.Equal(0, report.UnprocessedSlots);
            Assert.Equal(0, report.Empty);
            Assert.Equal(0, report.Failed);
            Assert.Equal(total / 4, report.Repaired);
            Assert.Equal(total / 4, report.WriteCount);
            Assert.Equal(total * 3 / 4, report.AlreadyLegal);
            Assert.Equal(0, report.Regenerated);
            Assert.Equal(0, report.PIDChanged);
            Assert.Equal(0, report.ECChanged);
        });
        long elapsed = timer.ElapsedMilliseconds;
        for (int i = 0; i < total; i++)
        {
            var actual = sav.GetBoxSlotAtIndex(i / sav.BoxSlotCount, i % sav.BoxSlotCount);
            Assert.True(new LegalityAnalysis(actual).Valid);
            Assert.Equal(original.PID, actual.PID);
            Assert.Equal(original.EncryptionConstant, actual.EncryptionConstant);
        }
        Assert.Equal(total, events);
        System.Console.WriteLine($"REPAIR_BATCH_DENSE slots={total} repaired={total / 4} elapsed_ms={elapsed}");
    }

    [Theory]
    [InlineData(480)]
    [InlineData(960)]
    public void AsyncBatchMixed960PreservesIdentityAndSeparatesChoices(int stopAfter)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.SL));
        original.RefreshChecksum();
        Assert.True(new LegalityAnalysis(original).Valid);
        var faults = new (string Name, System.Action<PKM> Mutate, RepairPath Path, string? Target)[]
        {
            ("control", _ => { }, RepairPath.AlreadyLegal, null),
            ("pp", p => p.Move1_PP = 255, RepairPath.IndependentStats, "PP"),
            ("ev", p => { p.EV_HP = 255; p.EV_ATK = 255; p.EV_DEF = 255; p.EV_SPE = 255; p.EV_SPA = 255; p.EV_SPD = 255; }, RepairPath.IndependentStats, "EVs"),
            ("ability", p => p.Ability = 0, RepairPath.MatchedGiftAbility, "Ability"),
            ("ball", p => p.Ball = 0, RepairPath.FixedBall, "Ball"),
            ("met-location", p => p.MetLocation = ushort.MaxValue, RepairPath.GiftMetLocation, "MetLocation"),
            ("met-level", p => p.MetLevel = 0, RepairPath.GiftMetLevel, "MetLevel"),
            ("version", p => p.Version = GameVersion.Any, RepairPath.CandidateSelectionRequired, "Version"),
        };
        int total = sav.BoxCount * sav.BoxSlotCount;
        Assert.Equal(960, total);
        var originals = new PKM[total];
        for (int i = 0; i < total; i++)
        {
            var source = RepairEntityClone.CopyDecoded(original);
            faults[i % faults.Length].Mutate(source);
            source.RefreshChecksum();
            sav.SetBoxSlotAtIndex(source, i / sav.BoxSlotCount, i % sav.BoxSlotCount, EntityImportSettings.None);
            originals[i] = RepairEntityClone.CopyDecoded(sav.GetBoxSlotAtIndex(i / sav.BoxSlotCount, i % sav.BoxSlotCount));
        }
        for (int i = 0; i < faults.Length; i++)
            Assert.Equal(i == 0, new LegalityAnalysis(originals[i]).Valid);

        using var cts = new System.Threading.CancellationTokenSource();
        int events = 0;
        RepairBatchReport? result = null;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        new RepairTestContext().Run(async () =>
        {
            result = await sav.LegalizeBoxesWithReportAsync(null, RepairRegenerationPolicy.PreferIdentity,
                cts.Token, () => true, p =>
                {
                    Assert.Equal(++events, p.ProcessedSlots);
                    if (stopAfter < total && events == stopAfter) cts.Cancel();
                });
        });
        long elapsed = timer.ElapsedMilliseconds;
        var report = result!;
        int groups = stopAfter / faults.Length;
        Assert.Equal(stopAfter < total, report.Cancelled);
        Assert.Null(report.Interruption);
        Assert.Equal(stopAfter, report.ProcessedSlots);
        Assert.Equal(total - stopAfter, report.UnprocessedSlots);
        Assert.Equal(stopAfter, events);
        Assert.Equal(groups, report.AlreadyLegal);
        Assert.Equal(groups * 6, report.LocalRepaired);
        Assert.Equal(groups * 6, report.WriteCount);
        Assert.Equal(groups, report.AwaitingSelection);
        Assert.Equal(groups, report.Failed);
        Assert.Equal(0, report.UnresolvedWithoutSelection);
        Assert.Equal(0, report.Regenerated);
        Assert.Equal(0, report.DeadlineExceeded);
        Assert.Equal(0, report.PIDChanged);
        Assert.Equal(0, report.ECChanged);

        for (int i = 0; i < total; i++)
        {
            var fault = faults[i % faults.Length];
            var actual = sav.GetBoxSlotAtIndex(i / sav.BoxSlotCount, i % sav.BoxSlotCount);
            Assert.Equal(originals[i].PID, actual.PID);
            Assert.Equal(originals[i].EncryptionConstant, actual.EncryptionConstant);
            Assert.Equal(originals[i].ID32, actual.ID32);
            Assert.Equal(originals[i].OriginalTrainerName, actual.OriginalTrainerName);
            if (i >= stopAfter)
            {
                Assert.True(RepairBatchSelectionSession.SameBytes(originals[i], actual), $"Unprocessed {i} changed");
                continue;
            }
            var entry = report.Entries[i];
            Assert.Equal(fault.Path, entry.Path);
            if (fault.Path == RepairPath.CandidateSelectionRequired)
            {
                Assert.True(entry.CanSelect);
                Assert.True(RepairBatchSelectionSession.SameBytes(originals[i], actual));
                Assert.Contains(entry.Diagnostics, d => d.Field == RepairDiagnosticField.OriginVersion &&
                    d.Complete && System.Array.Exists(d.Candidates, c => c.Value == (int)original.Version));
                Assert.False(new LegalityAnalysis(actual).Valid);
            }
            else
            {
                Assert.True(new LegalityAnalysis(actual).Valid);
                if (fault.Path == RepairPath.AlreadyLegal)
                    Assert.True(RepairBatchSelectionSession.SameBytes(originals[i], actual));
                else
                {
                    Assert.NotNull(entry.Changes);
                    Assert.Contains(entry.Changes!.Fields, c => c.Field == fault.Target);
                    Assert.DoesNotContain(entry.Changes.Fields, c => c.Identity && c.Field != fault.Target);
                    // Audit actual save readback, not just the pre-write candidate.
                    var delta = RepairChangeReport.Compare(original, actual);
                    Assert.DoesNotContain(delta.Fields, c => c.Identity);
                }
            }
        }
        System.Console.WriteLine($"REPAIR_BATCH_MIXED slots={total} processed={stopAfter} local={report.LocalRepaired} pending={report.AwaitingSelection} unresolved={report.UnresolvedWithoutSelection} pid={report.PIDChanged} ec={report.ECChanged} elapsed_ms={elapsed}");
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
