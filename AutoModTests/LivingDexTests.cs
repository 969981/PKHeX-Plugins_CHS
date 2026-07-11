using System.Collections.Generic;
using System.Linq;
using System.Threading;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;
using static PKHeX.Core.GameVersion;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace AutoModTests;

public static class LivingDexTests
{
    static LivingDexTests() => TestUtil.InitializePKHeXEnvironment();

    private static readonly GameVersion[] SupportedMainlineVersions =
    [
        RD, GN, BU, YW,
        GD, SI, C,
        R, S, E, FR, LG,
        D, P, Pt, HG, SS,
        B, W, B2, W2,
        X, Y, OR, AS,
        SN, MN, US, UM,
        GP, GE,
        SW, SH,
        BD, SP,
        PLA,
        SL, VL,
        ZA,
    ];

    public static IEnumerable<object[]> GetSupportedMainlineVersions() =>
        SupportedMainlineVersions.Select(version => new object[] { version });

    [Theory]
    [MemberData(nameof(GetSupportedMainlineVersions))]
    public static void DefaultLivingDex_IsCompleteForEverySupportedMainlineVersion(GameVersion version)
    {
        ConfigureGeneration();
        APILegality.Timeout = 15;

        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT" };
        var personal = GameData.GetPersonal(version);
        RecentTrainerCache.SetRecentTrainer(trainer);
        var generated = new List<PKM>();

        var report = trainer.GenerateLivingDex(personal, default, generated.Add, CancellationToken.None);

        report.Cancelled.Should().BeFalse();
        report.FailedTargets.Should().BeEmpty($"all requested targets should resolve for {version}");
        report.Generated.Should().Be(generated.Count);
        generated.Should().NotBeEmpty();
        generated.Select(pk => (pk.Species, pk.Form)).Should().OnlyHaveUniqueItems();
        generated.Should().OnlyContain(pk =>
            personal.IsSpeciesInGame(pk.Species) &&
            personal.IsPresentInGame(pk.Species, pk.Form));
        generated.Should().OnlyContain(pk => new LegalityAnalysis(pk).Valid);
        APILegality.Timeout.Should().Be(15, "generation must restore the caller's timeout");
    }

    [Fact]
    public static void APILegalitySettingsScope_RestoresAllMutableSettings()
    {
        var originalTimeout = APILegality.Timeout;
        var originalNaturePolicy = APILegality.RequestedNatureMatchPolicy;
        var originalPriority = APILegality.PriorityOrder.ToArray();
        var originalRandomTypes = APILegality.RandTypes.ToArray();

        try
        {
            using (APILegality.EnterSettingsScope())
            {
                APILegality.Timeout = 1;
                APILegality.RequestedNatureMatchPolicy = RequestedNatureMatchPolicy.NativeOnly;
                APILegality.PriorityOrder = [GameVersion.SW];
                APILegality.RandTypes = [MoveType.Fire];
            }

            APILegality.Timeout.Should().Be(originalTimeout);
            APILegality.RequestedNatureMatchPolicy.Should().Be(originalNaturePolicy);
            APILegality.PriorityOrder.Should().Equal(originalPriority);
            APILegality.RandTypes.Should().Equal(originalRandomTypes);
        }
        finally
        {
            APILegality.Timeout = originalTimeout;
            APILegality.RequestedNatureMatchPolicy = originalNaturePolicy;
            APILegality.PriorityOrder = [.. originalPriority];
            APILegality.RandTypes = [.. originalRandomTypes];
        }
    }

    [Theory]
    [InlineData(SL, true, false, false)]
    [InlineData(SL, false, true, false)]
    [InlineData(PLA, true, false, false)]
    [InlineData(PLA, false, false, true)]
    [InlineData(E, true, true, false)]
    public static void LivingDex_ConfigurationBranchesRemainComplete(
        GameVersion version,
        bool includeForms,
        bool setShiny,
        bool setAlpha)
    {
        ConfigureGeneration();
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT" };
        var personal = GameData.GetPersonal(version);
        RecentTrainerCache.SetRecentTrainer(trainer);
        var cfg = new LivingDexConfig
        {
            IncludeForms = includeForms,
            SetShiny = setShiny,
            SetAlpha = setAlpha,
        };
        var generated = new List<PKM>();

        var report = trainer.GenerateLivingDex(personal, cfg, generated.Add, CancellationToken.None);

        report.Cancelled.Should().BeFalse();
        report.FailedTargets.Should().BeEmpty();
        report.Generated.Should().Be(generated.Count);
        generated.Should().NotBeEmpty();
        generated.Should().OnlyContain(pk => new LegalityAnalysis(pk).Valid);
    }

