using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
public static class RequestedBuildMatchingSettingsTests
{
    static RequestedBuildMatchingSettingsTests() => TestUtil.ResetMutableSettings();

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
            result.Created.StatAlignment.Should().Be(Nature.Timid, "the default mint-adjusted policy preserves the requested competitive nature effect");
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

    [Fact]
    public static void GetLegalFromSet_ShouldSkipRequestedEVsWhenMatchRequestedEVsDisabled()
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

        var originalBuild = APILegality.MatchRequestedBuild;
        var originalMatchEVs = APILegality.MatchRequestedEVs;
        var originalNaturePolicy = APILegality.RequestedNatureMatchPolicy;

        try
        {
            APILegality.MatchRequestedBuild = true;
            APILegality.MatchRequestedEVs = false;
            APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.AllowMintAdjusted;

            var result = Generate(GameVersion.SL, setText);

            result.Status.Should().Be(LegalizationResult.Regenerated);
            result.Created.StatAlignment.Should().Be(Nature.Timid, "EV matching can be disabled independently while retaining the requested stat nature");
            SumEVs(result.Created).Should().Be(0, "EV matching should be independently disableable while keeping requested nature matching active");
            result.Created.Move1.Should().Be((int)Move.Thunderbolt);
            new LegalityAnalysis(result.Created).Valid.Should().BeTrue();
        }
        finally
        {
            APILegality.MatchRequestedBuild = originalBuild;
            APILegality.MatchRequestedEVs = originalMatchEVs;
            APILegality.RequestedNatureMatchPolicy = originalNaturePolicy;
            TrainerSettings.Clear();
        }
    }

    [Theory]
    [InlineData(Nature.Timid)]
    [InlineData(Nature.Jolly)]
    [InlineData(Nature.Modest)]
    public static void GetLegalFromSet_ShouldKeepNativeNatureOnlyInPLAWhenPolicyRequiresIt(Nature requestedNature)
    {
        var setText = $$"""
Pikachu
Ability: Static
Level: 50
{{requestedNature}} Nature
""";

        var originalBuild = APILegality.MatchRequestedBuild;
        var originalMatchEVs = APILegality.MatchRequestedEVs;
        var originalNaturePolicy = APILegality.RequestedNatureMatchPolicy;

        try
        {
            APILegality.MatchRequestedBuild = true;
            APILegality.MatchRequestedEVs = true;
            APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.NativeOnly;

            var result = Generate(GameVersion.PLA, setText);

            result.Status.Should().Be(LegalizationResult.Regenerated);
            result.Created.StatAlignment.Should().Be(result.Created.Nature, "NativeOnly should not keep a separate mint-adjusted nature");
            new LegalityAnalysis(result.Created).Valid.Should().BeTrue();
        }
        finally
        {
            APILegality.MatchRequestedBuild = originalBuild;
            APILegality.MatchRequestedEVs = originalMatchEVs;
            APILegality.RequestedNatureMatchPolicy = originalNaturePolicy;
            TrainerSettings.Clear();
        }
    }

    [Theory]
    [InlineData(Nature.Timid)]
    [InlineData(Nature.Jolly)]
    [InlineData(Nature.Modest)]
    public static void GetLegalFromSet_ShouldApplyRequestedStatNatureInPLAWhenMintAdjustedPolicyIsUsed(Nature requestedNature)
    {
        var setText = $$"""
Pikachu
Ability: Static
Level: 50
{{requestedNature}} Nature
""";

        var originalBuild = APILegality.MatchRequestedBuild;
        var originalMatchEVs = APILegality.MatchRequestedEVs;
        var originalNaturePolicy = APILegality.RequestedNatureMatchPolicy;

        try
        {
            APILegality.MatchRequestedBuild = true;
            APILegality.MatchRequestedEVs = true;
            APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.AllowMintAdjusted;

            var result = Generate(GameVersion.PLA, setText);

            result.Status.Should().Be(LegalizationResult.Regenerated);
            result.Created.StatAlignment.Should().Be(requestedNature, "AllowMintAdjusted should preserve the requested competitive nature effect when the target format supports it");
            new LegalityAnalysis(result.Created).Valid.Should().BeTrue();
        }
        finally
        {
            APILegality.MatchRequestedBuild = originalBuild;
            APILegality.MatchRequestedEVs = originalMatchEVs;
            APILegality.RequestedNatureMatchPolicy = originalNaturePolicy;
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GetLegalFromSet_ShouldPreferHigherLegalIVsForConstrainedGen3ShinyStaticWhenConfigured()
    {
        const string setText = """
Mew
Level: 100
Shiny: Yes
Jolly Nature
""";

        var originalBuild = APILegality.MatchRequestedBuild;
        var originalMatchEVs = APILegality.MatchRequestedEVs;
        var originalNaturePolicy = APILegality.RequestedNatureMatchPolicy;
        var originalConstrainedIVStrategy = APILegality.ConstrainedIVStrategy;

        try
        {
            APILegality.MatchRequestedBuild = true;
            APILegality.MatchRequestedEVs = true;
            APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.NativeOnly;
            APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.StrictRequestedIVs;

            var strictAverage = AverageIVSum(GameVersion.E, setText, attempts: 32);

            TrainerSettings.Clear();

            APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVs;

            var preferredAverage = AverageIVSum(GameVersion.E, setText, attempts: 32);

            preferredAverage.Should().BeGreaterThan(strictAverage + 15, $"strict average IV sum={strictAverage:F2}, preferred average IV sum={preferredAverage:F2}; the preferred strategy should find meaningfully stronger legal shiny candidates");
        }
        finally
        {
            APILegality.MatchRequestedBuild = originalBuild;
            APILegality.MatchRequestedEVs = originalMatchEVs;
            APILegality.RequestedNatureMatchPolicy = originalNaturePolicy;
            APILegality.ConstrainedIVStrategy = originalConstrainedIVStrategy;
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GetLegalFromSet_ShouldPreferHigherLegalIVsForConstrainedGen3OrdinaryStaticWhenConfigured()
    {
        const string setText = """
Mew
Level: 100
Jolly Nature
""";

        var originalBuild = APILegality.MatchRequestedBuild;
        var originalMatchEVs = APILegality.MatchRequestedEVs;
        var originalNaturePolicy = APILegality.RequestedNatureMatchPolicy;
        var originalConstrainedIVStrategy = APILegality.ConstrainedIVStrategy;

        try
        {
            APILegality.MatchRequestedBuild = true;
            APILegality.MatchRequestedEVs = true;
            APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.NativeOnly;
            APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.StrictRequestedIVs;

            var strictAverage = AverageIVSum(GameVersion.E, setText, attempts: 32);

            TrainerSettings.Clear();

            APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVs;

            var preferredAverage = AverageIVSum(GameVersion.E, setText, attempts: 32);

            preferredAverage.Should().BeGreaterThan(strictAverage + 15, $"strict average IV sum={strictAverage:F2}, preferred average IV sum={preferredAverage:F2}; ordinary correlated encounters should benefit from candidate rescoring");
        }
        finally
        {
            APILegality.MatchRequestedBuild = originalBuild;
            APILegality.MatchRequestedEVs = originalMatchEVs;
            APILegality.RequestedNatureMatchPolicy = originalNaturePolicy;
            APILegality.ConstrainedIVStrategy = originalConstrainedIVStrategy;
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GenerateEgg_ShouldPreserveRequestedZeroAttackWhenCompetitiveZeroStrategyIsUsed()
    {
        const string setText = """
Magikarp
Ability: Swift Swim
Level: 1
Egg: Yes
Shiny: Yes
Jolly Nature
IVs: 31 HP / 0 Atk / 31 Def / 31 SpA / 31 SpD / 31 Spe
""";

        var originalBuild = APILegality.MatchRequestedBuild;
        var originalMatchEVs = APILegality.MatchRequestedEVs;
        var originalNaturePolicy = APILegality.RequestedNatureMatchPolicy;
        var originalConstrainedIVStrategy = APILegality.ConstrainedIVStrategy;

        try
        {
            APILegality.MatchRequestedBuild = true;
            APILegality.MatchRequestedEVs = true;
            APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.NativeOnly;
            APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes;

            var result = GenerateEgg(GameVersion.E, setText);

            result.Status.Should().Be(LegalizationResult.Regenerated);
            result.Created.IsEgg.Should().BeTrue();
            result.Created.IsShiny.Should().BeTrue();
            result.Created.Nature.Should().Be(Nature.Jolly);
            result.Created.IV_ATK.Should().Be(0, "the competitive-zero preservation strategy should keep the explicitly requested 0 Atk IV in constrained shiny egg scenarios");
            new LegalityAnalysis(result.Created).Valid.Should().BeTrue();
        }
        finally
        {
            APILegality.MatchRequestedBuild = originalBuild;
            APILegality.MatchRequestedEVs = originalMatchEVs;
            APILegality.RequestedNatureMatchPolicy = originalNaturePolicy;
            APILegality.ConstrainedIVStrategy = originalConstrainedIVStrategy;
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GenerateEgg_ShouldPreferHigherLegalIVsForConstrainedGen3EventEggWhenConfigured()
    {
        const string setText = """
Farfetch'd
Level: 5
Jolly Nature
IVs: 31 HP / 31 Atk / 31 Def / 31 SpA / 31 SpD / 31 Spe
- Wish
- Yawn
""";

        var originalBuild = APILegality.MatchRequestedBuild;
        var originalMatchEVs = APILegality.MatchRequestedEVs;
        var originalNaturePolicy = APILegality.RequestedNatureMatchPolicy;
        var originalConstrainedIVStrategy = APILegality.ConstrainedIVStrategy;

        try
        {
            APILegality.MatchRequestedBuild = true;
            APILegality.MatchRequestedEVs = true;
            APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.NativeOnly;
            APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.StrictRequestedIVs;

            var strictAverage = AverageEggIVSum(GameVersion.FR, setText, attempts: 8);

            TrainerSettings.Clear();

            APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVs;

            var preferredAverage = AverageEggIVSum(GameVersion.FR, setText, attempts: 8);

            preferredAverage.Should().BeGreaterThan(strictAverage + 25, "old-generation event eggs should also resample correlated legal candidates and keep the strongest legal IV spread when higher-IV optimization is enabled");
        }
        finally
        {
            APILegality.MatchRequestedBuild = originalBuild;
            APILegality.MatchRequestedEVs = originalMatchEVs;
            APILegality.RequestedNatureMatchPolicy = originalNaturePolicy;
            APILegality.ConstrainedIVStrategy = originalConstrainedIVStrategy;
            TrainerSettings.Clear();
        }
    }

    [Fact]
    public static void GenerateEgg_ShouldPreserveRequestedZeroSpeedWhenCompetitiveZeroStrategyIsUsed()
    {
        const string setText = """
Magikarp
Ability: Swift Swim
Level: 1
Egg: Yes
Shiny: Yes
Quiet Nature
IVs: 31 HP / 31 Atk / 31 Def / 31 SpA / 31 SpD / 0 Spe
""";

        var originalBuild = APILegality.MatchRequestedBuild;
        var originalMatchEVs = APILegality.MatchRequestedEVs;
        var originalNaturePolicy = APILegality.RequestedNatureMatchPolicy;
        var originalConstrainedIVStrategy = APILegality.ConstrainedIVStrategy;

        try
        {
            APILegality.MatchRequestedBuild = true;
            APILegality.MatchRequestedEVs = true;
            APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.NativeOnly;
            APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes;

            var result = GenerateEgg(GameVersion.E, setText);

            result.Status.Should().Be(LegalizationResult.Regenerated);
            result.Created.IsEgg.Should().BeTrue();
            result.Created.IsShiny.Should().BeTrue();
            result.Created.Nature.Should().Be(Nature.Quiet);
            result.Created.IV_SPE.Should().Be(0, "the competitive-zero preservation strategy should keep the explicitly requested 0 Spe IV in constrained shiny egg scenarios");
            new LegalityAnalysis(result.Created).Valid.Should().BeTrue();
        }
        finally
        {
            APILegality.MatchRequestedBuild = originalBuild;
            APILegality.MatchRequestedEVs = originalMatchEVs;
            APILegality.RequestedNatureMatchPolicy = originalNaturePolicy;
            APILegality.ConstrainedIVStrategy = originalConstrainedIVStrategy;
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

    private static APILegality.AsyncLegalizationResult GenerateEgg(GameVersion version, string setText)
    {
        var sav = BlankSaveFile.Get(version, "ALM");
        var originalDevMode = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;
        TrainerSettings.Register(sav);
        RecentTrainerCache.SetRecentTrainer(sav);

        try
        {
            var regen = new RegenTemplate(new ShowdownSet(setText));
            var created = sav.GenerateEgg(regen, out var status);
            return new APILegality.AsyncLegalizationResult(created, status);
        }
        finally
        {
            APILegality.EnableDevMode = originalDevMode;
        }
    }

    private static double AverageIVSum(GameVersion version, string setText, int attempts)
    {
        int total = 0;
        for (int i = 0; i < attempts; i++)
            total += SumIVs(Generate(version, setText).Created);

        return total / (double)attempts;
    }

    private static double AverageEggIVSum(GameVersion version, string setText, int attempts)
    {
        int total = 0;
        for (int i = 0; i < attempts; i++)
            total += SumIVs(GenerateEgg(version, setText).Created);

        return total / (double)attempts;
    }

    private static int SumEVs(PKM pk) => pk.EV_HP + pk.EV_ATK + pk.EV_DEF + pk.EV_SPA + pk.EV_SPD + pk.EV_SPE;
    private static int SumIVs(PKM pk) => pk.IV_HP + pk.IV_ATK + pk.IV_DEF + pk.IV_SPA + pk.IV_SPD + pk.IV_SPE;
}
