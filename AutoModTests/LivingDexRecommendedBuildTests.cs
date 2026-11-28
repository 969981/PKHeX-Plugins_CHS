using System.Linq;
using System;
using System.Threading;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;
using static PKHeX.Core.Species;

namespace AutoModTests;

[Trait("Category", "LongRunning")]
public sealed class LivingDexRecommendedBuildTests : IDisposable
{
    public LivingDexRecommendedBuildTests()
    {
        TestUtil.InitializePKHeXEnvironment();
        ResetALMState();
    }

    private static void ResetALMState()
    {
        Legalizer.EnableEasterEggs = false;
        APILegality.UseTrainerData = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.MatchRequestedBuild = true;
        APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.AllowMintAdjusted;
        APILegality.MatchRequestedEVs = true;
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.StrictRequestedIVs;
        APILegality.GameVersionPriority = GameVersionPriorityType.NewestFirst;
        APILegality.PriorityOrder = [];
        APILegality.AllowBatchCommands = true;
        APILegality.Timeout = 99999;
    }

    public void Dispose()
    {
        Legalizer.EnableEasterEggs = false;
        APILegality.UseTrainerData = true;
        APILegality.SetAllLegalRibbons = false;
        APILegality.MatchRequestedBuild = true;
        APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.AllowMintAdjusted;
        APILegality.MatchRequestedEVs = true;
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.StrictRequestedIVs;
        APILegality.GameVersionPriority = GameVersionPriorityType.NewestFirst;
        APILegality.PriorityOrder = [];
        APILegality.AllowBatchCommands = true;
        APILegality.Timeout = 99999;
    }

