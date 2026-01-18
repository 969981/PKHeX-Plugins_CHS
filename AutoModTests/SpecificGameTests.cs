using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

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

        var trainer = TrainerSettings.GetSavedTrainerData(game);
        RecentTrainerCache.SetRecentTrainer(trainer);

        var set = new ShowdownSet(txt);
        var pkm = sav.GenerateEgg(new RegenTemplate(set), out var almres);
        
        APILegality.EnableDevMode = dev;

        var la = new LegalityAnalysis(pkm);
        la.Valid.Should().BeTrue("Egg should be legal");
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

        var trainer = TrainerSettings.GetSavedTrainerData(game);
        RecentTrainerCache.SetRecentTrainer(trainer);

        var set = new ShowdownSet(txt);
        var pkm = sav.GenerateEgg(new RegenTemplate(set), out var almres);
        
        APILegality.EnableDevMode = dev;

        var la = new LegalityAnalysis(pkm);
        la.Valid.Should().BeTrue("Egg should be legal");
        pkm.IsEgg.Should().BeTrue("Result should be an egg");
    }

    private static void VerifyLegal(GameVersion game, string txt)
    {
        var dev = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;

        var sav = BlankSaveFile.Get(game, "ALM");
        TrainerSettings.Register(sav);

        var trainer = TrainerSettings.GetSavedTrainerData(game);
        RecentTrainerCache.SetRecentTrainer(trainer);

        var set = new ShowdownSet(txt);
        var almres = sav.GetLegalFromSet(set);
        APILegality.EnableDevMode = dev;

        var la = new LegalityAnalysis(almres.Created);
        la.Valid.Should().BeTrue($"Set for {game} should be legal");
    }
}
