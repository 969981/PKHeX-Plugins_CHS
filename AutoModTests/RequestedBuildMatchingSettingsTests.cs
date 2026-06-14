using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

public static class RequestedBuildMatchingSettingsTests
{
    static RequestedBuildMatchingSettingsTests() => TestUtil.InitializePKHeXEnvironment();

    [Fact]
    public static void GetLegalFromSet_ShouldKeepRequestedBuildWhenEnabled()
    {
        const string setText = """
Pikachu @ Light Ball
Ability: Static
Level: 50
EVs: 4 Def / 252 SpA / 252 Spe
Timid Nature
- Thunderbolt
- Volt Switch
- Tera Blast
- Protect
""";

        var original = APILegality.MatchRequestedBuild;
        APILegality.MatchRequestedBuild = true;

        try
        {
            var result = Generate(GameVersion.SL, setText);

            result.Status.Should().Be(LegalizationResult.Regenerated);
            result.Created.Species.Should().Be((ushort)Species.Pikachu);
            result.Created.Nature.Should().Be(Nature.Timid);
            result.Created.EV_DEF.Should().Be(4);
            result.Created.EV_SPA.Should().Be(252);
            result.Created.EV_SPE.Should().Be(252);
            result.Created.Move1.Should().Be((int)Move.Thunderbolt);
            result.Created.Move2.Should().Be((int)Move.VoltSwitch);
            result.Created.Move3.Should().Be((int)Move.TeraBlast);
            result.Created.Move4.Should().Be((int)Move.Protect);
            new LegalityAnalysis(result.Created).Valid.Should().BeTrue();
        }
        finally
        {
            APILegality.MatchRequestedBuild = original;
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GetLegalFromSet_ShouldRelaxImpossibleMovesWhenDisabled()
    {
        const string setText = """
Pikachu @ Light Ball
Ability: Static
Level: 50
EVs: 4 Def / 252 SpA / 252 Spe
Timid Nature
- Roar of Time
- Volt Switch
- Tera Blast
- Protect
""";

        var original = APILegality.MatchRequestedBuild;

        try
        {
            var requested = new ShowdownSet(setText);
            APILegality.MatchRequestedBuild = true;
            var strictResult = Generate(GameVersion.SL, setText);
            strictResult.Status.Should().NotBe(LegalizationResult.Regenerated);

            TrainerSettings.Clear();

            APILegality.MatchRequestedBuild = false;
            var relaxedResult = Generate(GameVersion.SL, setText);

            relaxedResult.Status.Should().Be(LegalizationResult.Regenerated);
            relaxedResult.Created.Species.Should().Be((ushort)Species.Pikachu);
            relaxedResult.Created.Move1.Should().NotBe(requested.Moves[0]);
            new LegalityAnalysis(relaxedResult.Created).Valid.Should().BeTrue();
        }
        finally
        {
            APILegality.MatchRequestedBuild = original;
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GetLegalFromSet_ShouldSkipRequestedEVsWhenDisabled()
    {
        const string setText = """
Pikachu @ Light Ball
Ability: Static
Level: 50
EVs: 4 Def / 252 SpA / 252 Spe
Timid Nature
- Thunderbolt
- Volt Switch
- Tera Blast
- Protect
""";

        var original = APILegality.MatchRequestedBuild;
        APILegality.MatchRequestedBuild = false;

        try
        {
            var result = Generate(GameVersion.SL, setText);

            result.Status.Should().Be(LegalizationResult.Regenerated);
            SumEVs(result.Created).Should().Be(0, "requested EVs should be ignored when MatchRequestedBuild is disabled");
            new LegalityAnalysis(result.Created).Valid.Should().BeTrue();
        }
        finally
        {
            APILegality.MatchRequestedBuild = original;
            TrainerSettings.Clear();
        }
    }

    private static APILegality.AsyncLegalizationResult Generate(GameVersion version, string setText)
    {
        var sav = BlankSaveFile.Get(version, "ALM");
        var originalDevMode = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;
        TrainerSettings.Register(sav);
        RecentTrainerCache.SetRecentTrainer(sav);

        try
        {
            return sav.GetLegalFromSet(new ShowdownSet(setText));
        }
        finally
        {
            APILegality.EnableDevMode = originalDevMode;
        }
    }

    private static int SumEVs(PKM pk) => pk.EV_HP + pk.EV_ATK + pk.EV_DEF + pk.EV_SPA + pk.EV_SPD + pk.EV_SPE;
}