    [Fact]
    public void GenerateLivingDex_WithRecommendedBattleBuildAppliesSpecialTankDefaults()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var cfg = new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
        };

        var generated = trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SW), cfg).ToList();
        var blissey = generated.Single(pk => pk.Species == (ushort)Blissey);

        blissey.Nature.Should().Be(Nature.Careful);
        blissey.EV_HP.Should().Be(252);
        blissey.EV_SPD.Should().Be(252);
        blissey.EV_DEF.Should().Be(4);
        blissey.IV_HP.Should().Be(31);
        blissey.IV_ATK.Should().Be(31);
        blissey.IV_DEF.Should().Be(31);
        blissey.IV_SPA.Should().Be(31);
        blissey.IV_SPD.Should().Be(31);
        blissey.IV_SPE.Should().Be(31);
        new LegalityAnalysis(blissey).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_WithRecommendedNaturePrefersNativeNatureWhenLegal()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.ZA) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(GameVersion.ZA), (ushort)Mewtwo);

        var mewtwo = trainer.GenerateLivingDex(personal, new LivingDexConfig
        {
            SetShiny = false,
            UseRecommendedBattleBuild = true,
        }).Single(pk => pk.Species == (ushort)Mewtwo);

        mewtwo.Nature.Should().Be(Nature.Timid);
        mewtwo.StatAlignment.Should().Be(Nature.Timid);
        new LegalityAnalysis(mewtwo).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_ZA_RecommendedBuildIsNotDroppedForShinyAlphaForms()
    {
        APILegality.UseTrainerData = false;
        var trainer = new SimpleTrainerInfo(GameVersion.ZA) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(GameVersion.ZA), (ushort)Blastoise);

        var generated = trainer.GenerateLivingDex(personal, new LivingDexConfig
        {
            IncludeForms = true,
            SetShiny = true,
            SetAlpha = true,
            UseRecommendedBattleBuild = true,
            UseRecommendedBattleNature = true,
            UseRecommendedBattleIVs = true,
            UseRecommendedBattleEVs = true,
            UseRecommendedBattleMoves = true,
        }).ToList();

        generated.Should().ContainSingle();
        var blastoise = generated[0];
        blastoise.IsShiny.Should().BeTrue();
        (blastoise is IAlphaReadOnly { IsAlpha: true }).Should().BeTrue("ZA Blastoise has legal shiny alpha encounters");
        blastoise.Nature.Should().Be(Nature.Serious);
        blastoise.EV_HP.Should().Be(252);
        blastoise.EV_DEF.Should().Be(128);
        blastoise.EV_SPE.Should().Be(128);
        new LegalityAnalysis(blastoise).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_WithRecommendedBattleBuildStillRespectsShinyPreference()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SL) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var cfg = new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = true,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
        };

        var generated = trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SL), cfg).ToList();

        generated.Should().NotBeEmpty();
        generated.Should().OnlyContain(pk => pk.IsShiny || SimpleEdits.IsShinyLockedSpeciesForm(pk.Species, pk.Form));
    }

    [Fact]
    public void GenerateLivingDex_RecommendedBattleBuildCanDisableRecommendedEVs()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var cfg = new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
            UseRecommendedBattleNature = true,
            UseRecommendedBattleIVs = true,
            UseRecommendedBattleEVs = false,
            UseRecommendedBattleMoves = true,
        };

        var generated = trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SW), cfg).ToList();
        var blissey = generated.Single(pk => pk.Species == (ushort)Blissey);

        blissey.Nature.Should().Be(Nature.Careful);
        blissey.EV_HP.Should().Be(0);
        blissey.EV_ATK.Should().Be(0);
        blissey.EV_DEF.Should().Be(0);
        blissey.EV_SPA.Should().Be(0);
        blissey.EV_SPD.Should().Be(0);
        blissey.EV_SPE.Should().Be(0);
        new LegalityAnalysis(blissey).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_RecommendedBattleBuildCanDisableRecommendedIVs()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var cfg = new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
            UseRecommendedBattleNature = true,
            UseRecommendedBattleIVs = false,
            UseRecommendedBattleEVs = true,
            UseRecommendedBattleMoves = true,
        };

        var generated = trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SW), cfg).ToList();
        var blissey = generated.Single(pk => pk.Species == (ushort)Blissey);
        var ivs = new[] { blissey.IV_HP, blissey.IV_ATK, blissey.IV_DEF, blissey.IV_SPA, blissey.IV_SPD, blissey.IV_SPE };

        blissey.Nature.Should().Be(Nature.Careful);
        ivs.Should().Contain(iv => iv != 31);
        blissey.EV_HP.Should().Be(252);
        blissey.EV_SPD.Should().Be(252);
        new LegalityAnalysis(blissey).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_RecommendedBattleBuildCanDisableRecommendedNature()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var cfg = new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
            UseRecommendedBattleNature = false,
            UseRecommendedBattleIVs = true,
            UseRecommendedBattleEVs = true,
            UseRecommendedBattleMoves = true,
        };

        var blisseyRuns = Enumerable.Range(0, 5)
            .Select(_ => trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SW), cfg).Single(pk => pk.Species == (ushort)Blissey))
            .ToArray();
        var blissey = blisseyRuns[0];

        blisseyRuns.Should().Contain(pk => pk.Nature != Nature.Careful);
        blissey.EV_HP.Should().Be(252);
        blissey.EV_SPD.Should().Be(252);
        blisseyRuns.Should().OnlyContain(pk => new LegalityAnalysis(pk).Valid);
    }

    [Fact]
    public void GenerateLivingDex_RecommendedBattleBuildCanDisableRecommendedMoves()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var withMoves = trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SW), new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
            UseRecommendedBattleNature = true,
            UseRecommendedBattleIVs = true,
            UseRecommendedBattleEVs = true,
            UseRecommendedBattleMoves = true,
        }).Single(pk => pk.Species == (ushort)Blissey);

        var withoutMoves = trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SW), new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
            UseRecommendedBattleNature = true,
            UseRecommendedBattleIVs = true,
            UseRecommendedBattleEVs = true,
            UseRecommendedBattleMoves = false,
        }).Single(pk => pk.Species == (ushort)Blissey);

        withMoves.Moves.Should().NotEqual(withoutMoves.Moves);
        new LegalityAnalysis(withMoves).Valid.Should().BeTrue();
        new LegalityAnalysis(withoutMoves).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_RecommendedBattleBuildUsesZeroSpeedIVForTrickRoomProfile()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var cfg = new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
        };

        var generated = trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SW), cfg).ToList();
        var snorlax = generated.Single(pk => pk.Species == (ushort)Snorlax);

        snorlax.Nature.Should().Be(Nature.Brave);
        snorlax.EV_HP.Should().Be(252);
        snorlax.EV_ATK.Should().Be(252);
        snorlax.IV_SPE.Should().Be(0);
        new LegalityAnalysis(snorlax).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_CustomShowdownBuildOverridesProvidedFieldsAndCompletesMissingRecommendations()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var cfg = new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
            CustomShowdownSets = "Blissey\nBold Nature",
        };

        var generated = trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SW), cfg).ToList();
        var blissey = generated.Single(pk => pk.Species == (ushort)Blissey);

        blissey.Nature.Should().Be(Nature.Bold);
        blissey.EV_HP.Should().Be(252);
        blissey.EV_DEF.Should().Be(4);
        blissey.EV_SPD.Should().Be(252);
        blissey.IV_HP.Should().Be(31);
        blissey.IV_ATK.Should().Be(31);
        blissey.Moves.Should().Contain(move => move != 0);
        new LegalityAnalysis(blissey).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_CustomShowdownBuildKeepsNatureIVsEVsAndMoves()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var cfg = new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
            CustomShowdownSets = """
                Pikachu
                Timid Nature
                EVs: 4 HP / 252 SpA / 252 Spe
                IVs: 0 Atk
                - Thunderbolt
                - Quick Attack
                - Iron Tail
                - Nasty Plot
                """,
        };

        var generated = trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SW), cfg).ToList();
        var pikachu = generated.Single(pk => pk.Species == (ushort)Pikachu);

        pikachu.Nature.Should().Be(Nature.Timid);
        pikachu.StatAlignment.Should().Be(Nature.Timid);
        pikachu.IV_HP.Should().Be(31);
        pikachu.IV_ATK.Should().Be(0);
        pikachu.IV_DEF.Should().Be(31);
        pikachu.IV_SPA.Should().Be(31);
        pikachu.IV_SPD.Should().Be(31);
        pikachu.IV_SPE.Should().Be(31);
        pikachu.EV_HP.Should().Be(4);
        pikachu.EV_ATK.Should().Be(0);
        pikachu.EV_DEF.Should().Be(0);
        pikachu.EV_SPA.Should().Be(252);
        pikachu.EV_SPD.Should().Be(0);
        pikachu.EV_SPE.Should().Be(252);
        pikachu.Moves.Should().BeEquivalentTo(new ushort[] { (ushort)Move.Thunderbolt, (ushort)Move.QuickAttack, (ushort)Move.IronTail, (ushort)Move.NastyPlot });
        new LegalityAnalysis(pikachu).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_CustomShowdownBuildMatchesSpeciesAndForm()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var cfg = new LivingDexConfig
        {
            IncludeForms = true,
            SetShiny = false,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
            CustomShowdownSets = "Meowstic-F\nBold Nature",
        };

        var generated = trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SW), cfg).ToList();
        var meowsticForms = generated.Where(pk => pk.Species == (ushort)Meowstic).ToArray();

        meowsticForms.Should().Contain(pk => pk.Form == 0);
        meowsticForms.Should().Contain(pk => pk.Form == 1);
        meowsticForms.Single(pk => pk.Form == 1).Nature.Should().Be(Nature.Bold);
        meowsticForms.Single(pk => pk.Form == 0).Nature.Should().NotBe(Nature.Bold);
        meowsticForms.Should().OnlyContain(pk => new LegalityAnalysis(pk).Valid);
    }

    [Fact]
    public void GenerateLivingDex_InvalidCustomShowdownBuildFallsBackWithoutStoppingGeneration()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var cfg = new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
            CustomShowdownSets = "Pikachu\n- Explosion",
        };
        var generated = new System.Collections.Generic.List<PKM>();

        var report = trainer.GenerateLivingDex(
            GameData.GetPersonal(GameVersion.SW),
            cfg,
            generated.Add,
            CancellationToken.None);
        var pikachu = generated.Single(pk => pk.Species == (ushort)Pikachu);

        report.Cancelled.Should().BeFalse();
        report.FailedTargets.Should().BeEmpty();
        pikachu.Moves.Should().NotContain((ushort)Move.Explosion);
        new LegalityAnalysis(pikachu).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_InvalidCustomAbilityFallsBackWithoutStoppingGeneration()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var cfg = new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
            CustomShowdownSets = """
                Pikachu
                Ability: Wonder Guard
                Timid Nature
                """,
        };

        var generated = new System.Collections.Generic.List<PKM>();
        var report = trainer.GenerateLivingDex(
            GameData.GetPersonal(GameVersion.SW),
            cfg,
            generated.Add,
            CancellationToken.None);
        var pikachu = generated.Single(pk => pk.Species == (ushort)Pikachu);

        report.Cancelled.Should().BeFalse();
        report.FailedTargets.Should().BeEmpty();
        pikachu.Ability.Should().NotBe((int)Ability.WonderGuard);
        pikachu.Nature.Should().Be(Nature.Timid);
        new LegalityAnalysis(pikachu).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_CustomShowdownShinyIsUsedWhenGlobalShinyDoesNotForceOff()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var cfg = new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = null,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
            CustomShowdownSets = """
                Pikachu
                Shiny: Yes
                Timid Nature
                """,
        };

        var generated = trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SW), cfg).ToList();
        var pikachu = generated.Single(pk => pk.Species == (ushort)Pikachu);

        pikachu.IsShiny.Should().BeTrue();
        pikachu.Nature.Should().Be(Nature.Timid);
        new LegalityAnalysis(pikachu).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_GlobalNonShinyOverridesCustomShowdownShiny()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var cfg = new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
            CustomShowdownSets = """
                Pikachu
                Shiny: Yes
                Timid Nature
                """,
        };

        var generated = trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SW), cfg).ToList();
        var pikachu = generated.Single(pk => pk.Species == (ushort)Pikachu);

        pikachu.IsShiny.Should().BeFalse();
        pikachu.Nature.Should().Be(Nature.Timid);
        new LegalityAnalysis(pikachu).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_GlobalShinySurvivesIllegalCustomBuildFallback()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var cfg = new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = true,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
            CustomShowdownSets = "Pikachu\n- Explosion",
        };

        var generated = trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SW), cfg).ToList();
        var pikachu = generated.Single(pk => pk.Species == (ushort)Pikachu);

        pikachu.IsShiny.Should().BeTrue();
        pikachu.Moves.Should().NotContain((ushort)Move.Explosion);
        new LegalityAnalysis(pikachu).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_ShinyLockedTargetUsesLegalNonShiny()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var cfg = new LivingDexConfig
        {
            IncludeForms = true,
            SetShiny = true,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
        };

        var generated = trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SW), cfg).ToList();
        var capPikachu = generated.Single(pk => pk.Species == (ushort)Pikachu && pk.Form == 1);

        SimpleEdits.IsShinyLockedSpeciesForm(capPikachu.Species, capPikachu.Form).Should().BeTrue();
        capPikachu.IsShiny.Should().BeFalse();
        new LegalityAnalysis(capPikachu).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_RecommendedBuildPrioritizesConfiguredTargetVersion()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var originalPriority = APILegality.GameVersionPriority;
        var originalOrder = APILegality.PriorityOrder.ToArray();
        try
        {
            APILegality.GameVersionPriority = GameVersionPriorityType.PriorityOrder;
            APILegality.PriorityOrder = [GameVersion.SW, GameVersion.SH];

            var cfg = new LivingDexConfig
            {
                IncludeForms = false,
                SetShiny = false,
                SetAlpha = false,
                UseRecommendedBattleBuild = true,
                LivingDexTargetVersion = GameVersion.SH,
            };

            var generated = trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SW), cfg).ToList();
            var blissey = generated.Single(pk => pk.Species == (ushort)Blissey);

            blissey.Version.Should().Be(GameVersion.SH);
            new LegalityAnalysis(blissey).Valid.Should().BeTrue();
        }
        finally
        {
            APILegality.GameVersionPriority = originalPriority;
            APILegality.PriorityOrder = [.. originalOrder];
        }
    }

    [Fact]
    public void GenerateLivingDex_RecommendedBuildPrioritizesConfiguredTargetGeneration()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var cfg = new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
            LivingDexTargetGeneration = 7,
        };

        var generated = trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SW), cfg).ToList();
        var blissey = generated.Single(pk => pk.Species == (ushort)Blissey);

        blissey.Version.Generation.Should().Be(7);
        new LegalityAnalysis(blissey).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_ConfiguredTargetVersionWinsWhenGenerationConflicts()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);

        var cfg = new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
            LivingDexTargetVersion = GameVersion.SH,
            LivingDexTargetGeneration = 7,
        };

        var generated = trainer.GenerateLivingDex(GameData.GetPersonal(GameVersion.SW), cfg).ToList();
        var blissey = generated.Single(pk => pk.Species == (ushort)Blissey);

        blissey.Version.Should().Be(GameVersion.SH);
        new LegalityAnalysis(blissey).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_MinimumLevelPriorityCanDropRequestedMovesToKeepLowerLevel()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        const string customSet = """
            Charizard
            - Inferno
            """;

        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(GameVersion.SW), (ushort)Charizard);
        var preferMoves = trainer.GenerateLivingDex(personal, new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
            UseLivingDexMinimumLevel = true,
            LivingDexMinimumLevelPriority = LivingDexMinimumLevelPriority.PreferMoves,
            CustomShowdownSets = customSet,
        }).Single(pk => pk.Species == (ushort)Charizard);

        var preferMinimumLevel = trainer.GenerateLivingDex(personal, new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
            UseLivingDexMinimumLevel = true,
            LivingDexMinimumLevelPriority = LivingDexMinimumLevelPriority.PreferMinimumLevel,
            CustomShowdownSets = customSet,
        }).Single(pk => pk.Species == (ushort)Charizard);

        preferMoves.Moves.Should().Contain((ushort)Move.Inferno);
        preferMoves.CurrentLevel.Should().BeGreaterThan(preferMinimumLevel.CurrentLevel);
        preferMinimumLevel.Moves.Should().NotContain((ushort)Move.Inferno);
        new LegalityAnalysis(preferMoves).Valid.Should().BeTrue();
        new LegalityAnalysis(preferMinimumLevel).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_MinimumLevelSettingPreservesDefaultLevelWhenDisabled()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(GameVersion.SW), (ushort)Charizard);

        var defaultResult = trainer.GenerateLivingDex(personal, new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseLivingDexMinimumLevel = false,
        }).Single(pk => pk.Species == (ushort)Charizard);

        var minimumLevelResult = trainer.GenerateLivingDex(personal, new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseLivingDexMinimumLevel = true,
            LivingDexMinimumLevelPriority = LivingDexMinimumLevelPriority.PreferMinimumLevel,
        }).Single(pk => pk.Species == (ushort)Charizard);

        defaultResult.CurrentLevel.Should().Be(100);
        minimumLevelResult.CurrentLevel.Should().BeLessThan(defaultResult.CurrentLevel);
        new LegalityAnalysis(defaultResult).Valid.Should().BeTrue();
        new LegalityAnalysis(minimumLevelResult).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_LeafGreenWithAnyTargetVersionDoesNotStopBeforeFirstEntry()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.LG) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(GameVersion.LG), (ushort)Bulbasaur);
        var generated = new System.Collections.Generic.List<PKM>();

        var report = trainer.GenerateLivingDex(
            personal,
            new LivingDexConfig
            {
                IncludeForms = false,
                SetShiny = false,
                SetAlpha = false,
                UseRecommendedBattleBuild = true,
                LivingDexTargetVersion = GameVersion.Any,
            },
            generated.Add,
            CancellationToken.None);

        report.Cancelled.Should().BeFalse();
        generated.Should().ContainSingle(pk => pk.Species == (ushort)Bulbasaur);
        new LegalityAnalysis(generated.Single()).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_GlobalShinyDoesNotAcceptNonShinyCoreFallback()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.LG) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var generated = new System.Collections.Generic.List<PKM>();

        var report = trainer.GenerateLivingDex(
            GameData.GetPersonal(GameVersion.LG),
            new LivingDexConfig
            {
                IncludeForms = false,
                SetShiny = true,
                SetAlpha = false,
                UseRecommendedBattleBuild = true,
            },
            generated.Add,
            CancellationToken.None);

        report.Cancelled.Should().BeFalse();
        report.FailedTargets.Should().BeEmpty("LG shiny Living Dex should not randomly lose legal shiny targets");
        generated
            .Where(pk => !pk.IsShiny && !IsExpectedLivingDexNonShinyLock(trainer, pk))
            .Should().BeEmpty("global shiny Living Dex must not silently accept non-shiny core fallback results");
    }

    [Theory]
    [InlineData((ushort)Mewtwo, 0)]
    [InlineData((ushort)Latias, 0)]
    [InlineData((ushort)Latios, 0)]
    [InlineData((ushort)Kyogre, 0)]
    [InlineData((ushort)Groudon, 0)]
    [InlineData((ushort)Rayquaza, 0)]
    [InlineData((ushort)Heatran, 0)]
    [InlineData((ushort)Darkrai, 0)]
    [InlineData((ushort)Terrakion, 0)]
    [InlineData((ushort)Keldeo, 1)]
    public void GenerateLivingDex_ZAShinyLivingDexKeepsPreviewedFailedTargetsLegalInsteadOfFailing(ushort species, byte form)
    {
        var trainer = new SimpleTrainerInfo(GameVersion.ZA) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(GameVersion.ZA), species, true);
        var generated = new System.Collections.Generic.List<PKM>();

        var report = trainer.GenerateLivingDex(
            personal,
            new LivingDexConfig
            {
                IncludeForms = true,
                SetShiny = true,
                SetAlpha = true,
                UseRecommendedBattleBuild = true,
            },
            generated.Add,
            CancellationToken.None);

        report.Cancelled.Should().BeFalse();
        report.FailedTargets.Should().BeEmpty("ZA shiny-locked encounters should keep generating legal non-shiny Pokemon instead of failing the target");
        var result = generated.Should().ContainSingle(pk => pk.Species == species && pk.Form == form).Subject;
        new LegalityAnalysis(result).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_ZAShinyAlphaAllFormsRecommendedBuildCompletes()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.ZA) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var generated = new System.Collections.Generic.List<PKM>();

        var report = trainer.GenerateLivingDex(
            GameData.GetPersonal(GameVersion.ZA),
            new LivingDexConfig
            {
                IncludeForms = true,
                SetShiny = true,
                SetAlpha = true,
                UseRecommendedBattleBuild = true,
            },
            generated.Add,
            CancellationToken.None);

        report.Cancelled.Should().BeFalse();
        report.FailedTargets.Should().BeEmpty("ZA shiny Alpha all-form Living Dex should prefer legal fallback over failed targets");
        report.Generated.Should().Be(generated.Count);
        report.ProcessedTargets.Should().Be(generated.Count);
        generated.Should().OnlyContain(pk => new LegalityAnalysis(pk).Valid);
    }

    [Fact]
    public void GenerateLivingDex_LeafGreenShinyMewUsesCompatibleFarawayIsland()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.LG) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(GameVersion.LG), (ushort)Mew);
        var generated = new System.Collections.Generic.List<PKM>();

        var report = trainer.GenerateLivingDex(
            personal,
            new LivingDexConfig
            {
                IncludeForms = false,
                SetShiny = true,
                SetAlpha = false,
                UseRecommendedBattleBuild = true,
            },
            generated.Add,
            CancellationToken.None);

        report.Cancelled.Should().BeFalse();
        report.FailedTargets.Should().BeEmpty("Faraway Island Mew should be allowed as a compatible Gen 3 shiny source for a LeafGreen Living Dex");
        var mew = generated.Should().ContainSingle(pk => pk.Species == (ushort)Mew).Subject;
        mew.IsShiny.Should().BeTrue();
        new LegalityAnalysis(mew).Valid.Should().BeTrue();
    }

    [Fact]
    public void LeafGreenShinyMewDirectShowdownUsesCompatibleFarawayIsland()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.LG) { OT = "ALMUT" };
        var set = new ShowdownSet("Mew\nLevel: 100\nShiny: Yes");

        var result = trainer.GetLegalFromSet(set);
        var legality = new LegalityAnalysis(result.Created);

        result.Status.Should().Be(LegalizationResult.Regenerated, legality.Report(true));
        result.Created.IsShiny.Should().BeTrue();
        legality.Valid.Should().BeTrue(legality.Report());
    }

    [Fact]
    public void GenerateLivingDex_LeafGreenShinyCelebiFallsBackToLegalNonShinyEvent()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.LG) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(GameVersion.LG), (ushort)Celebi);
        var generated = new System.Collections.Generic.List<PKM>();

        var report = trainer.GenerateLivingDex(
            personal,
            new LivingDexConfig
            {
                IncludeForms = false,
                SetShiny = true,
                SetAlpha = false,
                UseRecommendedBattleBuild = true,
            },
            generated.Add,
            CancellationToken.None);

        report.Cancelled.Should().BeFalse();
        report.FailedTargets.Should().BeEmpty("Gen 3 Celebi has no legal shiny event source, so Living Dex should keep legality and generate the non-shiny event");
        var celebi = generated.Should().ContainSingle(pk => pk.Species == (ushort)Celebi).Subject;
        celebi.IsShiny.Should().BeFalse();
        new LegalityAnalysis(celebi).Valid.Should().BeTrue();
    }

    [Fact]
    public void GenerateLivingDex_LeafGreenNativeOnlyFallsBackToCompatibleVersionForShinyRegirock()
    {
        APILegality.GameVersionPriority = GameVersionPriorityType.NativeOnly;
        var trainer = new SimpleTrainerInfo(GameVersion.LG) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(GameVersion.LG), (ushort)Regirock);
        var generated = new System.Collections.Generic.List<PKM>();

        var report = trainer.GenerateLivingDex(
            personal,
            new LivingDexConfig
            {
                IncludeForms = false,
                SetShiny = true,
                SetAlpha = false,
                UseRecommendedBattleBuild = true,
            },
            generated.Add,
            CancellationToken.None);

        report.Cancelled.Should().BeFalse();
        report.FailedTargets.Should().BeEmpty("Living Dex should prefer LeafGreen but still try compatible Gen 3 sources when a target is not native to LeafGreen");
        var regirock = generated.Should().ContainSingle(pk => pk.Species == (ushort)Regirock).Subject;
        regirock.IsShiny.Should().BeTrue();
        new LegalityAnalysis(regirock).Valid.Should().BeTrue();
    }

    private sealed class SingleSpeciesPersonalTable(IPersonalTable inner, ushort species, bool forcePresent = false) : IPersonalTable
    {
        public ushort MaxSpeciesID => species;
        public int Count => inner.Count;
        public PersonalInfo this[int index] => inner[index];
        public PersonalInfo this[ushort species, byte form] => inner[species, form];
        public int GetFormIndex(ushort species, byte form) => inner.GetFormIndex(species, form);
        public PersonalInfo GetFormEntry(ushort species, byte form) => inner.GetFormEntry(species, form);
        public bool IsSpeciesInGame(ushort requestedSpecies) => requestedSpecies == species && (forcePresent || inner.IsSpeciesInGame(requestedSpecies));
        public bool IsPresentInGame(ushort requestedSpecies, byte form) => requestedSpecies == species && (forcePresent || inner.IsPresentInGame(requestedSpecies, form));
    }

    private static bool IsExpectedLivingDexNonShinyLock(ITrainerInfo trainer, PKM pk) =>
        SimpleEdits.IsShinyLockedSpeciesForm(pk.Species, pk.Form) ||
        trainer.Context == EntityContext.Gen3 && pk.Species == (ushort)Celebi;
}
