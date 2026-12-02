using System.Linq;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationCombinedLocalRepairTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RepairsMultipleFaultsWithoutEncounterRegeneration(bool corruptString)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var original = NativeRepairFixture.Create(sav);
        var input = original.Clone();
        input.Ability = 0;
        input.SetEVs([255, 255, 255, 255, 255, 255]);
        input.Move1_PP = 255;
        if (corruptString)
        {
            input.OriginalTrainerTrash[^2] = 0x12;
            input.OriginalTrainerTrash[^1] = 0x34;
        }
        input.RefreshChecksum();
        var bytes = input.Data.ToArray();
        var before = new LegalityAnalysis(input);
        Assert.False(before.Valid);
        APILegality.Timeout = 0;

        var direct = CombinedLocalRepair.TryRepair(input);
        Assert.NotNull(direct);
        Assert.True(new LegalityAnalysis(direct).Valid);
        var repaired = sav.LegalizeWithTrashAndTerminator(input, before);
        Assert.True(new LegalityAnalysis(repaired).Valid, new LegalityAnalysis(repaired).Report());
        Assert.Equal(bytes, input.Data.ToArray());
        Assert.Equal(original.Ability, repaired.Ability);
        Assert.Equal(original.AbilityNumber, repaired.AbilityNumber);
        Assert.Equal(original.PID, repaired.PID);
        Assert.Equal(original.EncryptionConstant, repaired.EncryptionConstant);
        Assert.Equal(original.ID32, repaired.ID32);
        Assert.Equal(original.Version, repaired.Version);
        Assert.Equal(original.MetLocation, repaired.MetLocation);
        Assert.Equal(original.MetLevel, repaired.MetLevel);
        Assert.Equal(original.Moves, repaired.Moves);
        Assert.Equal(original.OriginalTrainerName, repaired.OriginalTrainerName);
        Assert.Equal(510, repaired.EV_HP + repaired.EV_ATK + repaired.EV_DEF +
            repaired.EV_SPE + repaired.EV_SPA + repaired.EV_SPD);
        Assert.Equal(repaired.GetMovePP(repaired.Move1, repaired.Move1_PPUps), repaired.Move1_PP);
    }

    [Theory]
    [InlineData(GameVersion.X, 3)]
    [InlineData(GameVersion.US, 3)]
    [InlineData(GameVersion.GP, 3)]
    [InlineData(GameVersion.SW, 3)]
    [InlineData(GameVersion.SL, 3)]
    [InlineData(GameVersion.SL, 12)]
    [InlineData(GameVersion.SL, 15)]
    public void NativeGiftCombinedMissingFieldsRestoreExactPinnedFixture(GameVersion game, int mask)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        APILegality.Timeout = 15;
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        original.RefreshChecksum();
        Assert.True(new LegalityAnalysis(original).Valid);
        var source = RepairEntityClone.CopyDecoded(original);
        if ((mask & 1) != 0) source.MetLocation = ushort.MaxValue;
        if ((mask & 2) != 0) source.MetLevel = 0;
        if ((mask & 4) != 0) source.Ball = 0;
        if ((mask & 8) != 0) source.Ability = 0;
        source.RefreshChecksum();
        Assert.False(new LegalityAnalysis(source).Valid);
        var snapshot = RepairSnapshot.Capture(source);
        var result = sav.LegalizeWithTrashAndTerminator(source, RepairRegenerationPolicy.PreferIdentity, out var path);
        Assert.Equal(RepairPath.GiftCombined, path);
        Assert.True(new LegalityAnalysis(result).Valid);
        Assert.True(RepairBatchSelectionSession.SameBytes(original, result));
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(source)).Buffers);
    }

    [Fact]
    public void NativeGiftCombinedRejectsUnknownAbilitySlotWithoutRegeneration()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var source = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.SL));
        source.Ball = 0;
        source.Ability = 0;
        source.AbilityNumber = 0;
        source.RefreshChecksum();
        var snapshot = RepairSnapshot.Capture(source);
        var result = NativeGiftCombinedRepair.TryRepair(source, new LegalityAnalysis(source), out bool review);
        Assert.Null(result);
        Assert.True(review);
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(source)).Buffers);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void MatchedGiftFixedMultipleIVsRestoreOnlyTemplateValues(int count)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.SL));
        original.RefreshChecksum();
        var control = new LegalityAnalysis(original);
        Assert.True(control.Valid);
        var gift = Assert.IsType<WC9>(control.EncounterOriginal);
        var expected = gift.IVs;
        var values = new int[6];
        original.GetIVs(values);
        var fixedIndices = Enumerable.Range(0, 6).Where(i => (uint)expected[i] <= 31 && values[i] == expected[i]).ToArray();
        Assert.True(fixedIndices.Length >= count, "Pinned fixture must have sufficient explicitly fixed IVs.");
        foreach (int i in fixedIndices.Take(count))
            values[i] = values[i] == 31 ? 0 : 31;
        var source = RepairEntityClone.CopyDecoded(original);
        source.SetIVs(values);
        source.RefreshChecksum();
        var before = new LegalityAnalysis(source);
        Assert.False(before.Valid);
        var snapshot = RepairSnapshot.Capture(source);
        var result = sav.LegalizeWithTrashAndTerminator(source, RepairRegenerationPolicy.PreferIdentity, out var path);
        Assert.Equal(RepairPath.MatchedGiftFixedIVs, path);
        Assert.True(new LegalityAnalysis(result).Valid);
        Assert.True(RepairBatchSelectionSession.SameBytes(original, result));
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(source)).Buffers);
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(result)).IdentityFields);
    }

    [Fact]
    public void MatchedGiftFixedMultipleIVsRefusesUnrelatedInvalidMetadata()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var source = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.SL));
        var control = new LegalityAnalysis(source);
        Assert.True(control.Valid);
        var gift = Assert.IsType<WC9>(control.EncounterOriginal);
        var expected = gift.IVs;
        var values = new int[6];
        source.GetIVs(values);
        var fixedIndices = Enumerable.Range(0, 6).Where(i => (uint)expected[i] <= 31).Take(2).ToArray();
        Assert.Equal(2, fixedIndices.Length);
        foreach (int i in fixedIndices)
            values[i] = expected[i] == 31 ? 0 : 31;
        source.SetIVs(values);
        source.Ball = 0;
        source.RefreshChecksum();
        var snapshot = RepairSnapshot.Capture(source);
        Assert.Null(MatchedGiftFixedIvRepair.TryRepair(source, new LegalityAnalysis(source)));
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(source)).Buffers);
    }

    [Fact]
    public void FixedGiftIdentityEvidenceDistinguishesRandomAndFixedValues()
    {
        var source = new PK9 { PID = 0x12345678, EncryptionConstant = 0x87654321 };
        var gift = new WC9 { PID = 0x11223344, EncryptionConstant = 0x55667788, PIDType = ShinyType8.FixedValue };
        Assert.True(GiftIdentityEvidence.TryGetFixedValues(gift, source, GiftIdentityField.PID | GiftIdentityField.EC, out uint pid, out uint ec));
        Assert.Equal(gift.PID, pid);
        Assert.Equal(gift.EncryptionConstant, ec);
        gift.EncryptionConstant = 0;
        Assert.False(GiftIdentityEvidence.TryGetFixedValues(gift, source, GiftIdentityField.EC, out _, out _));
        Assert.True(GiftIdentityEvidence.TryGetFixedValues(gift, source, GiftIdentityField.PID, out pid, out ec));
        Assert.Equal(source.EncryptionConstant, ec);
        foreach (var type in new[] { ShinyType8.Never, ShinyType8.Random, ShinyType8.AlwaysStar, ShinyType8.AlwaysSquare })
        {
            gift.PIDType = type;
            Assert.False(GiftIdentityEvidence.TryGetFixedValues(gift, source, GiftIdentityField.PID, out _, out _));
        }
    }

    [Theory]
    [InlineData(GiftIdentityField.PID)]
    [InlineData(GiftIdentityField.EC)]
    [InlineData(GiftIdentityField.PID | GiftIdentityField.EC)]
    public void FixedGiftIdentityEvidenceIsReadOnlyAndBounded(GiftIdentityField fields)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.SL));
        Assert.True(new LegalityAnalysis(original).Valid);
        Assert.False(GiftIdentityEvidence.Inspect(original, fields).Eligible);
        var source = RepairEntityClone.CopyDecoded(original);
        if ((fields & GiftIdentityField.PID) != 0) source.PID ^= 0x00010000u;
        if ((fields & GiftIdentityField.EC) != 0) source.EncryptionConstant ^= 0x00000001u;
        source.RefreshChecksum();
        var snapshot = RepairSnapshot.Capture(source);
        var report = GiftIdentityEvidence.Inspect(source, fields);
        Assert.Equal(!new LegalityAnalysis(source).Valid, report.Eligible);
        Assert.InRange(report.Candidates.Length, 0, 2048);
        Assert.Equal(report.TemplatesExamined, report.FixedTemplatesExamined + report.VariableTemplatesSkipped);
        foreach (var row in report.Candidates)
        {
            var copy = RepairEntityClone.CopyDecoded(source);
            copy.PID = row.PID;
            copy.EncryptionConstant = row.EC;
            copy.RefreshChecksum();
            Assert.True(new LegalityAnalysis(copy).Valid);
            Assert.Equal(source.IsShiny, copy.IsShiny);
            if ((fields & GiftIdentityField.PID) == 0) Assert.Equal(source.PID, copy.PID);
            if ((fields & GiftIdentityField.EC) == 0) Assert.Equal(source.EncryptionConstant, copy.EncryptionConstant);
        }
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(source)).Buffers);
        using var cts = new System.Threading.CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<System.OperationCanceledException>(() => GiftIdentityEvidence.Inspect(source, fields, cts.Token));
        System.Console.WriteLine($"GIFT_IDENTITY_EVIDENCE {fields} status={report.Status} templates={report.TemplatesExamined} fixed={report.FixedTemplatesExamined} variable={report.VariableTemplatesSkipped} candidates={report.Candidates.Length}");
    }

    [Theory]
    [InlineData(ShinyType8.AlwaysStar, 1u, GiftPidEvidence.TrainerDerivedStar)]
    [InlineData(ShinyType8.AlwaysSquare, 0u, GiftPidEvidence.TrainerDerivedSquare)]
    public void DerivedGiftPIDUsesActualStoredTrainer(ShinyType8 type, uint xor, GiftPidEvidence expectedEvidence)
    {
        var gift = new WC9 { PID = 0xABCD1234, PIDType = type, EncryptionConstant = 0x55667788 };
        var source = new PK9 { PID = 0x11223344, EncryptionConstant = 0x88776655, TID16 = 12345, SID16 = 54321 };
        Assert.False(GiftIdentityEvidence.TryGetDeterministicValues(gift, source, GiftIdentityField.PID, false, out _, out _, out _));
        Assert.True(GiftIdentityEvidence.TryGetDeterministicValues(gift, source, GiftIdentityField.PID | GiftIdentityField.EC,
            true, out uint pid, out uint ec, out var evidence));
        Assert.Equal(expectedEvidence, evidence);
        Assert.Equal(gift.PID & 0xFFFF, pid & 0xFFFF);
        Assert.Equal(xor, (pid >> 16) ^ (pid & 0xFFFF) ^ source.TID16 ^ source.SID16);
        Assert.Equal(gift.EncryptionConstant, ec);
        gift.EncryptionConstant = 0;
        Assert.False(GiftIdentityEvidence.TryGetDeterministicValues(gift, source, GiftIdentityField.PID | GiftIdentityField.EC, true, out _, out _, out _));
        Assert.True(GiftIdentityEvidence.TryGetDeterministicValues(gift, source, GiftIdentityField.PID, true, out _, out ec, out _));
        Assert.Equal(source.EncryptionConstant, ec);
    }

    [Fact]
    public void RealGiftIdentityEvidenceFromBuiltinWC9Templates()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var cards = EncounterEvent.MGDB_G9.Where(g => g.IsEntity && !g.IsEgg).ToArray();
        Assert.NotEmpty(cards);
        int confirmed = 0;
        foreach (var kind in new[] { "EC", "FixedPID", "StarPID", "SquarePID", "FixedPair" })
        {
            bool useEC = kind is "EC" or "FixedPair";
            bool usePID = kind != "EC";
            var fields = useEC && usePID ? GiftIdentityField.PID | GiftIdentityField.EC :
                useEC ? GiftIdentityField.EC : GiftIdentityField.PID;
            var eligible = cards.Where(g => (!useEC || g.EncryptionConstant != 0) &&
                (!usePID || g.PIDType == (kind == "StarPID" ? ShinyType8.AlwaysStar :
                    kind == "SquarePID" ? ShinyType8.AlwaysSquare : ShinyType8.FixedValue))).ToArray();
            if (eligible.Length == 0)
            {
                System.Console.WriteLine($"GIFT_REAL_EVIDENCE {kind} templates=0 status=AbsentInPinnedDatabase");
                continue;
            }
            PK9? original = null;
            int attempted = 0;
            // Select a legal control independently using Core's card converter,
            // not the candidate diagnostic under test.
            foreach (var gift in eligible.Take(96))
            {
                attempted++;
                var pk = gift.ConvertToPKM(sav, EncounterCriteria.Unrestricted);
                pk.RefreshChecksum();
                var analysis = new LegalityAnalysis(pk);
                if (!analysis.Valid || analysis.EncounterOriginal is not WC9 matched ||
                    !gift.Data.SequenceEqual(matched.Data) || pk.IsEgg || pk.WasEgg || pk is IHomeTrack { HasTracker: true })
                    continue;
                if (useEC && pk.EncryptionConstant != gift.EncryptionConstant) continue;
                var source = RepairEntityClone.CopyDecoded(pk);
                // Flip both halves of PID identically, preserving shiny XOR.
                if (usePID) source.PID ^= 0x00010001u;
                if (useEC) source.EncryptionConstant ^= 1u;
                source.RefreshChecksum();
                if (new LegalityAnalysis(source).Valid) continue;
                original = pk;
                break;
            }
            Assert.NotNull(original);
            var damaged = RepairEntityClone.CopyDecoded(original!);
            if (usePID) damaged.PID ^= 0x00010001u;
            if (useEC) damaged.EncryptionConstant ^= 1u;
            damaged.RefreshChecksum();
            var snapshot = RepairSnapshot.Capture(damaged);
            var report = GiftIdentityEvidence.Inspect(damaged, fields, includeDerivedPid: true);
            Assert.True(report.FixedDomainComplete);
            Assert.Equal(report.TemplatesExamined, report.FixedTemplatesExamined + report.DerivedTemplatesExamined + report.VariableTemplatesSkipped);
            Assert.Contains(report.Candidates, c => c.PID == original!.PID && c.EC == original.EncryptionConstant &&
                (!usePID || c.PidEvidence == (kind == "StarPID" ? GiftPidEvidence.TrainerDerivedStar :
                    kind == "SquarePID" ? GiftPidEvidence.TrainerDerivedSquare : GiftPidEvidence.FixedValue)));
            Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(damaged)).Buffers);
            confirmed++;
            System.Console.WriteLine($"GIFT_REAL_EVIDENCE {kind} templates={eligible.Length} attempted={attempted} candidates={report.Candidates.Length} status=OriginalTupleFound");
        }
        Assert.True(confirmed > 0, "No real-card positive diagnostic fixture was verified.");
    }

    [Theory]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.Pt)]
    public void ClassicMethod1EvidenceMatchesIndependentSyntheticVector(GameVersion game)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var pk = EntityBlank.GetBlank(sav);
        pk.Species = (ushort)Species.Pikachu;
        pk.Version = game;
        // Independent constant vector: seed 12345678 -> 0B71C18B,
        // 84EA22A2, D98A7B6D, F4E023DC. Native Method1 low/high/IV/IV.
        pk.PID = 0x84EA0B71;
        uint packed = 0x598A | (0x74E0u << 15);
        var values = Enumerable.Range(0, 6).Select(i => (int)((packed >> (i * 5)) & 31)).ToArray();
        pk.SetIVs(values);
        pk.RefreshChecksum();
        Assert.Equal(packed, pk.GetIVs());
        Assert.Equal(pk.PID, pk.EncryptionConstant);
        var before = RepairSnapshot.Capture(pk);
        var report = ClassicRngEvidence.Inspect(pk);
        Assert.True(report.Eligible);
        Assert.True(report.Method1Compatible);
        Assert.Contains(0x12345678u, report.Method1OriginSeeds);
        Assert.True(MethodFinder.GetLCRNGMethod1Match(pk, out _));
        Assert.InRange(report.PidSeedCount, 1, LCRNG.MaxCountSeedsPID);
        Assert.Empty(before.Diff(RepairSnapshot.Capture(pk)).Buffers);

        // Perturb one IV, not PID; independent Core boolean is the oracle.
        pk.IV_HP ^= 1;
        pk.RefreshChecksum();
        before = RepairSnapshot.Capture(pk);
        report = ClassicRngEvidence.Inspect(pk);
        Assert.Equal(MethodFinder.GetLCRNGMethod1Match(pk, out _), report.Method1Compatible);
        Assert.DoesNotContain(0x12345678u, report.Method1OriginSeeds);
        Assert.Empty(before.Diff(RepairSnapshot.Capture(pk)).Buffers);
    }

    [Theory]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.Pt)]
    public void ClassicRngEvidenceOnPinnedNativeControl(GameVersion game)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var pk = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        pk.RefreshChecksum();
        Assert.True(new LegalityAnalysis(pk).Valid);
        var before = RepairSnapshot.Capture(pk);
        var report = ClassicRngEvidence.Inspect(pk);
        // Some fixed corpus specimens are hatched or otherwise excluded.
        if (report.Eligible)
        {
            Assert.True(report.InputLegal);
            Assert.Equal(MethodFinder.GetLCRNGMethod1Match(pk, out _), report.Method1Compatible);
            Assert.Equal(MethodFinder.Analyze(pk).Type, report.ObservedMethod);
        }
        else
            Assert.True(pk.IsEgg || pk.WasEgg || pk.Context != pk.Version.Context);
        Assert.Empty(before.Diff(RepairSnapshot.Capture(pk)).Buffers);
        System.Console.WriteLine($"CLASSIC_RNG_EVIDENCE {game} status={report.Status} legal={report.InputLegal} observed={report.ObservedMethod} pidSeeds={report.PidSeedCount} method1={report.Method1OriginSeeds.Length}");
    }

    [Fact]
    public void ClassicRngEvidenceRejectsModernEntitiesAndCancelledCalls()
    {
        Assert.False(ClassicRngEvidence.Inspect(new PK9 { Species = (ushort)Species.Pikachu }).Eligible);
        using var cts = new System.Threading.CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<System.OperationCanceledException>(() => ClassicRngEvidence.Inspect(new PK3(), cts.Token));
    }

    [Theory]
    [InlineData(GameVersion.E, PIDType.Method_1, 0x84EA0B71u, 0x598Au, 0x74E0u)]
    [InlineData(GameVersion.E, PIDType.Method_2, 0x84EA0B71u, 0x74E0u, 0x2684u)]
    [InlineData(GameVersion.E, PIDType.Method_3, 0xD98A0B71u, 0x74E0u, 0x2684u)]
    [InlineData(GameVersion.E, PIDType.Method_4, 0x84EA0B71u, 0x598Au, 0x2684u)]
    [InlineData(GameVersion.Pt, PIDType.Method_1, 0x84EA0B71u, 0x598Au, 0x74E0u)]
    [InlineData(GameVersion.Pt, PIDType.Method_2, 0x84EA0B71u, 0x74E0u, 0x2684u)]
    [InlineData(GameVersion.Pt, PIDType.Method_3, 0xD98A0B71u, 0x74E0u, 0x2684u)]
    [InlineData(GameVersion.Pt, PIDType.Method_4, 0x84EA0B71u, 0x598Au, 0x2684u)]
    public void ClassicMethodsMatchIndependentExhaustiveFirstStateOracle(GameVersion game, PIDType expected,
        uint pid, uint first, uint second)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var pk = EntityBlank.GetBlank(sav);
        pk.Species = (ushort)Species.Pikachu;
        pk.Version = game;
        pk.PID = pid;
        uint packed = first | (second << 15);
        pk.SetIVs(Enumerable.Range(0, 6).Select(i => (int)((packed >> (5 * i)) & 31)).ToArray());
        pk.RefreshChecksum();
        Assert.Equal(packed, pk.GetIVs());
        var snapshot = RepairSnapshot.Capture(pk);
        var report = ClassicRngEvidence.Inspect(pk);
        Assert.True(report.Eligible);
        Assert.Equal(4, report.ClassicMethods.Length);
        Assert.Contains(0x12345678u, report.ClassicMethods.Single(m => m.Method == expected).OriginSeeds);

        // Independent oracle: exhaust every unobserved lower half of the
        // first state. Do not reuse LCRNG or reversal helpers in this test.
        static uint Next(uint s) => unchecked(s * 0x41C64E6Du + 0x6073u);
        static uint Prev(uint s) => unchecked(s * 0xEEB9EB65u + 0x0A3561A1u);
        foreach (var method in report.ClassicMethods)
        {
            var oracle = new System.Collections.Generic.List<uint>();
            int pidCount = 0;
            for (uint unknown = 0; unknown <= 0xFFFF; unknown++)
            {
                uint a = (pid << 16) | unknown;
                uint b = Next(a);
                uint c = Next(b);
                uint d = Next(c);
                uint e = Next(d);
                uint high = method.Method == PIDType.Method_3 ? c : b;
                if ((high >> 16) != (pid >> 16)) continue;
                pidCount++;
                uint ivA = method.Method is PIDType.Method_2 or PIDType.Method_3 ? d : c;
                uint ivB = method.Method == PIDType.Method_1 ? d : e;
                if (((ivA >> 16) & 0x7FFF) == first && ((ivB >> 16) & 0x7FFF) == second)
                    oracle.Add(Prev(a));
            }
            Assert.Equal(pidCount, method.PidSeedCount);
            Assert.Equal(oracle.OrderBy(z => z).ToArray(), method.OriginSeeds);
        }
        Assert.Equal(report.Method1OriginSeeds, report.ClassicMethods[0].OriginSeeds);
        Assert.Equal(MethodFinder.GetLCRNGMethod1Match(pk, out _), report.Method1Compatible);
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(pk)).Buffers);
        System.Console.WriteLine($"CLASSIC_METHOD_VECTOR {game}/{expected} matches={string.Join(",", report.ClassicMethods.Where(m => m.Compatible).Select(m => m.Method))}");
    }

    [Fact]
    public void RejectsIncompleteTransactionWithoutMutatingInput()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        var input = NativeRepairFixture.Create(sav);
        input.Ability = 0;
        input.SetEVs([255, 255, 255, 255, 255, 255]);
        input.Ball = 0;
        input.RefreshChecksum();
        var bytes = input.Data.ToArray();
        Assert.Null(CombinedLocalRepair.TryRepair(input));
        Assert.Equal(bytes, input.Data.ToArray());
    }
}
