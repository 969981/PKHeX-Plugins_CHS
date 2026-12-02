using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests;

/// <summary>
/// Characterization of the production one-click repair API, not a target success-rate assertion.
/// Invalid input which remains invalid is measured; unsafe replacement or mutation is a test failure.
/// </summary>
[Collection(GlobalStateTestCollection.Name)]
public sealed class LegalizationRepairBaselineTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(GameVersion.RD, "Pikachu")]
    [InlineData(GameVersion.GD, "Pikachu")]
    [InlineData(GameVersion.E, "Zigzagoon")]
    [InlineData(GameVersion.Pt, "Shinx")]
    [InlineData(GameVersion.B, "Patrat")]
    [InlineData(GameVersion.X, "Pikachu")]
    [InlineData(GameVersion.US, "Pikachu")]
    [InlineData(GameVersion.GP, "Pikachu")]
    [InlineData(GameVersion.SW, "Pikachu")]
    [InlineData(GameVersion.BD, "Pikachu")]
    [InlineData(GameVersion.PLA, "Pikachu")]
    [InlineData(GameVersion.SL, "Pikachu")]
    [InlineData(GameVersion.ZA, "Pikachu")]
    public void MeasureOneClickRepair(GameVersion game, string species)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        TrainerSettings.Register(sav);

        // Fixture generation and repair use intentionally different settings.
        // Do not require perfect IVs or use the user-facing repair budget for fixture setup.
        APILegality.EnableDevMode = true; // CI Core compatibility is validated by separate source/fallback builds.
        APILegality.UseTrainerData = false;
        APILegality.MatchRequestedBuild = false;
        APILegality.ForceLevel100for50 = false;
        APILegality.GameVersionPriority = GameVersionPriorityType.NativeOnly;
        APILegality.Timeout = 30;
        var set = new RegenTemplate(new ShowdownSet(species), sav.Generation) { Level = 100 };
        bool random = Environment.GetEnvironmentVariable("CHS_REPAIR_RANDOM") == "1";
        var fixedFixture = random ? null : FixedRepairCorpus.Get(game);
        PKM baseline;
        string fixtureMethod;
        string fixtureStatus;
        if (fixedFixture is not null)
        {
            baseline = FixedRepairCorpus.Load(sav, fixedFixture);
            fixtureMethod = "FixedCorpusV1";
            fixtureStatus = "Pinned";
        }
        else
        {
            var generated = sav.GetLegalFromSet(set);
            baseline = generated.Created;
            fixtureMethod = "ALM";
            fixtureStatus = generated.Status.ToString();
            var generatedAnalysis = new LegalityAnalysis(baseline);
            if (generated.Status != LegalizationResult.Regenerated || !generatedAnalysis.Valid || baseline.Species != set.Species)
            {
                var native = TryCreateCoreFixture(sav, set.Species);
                if (native != null)
                {
                    baseline = native;
                    fixtureMethod = "CoreEncounter";
                }
            }
        }
        var initial = new LegalityAnalysis(baseline);
        var records = new List<RepairRow>();
        var expectedSpecies = set.Species;
        bool fixtureValid = (fixedFixture is not null || fixtureMethod == "CoreEncounter" || fixtureStatus == nameof(LegalizationResult.Regenerated)) && initial.Valid &&
                            baseline.Species == expectedSpecies && !baseline.IsEgg;
        if (!fixtureValid)
        {
            Publish(game, new(game.ToString(), species, fixtureStatus, false,
                initial.Report(), null, records));
            Assert.True(fixtureValid, $"No legal fixture: {game}/{species}: {fixtureStatus} {initial.Report()}");
            return;
        }

        // Mirror the relevant shipping PluginSettings defaults; no user trainer folder
        // is loaded in CI. The registered synthetic trainer is the only intended fixture.
        APILegality.UseTrainerData = true;
        APILegality.AllowTrainerOverride = true;
        APILegality.ForceSpecifiedBall = true;
        APILegality.SetAllLegalRibbons = true;
        APILegality.SetBattleVersion = true;
        APILegality.MatchRequestedBuild = true;
        APILegality.MatchRequestedEVs = true;
        APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.AllowMintAdjusted;
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.StrictRequestedIVs;
        APILegality.GameVersionPriority = GameVersionPriorityType.NewestFirst;
        APILegality.UseCompetitiveMarkings = true;
        APILegality.ForceLevel100for50 = true;
        APILegality.Timeout = 15;
        var canonical = RepairEntityClone.CopyDecoded(baseline);
        canonical.RefreshChecksum();
        var referenceSnapshot = RepairSnapshot.Capture(canonical);
        var baselineBytes = baseline.Data.ToArray();
        var baselineNickname = baseline.NicknameTrash.ToArray();
        var baselineOT = baseline.OriginalTrainerTrash.ToArray();
        var baselineHT = baseline.HandlingTrainerTrash.ToArray();
        var unsafeCases = new List<string>();
        var historicalInputs = new List<string>();
        var pairedChanges = new List<string>();
        int rowIndex = 0;
        void Measure(string fault, Action<PKM> mutate)
        {
            int index = rowIndex++;
            var input = RepairEntityClone.CopyDecoded(baseline);
            string beforeReport = "";
            byte[] bytes = [];
            RepairSnapshot? inputSnapshot = null;
            var timer = new Stopwatch();
            try
            {
                mutate(input);
                input.RefreshChecksum();
                var before = new LegalityAnalysis(input);
                beforeReport = before.Report();
                bytes = input.Data.ToArray();
                if (fixedFixture is not null && fixedFixture.Outcomes[index] != 'N')
                    historicalInputs.Add(fault + ":" + Convert.ToBase64String(bytes));
                if (before.Valid && fault != "control")
                {
                    records.Add(new(fault, "NotInvalid", 0, beforeReport, null, [], true, Convert.ToBase64String(bytes),
                        RepairEncounterDiagnostic.Capture(input, before)));
                    return;
                }
                inputSnapshot = RepairSnapshot.Capture(input);
                timer.Start();
                RepairTrainerTransition? trainerTransition = null;
                var result = sav.LegalizeWithTrashAndTerminator(input, out var repairPath, before, x => trainerTransition = x);
                timer.Stop();
                var after = new LegalityAnalysis(result);
                bool unchanged = inputSnapshot.Diff(RepairSnapshot.Capture(input)).Buffers.Length == 0;
                var resultSnapshot = RepairSnapshot.Capture(result);
                var repairDelta = inputSnapshot.Diff(resultSnapshot);
                var referenceDelta = RepairSnapshot.Capture(baseline).Diff(resultSnapshot);
                var injectedDelta = referenceSnapshot.Diff(inputSnapshot);
                var collateral = RepairCollateral.Compare(injectedDelta, repairDelta);
                bool invariant = result.Species == input.Species && result.Form == input.Form &&
                                 result.IsShiny == input.IsShiny && result.IsEgg == input.IsEgg;
                var changes = Changes(baseline, result);
                string status = before.Valid ? after.Valid && ReferenceEquals(result, input) ? "AlreadyLegal" : "ControlChanged"
                    : after.Valid ? "Repaired" : ReferenceEquals(result, input) ? "Unrepaired" : "InvalidReplacement";
                if (repairPath == RepairPath.Regeneration && (trainerTransition is null || !trainerTransition.FinalValid))
                    unsafeCases.Add(fault + ": missing accepted regeneration audit");
                // Pin the known Emerald regression only for the immutable fixture;
                // do not force a particular repair path or any historical origin.
                if (fixedFixture is not null && game == GameVersion.E && fault == "met-location")
                {
                    if (status != "Repaired" ||
                        !RepairTrainerState.Capture(input).Equals(RepairTrainerState.Capture(result)))
                        unsafeCases.Add(fault + ": fixed Emerald trainer preservation regression");
                }
                if (!unchanged || !invariant || status is "ControlChanged" or "InvalidReplacement")
                    unsafeCases.Add(fault + ": " + status);
                records.Add(new(fault, status, timer.ElapsedMilliseconds, beforeReport, after.Report(),
                    changes, unchanged, Convert.ToBase64String(bytes),
                    RepairEncounterDiagnostic.Capture(input, before), RepairEncounterDiagnostic.Capture(result, after),
                    repairDelta, referenceDelta, injectedDelta, collateral, repairPath.ToString(),
                    fault == "origin-version" ? OriginVersionProbe.Inspect(input) : null,
                    trainerTransition));
            }
            catch (Exception ex)
            {
                timer.Stop();
                bool unchanged = inputSnapshot is not null
                    ? inputSnapshot.Diff(RepairSnapshot.Capture(input)).Buffers.Length == 0
                    : bytes.Length == 0 || bytes.SequenceEqual(input.Data.ToArray());
                unsafeCases.Add(fault + ": exception " + ex.GetType().Name + (unchanged ? "" : " (source mutated)"));
                records.Add(new(fault, "Exception", timer.ElapsedMilliseconds, beforeReport,
                    ex.GetType().Name + ": " + ex.Message, [], unchanged,
                    bytes.Length == 0 ? null : Convert.ToBase64String(bytes)));
            }
        }

        Measure("control", _ => { });
        Measure("move1-zero", pk => pk.Move1 = 0);
        Measure("move-pp", pk => pk.Move1_PP = 255);
        Measure("ev-total", pk =>
        {
            pk.EV_HP = 255; pk.EV_ATK = 255; pk.EV_DEF = 255;
            pk.EV_SPE = 255; pk.EV_SPA = 255; pk.EV_SPD = 255;
        });
        if (baseline.Format >= 3)
        {
            Measure("met-location", pk => pk.MetLocation = ushort.MaxValue);
            Measure("met-level", pk => pk.MetLevel = 0);
            Measure("ball", pk => pk.Ball = 0);
            Measure("ability", pk => pk.Ability = 0);
            Measure("pid", pk => pk.PID ^= 0x00010000u);
            Measure("iv-hp", pk => pk.IV_HP = pk.IV_HP == 0 ? 31 : 0);
            Measure("origin-version", pk => pk.Version = GameVersion.Any);
        }
        if (baseline.Format >= 6)
            Measure("relearn-move", pk => pk.RelearnMove1 = 1);
        if (baseline.Format >= 8)
            Measure("trash-terminator", pk =>
            {
                var trash = pk.OriginalTrainerTrash;
                if (trash.Length >= 2) { trash[^2] = 0x12; trash[^1] = 0x34; }
            });
        if (!baselineBytes.SequenceEqual(baseline.Data.ToArray()) ||
            !baselineNickname.SequenceEqual(baseline.NicknameTrash.ToArray()) ||
            !baselineOT.SequenceEqual(baseline.OriginalTrainerTrash.ToArray()) ||
            !baselineHT.SequenceEqual(baseline.HandlingTrainerTrash.ToArray()))
            unsafeCases.Add("fixture was mutated");
        Publish(game, new(game.ToString(), species, fixtureStatus, true,
            initial.Report(), Convert.ToBase64String(baselineBytes), records, fixtureMethod,
            Convert.ToBase64String(baselineNickname), Convert.ToBase64String(baselineOT),
            Convert.ToBase64String(baselineHT)));
        Assert.Contains(records, x => x.Status == "AlreadyLegal");
        Assert.Empty(unsafeCases);
        if (fixedFixture is not null)
        {
            Assert.Equal(fixedFixture.Outcomes.Length, rowIndex);
            Assert.Equal(rowIndex, records.Count);
            var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", historicalInputs))));
            Assert.Equal(fixedFixture.InputDigest, digest);
            for (int i = 0; i < records.Count; i++)
            {
                var previous = FixedRepairCorpus.Status(fixedFixture.Outcomes[i]);
                if (previous != records[i].Status)
                    pairedChanges.Add($"{records[i].Fault}: {previous} -> {records[i].Status}");
            }
            output.WriteLine($"FIXED_REPLAY {game} digest={digest} changes={pairedChanges.Count}");
            foreach (var change in pairedChanges) output.WriteLine(change);
        }
    }

    // LEG-V2-032: immutable failure fixtures, one-field compatibility only.
    // The known synthetic baseline is an oracle, never the candidate source.
    [Theory]
    [InlineData(GameVersion.Pt, "met-location")]
    [InlineData(GameVersion.B, "met-location")]
    [InlineData(GameVersion.BD, "met-location")]
    [InlineData(GameVersion.X, "met-location")]
    [InlineData(GameVersion.X, "met-level")]
    [InlineData(GameVersion.X, "origin-version")]
    [InlineData(GameVersion.US, "met-location")]
    [InlineData(GameVersion.US, "met-level")]
    [InlineData(GameVersion.US, "origin-version")]
    [InlineData(GameVersion.GP, "met-location")]
    [InlineData(GameVersion.GP, "met-level")]
    [InlineData(GameVersion.SW, "met-location")]
    [InlineData(GameVersion.SW, "met-level")]
    [InlineData(GameVersion.SL, "met-location")]
    [InlineData(GameVersion.SL, "met-level")]
    public void AuditRemainingMetadataCandidates(GameVersion game, string fault)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        original.RefreshChecksum();
        Assert.True(new LegalityAnalysis(original).Valid);
        var source = RepairEntityClone.CopyDecoded(original);
        int oracle;
        string field;
        IEnumerable<int> domain;
        switch (fault)
        {
            case "met-location":
                oracle = original.MetLocation;
                field = "MetLocation";
                source.MetLocation = ushort.MaxValue;
                domain = GameInfo.GetLocationList(source.Version, source.Context, egg: false)
                    .Select(z => z.Value).Where(z => z >= 0 && z <= ushort.MaxValue);
                break;
            case "met-level":
                oracle = original.MetLevel;
                field = "MetLevel";
                source.MetLevel = 0;
                domain = Enumerable.Range(1, 100);
                break;
            case "origin-version":
                oracle = (int)original.Version;
                field = "Version";
                source.Version = GameVersion.Any;
                domain = Enum.GetValues<GameVersion>()
                    .Where(z => z.IsValidSavedVersion() && z.Context == source.Context)
                    .Select(z => (int)z);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(fault));
        }
        source.RefreshChecksum();
        Assert.False(new LegalityAnalysis(source).Valid);
        var before = RepairSnapshot.Capture(source);
        var candidates = new List<int>();
        var values = domain.Distinct().OrderBy(z => z).ToArray();
        var timer = Stopwatch.StartNew();
        int attempted = 0;
        foreach (var value in values)
        {
            if (timer.Elapsed.TotalSeconds >= 20)
                break;
            attempted++;
            var copy = RepairEntityClone.CopyDecoded(source);
            bool stored;
            switch (fault)
            {
                case "met-location": copy.MetLocation = (ushort)value; stored = copy.MetLocation == value; break;
                case "met-level": copy.MetLevel = (byte)value; stored = copy.MetLevel == value; break;
                default: copy.Version = (GameVersion)value; stored = (int)copy.Version == value; break;
            }
            if (!stored) continue;
            copy.RefreshChecksum();
            var analysis = new LegalityAnalysis(copy);
            if (!analysis.Valid) continue;
            var delta = RepairChangeReport.Compare(source, copy);
            Assert.Contains(delta.Fields, z => z.Field == field);
            Assert.All(delta.Fields, z => Assert.True(z.Field == field || z.Field == "ChecksumValid", z.Field));
            Assert.Equal(source.PID, copy.PID);
            Assert.Equal(source.EncryptionConstant, copy.EncryptionConstant);
            Assert.Equal(source.OriginalTrainerName, copy.OriginalTrainerName);
            Assert.Equal(source.ID32, copy.ID32);
            Assert.True(source.WasEgg ? analysis.EncounterOriginal is IEncounterEgg : analysis.EncounterOriginal is MysteryGift);
            candidates.Add(value);
        }
        Assert.Empty(before.Diff(RepairSnapshot.Capture(source)).Buffers);
        // Known input mutation is reversible, even if the candidate domain was incomplete.
        var oracleCopy = RepairEntityClone.CopyDecoded(source);
        switch (fault)
        {
            case "met-location": oracleCopy.MetLocation = (ushort)oracle; break;
            case "met-level": oracleCopy.MetLevel = (byte)oracle; break;
            default: oracleCopy.Version = (GameVersion)oracle; break;
        }
        oracleCopy.RefreshChecksum();
        Assert.True(new LegalityAnalysis(oracleCopy).Valid);
        bool complete = attempted == values.Length;
        output.WriteLine($"METADATA_CANDIDATES {game}/{fault} domain={values.Length} attempted={attempted} complete={complete} oracleInDomain={values.Contains(oracle)} oracleCompatible={candidates.Contains(oracle)} candidates={candidates.Count} values={string.Join(",", candidates)}");
        if (complete && values.Contains(oracle))
            Assert.Contains(oracle, candidates);
    }

    [Theory]
    [InlineData(GameVersion.X, 10)]
    [InlineData(GameVersion.US, 10)]
    [InlineData(GameVersion.GP, 10)]
    [InlineData(GameVersion.SW, 5)]
    [InlineData(GameVersion.SL, 25)]
    public void NativeGiftMetLevelRepairRestoresExactFixture(GameVersion game, int expected)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        TrainerSettings.Register(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        original.RefreshChecksum();
        var legal = new LegalityAnalysis(original);
        Assert.True(legal.Valid);
        Assert.IsAssignableFrom<MysteryGift>(legal.EncounterOriginal);
        Assert.Equal(expected, (int)original.MetLevel);
        Assert.Null(NativeGiftMetLevelRepair.TryRepair(original, legal));
        var input = RepairEntityClone.CopyDecoded(original);
        input.MetLevel = 0;
        input.RefreshChecksum();
        var before = new LegalityAnalysis(input);
        Assert.False(before.Valid);
        var snapshot = RepairSnapshot.Capture(input);
        var direct = NativeGiftMetLevelRepair.TryRepair(input, before);
        Assert.NotNull(direct);
        Assert.Equal(original.Data.ToArray(), direct!.Data.ToArray());
        APILegality.Timeout = 0;
        var result = sav.LegalizeWithTrashAndTerminator(input, RepairRegenerationPolicy.LocalOnly, out var path, before);
        Assert.Equal(RepairPath.GiftMetLevel, path);
        Assert.Equal(original.Data.ToArray(), result.Data.ToArray());
        Assert.True(new LegalityAnalysis(result).Valid);
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);
        var delta = RepairChangeReport.Compare(input, result);
        Assert.All(delta.Fields, z => Assert.True(z.Field is "MetLevel" or "ChecksumValid", z.Field));
        Assert.Equal(input.PID, result.PID);
        Assert.Equal(input.EncryptionConstant, result.EncryptionConstant);
        var multiFault = RepairEntityClone.CopyDecoded(input);
        multiFault.Version = GameVersion.Any;
        multiFault.RefreshChecksum();
        Assert.Null(NativeGiftMetLevelRepair.TryRepair(multiFault, new LegalityAnalysis(multiFault)));
    }

    [Theory]
    [InlineData(GameVersion.X, 2)]
    [InlineData(GameVersion.US, 4)]
    public void AmbiguousGiftOriginVersionRequiresExplicitSelection(GameVersion game, int count)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        original.RefreshChecksum();
        var source = RepairEntityClone.CopyDecoded(original);
        source.Version = GameVersion.Any;
        source.RefreshChecksum();
        var before = RepairSnapshot.Capture(source);
        var report = RepairAmbiguityDiagnostic.Inspect(source, RepairDiagnosticField.OriginVersion);
        Assert.True(report.Complete);
        Assert.Equal("Ambiguous", report.Status);
        Assert.Equal(count, report.Candidates.Length);
        var local = sav.LegalizeWithTrashAndTerminator(source, RepairRegenerationPolicy.LocalOnly, out var path);
        Assert.Same(source, local);
        Assert.Equal(RepairPath.Unrepaired, path);
        var chosen = RepairAmbiguityDiagnostic.TryCreateSelected(source, RepairDiagnosticField.OriginVersion, (int)original.Version);
        Assert.NotNull(chosen);
        Assert.Equal(original.Data.ToArray(), chosen!.Data.ToArray());
        Assert.Empty(before.Diff(RepairSnapshot.Capture(source)).Buffers);
    }

    [Theory]
    [InlineData(GameVersion.X, 40010)]
    [InlineData(GameVersion.US, 40010)]
    [InlineData(GameVersion.GP, 40001)]
    [InlineData(GameVersion.SW, 30018)]
    [InlineData(GameVersion.SL, 40011)]
    public void NativeGiftMetLocationRestoresExactFixture(GameVersion game, int expected)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        original.RefreshChecksum();
        var legal = new LegalityAnalysis(original);
        Assert.True(legal.Valid);
        var gift = Assert.IsAssignableFrom<MysteryGift>(legal.EncounterOriginal);
        Assert.Equal(expected, (int)original.MetLocation);
        Assert.Equal(expected, (int)gift.Location);
        Assert.Null(NativeGiftMetLocationRepair.TryRepair(original, legal));
        var input = RepairEntityClone.CopyDecoded(original);
        input.MetLocation = ushort.MaxValue;
        input.RefreshChecksum();
        var before = new LegalityAnalysis(input);
        Assert.False(before.Valid);
        var snapshot = RepairSnapshot.Capture(input);
        var direct = NativeGiftMetLocationRepair.TryRepair(input, before);
        Assert.NotNull(direct);
        Assert.Equal(original.Data.ToArray(), direct!.Data.ToArray());
        APILegality.Timeout = 0;
        var result = sav.LegalizeWithTrashAndTerminator(input, RepairRegenerationPolicy.LocalOnly, out var path, before);
        Assert.Equal(RepairPath.GiftMetLocation, path);
        Assert.Equal(original.Data.ToArray(), result.Data.ToArray());
        Assert.True(new LegalityAnalysis(result).Valid);
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);
        var delta = RepairChangeReport.Compare(input, result);
        Assert.All(delta.Fields, z => Assert.True(z.Field is "MetLocation" or "ChecksumValid", z.Field));
        var multiFault = RepairEntityClone.CopyDecoded(input);
        multiFault.MetLevel = 0;
        multiFault.RefreshChecksum();
        Assert.Null(NativeGiftMetLocationRepair.TryRepair(multiFault, new LegalityAnalysis(multiFault)));
    }

    [Theory]
    [InlineData(GameVersion.Pt, 124)]
    [InlineData(GameVersion.B, 112)]
    [InlineData(GameVersion.BD, 598)]
    public void NativeHatchedLocationRequiresExplicitSelection(GameVersion game, int count)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        original.RefreshChecksum();
        var input = RepairEntityClone.CopyDecoded(original);
        input.MetLocation = ushort.MaxValue;
        input.RefreshChecksum();
        var snapshot = RepairSnapshot.Capture(input);
        var before = new LegalityAnalysis(input);
        Assert.False(before.Valid);
        Assert.Null(NativeGiftMetLocationRepair.TryRepair(input, before));
        var report = RepairAmbiguityDiagnostic.Inspect(input, RepairDiagnosticField.MetLocation);
        Assert.True(report.Eligible);
        Assert.True(report.Complete);
        Assert.Equal("Ambiguous", report.Status);
        Assert.Equal(count, report.Candidates.Length);
        Assert.Contains(report.Candidates, z => z.Value == original.MetLocation);
        var local = sav.LegalizeWithTrashAndTerminator(input, RepairRegenerationPolicy.LocalOnly, out var path, before);
        Assert.Same(input, local);
        Assert.Equal(RepairPath.Unrepaired, path);
        var selected = RepairAmbiguityDiagnostic.TryCreateSelected(input, RepairDiagnosticField.MetLocation, original.MetLocation);
        Assert.NotNull(selected);
        Assert.Equal(original.Data.ToArray(), selected!.Data.ToArray());
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(input)).Buffers);
        var collector = new RepairBatchCollector(RepairRegenerationPolicy.LocalOnly);
        collector.Add(0, 0, input, RepairBatchOutcome.Unrepaired);
        var batch = collector.Finish(0);
        Assert.Equal(1, batch.Ambiguous);
        Assert.Equal(0, batch.Repaired);
    }

    [Theory]
    [InlineData(GameVersion.BD, RepairDiagnosticField.Ball)]
    [InlineData(GameVersion.PLA, RepairDiagnosticField.Ball)]
    [InlineData(GameVersion.ZA, RepairDiagnosticField.Ball)]
    [InlineData(GameVersion.E, RepairDiagnosticField.MetLocation)]
    [InlineData(GameVersion.E, RepairDiagnosticField.OriginVersion)]
    [InlineData(GameVersion.Pt, RepairDiagnosticField.OriginVersion)]
    [InlineData(GameVersion.B, RepairDiagnosticField.OriginVersion)]
    [InlineData(GameVersion.BD, RepairDiagnosticField.OriginVersion)]
    [InlineData(GameVersion.GP, RepairDiagnosticField.OriginVersion)]
    [InlineData(GameVersion.SL, RepairDiagnosticField.OriginVersion)]
    [InlineData(GameVersion.X, RepairDiagnosticField.OriginVersion)]
    [InlineData(GameVersion.US, RepairDiagnosticField.OriginVersion)]
    [InlineData(GameVersion.Pt, RepairDiagnosticField.MetLocation)]
    [InlineData(GameVersion.B, RepairDiagnosticField.MetLocation)]
    [InlineData(GameVersion.BD, RepairDiagnosticField.MetLocation)]
    public void PreferIdentityDefersAllKnownAmbiguousMetadata(GameVersion game, RepairDiagnosticField field)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        APILegality.EnableDevMode = true;
        APILegality.Timeout = 15;
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        TrainerSettings.Register(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        original.RefreshChecksum();
        Assert.True(new LegalityAnalysis(original).Valid);
        var source = RepairEntityClone.CopyDecoded(original);
        int expected;
        switch (field)
        {
            case RepairDiagnosticField.Ball:
                expected = original.Ball; source.Ball = 0; break;
            case RepairDiagnosticField.OriginVersion:
                expected = (int)original.Version; source.Version = GameVersion.Any; break;
            default:
                expected = original.MetLocation; source.MetLocation = ushort.MaxValue; break;
        }
        source.RefreshChecksum();
        var analysis = new LegalityAnalysis(source);
        Assert.False(analysis.Valid);
        var snapshot = RepairSnapshot.Capture(source);
        var report = RepairAmbiguityDiagnostic.Inspect(source, field);
        Assert.True(report.Complete);
        Assert.Equal("Ambiguous", report.Status);
        Assert.Contains(report.Candidates, z => z.Value == expected);
        bool regenerationObserved = false;
        var result = sav.LegalizeWithTrashAndTerminator(source, out var path, analysis,
            _ => regenerationObserved = true, RepairRegenerationPolicy.PreferIdentity);
        Assert.False(regenerationObserved);
        Assert.Same(source, result);
        Assert.Equal(RepairPath.CandidateSelectionRequired, path);
        var selected = RepairAmbiguityDiagnostic.TryCreateSelected(source, field, expected);
        Assert.NotNull(selected);
        Assert.Equal(original.Data.ToArray(), selected!.Data.ToArray());
        Assert.Empty(snapshot.Diff(RepairSnapshot.Capture(source)).Buffers);
        Assert.Equal(source.PID, selected.PID);
        Assert.Equal(source.EncryptionConstant, selected.EncryptionConstant);
        output.WriteLine($"PREFER_IDENTITY {game}/{field} count={report.Candidates.Length} path={path} exact=true");
    }

    [Fact]
    public void PreferIdentityKeepsDeterministicLocalRepair()
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(GameVersion.B, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(GameVersion.B));
        var source = RepairEntityClone.CopyDecoded(original);
        source.Ball = 0;
        source.RefreshChecksum();
        var result = sav.LegalizeWithTrashAndTerminator(source, RepairRegenerationPolicy.PreferIdentity, out var path);
        Assert.Equal(RepairPath.FixedBall, path);
        Assert.True(new LegalityAnalysis(result).Valid);
        Assert.Equal(original.PID, result.PID);
        Assert.Equal(original.EncryptionConstant, result.EncryptionConstant);
    }

    private sealed record PolicyComparisonRow(string Game, ushort Species, string Fault, string Policy,
        string Path, bool InputValid, bool OutputValid, bool Repaired, bool AwaitingChoice,
        bool SearchIncomplete, bool DeadlineExceeded, bool Regenerated, bool SourceUnchanged,
        bool ExactOriginal, bool ExactInput, string[] TargetFields, string[] NonTargetFields, string[] NonTargetIdentityFields,
        bool PIDChanged, bool ECChanged, bool TrainerChanged, bool? OracleChoiceExact, long ElapsedMs);

    [Theory]
    [InlineData(GameVersion.RD)]
    [InlineData(GameVersion.GD)]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.B)]
    [InlineData(GameVersion.X)]
    [InlineData(GameVersion.US)]
    [InlineData(GameVersion.GP)]
    [InlineData(GameVersion.SW)]
    [InlineData(GameVersion.BD)]
    [InlineData(GameVersion.PLA)]
    [InlineData(GameVersion.SL)]
    [InlineData(GameVersion.ZA)]
    public void CompareRepairPoliciesOnSamePinnedInputs(GameVersion game)
    {
        using var scope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        var sav = BlankSaveFile.Get(game, "ALM");
        RecentTrainerCache.SetRecentTrainer(sav);
        TrainerSettings.Register(sav);
        APILegality.EnableDevMode = true;
        APILegality.UseTrainerData = true;
        APILegality.AllowTrainerOverride = true;
        APILegality.ForceSpecifiedBall = true;
        APILegality.SetAllLegalRibbons = true;
        APILegality.SetBattleVersion = true;
        APILegality.MatchRequestedBuild = true;
        APILegality.MatchRequestedEVs = true;
        APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.AllowMintAdjusted;
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.StrictRequestedIVs;
        APILegality.GameVersionPriority = GameVersionPriorityType.NewestFirst;
        APILegality.UseCompetitiveMarkings = true;
        APILegality.ForceLevel100for50 = true;
        APILegality.Timeout = 15;

        var original = FixedRepairCorpus.Load(sav, FixedRepairCorpus.Get(game));
        original.RefreshChecksum();
        Assert.True(new LegalityAnalysis(original).Valid);
        var reference = RepairSnapshot.Capture(original);
        var faults = new List<(string Name, Action<PKM> Mutate, RepairDiagnosticField? Field)>
        {
            ("control", _ => { }, null),
            ("move1-zero", p => p.Move1 = 0, null),
            ("move-pp", p => p.Move1_PP = 255, null),
            ("ev-total", p => { p.EV_HP = 255; p.EV_ATK = 255; p.EV_DEF = 255; p.EV_SPE = 255; p.EV_SPA = 255; p.EV_SPD = 255; }, null),
        };
        if (original.Format >= 3)
        {
            faults.Add(("met-location", p => p.MetLocation = ushort.MaxValue, RepairDiagnosticField.MetLocation));
            faults.Add(("met-level", p => p.MetLevel = 0, null));
            faults.Add(("ball", p => p.Ball = 0, RepairDiagnosticField.Ball));
            faults.Add(("ability", p => p.Ability = 0, null));
            faults.Add(("pid", p => p.PID ^= 0x00010000u, null));
            faults.Add(("iv-hp", p => p.IV_HP = p.IV_HP == 0 ? 31 : 0, null));
            faults.Add(("origin-version", p => p.Version = GameVersion.Any, RepairDiagnosticField.OriginVersion));
        }
        if (original.Format >= 6) faults.Add(("relearn-move", p => p.RelearnMove1 = 1, null));
        if (original.Format >= 8)
            faults.Add(("trash-terminator", p => { var trash = p.OriginalTrainerTrash; if (trash.Length >= 2) { trash[^2] = 0x12; trash[^1] = 0x34; } }, null));

        var rows = new List<PolicyComparisonRow>();
        foreach (var fault in faults)
        {
            var damaged = RepairEntityClone.CopyDecoded(original);
            fault.Mutate(damaged);
            damaged.RefreshChecksum();
            var before = RepairSnapshot.Capture(damaged);
            var injected = reference.Diff(before);
            bool inputValid = new LegalityAnalysis(damaged).Valid;
            foreach (var policy in Enum.GetValues<RepairRegenerationPolicy>())
            {
                var source = RepairEntityClone.CopyDecoded(damaged);
                var timer = Stopwatch.StartNew();
                var result = sav.LegalizeWithTrashAndTerminator(source, policy, out var path);
                timer.Stop();
                bool valid = new LegalityAnalysis(result).Valid;
                bool unchanged = before.Diff(RepairSnapshot.Capture(source)).Buffers.Length == 0;
                var actual = RepairSnapshot.Capture(result);
                var collateral = RepairCollateral.Compare(injected, before.Diff(actual));
                bool exact = reference.Diff(actual).Buffers.Length == 0;
                bool exactInput = before.Diff(actual).Buffers.Length == 0;
                bool awaiting = path == RepairPath.CandidateSelectionRequired;
                bool? oracleExact = null;
                // Measure a hypothetical explicit choice only when the actual
                // PreferIdentity gate defers. Never count it as an automatic repair.
                if (awaiting && fault.Field is { } field)
                {
                    int value = field switch
                    {
                        RepairDiagnosticField.Ball => original.Ball,
                        RepairDiagnosticField.OriginVersion => (int)original.Version,
                        _ => original.MetLocation,
                    };
                    var selected = RepairAmbiguityDiagnostic.TryCreateSelected(source, field, value);
                    oracleExact = selected is not null && reference.Diff(RepairSnapshot.Capture(selected)).Buffers.Length == 0;
                }
                Assert.True(unchanged, $"{game}/{fault.Name}/{policy}: source mutation");
                Assert.Equal(source.Species, result.Species);
                Assert.Equal(source.Form, result.Form);
                Assert.Equal(source.IsShiny, result.IsShiny);
                Assert.Equal(source.IsEgg, result.IsEgg);
                if (inputValid || !valid) { Assert.Same(source, result); Assert.True(exactInput); }
                if (policy == RepairRegenerationPolicy.LocalOnly) Assert.NotEqual(RepairPath.Regeneration, path);
                // Fixed corpus gate: identity-oriented policies must not alter
                // unrelated identity fields on a successful automatic repair.
                if (!inputValid && valid && policy != RepairRegenerationPolicy.ExistingFallback)
                    Assert.True(collateral.NonTargetIdentityFields.Length == 0,
                        $"{game}/{fault.Name}/{policy}: non-target identity {string.Join(",", collateral.NonTargetIdentityFields)}");
                if (awaiting || path is RepairPath.CandidateSearchIncomplete or RepairPath.RepairDeadlineExceeded)
                    Assert.Same(source, result);
                rows.Add(new(game.ToString(), original.Species, fault.Name, policy.ToString(), path.ToString(),
                    inputValid, valid, !inputValid && valid, awaiting, path == RepairPath.CandidateSearchIncomplete,
                    path == RepairPath.RepairDeadlineExceeded, path == RepairPath.Regeneration, unchanged, exact, exactInput,
                    collateral.TargetFields, collateral.NonTargetFields, collateral.NonTargetIdentityFields,
                    result.PID != source.PID, result.EncryptionConstant != source.EncryptionConstant,
                    result.ID32 != source.ID32 || result.OriginalTrainerName != source.OriginalTrainerName ||
                    result.OriginalTrainerGender != source.OriginalTrainerGender, oracleExact, timer.ElapsedMilliseconds));
            }
        }
        Assert.Equal(faults.Count * 3, rows.Count);
        foreach (var group in rows.Where(x => !x.InputValid).GroupBy(x => x.Policy))
            output.WriteLine($"REPAIR_POLICY {game} {group.Key} invalid={group.Count()} repaired={group.Count(x => x.Repaired)} local={group.Count(x => x.Repaired && !x.Regenerated)} regen={group.Count(x => x.Regenerated)} pending={group.Count(x => x.AwaitingChoice)} collateral_identity={group.Count(x => x.Repaired && x.NonTargetIdentityFields.Length > 0)} exact={group.Count(x => x.Repaired && x.ExactOriginal)}");
        string? folder = Environment.GetEnvironmentVariable("CHS_REPAIR_BASELINE");
        if (!string.IsNullOrWhiteSpace(folder))
        {
            string dir = Path.Combine(folder, "policy-comparison");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, $"{game}.json"), JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    private static PKM? TryCreateCoreFixture(SaveFile sav, ushort species)
    {
        var template = EntityBlank.GetBlank(sav);
        template.Version = sav.Version;
        template.Species = species;
        template.Form = 0;
        template.SetGender(template.GetSaneGender());
        var timer = Stopwatch.StartNew();
        var encounters = EncounterMovesetGenerator.GenerateEncounters(template, sav,
            ReadOnlyMemory<ushort>.Empty, sav.Version);
        foreach (var enc in encounters.Take(128))
        {
            if (timer.Elapsed.TotalSeconds >= 30) break;
            if (enc.Species != species || enc.Form != 0) continue;
            var raw = enc.ConvertToPKM(sav, EncounterCriteria.Unrestricted with { Shiny = Shiny.Never });
            var candidate = EntityConverter.ConvertToType(raw, template.GetType(), out _);
            if (candidate is null || candidate.IsEgg || candidate.Species != species) continue;
            candidate.RefreshChecksum();
            if (new LegalityAnalysis(candidate).Valid) return candidate;
        }
        return null;
    }

    private static string[] Changes(PKM original, PKM result)
    {
        var changes = new List<string>();
        void Add(string name, bool changed) { if (changed) changes.Add(name); }
        Add("Species", original.Species != result.Species);
        Add("Form", original.Form != result.Form);
        Add("Version", original.Version != result.Version);
        Add("PID", original.PID != result.PID);
        Add("EC", original.EncryptionConstant != result.EncryptionConstant);
        Add("TrainerID", original.ID32 != result.ID32);
        Add("OT", original.OriginalTrainerName != result.OriginalTrainerName);
        Add("Language", original.Language != result.Language);
        Add("Shiny", original.IsShiny != result.IsShiny);
        Add("Egg", original.IsEgg != result.IsEgg);
        Add("Gender", original.Gender != result.Gender);
        Add("Nature", original.Nature != result.Nature);
        Add("Ball", original.Ball != result.Ball);
        Add("Ability", original.Ability != result.Ability);
        Add("Level", original.CurrentLevel != result.CurrentLevel);
        Add("MetLevel", original.MetLevel != result.MetLevel);
        Add("MetLocation", original.MetLocation != result.MetLocation);
        Add("MetDate", original.MetDate != result.MetDate);
        Add("IVs", original.IV_HP != result.IV_HP || original.IV_ATK != result.IV_ATK ||
            original.IV_DEF != result.IV_DEF || original.IV_SPE != result.IV_SPE ||
            original.IV_SPA != result.IV_SPA || original.IV_SPD != result.IV_SPD);
        Add("Moves", original.Move1 != result.Move1 || original.Move2 != result.Move2 ||
            original.Move3 != result.Move3 || original.Move4 != result.Move4);
        return changes.ToArray();
    }

    private void Publish(GameVersion game, RepairRun run)
    {
        output.WriteLine($"REPAIR_BASELINE {game} fixture={run.FixtureValid} " +
            string.Join(" ", run.Rows.GroupBy(x => x.Status).Select(g => $"{g.Key}={g.Count()}")));
        foreach (var row in run.Rows)
        {
            output.WriteLine($"{game}/{row.Fault}: {row.Status} {row.ElapsedMs}ms changes={string.Join(",", row.Changes)}");
            if (row.Status == "Repaired" && row.RepairDelta is { } delta)
                output.WriteLine($"REPAIR_DELTA {game}/{row.Fault} changed={string.Join(",", delta.Fields.Select(z => z.Name))} identity={string.Join(",", delta.IdentityFields)} reference={row.ReferenceDelta?.Fields.Length ?? 0} buffers={delta.Buffers.Length}");
            if (row.Path is { } path)
                output.WriteLine($"REPAIR_PATH {game}/{row.Fault} path={path}");
            if (row.TrainerTransition is { } trainer)
                output.WriteLine($"REPAIR_TRAINER {game}/{row.Fault} generated={string.Join(",", trainer.GenerationChanges)} finalized={string.Join(",", trainer.FinalizationChanges)} finalValid={trainer.FinalValid}");
            if (row.Path == nameof(RepairPath.Regeneration) && row.BeforeDiagnostic is { } prior && row.AfterDiagnostic is { } next)
                output.WriteLine($"REPAIR_ENCOUNTER_TRANSITION {game}/{row.Fault} before={prior.OriginalType}:{prior.EncounterVersion}:{prior.EncounterSpecies}:fixed={prior.FixedTrainer} after={next.OriginalType}:{next.EncounterVersion}:{next.EncounterSpecies}:fixed={next.FixedTrainer}");
            if (row.VersionProbe is { } probe)
                output.WriteLine($"REPAIR_VERSION_PROBE {game}/{row.Fault} tested={probe.Attempted} compatible={string.Join(",", probe.CompatibleVersions)}");
            if (row.Status == "Repaired" && row.Collateral is { } c)
                output.WriteLine($"REPAIR_COLLATERAL {game}/{row.Fault} target={string.Join(",", c.TargetFields)} nonTarget={string.Join(",", c.NonTargetFields)} identity={string.Join(",", c.NonTargetIdentityFields)}");
            if (row.Status == "Unrepaired" && row.BeforeDiagnostic is { } d)
                output.WriteLine($"REPAIR_DIAGNOSTIC {game}/{row.Fault} origin={d.OriginClass} match={d.MatchType} original={d.OriginalType} codes={string.Join(",", d.InvalidCodes)}");
        }
        string? folder = Environment.GetEnvironmentVariable("CHS_REPAIR_BASELINE");
        if (string.IsNullOrWhiteSpace(folder)) return;
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, $"{game}.json"),
            JsonSerializer.Serialize(run, new JsonSerializerOptions { WriteIndented = true }));
    }

    private sealed record RepairRun(string Game, string Species, string FixtureStatus, bool FixtureValid,
        string FixtureReport, string? FixtureBytes, List<RepairRow> Rows, string FixtureMethod = "ALM",
        string? FixtureNicknameBytes = null, string? FixtureOTBytes = null, string? FixtureHTBytes = null);
    private sealed record RepairRow(string Fault, string Status, long ElapsedMs, string Before,
        string? After, string[] Changes, bool SourceUnchanged, string? InputBytes,
        RepairEncounterDiagnostic? BeforeDiagnostic = null, RepairEncounterDiagnostic? AfterDiagnostic = null,
        RepairDelta? RepairDelta = null, RepairDelta? ReferenceDelta = null,
        RepairDelta? InjectedDelta = null, RepairCollateral? Collateral = null,
        string? Path = null, OriginVersionProbe? VersionProbe = null, RepairTrainerTransition? TrainerTransition = null);
}
