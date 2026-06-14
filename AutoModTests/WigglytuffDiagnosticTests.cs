using System;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests;

public class WigglytuffDiagnosticTests
{
    private readonly ITestOutputHelper _output;

    public WigglytuffDiagnosticTests(ITestOutputHelper output)
    {
        _output = output;
        TestUtil.InitializePKHeXEnvironment();
    }

    [Fact]
    public void Diagnose_Wigglytuff_Request()
    {
        var originalPriority = APILegality.GameVersionPriority;
        var originalMatch = APILegality.MatchRequestedBuild;
        var originalForceBall = APILegality.ForceSpecifiedBall;
        var originalSetMatchingBalls = APILegality.SetMatchingBalls;
        var originalUseTrainerData = APILegality.UseTrainerData;
        var originalDevMode = APILegality.EnableDevMode;

        APILegality.GameVersionPriority = GameVersionPriorityType.NativeOnly;
        APILegality.MatchRequestedBuild = true;
        APILegality.ForceSpecifiedBall = true;
        APILegality.SetMatchingBalls = true;
        APILegality.UseTrainerData = true;
        APILegality.EnableDevMode = true;

        try
        {
            Diagnose("original", """
Wigglytuff (F)
Shiny: Yes
Ball: Dream Ball
Language: ChineseT
IVs: 21 HP / 0 Atk / 13 Def / 14 SpA / 6 SpD / 27 Spe
Brave Nature
.MetDate=20251225
.RibbonMarkJoyful=true
.HeightScalar=0
.WeightScalar=0
.Moves=$suggest
""");

            Diagnose("without_mark", """
Wigglytuff (F)
Shiny: Yes
Ball: Dream Ball
Language: ChineseT
IVs: 21 HP / 0 Atk / 13 Def / 14 SpA / 6 SpD / 27 Spe
Brave Nature
.MetDate=20251225
.HeightScalar=0
.WeightScalar=0
.Moves=$suggest
""");

            Diagnose("without_ball", """
Wigglytuff (F)
Shiny: Yes
Language: ChineseT
IVs: 21 HP / 0 Atk / 13 Def / 14 SpA / 6 SpD / 27 Spe
Brave Nature
.MetDate=20251225
.RibbonMarkJoyful=true
.HeightScalar=0
.WeightScalar=0
.Moves=$suggest
""");

            Diagnose("without_size", """
Wigglytuff (F)
Shiny: Yes
Ball: Dream Ball
Language: ChineseT
IVs: 21 HP / 0 Atk / 13 Def / 14 SpA / 6 SpD / 27 Spe
Brave Nature
.MetDate=20251225
.RibbonMarkJoyful=true
.Moves=$suggest
""");

            Diagnose("without_metdate", """
Wigglytuff (F)
Shiny: Yes
Ball: Dream Ball
Language: ChineseT
IVs: 21 HP / 0 Atk / 13 Def / 14 SpA / 6 SpD / 27 Spe
Brave Nature
.RibbonMarkJoyful=true
.HeightScalar=0
.WeightScalar=0
.Moves=$suggest
""");

            Diagnose("without_shiny", """
Wigglytuff (F)
Ball: Dream Ball
Language: ChineseT
IVs: 21 HP / 0 Atk / 13 Def / 14 SpA / 6 SpD / 27 Spe
Brave Nature
.MetDate=20251225
.RibbonMarkJoyful=true
.HeightScalar=0
.WeightScalar=0
.Moves=$suggest
""");

            Diagnose("mark_and_ball_removed", """
Wigglytuff (F)
Shiny: Yes
Language: ChineseT
IVs: 21 HP / 0 Atk / 13 Def / 14 SpA / 6 SpD / 27 Spe
Brave Nature
.MetDate=20251225
.HeightScalar=0
.WeightScalar=0
.Moves=$suggest
""");
        }
        finally
        {
            APILegality.GameVersionPriority = originalPriority;
            APILegality.MatchRequestedBuild = originalMatch;
            APILegality.ForceSpecifiedBall = originalForceBall;
            APILegality.SetMatchingBalls = originalSetMatchingBalls;
            APILegality.UseTrainerData = originalUseTrainerData;
            APILegality.EnableDevMode = originalDevMode;
            TrainerSettings.Clear();
        }
    }

    private void Diagnose(string label, string setText)
    {
        var sav = BlankSaveFile.Get(GameVersion.SW, "ALM");
        TrainerSettings.Register(sav);
        RecentTrainerCache.SetRecentTrainer(sav);

        var set = new ShowdownSet(setText);
        var regen = new RegenTemplate(set, sav.Generation);
        var result = sav.GetLegalFromSet(regen);
        var legal = new LegalityAnalysis(result.Created);
        var analysis = regen.SetAnalysis(sav, result.Created);

        _output.WriteLine($"=== {label} ===");
        _output.WriteLine($"Status: {result.Status}");
        _output.WriteLine($"InvalidLines: {set.InvalidLines.Count}");
        _output.WriteLine($"Analysis: {analysis}");
        _output.WriteLine($"Legality valid: {legal.Valid}");
        _output.WriteLine($"Encounter: {legal.EncounterOriginal?.Name ?? "<null>"}");
        _output.WriteLine(legal.Report(verbose: false));
        _output.WriteLine(string.Empty);

        set.Species.Should().Be((ushort)Species.Wigglytuff);
    }
}
