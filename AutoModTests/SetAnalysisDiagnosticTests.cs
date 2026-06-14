using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

public static class SetAnalysisDiagnosticTests
{
    static SetAnalysisDiagnosticTests() => TestUtil.InitializePKHeXEnvironment();

    [Fact]
    public static void SetAnalysis_ShouldExplainMarkAndSizeConflictsForFailedBatchRequests()
    {
        const string setText = """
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
""";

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
            var sav = BlankSaveFile.Get(GameVersion.SW, "ALM");
            TrainerSettings.Register(sav);
            RecentTrainerCache.SetRecentTrainer(sav);

            var showdown = new ShowdownSet(setText);
            var regen = new RegenTemplate(showdown, sav.Generation);
            var result = sav.GetLegalFromSet(regen);

            result.Status.Should().Be(LegalizationResult.Failed);

            var analysis = regen.SetAnalysis(sav, result.Created);

            analysis.Should().StartWith("检测到可能的约束冲突：");
            analysis.Should().Contain("RibbonMarkJoyful");
            analysis.Should().Contain("HeightScalar");
            analysis.Should().Contain("WeightScalar");
            analysis.Should().Contain("标记约束");
            analysis.Should().Contain("体型约束");
            analysis.Should().Contain("最终生成结果仍非法：");
            analysis.Should().NotContain("最终生成结果仍非法：Invalid:");
            analysis.Should().Contain("移除标记约束");
            analysis.Should().Contain("移除体型约束");
            analysis.Should().NotContain("没有可用的匹配遭遇");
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
}
