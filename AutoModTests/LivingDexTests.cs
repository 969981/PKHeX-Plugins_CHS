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

    private static void ConfigureGeneration()
    {
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
    }
}
