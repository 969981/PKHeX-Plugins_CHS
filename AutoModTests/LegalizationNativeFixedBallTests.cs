using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;
using Xunit.Abstractions;
using System.Collections.Generic;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationNativeFixedBallTests(ITestOutputHelper output)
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

    // Discovery only: do not select a historical ball from compatible candidates.
    // The known synthetic baseline is an oracle for the audit, never a production input.
    [Theory]
    [InlineData(GameVersion.BD)]
    [InlineData(GameVersion.GP)]
    [InlineData(GameVersion.PLA)]
    [InlineData(GameVersion.SL)]
    [InlineData(GameVersion.US)]
    [InlineData(GameVersion.X)]
    [InlineData(GameVersion.ZA)]
    public void AuditBallOnlyIdentityPreservation(GameVersion game)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        TrainerSettings.Register(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        original.RefreshChecksum();
        var originalAnalysis = new LegalityAnalysis(original);
        Assert.True(originalAnalysis.Valid, originalAnalysis.Report());
        var input = RepairEntityClone.CopyDecoded(original);
        input.Ball = 0;
        input.RefreshChecksum();
        Assert.False(new LegalityAnalysis(input).Valid);
        var snapshot = RepairSnapshot.Capture(input);
        var compatible = new List<int>();
        var sameEncounter = new List<int>();
        int maxBall = System.Math.Min((int)input.MaxBallID, byte.MaxValue);
        for (int ball = 1; ball <= maxBall; ball++)
        {
            var candidate = RepairEntityClone.CopyDecoded(input);
            candidate.Ball = (byte)ball;
            if (candidate.Ball != ball) continue;
            candidate.RefreshChecksum();
            var analysis = new LegalityAnalysis(candidate);
            if (!analysis.Valid) continue;
            Assert.Equal(input.PID, candidate.PID);
            Assert.Equal(input.EncryptionConstant, candidate.EncryptionConstant);
            var delta = snapshot.Diff(RepairSnapshot.Capture(candidate));
            Assert.Equal(new[] { "Ball" }, delta.IdentityFields);
            Assert.All(delta.Fields, change => Assert.Contains(change.Name, new[] { "Ball", "ChecksumValid" }));
            compatible.Add(ball);
            if (Equals(originalAnalysis.EncounterOriginal, analysis.EncounterOriginal))
                sameEncounter.Add(ball);
            if (ball == original.Ball)
                Assert.Equal(original.Data.ToArray(), candidate.Data.ToArray());
        }
        Assert.Contains((int)original.Ball, compatible);

        var recovered = NativeFixedBallRepair.TryRepairMissingGiftBall(input, new LegalityAnalysis(input));
        if (game is GameVersion.GP or GameVersion.US or GameVersion.X or GameVersion.SL)
        {
            Assert.Single(compatible);
            Assert.NotNull(recovered);
            Assert.Equal(original.Data.ToArray(), recovered!.Data.ToArray());
            APILegality.Timeout = 0;
            var result = sav.LegalizeWithTrashAndTerminator(input, out var path, new LegalityAnalysis(input));
            Assert.Equal(RepairPath.FixedBall, path);
            Assert.Equal(original.Data.ToArray(), result.Data.ToArray());
            var localOnly = sav.LegalizeWithTrashAndTerminator(input, RepairRegenerationPolicy.LocalOnly);
            Assert.Equal(original.Data.ToArray(), localOnly.Data.ToArray());
        }
        else
        {
            Assert.True(compatible.Count > 1);
            Assert.Null(recovered);
        }

        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);
        output.WriteLine($"BALL_ONLY_AUDIT {game} original={original.Ball} compatible=[{string.Join(",", compatible)}] sameKnownEncounter=[{string.Join(",", sameEncounter)}]");
    }

    // A known fixture is a research oracle, not evidence that a compatible
    // candidate is the actual historical origin of an arbitrary damaged input.
    [Theory]
    [InlineData(GameVersion.B)]
    [InlineData(GameVersion.BD)]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.GP)]
    [InlineData(GameVersion.PLA)]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.SL)]
    [InlineData(GameVersion.ZA)]
    public void AuditVersionOnlyIdentityPreservation(GameVersion game)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        TrainerSettings.Register(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        original.RefreshChecksum();
        var originalAnalysis = new LegalityAnalysis(original);
        Assert.True(originalAnalysis.Valid, originalAnalysis.Report());
        var input = RepairEntityClone.CopyDecoded(original);
        input.Version = GameVersion.Any;
        input.RefreshChecksum();
        Assert.False(new LegalityAnalysis(input).Valid);
        var snapshot = RepairSnapshot.Capture(input);
        var compatible = new List<string>();
        var sameEncounter = new List<string>();
        var seen = new HashSet<GameVersion>();
        foreach (var version in System.Enum.GetValues<GameVersion>())
        {
            if (!seen.Add(version) || !version.IsValidSavedVersion() || version.Context != input.Context)
                continue;
            var candidate = RepairEntityClone.CopyDecoded(input);
            candidate.Version = version;
            if (candidate.Version != version) continue;
            candidate.RefreshChecksum();
            var analysis = new LegalityAnalysis(candidate);
            if (!analysis.Valid) continue;
            Assert.Equal(input.PID, candidate.PID);
            Assert.Equal(input.EncryptionConstant, candidate.EncryptionConstant);
            var delta = snapshot.Diff(RepairSnapshot.Capture(candidate));
            Assert.Equal(new[] { "Version" }, delta.IdentityFields);
            Assert.All(delta.Fields, change => Assert.Contains(change.Name, new[] { "Version", "ChecksumValid" }));
            compatible.Add(version.ToString());
            if (Equals(originalAnalysis.EncounterOriginal, analysis.EncounterOriginal))
                sameEncounter.Add(version.ToString());
            if (version == original.Version)
                Assert.Equal(original.Data.ToArray(), candidate.Data.ToArray());
        }
        Assert.Contains(original.Version.ToString(), compatible);
        var repaired = NativeOriginVersionRepair.TryRepair(input, new LegalityAnalysis(input));
        if (game is GameVersion.PLA or GameVersion.ZA)
        {
            Assert.Single(compatible);
            Assert.NotNull(repaired);
            Assert.Equal(original.Data.ToArray(), repaired!.Data.ToArray());
            APILegality.Timeout = 0;
            var result = sav.LegalizeWithTrashAndTerminator(input, out var path, new LegalityAnalysis(input));
            Assert.Equal(RepairPath.OriginVersion, path);
            Assert.Equal(original.Data.ToArray(), result.Data.ToArray());
        }
        else
        {
            Assert.True(compatible.Count > 1);
            Assert.Null(repaired);
        }
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);
        output.WriteLine($"VERSION_ONLY_AUDIT {game} original={original.Version} compatible=[{string.Join(",", compatible)}] sameKnownEncounter=[{string.Join(",", sameEncounter)}]");
    }

    [Fact]
    public void AuditWc9HpIvOnlyIdentityPreservation()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        var sav = BlankSaveFile.Get(GameVersion.SL, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        TrainerSettings.Register(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.SL));
        original.RefreshChecksum();
        var originalAnalysis = new LegalityAnalysis(original);
        Assert.True(originalAnalysis.Valid, originalAnalysis.Report());
        var input = RepairEntityClone.CopyDecoded(original);
        input.IV_HP = input.IV_HP == 0 ? 31 : 0;
        input.RefreshChecksum();
        Assert.False(new LegalityAnalysis(input).Valid);
        var snapshot = RepairSnapshot.Capture(input);
        var compatible = new List<int>();
        var sameEncounter = new List<int>();
        for (int iv = 0; iv <= 31; iv++)
        {
            var candidate = RepairEntityClone.CopyDecoded(input);
            candidate.IV_HP = iv;
            if (candidate.IV_HP != iv) continue;
            candidate.RefreshChecksum();
            var analysis = new LegalityAnalysis(candidate);
            if (!analysis.Valid) continue;
            Assert.Equal(input.PID, candidate.PID);
            Assert.Equal(input.EncryptionConstant, candidate.EncryptionConstant);
            var delta = snapshot.Diff(RepairSnapshot.Capture(candidate));
            Assert.Empty(delta.IdentityFields);
            Assert.All(delta.Fields, change => Assert.Contains(change.Name, new[] { "IVs", "ChecksumValid" }));
            compatible.Add(iv);
            if (Equals(originalAnalysis.EncounterOriginal, analysis.EncounterOriginal))
                sameEncounter.Add(iv);
            if (iv == original.IV_HP)
                Assert.Equal(original.Data.ToArray(), candidate.Data.ToArray());
        }
        Assert.Contains(original.IV_HP, compatible);
        Assert.Single(compatible);
        var recovered = MatchedGiftIvRepair.TryRepair(input, new LegalityAnalysis(input));
        Assert.NotNull(recovered);
        Assert.Equal(original.Data.ToArray(), recovered!.Data.ToArray());
        APILegality.Timeout = 0;
        var result = sav.LegalizeWithTrashAndTerminator(input, out var path, new LegalityAnalysis(input));
        Assert.Equal(RepairPath.MatchedGiftIV, path);
        Assert.Equal(original.Data.ToArray(), result.Data.ToArray());
        Assert.Null(MatchedGiftIvRepair.TryRepair(original, originalAnalysis));
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);
        output.WriteLine($"WC9_IV_HP_AUDIT original={original.IV_HP} damaged={input.IV_HP} compatible=[{string.Join(",", compatible)}] sameKnownEncounter=[{string.Join(",", sameEncounter)}]");
    }

    [Fact]
    public void AuditEmeraldMetLocationOnlyIdentityPreservation()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        var sav = BlankSaveFile.Get(GameVersion.E, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        TrainerSettings.Register(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.E));
        original.RefreshChecksum();
        var originalAnalysis = new LegalityAnalysis(original);
        Assert.True(originalAnalysis.Valid, originalAnalysis.Report());
        Assert.IsType<PK3>(original);
        var input = RepairEntityClone.CopyDecoded(original);
        input.MetLocation = ushort.MaxValue;
        input.RefreshChecksum();
        Assert.False(new LegalityAnalysis(input).Valid);
        var snapshot = RepairSnapshot.Capture(input);
        var compatible = new List<string>();
        var sameEncounter = new List<int>();
        // PK3 stores the met location in one byte. The known baseline is
        // an offline oracle only; never infer history from legality alone.
        for (int location = 0; location <= byte.MaxValue; location++)
        {
            var candidate = RepairEntityClone.CopyDecoded(input);
            candidate.MetLocation = (ushort)location;
            if (candidate.MetLocation != location) continue;
            candidate.RefreshChecksum();
            var analysis = new LegalityAnalysis(candidate);
            if (!analysis.Valid) continue;
            Assert.Equal(input.PID, candidate.PID);
            Assert.Equal(input.EncryptionConstant, candidate.EncryptionConstant);
            var delta = snapshot.Diff(RepairSnapshot.Capture(candidate));
            Assert.Equal(new[] { "MetLocation" }, delta.IdentityFields);
            Assert.All(delta.Fields, change => Assert.Contains(change.Name, new[] { "MetLocation", "ChecksumValid" }));
            compatible.Add($"{location}:{analysis.EncounterOriginal.GetType().Name}");
            if (Equals(originalAnalysis.EncounterOriginal, analysis.EncounterOriginal))
                sameEncounter.Add(location);
            if (location == original.MetLocation)
                Assert.Equal(original.Data.ToArray(), candidate.Data.ToArray());
        }
        Assert.Contains((int)original.MetLocation, sameEncounter);
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);
        output.WriteLine($"EMERALD_MET_ONLY_AUDIT original={original.MetLocation} damaged={input.MetLocation} originalMatch={originalAnalysis.EncounterOriginal.GetType().Name} compatible=[{string.Join(",", compatible)}] sameKnownEncounter=[{string.Join(",", sameEncounter)}]");
    }

    [Theory]
    [InlineData(GameVersion.BD, (int)RepairDiagnosticField.Ball, 24)]
    [InlineData(GameVersion.PLA, (int)RepairDiagnosticField.Ball, 9)]
    [InlineData(GameVersion.ZA, (int)RepairDiagnosticField.Ball, 25)]
    [InlineData(GameVersion.B, (int)RepairDiagnosticField.OriginVersion, 4)]
    [InlineData(GameVersion.BD, (int)RepairDiagnosticField.OriginVersion, 2)]
    [InlineData(GameVersion.E, (int)RepairDiagnosticField.OriginVersion, 5)]
    [InlineData(GameVersion.GP, (int)RepairDiagnosticField.OriginVersion, 2)]
    [InlineData(GameVersion.Pt, (int)RepairDiagnosticField.OriginVersion, 3)]
    [InlineData(GameVersion.SL, (int)RepairDiagnosticField.OriginVersion, 2)]
    [InlineData(GameVersion.E, (int)RepairDiagnosticField.MetLocation, 200)]
    public void AuditAmbiguousCandidateReport(GameVersion game, int fieldId, int expectedCount)
    {
        var field = (RepairDiagnosticField)fieldId;
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        TrainerSettings.Register(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        original.RefreshChecksum();
        Assert.True(new LegalityAnalysis(original).Valid);
        var input = RepairEntityClone.CopyDecoded(original);
        int originalValue;
        switch (field)
        {
            case RepairDiagnosticField.Ball:
                originalValue = original.Ball;
                input.Ball = 0;
                break;
            case RepairDiagnosticField.OriginVersion:
                originalValue = (int)original.Version;
                input.Version = GameVersion.Any;
                break;
            default:
                originalValue = original.MetLocation;
                input.MetLocation = ushort.MaxValue;
                break;
        }
        input.RefreshChecksum();
        Assert.False(new LegalityAnalysis(input).Valid);
        var snapshot = RepairSnapshot.Capture(input);
        var report = RepairAmbiguityDiagnostic.Inspect(input, field);
        Assert.True(report.Eligible);
        Assert.True(report.Complete);
        Assert.Equal("Ambiguous", report.Status);
        Assert.True(report.Candidates.Length > 1);
        if (expectedCount >= 0) Assert.Equal(expectedCount, report.Candidates.Length);
        Assert.Contains(report.Candidates, x => x.Value == originalValue);
        Assert.All(report.Candidates, x => Assert.False(string.IsNullOrEmpty(x.EncounterType)));
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);
        Assert.Equal("NotEligible", RepairAmbiguityDiagnostic.Inspect(original, field).Status);
        // The known fixture value simulates an explicit external choice.
        // It is never inferred from the compatible candidate order.
        var preview = report.GetPreviewOrder();
        var preferred = report.GetPreviewOrder(originalValue);
        Assert.Equal(report.Candidates.Length, preview.Length);
        Assert.Equal(originalValue, preferred[0].Value);
        for (int i = 1; i < preview.Length; i++)
            Assert.True(preview[i - 1].Value < preview[i].Value);
        Assert.Equal("Ambiguous", report.Status);
        var localOnly = sav.LegalizeWithTrashAndTerminator(input, out var localPath,
            new LegalityAnalysis(input), policy: RepairRegenerationPolicy.LocalOnly);
        Assert.NotEqual(RepairPath.Regeneration, localPath);
        Assert.Same(input, localOnly);
        Assert.Equal(RepairPath.Unrepaired, localPath);
        var batch = new List<PKM> { input, original };
        Assert.Equal(0, sav.LegalizeAll(batch, RepairRegenerationPolicy.LocalOnly));
        Assert.Same(input, batch[0]);
        Assert.Same(original, batch[1]);
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);

        var chosen = RepairAmbiguityDiagnostic.TryCreateSelected(input, field, originalValue);
        Assert.NotNull(chosen);
        Assert.Equal(original.Data.ToArray(), chosen!.Data.ToArray());
        Assert.NotSame(input, chosen);
        var changes = RepairChangeReport.Compare(input, chosen!);
        var fieldChange = Assert.Single(changes.Fields);
        Assert.Equal(field == RepairDiagnosticField.OriginVersion ? "Version" : field.ToString(), fieldChange.Field);
        Assert.True(fieldChange.Identity);
        Assert.True(changes.IdentityChanged);
        Assert.Contains(changes.Buffers, z => z.Buffer == "Data" && z.ChangedByteCount > 0);
        var unchanged = RepairChangeReport.Compare(input, input);
        Assert.Empty(unchanged.Fields);
        Assert.Empty(unchanged.Buffers);
        Assert.False(unchanged.IdentityChanged);

        Assert.Null(RepairAmbiguityDiagnostic.TryCreateSelected(input, field, -1));
        Assert.Null(RepairAmbiguityDiagnostic.TryCreateSelected(original, field, originalValue));
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);
        output.WriteLine($"AMBIGUITY_AUDIT {game} {field} status={report.Status} attempted={report.Attempted} candidates={report.Candidates.Length}");
    }
}