    [Fact]
    public static void LivingDex_PreCancelledRunDoesNotGenerateOrReportFailures()
    {
        ConfigureGeneration();
        var trainer = new SimpleTrainerInfo(SL) { OT = "ALMUT" };
        var generated = new List<PKM>();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var report = trainer.GenerateLivingDex(
            GameData.GetPersonal(SL),
            default,
            generated.Add,
            cancellation.Token);

        report.Cancelled.Should().BeTrue();
        report.Generated.Should().Be(0);
        report.ProcessedTargets.Should().Be(0);
        report.FailedTargets.Should().BeEmpty();
        generated.Should().BeEmpty();
    }

    [Fact]
    public static void LivingDex_MidRunCancellationKeepsStreamedResults()
    {
        ConfigureGeneration();
        var trainer = new SimpleTrainerInfo(E) { OT = "ALMUT" };
        var generated = new List<PKM>();
        using var cancellation = new CancellationTokenSource();

        var report = trainer.GenerateLivingDex(
            GameData.GetPersonal(E),
            default,
            pk =>
            {
                generated.Add(pk);
                if (generated.Count == 10)
                    cancellation.Cancel();
            },
            cancellation.Token);

        report.Cancelled.Should().BeTrue();
        report.Generated.Should().Be(10);
        report.FailedTargets.Should().BeEmpty();
        generated.Should().HaveCount(10);
    }

    [Fact]
    public static void LivingDex_ReportsMonotonicProgressWhileStreaming()
    {
        ConfigureGeneration();
        var trainer = new SimpleTrainerInfo(E) { OT = "ALMUT" };
        var personal = GameData.GetPersonal(E);
        var progress = new List<int>();
        int generated = 0;

        var report = trainer.GenerateLivingDex(
            personal,
            default,
            _ => generated++,
            progress.Add,
            CancellationToken.None);

        report.Cancelled.Should().BeFalse();
        progress.Should().NotBeEmpty();
        progress.Should().BeInAscendingOrder();
        progress.Should().OnlyHaveUniqueItems();
        progress[^1].Should().Be(personal.MaxSpeciesID);
        progress.Should().Contain(value => value < personal.MaxSpeciesID,
            "the UI must receive progress before generation completes");
        generated.Should().Be(report.Generated);
    }

    [Theory]
    [InlineData("Meloetta")]
    [InlineData("Diancie")]
    public static void ScarletLegalEventShiny_UsesMysteryGiftDistribution(string species)
    {
        ConfigureGeneration();
        var trainer = new SimpleTrainerInfo(SL) { OT = "ALMUT" };
        var set = new ShowdownSet($"{species}\nLevel: 100\nShiny: Yes");

        var previousPriority = EncounterMovesetGenerator.PriorityList;
        APILegality.AsyncLegalizationResult result;
        try
        {
            EncounterMovesetGenerator.PriorityList = [EncounterTypeGroup.Mystery];
            result = trainer.GetLegalFromSet(set);
        }
        finally
        {
            EncounterMovesetGenerator.PriorityList = previousPriority;
        }
        var legality = new LegalityAnalysis(result.Created);

        result.Status.Should().Be(
            LegalizationResult.Regenerated,
            $"the HOME shiny distribution should be usable: moves={string.Join(",", result.Created.Moves)}; {legality.Report(true)}");
        result.Created.IsShiny.Should().BeTrue();
        legality.Valid.Should().BeTrue(legality.Report());
    }

    [Fact]
    public static void EmeraldShinyMew_UsesFarawayIslandEncounter()
    {
        ConfigureGeneration();
        var trainer = new SimpleTrainerInfo(E) { OT = "ALMUT" };
        var set = new ShowdownSet("Mew\nLevel: 100\nShiny: Yes");

        var previousPriority = EncounterMovesetGenerator.PriorityList;
        APILegality.AsyncLegalizationResult result;
        try
        {
            EncounterMovesetGenerator.PriorityList = [EncounterTypeGroup.Static];
            result = trainer.GetLegalFromSet(set);
        }
        finally
        {
            EncounterMovesetGenerator.PriorityList = previousPriority;
        }
        var legality = new LegalityAnalysis(result.Created);

        result.Status.Should().Be(
            LegalizationResult.Regenerated,
            $"Faraway Island Mew should be usable: {legality.Report(true)}");
        result.Created.IsShiny.Should().BeTrue();
        legality.Valid.Should().BeTrue(legality.Report());
    }

