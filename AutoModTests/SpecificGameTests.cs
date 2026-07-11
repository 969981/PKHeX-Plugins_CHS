using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public static class SpecificGameTests
{
    static SpecificGameTests() => TestUtil.InitializePKHeXEnvironment();

    [Fact]
    public static void VerifySV()
    {
        var game = GameVersion.SL;
        var txt = @"
Tinkaton @ Leftovers
Ability: Mold Breaker
Tera Type: Steel
EVs: 252 HP / 252 Atk / 4 SpD
Adamant Nature
- Gigaton Hammer
- Play Rough
- Swords Dance
- Stealth Rock";

        VerifyLegal(game, txt);
    }

    [Fact]
    public static void VerifyBDSP()
    {
        var game = GameVersion.BD;
        var txt = @"
Garchomp @ Life Orb
Ability: Rough Skin
EVs: 252 Atk / 4 SpD / 252 Spe
Jolly Nature
- Earthquake
- Dragon Claw
- Swords Dance
- Poison Jab";

        VerifyLegal(game, txt);
    }

    [Fact]
    public static void VerifySWSH()
    {
        var game = GameVersion.SW;
        var txt = @"
Cinderace @ Life Orb
Ability: Libero
EVs: 252 Atk / 4 SpD / 252 Spe
Jolly Nature
- Pyro Ball
- High Jump Kick
- Sucker Punch
- U-turn";

        VerifyLegal(game, txt);
    }

    [Theory]
    [InlineData(GameVersion.ZA)]
    [InlineData(GameVersion.SW)]
    [InlineData(GameVersion.BD)]
    [InlineData(GameVersion.GP)]
    [InlineData(GameVersion.GE)]
    public static void ShinyRequest_IsPreservedAcrossTargetGames(GameVersion game)
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        APILegality.EnableDevMode = true;
        APILegality.UseTrainerData = false;
        APILegality.SetMatchingBalls = true;
        APILegality.SetAllLegalRibbons = false;
        APILegality.MatchRequestedBuild = true;
        APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.AllowMintAdjusted;
        APILegality.MatchRequestedEVs = true;
        APILegality.PriorityOrder = [];

        var sav = BlankSaveFile.Get(game, "ALM");
        TrainerSettings.Register(sav);
        RecentTrainerCache.SetRecentTrainer(sav);

        var set = new ShowdownSet("Magikarp\nLevel: 50\nShiny: Yes");
        var result = sav.GetLegalFromSet(set);
        var analysis = new LegalityAnalysis(result.Created);

        result.Created.IsShiny.Should().BeTrue($"{game} should preserve an explicit shiny request. Status={result.Status}");
        analysis.Valid.Should().BeTrue($"{game} shiny Magikarp should be legal: {DescribeLegalityFailures(analysis)}");
    }

    [Fact]
    public static void VerifyEgg()
    {
        var game = GameVersion.SL;
        var txt = @"
Sprigatito
Ability: Protean
EVs: 252 Atk / 4 SpD / 252 Spe
Jolly Nature
- Scratch
- Tail Whip";

        var dev = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;

        var sav = BlankSaveFile.Get(game, "ALM");
        TrainerSettings.Register(sav);
        RecentTrainerCache.SetRecentTrainer(sav);

        var set = new ShowdownSet(txt);
        var pkm = sav.GenerateEgg(new RegenTemplate(set), out var almres);
        
        APILegality.EnableDevMode = dev;

        var la = new LegalityAnalysis(pkm);
        la.Valid.Should().BeTrue($"Egg should be legal. {DescribeLegalityFailures(la)}");
        pkm.IsEgg.Should().BeTrue("Result should be an egg");
    }

    [Fact]
    public static void VerifyComplexEgg_SWSH()
    {
        var game = GameVersion.SW;
        // User provided set with batch attributes
        var txt = @"
Egg(Bulbasaur) (M)
Level: 1
.DynamaxLevel=5
Shiny: Yes
Ball: Poké Ball
Ability: Overgrow
Hardy Nature
IVs: 31 HP / 31 Atk / 31 Def / 31 SpA / 31 SpD / 31 Spe
EVs: 0 HP / 0 Atk / 0 Def / 0 SpA / 0 SpD / 0 Spe
Language: ChineseS
.CurrentFriendship=255
.MetDate=20260118";

        VerifyEggForGame(game, txt);
    }

    [Fact]
    public static void VerifyComplexEgg_SV()
    {
        var game = GameVersion.SL;
        // Batch attributes with irrelevant DynamaxLevel for SV
        var txt = @"
Egg(Sprigatito) (M)
Level: 1
.DynamaxLevel=5
Shiny: Yes
Ball: Poké Ball
Ability: Overgrow
Hardy Nature
IVs: 31 HP / 31 Atk / 31 Def / 31 SpA / 31 SpD / 31 Spe
EVs: 0 HP / 0 Atk / 0 Def / 0 SpA / 0 SpD / 0 Spe
Language: ChineseS
.CurrentFriendship=255
.MetDate=20260118";

        VerifyEggForGame(game, txt);
    }

    [Fact]
    public static void VerifyComplexEgg_BDSP()
    {
        var game = GameVersion.BD;
        // Batch attributes with irrelevant DynamaxLevel for BDSP
        var txt = @"
Egg(Turtwig) (M)
Level: 1
.DynamaxLevel=5
Shiny: Yes
Ball: Poké Ball
Ability: Overgrow
Hardy Nature
IVs: 31 HP / 31 Atk / 31 Def / 31 SpA / 31 SpD / 31 Spe
EVs: 0 HP / 0 Atk / 0 Def / 0 SpA / 0 SpD / 0 Spe
Language: ChineseS
.CurrentFriendship=255
.MetDate=20260118";

        VerifyEggForGame(game, txt);
    }

    private static void VerifyEggForGame(GameVersion game, string txt)
    {
        var dev = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;

        var sav = BlankSaveFile.Get(game, "ALM");
        TrainerSettings.Register(sav);
        RecentTrainerCache.SetRecentTrainer(sav);

        var set = new ShowdownSet(txt);
        var pkm = sav.GenerateEgg(new RegenTemplate(set), out var almres);
        
        APILegality.EnableDevMode = dev;

        var la = new LegalityAnalysis(pkm);
        la.Valid.Should().BeTrue($"Egg should be legal. {DescribeLegalityFailures(la)}");
        pkm.IsEgg.Should().BeTrue("Result should be an egg");
    }

    private static void VerifyLegal(GameVersion game, string txt)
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

            var sav = BlankSaveFile.Get(game, "ALM");
            TrainerSettings.Register(sav);
            RecentTrainerCache.SetRecentTrainer(sav);
            EncounterMovesetGenerator.ResetFilters();

            var set = new ShowdownSet(txt);
            var almres = sav.GetLegalFromSet(set);
            var la = new LegalityAnalysis(almres.Created);
            la.Valid.Should().BeTrue($"Set for {game} should be legal. SetSpecies={set.Species}; SetForm={set.Form}; Status={almres.Status}; Species={almres.Created.Species}; Version={almres.Created.Version}; {DescribeLegalityFailures(la)}");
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

    private static string DescribeLegalityFailures(LegalityAnalysis analysis)
    {
        var messages = System.Linq.Enumerable.Select(
            System.Linq.Enumerable.Where(analysis.Results, z => z.Judgement != Severity.Valid),
            z => $"{z.Identifier}:{z.Judgement}:{z.Result}");

        return string.Join("; ", messages);
    }
}
