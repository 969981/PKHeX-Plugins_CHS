using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;
using static PKHeX.Core.GameVersion;

namespace AutoModTests;

[Trait("Category", "LongRunning")]
public static class LivingDexShinyTests
{
    static LivingDexShinyTests() => TestUtil.InitializePKHeXEnvironment();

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
    public static void ShinyLivingDex_IsCompleteForEverySupportedMainlineVersion(GameVersion version)
    {
        ConfigureGeneration();
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT" };
        var personal = GameData.GetPersonal(version);
        RecentTrainerCache.SetRecentTrainer(trainer);
        var generated = new List<PKM>();
        var cfg = new LivingDexConfig { SetShiny = true };

        var report = trainer.GenerateLivingDex(personal, cfg, generated.Add, CancellationToken.None);

        report.Cancelled.Should().BeFalse();
        report.FailedTargets.Should().BeEmpty($"all requested shiny Living Dex targets should resolve for {version}");
        report.Generated.Should().Be(generated.Count);
        generated.Should().NotBeEmpty();
        generated.Select(pk => (pk.Species, pk.Form)).Should().OnlyHaveUniqueItems();
        generated.Should().OnlyContain(pk =>
            personal.IsSpeciesInGame(pk.Species) &&
            personal.IsPresentInGame(pk.Species, pk.Form));
        generated.Should().OnlyContain(pk => new LegalityAnalysis(pk).Valid);
        generated
            .Where(pk => !pk.IsShiny && !IsExpectedShinyPreferenceFallback(trainer, pk))
            .Select(pk =>
            {
                var analysis = new LegalityAnalysis(pk);
                return $"{GameInfo.Strings.Species[pk.Species]}:{pk.Form} format={pk.Format} encounter={analysis.EncounterOriginal?.GetType().Name} encounterShiny={analysis.EncounterOriginal?.Shiny}";
            })
            .Should()
            .BeEmpty("global shiny Living Dex should only fall back to non-shiny for locked or encounter-constrained targets");

        GC.Collect();
        GC.WaitForPendingFinalizers();
    }

    private static void ConfigureGeneration()
    {
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
    }

    private static bool IsExpectedShinyPreferenceFallback(ITrainerInfo trainer, PKM pk)
    {
        var analysis = new LegalityAnalysis(pk);
        return analysis is { Valid: true, EncounterOriginal.Shiny: Shiny.Never } ||
            SimpleEdits.IsShinyLockedSpeciesForm(pk.Species, pk.Form) ||
            trainer.Context == EntityContext.Gen3 && pk.Species == (ushort)Species.Celebi ||
            (trainer.Context is EntityContext.Gen1 or EntityContext.Gen2) && pk.Species == (ushort)Species.Mew ||
            trainer.Context == EntityContext.Gen1 && pk.Species == (ushort)Species.Jynx ||
            pk.Species == (ushort)Species.Vivillon && pk.Form is 18 or 19;
    }
}