    [Fact]
    public static void ScarletShinyLivingDex_KeepsShinyForEligibleTargets()
    {
        ConfigureGeneration();
        var trainer = new SimpleTrainerInfo(SL) { OT = "ALMUT" };
        var generated = new List<PKM>();
        var cfg = new LivingDexConfig { SetShiny = true };

        var report = trainer.GenerateLivingDex(
            GameData.GetPersonal(SL),
            cfg,
            generated.Add,
            CancellationToken.None);

        report.FailedTargets.Should().BeEmpty();
        var unexpectedlyNonShiny = generated
            .Where(pk => !pk.IsShiny && !SimpleEdits.IsShinyLockedSpeciesForm(pk.Species, pk.Form))
            .Select(pk => $"{pk.Species}:{pk.Form}")
            .ToArray();
        unexpectedlyNonShiny.Should().BeEmpty(
            "eligible targets requested by a shiny Living Dex must not silently fall back to non-shiny");
    }

    [Fact]
    public static void Gholdengo_IsNotShinyLocked()
    {
        SimpleEdits.IsShinyLockedSpeciesForm((ushort)Species.Gholdengo, 0).Should().BeFalse();
        SimpleEdits.IsShinyLockedSpeciesForm((ushort)Species.Gimmighoul, 1).Should().BeTrue();
    }

    [Fact]
    public static void Scarlet_GholdengoCanBeGeneratedAsShiny()
    {
        ConfigureGeneration();
        var trainer = new SimpleTrainerInfo(SL) { OT = "ALMUT" };
        var result = trainer.GetLegalFromSet(new ShowdownSet("Gholdengo\nLevel: 100\nShiny: Yes"));
        var legality = new LegalityAnalysis(result.Created);

        result.Status.Should().Be(LegalizationResult.Regenerated, legality.Report(true));
        result.Created.Species.Should().Be((ushort)Species.Gholdengo);
        result.Created.IsShiny.Should().BeTrue(legality.Report(true));
        legality.EncounterOriginal.Should().NotBeNull(legality.Report(true));
        legality.EncounterOriginal!.Shiny.Should().NotBe(Shiny.Never, legality.Report(true));
        legality.Valid.Should().BeTrue(legality.Report(true));
    }

    [Fact]
    public static void VioletShinyAllFormsLivingDex_CoversSpecialLegalForms()
    {
        ConfigureGeneration();
        var trainer = new SimpleTrainerInfo(VL) { OT = "ALMUT", Language = (int)LanguageID.ChineseS };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var generated = new List<PKM>();
        var cfg = new LivingDexConfig { IncludeForms = true, SetShiny = true };

        var report = trainer.GenerateLivingDex(
            GameData.GetPersonal(VL),
            cfg,
            generated.Add,
            CancellationToken.None);

        var target = new LivingDexTarget((ushort)Species.Vivillon, 19, 0);
        report.FailedTargets.Should().NotContain(target);
        var vivillon = generated.SingleOrDefault(pk => pk.Species == (ushort)Species.Vivillon && pk.Form == 19);
        vivillon.Should().NotBeNull("Poke Ball Pattern Vivillon is still a requested all-forms target");
        vivillon!.IsShiny.Should().BeFalse("Poke Ball Pattern Vivillon is shiny locked");
        new LegalityAnalysis(vivillon).Valid.Should().BeTrue();

        var alcremie = generated.Where(pk => pk.Species == (ushort)Species.Alcremie).ToArray();
        alcremie.Should().NotBeEmpty();
        var expectedDecorations = Enumerable.Range(0, (int)AlcremieDecoration.Ribbon + 1).Select(z => (uint)z);
        foreach (var formGroup in alcremie.GroupBy(pk => pk.Form))
        {
            formGroup
                .Select(pk => ((IFormArgument)pk).FormArgument)
                .Should().BeEquivalentTo(expectedDecorations, $"Alcremie form {formGroup.Key} should include every decoration");
        }
    }

    [Fact]
    public static void ChineseVioletTrainer_GeneratesLegalPokeBallVivillon()
    {
        ConfigureGeneration();
        var trainer = new SimpleTrainerInfo(VL) { OT = "ALMUT", Language = (int)LanguageID.ChineseS };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var set = new ShowdownSet("Vivillon-Pokeball\nLevel: 100");

        var result = trainer.GetLegalFromSet(set);
        var legality = new LegalityAnalysis(result.Created);

        result.Status.Should().Be(LegalizationResult.Regenerated, legality.Report(true));
        result.Created.Form.Should().Be(19);
        result.Created.IsShiny.Should().BeFalse("Poke Ball Pattern Vivillon is shiny locked");
        legality.Valid.Should().BeTrue(legality.Report());
    }

    private static void ConfigureGeneration()
    {
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
    }
}
