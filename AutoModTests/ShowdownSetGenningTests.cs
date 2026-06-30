using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public static class ShowdownSetGenningTests
{
    static ShowdownSetGenningTests() => TestUtil.InitializePKHeXEnvironment();

    [Theory]
    [InlineData(GameVersion.US, Meowstic)]
    [InlineData(GameVersion.US, Darkrai)]
    [InlineData(GameVersion.B2, Genesect)]
    /// <summary>
    /// Verifies that a specific Showdown set can be legally generated for a given game version.
    /// 验证特定的 Showdown 配置是否可以在给定的游戏版本中合法生成。
    /// </summary>
    /// <param name="game">The game version. / 游戏版本。</param>
    /// <param name="txt">The Showdown set text. / Showdown 配置文本。</param>
    public static void VerifyManually(GameVersion game, string txt)
    {
        var dev = APILegality.EnableDevMode;
        var useTrainerData = APILegality.UseTrainerData;
        var setMatchingBalls = APILegality.SetMatchingBalls;
        var forceSpecifiedBall = APILegality.ForceSpecifiedBall;
        var setAllLegalRibbons = APILegality.SetAllLegalRibbons;
        var matchRequestedBuild = APILegality.MatchRequestedBuild;
        var requestedNaturePolicy = APILegality.RequestedNatureMatchPolicy;
        var matchRequestedEVs = APILegality.MatchRequestedEVs;
        var constrainedIVStrategy = APILegality.ConstrainedIVStrategy;
        var priority = APILegality.GameVersionPriority;
        var priorityOrder = APILegality.PriorityOrder.ToArray();
        var setBattleVersion = APILegality.SetBattleVersion;
        var allowTrainerOverride = APILegality.AllowTrainerOverride;
        var allowBatchCommands = APILegality.AllowBatchCommands;
        var forceLevel100for50 = APILegality.ForceLevel100for50;
        var encounterPriority = EncounterMovesetGenerator.PriorityList;

        try
        {
            APILegality.EnableDevMode = true;
            APILegality.UseTrainerData = false;
            APILegality.SetMatchingBalls = true;
            APILegality.ForceSpecifiedBall = false;
            APILegality.SetAllLegalRibbons = false;
            APILegality.MatchRequestedBuild = true;
            APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.AllowMintAdjusted;
            APILegality.MatchRequestedEVs = true;
            APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.StrictRequestedIVs;
            APILegality.GameVersionPriority = GameVersionPriorityType.NewestFirst;
            APILegality.PriorityOrder = [];
            APILegality.SetBattleVersion = false;
            APILegality.AllowTrainerOverride = false;
            APILegality.AllowBatchCommands = true;
            APILegality.ForceLevel100for50 = true;
            EncounterMovesetGenerator.ResetFilters();

            var sav = BlankSaveFile.Get(game, "ALM");
            TrainerSettings.Register(sav);
            RecentTrainerCache.SetRecentTrainer(sav);

            var set = new ShowdownSet(txt);
            var almres = sav.GetLegalFromSet(set);
            var la = new LegalityAnalysis(almres.Created);
            la.Valid.Should().BeTrue($"Status={almres.Status}, Species={(Species)almres.Created.Species}, Version={almres.Created.Version}, Language={(LanguageID)almres.Created.Language}, Report:{System.Environment.NewLine}{la.Report()}");
        }
        finally
        {
            APILegality.EnableDevMode = dev;
            APILegality.UseTrainerData = useTrainerData;
            APILegality.SetMatchingBalls = setMatchingBalls;
            APILegality.ForceSpecifiedBall = forceSpecifiedBall;
            APILegality.SetAllLegalRibbons = setAllLegalRibbons;
            APILegality.MatchRequestedBuild = matchRequestedBuild;
            APILegality.RequestedNatureMatchPolicy = requestedNaturePolicy;
            APILegality.MatchRequestedEVs = matchRequestedEVs;
            APILegality.ConstrainedIVStrategy = constrainedIVStrategy;
            APILegality.GameVersionPriority = priority;
            APILegality.PriorityOrder = [.. priorityOrder];
            APILegality.SetBattleVersion = setBattleVersion;
            APILegality.AllowTrainerOverride = allowTrainerOverride;
            APILegality.AllowBatchCommands = allowBatchCommands;
            APILegality.ForceLevel100for50 = forceLevel100for50;
            EncounterMovesetGenerator.PriorityList = encounterPriority;
        }
    }

    private const string Darkrai =
        @"Darkrai
IVs: 7 Atk
Ability: Bad Dreams
Shiny: Yes
Timid Nature
- Hypnosis
- Feint Attack
- Nightmare
- Double Team";

    private const string Genesect =
        @"Genesect
Ability: Download
Shiny: Yes
Hasty Nature
- Extreme Speed
- Techno Blast
- Blaze Kick
- Shift Gear";

    private const string Meowstic =
        @"Meowstic-F @ Life Orb
Ability: Competitive
EVs: 4 Def / 252 SpA / 252 Spe
Timid Nature
- Psyshock
- Signal Beam
- Hidden Power Ground
- Calm Mind";
}
