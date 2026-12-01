using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
        var generated = sav.GetLegalFromSet(set);
        var baseline = generated.Created;
        string fixtureMethod = "ALM";
        var initial = new LegalityAnalysis(baseline);
        if (generated.Status != LegalizationResult.Regenerated || !initial.Valid || baseline.Species != set.Species)
        {
            // Do not require the generator under test to provide every fixture.
            // Independently convert actual Core encounters for missing controls.
            var native = TryCreateCoreFixture(sav, set.Species);
            if (native != null)
            {
                baseline = native;
                initial = new LegalityAnalysis(baseline);
                fixtureMethod = "CoreEncounter";
            }
        }
        var records = new List<RepairRow>();
        var expectedSpecies = set.Species;
        bool fixtureValid = (fixtureMethod == "CoreEncounter" || generated.Status == LegalizationResult.Regenerated) && initial.Valid &&
                            baseline.Species == expectedSpecies && !baseline.IsEgg;
        if (!fixtureValid)
        {
            Publish(game, new(game.ToString(), species, generated.Status.ToString(), false,
                initial.Report(), null, records));
            Assert.True(fixtureValid, $"No legal fixture: {game}/{species}: {generated.Status} {initial.Report()}");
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
        var baselineBytes = baseline.Data.ToArray();
        var unsafeCases = new List<string>();
        void Measure(string fault, Action<PKM> mutate)
        {
            var input = baseline.Clone();
            string beforeReport = "";
            byte[] bytes = [];
            var timer = new Stopwatch();
            try
            {
                mutate(input);
                input.RefreshChecksum();
                var before = new LegalityAnalysis(input);
                beforeReport = before.Report();
                bytes = input.Data.ToArray();
                if (before.Valid && fault != "control")
                {
                    records.Add(new(fault, "NotInvalid", 0, beforeReport, null, [], true, null));
                    return;
                }
                timer.Start();
                var result = sav.LegalizeWithTrashAndTerminator(input, before);
                timer.Stop();
                var after = new LegalityAnalysis(result);
                bool unchanged = bytes.SequenceEqual(input.Data.ToArray());
                bool invariant = result.Species == input.Species && result.Form == input.Form &&
                                 result.IsShiny == input.IsShiny && result.IsEgg == input.IsEgg;
                var changes = Changes(baseline, result);
                string status = before.Valid ? after.Valid && ReferenceEquals(result, input) ? "AlreadyLegal" : "ControlChanged"
                    : after.Valid ? "Repaired" : ReferenceEquals(result, input) ? "Unrepaired" : "InvalidReplacement";
                if (!unchanged || !invariant || status is "ControlChanged" or "InvalidReplacement")
                    unsafeCases.Add(fault + ": " + status);
                records.Add(new(fault, status, timer.ElapsedMilliseconds, beforeReport, after.Report(),
                    changes, unchanged, Convert.ToBase64String(bytes)));
            }
            catch (Exception ex)
            {
                timer.Stop();
                bool unchanged = bytes.Length == 0 || bytes.SequenceEqual(input.Data.ToArray());
                if (!unchanged) unsafeCases.Add(fault + ": mutated on exception");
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
        if (!baselineBytes.SequenceEqual(baseline.Data.ToArray()))
            unsafeCases.Add("fixture was mutated");
        Publish(game, new(game.ToString(), species, generated.Status.ToString(), true,
            initial.Report(), Convert.ToBase64String(baselineBytes), records, fixtureMethod));
        Assert.Contains(records, x => x.Status == "AlreadyLegal");
        Assert.Empty(unsafeCases);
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
            output.WriteLine($"{game}/{row.Fault}: {row.Status} {row.ElapsedMs}ms changes={string.Join(",", row.Changes)}");
        string? folder = Environment.GetEnvironmentVariable("CHS_REPAIR_BASELINE");
        if (string.IsNullOrWhiteSpace(folder)) return;
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, $"{game}.json"),
            JsonSerializer.Serialize(run, new JsonSerializerOptions { WriteIndented = true }));
    }

    private sealed record RepairRun(string Game, string Species, string FixtureStatus, bool FixtureValid,
        string FixtureReport, string? FixtureBytes, List<RepairRow> Rows, string FixtureMethod = "ALM");
    private sealed record RepairRow(string Fault, string Status, long ElapsedMs, string Before,
        string? After, string[] Changes, bool SourceUnchanged, string? InputBytes);
}
