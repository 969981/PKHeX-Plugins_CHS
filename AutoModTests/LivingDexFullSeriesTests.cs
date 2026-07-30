using System.Collections.Generic;
using System.Linq;
using System.Threading;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;
using static PKHeX.Core.GameVersion;

namespace AutoModTests;

/// <summary>
/// Cross-version acceptance tests for the public Living Dex generation seam.
/// 覆盖所有主线版本的公开全图鉴生成接口，验证全形态目标集合、合法性与形态参数。
/// </summary>
[Trait("Category", "LongRunning")]
public static class LivingDexFullSeriesTests
{
    static LivingDexFullSeriesTests() => TestUtil.InitializePKHeXEnvironment();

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
    public static void AllFormsLivingDex_IsCompleteAndLegalForEverySupportedMainlineVersion(GameVersion version)
    {
        ConfigureGeneration();
        using var settingsScope = APILegality.EnterSettingsScope();
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = GameData.GetPersonal(version);
        var generated = new List<PKM>();
        var config = new LivingDexConfig
        {
            IncludeForms = true,
            SetShiny = false,
            SetAlpha = false,
        };

        var report = trainer.GenerateLivingDex(personal, config, generated.Add, CancellationToken.None);

        report.Cancelled.Should().BeFalse();
        var failures = string.Join(
            " | ",
            report.TargetResults
                .Where(result => !result.Succeeded)
                .Select(result =>
                    $"{result.Target.Species}:{result.Target.Form} " +
                    $"{result.FailureReason} {result.FinalLegalityReport}"));
        var zygarde = string.Join(
            ", ",
            generated
                .Where(pk => pk.Species == (ushort)Species.Zygarde)
                .Select(pk => $"{pk.Form}/{new LegalityAnalysis(pk).Valid}"));
        report.FailedTargets.Should().BeEmpty(
            $"every legal all-forms target should resolve for {version}; failures={failures}; generatedZygarde={zygarde}");
        report.TargetResults.Should().NotBeEmpty();
        report.TargetResults.Should().OnlyContain(result => result.Succeeded);
        report.Generated.Should().Be(generated.Count);

        var targetKeys = report.TargetResults
            .Select(result => (result.Target.Species, result.Target.Form, result.Target.FormArgument))
            .ToArray();
        targetKeys.Should().OnlyHaveUniqueItems();

        var generatedKeys = generated
            .Select(pk => (pk.Species, pk.Form, GetFormArgument(pk)))
            .ToArray();
        generatedKeys.Should().OnlyHaveUniqueItems();
        generatedKeys.Should().BeEquivalentTo(targetKeys,
            $"the streamed entries must cover each persisted all-forms target for {version}");

        generated.Should().OnlyContain(pk =>
            personal.IsSpeciesInGame(pk.Species) &&
            personal.IsPresentInGame(pk.Species, pk.Form),
            $"every generated target must belong to the {version} personal table");
        generated.Should().OnlyContain(pk => new LegalityAnalysis(pk).Valid,
            $"every generated target must be legal for {version}");
    }

    [Theory]
    [MemberData(nameof(GetSupportedMainlineVersions))]
    public static void AllFormsShinyLivingDex_IsCompleteAndLegalForEverySupportedMainlineVersion(GameVersion version)
    {
        ConfigureGeneration();
        using var settingsScope = APILegality.EnterSettingsScope();
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = GameData.GetPersonal(version);
        var generated = new List<PKM>();
        var config = new LivingDexConfig
        {
            IncludeForms = true,
            SetShiny = true,
            SetAlpha = false,
        };

        var report = trainer.GenerateLivingDex(personal, config, generated.Add, CancellationToken.None);
        var failures = string.Join(
            " | ",
            report.TargetResults
                .Where(result => !result.Succeeded)
                .Select(result =>
                    $"{result.Target.Species}:{result.Target.Form} " +
                    $"{result.FailureReason} {result.FinalLegalityReport}"));

        report.Cancelled.Should().BeFalse();
        report.FailedTargets.Should().BeEmpty(
            $"every legal all-forms shiny target should resolve for {version}; failures={failures}");
        report.TargetResults.Should().NotBeEmpty();
        report.TargetResults.Should().OnlyContain(result => result.Succeeded);
        report.Generated.Should().Be(generated.Count);

        var targetKeys = report.TargetResults
            .Select(result => (result.Target.Species, result.Target.Form, result.Target.FormArgument))
            .ToArray();
        var generatedKeys = generated
            .Select(pk => (pk.Species, pk.Form, GetFormArgument(pk)))
            .ToArray();
        targetKeys.Should().OnlyHaveUniqueItems();
        generatedKeys.Should().OnlyHaveUniqueItems();
        generatedKeys.Should().BeEquivalentTo(targetKeys,
            $"the streamed shiny entries must cover each persisted all-forms target for {version}");
        generated.Should().OnlyContain(pk =>
            personal.IsSpeciesInGame(pk.Species) &&
            personal.IsPresentInGame(pk.Species, pk.Form));
        generated.Should().OnlyContain(pk => new LegalityAnalysis(pk).Valid);
    }

    [Theory]
    [InlineData(PLA)]
    [InlineData(ZA)]
    public static void AllFormsShinyAlphaLivingDex_IsCompleteAndLegalForAlphaVersions(GameVersion version)
    {
        ConfigureGeneration();
        using var settingsScope = APILegality.EnterSettingsScope();
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = GameData.GetPersonal(version);
        var generated = new List<PKM>();
        var config = new LivingDexConfig
        {
            IncludeForms = true,
            SetShiny = true,
            SetAlpha = true,
        };

        var report = trainer.GenerateLivingDex(personal, config, generated.Add, CancellationToken.None);

        report.Cancelled.Should().BeFalse();
        report.FailedTargets.Should().BeEmpty(
            $"every legal all-forms shiny Alpha target should resolve for {version}");
        report.TargetResults.Should().NotBeEmpty();
        report.TargetResults.Should().OnlyContain(result => result.Succeeded);
        report.Generated.Should().Be(generated.Count);

        var targetKeys = report.TargetResults
            .Select(result => (result.Target.Species, result.Target.Form, result.Target.FormArgument))
            .ToArray();
        var generatedKeys = generated
            .Select(pk => (pk.Species, pk.Form, GetFormArgument(pk)))
            .ToArray();
        targetKeys.Should().OnlyHaveUniqueItems();
        generatedKeys.Should().OnlyHaveUniqueItems();
        generatedKeys.Should().BeEquivalentTo(targetKeys,
            $"the streamed shiny Alpha entries must cover each persisted all-forms target for {version}");
        generated.Should().OnlyContain(pk =>
            personal.IsSpeciesInGame(pk.Species) &&
            personal.IsPresentInGame(pk.Species, pk.Form));
        generated.Should().OnlyContain(pk => new LegalityAnalysis(pk).Valid);
    }

    private static uint GetFormArgument(PKM pk) =>
        pk.Species == (ushort)Species.Alcremie && pk is IFormArgument argument
            ? argument.FormArgument
            : 0;

    private static void ConfigureGeneration()
    {
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
    }
}
