using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Trait("Category", "LongRunning")]
public static class LivingDexEmeraldRegressionTests
{
    static LivingDexEmeraldRegressionTests() => TestUtil.InitializePKHeXEnvironment();

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public static void Emerald_DefaultTimeout_GeneratesExpectedDexCount(bool includeForms, bool setShiny)
    {
        APILegality.Timeout = 15;
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;

        var cfg = new LivingDexConfig
        {
            IncludeForms = includeForms,
            SetShiny = setShiny,
            SetAlpha = false,
        };

        var trainer = new SimpleTrainerInfo(GameVersion.E) { OT = "ALMUT" };
        var personal = GameData.GetPersonal(GameVersion.E);
        RecentTrainerCache.SetRecentTrainer(trainer);

        var expected = trainer.GetExpectedDexCount(personal, cfg);
        expected.Should().BeGreaterThan(0);

        var firstRun = trainer.GenerateLivingDex(personal, cfg).Count();
        var secondRun = trainer.GenerateLivingDex(personal, cfg).Count();

        firstRun.Should().Be(expected, $"Cfg={cfg}");
        secondRun.Should().Be(expected, $"Cfg={cfg}");
        secondRun.Should().Be(firstRun, "Living Dex generation should be deterministic for Emerald");

        APILegality.Timeout.Should().Be(15, "GenerateLivingDex must restore caller timeout after generation");
    }

    [Fact]
    public static void Emerald_ResultIntegrity_NoMismatchedSpeciesOrForms_AndNoDuplicates()
    {
        APILegality.Timeout = 15;
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;

        var cfg = new LivingDexConfig
        {
            IncludeForms = true,
            SetShiny = true,
            SetAlpha = false,
        };

        var trainer = new SimpleTrainerInfo(GameVersion.E) { OT = "ALMUT" };
        var personal = GameData.GetPersonal(GameVersion.E);
        RecentTrainerCache.SetRecentTrainer(trainer);

        var generated = trainer.GenerateLivingDex(personal, cfg).ToList();

        generated.Should().NotBeEmpty();

        foreach (var pk in generated)
        {
            personal.IsSpeciesInGame((ushort)pk.Species).Should().BeTrue($"Species {pk.Species} should exist in Emerald personal table");
            personal.IsPresentInGame((ushort)pk.Species, pk.Form).Should().BeTrue($"Species/Form ({pk.Species}, {pk.Form}) should be present in Emerald");
        }

        var distinctPairs = generated
            .Select(z => (z.Species, z.Form))
            .Distinct()
            .Count();
        distinctPairs.Should().Be(generated.Count, "Generated Living Dex should not contain duplicate species/form entries");

        APILegality.Timeout.Should().Be(15, "GenerateLivingDex must restore caller timeout after generation");
    }

    private static int GetExpectedDexCount(this SimpleTrainerInfo sav, IPersonalTable personal, LivingDexConfig cfg)
    {
        Dictionary<ushort, List<byte>> speciesDict = [];
        var context = sav.Context;
        var generation = sav.Generation;
        for (ushort s = 1; s <= personal.MaxSpeciesID; s++)
        {
            if (!personal.IsSpeciesInGame(s))
                continue;

            List<byte> forms = [];
            var formCount = personal[s].FormCount;
            var str = GameInfo.Strings;
            if (formCount == 1 && cfg.IncludeForms)
                formCount = (byte)FormConverter.GetFormList(s, str.types, str.forms, GameInfo.GenderSymbolUnicode, context).Length;
            if (s == (ushort)Species.Alcremie)
                formCount = (byte)(formCount * 6);
            uint formarg = 0;
            byte acform = 0;
            for (byte f = 0; f < formCount; f++)
            {
                byte form = f;
                if (s == (ushort)Species.Alcremie)
                {
                    form = acform;
                    if (f % 6 == 0)
                    {
                        acform++;
                        formarg = 0;
                    }
                    else
                    {
                        formarg++;
                    }
                }
                if (!personal.IsPresentInGame(s, form) || FormInfo.IsFusedForm(s, form, generation) || FormInfo.IsBattleOnlyForm(s, form, generation) || (FormInfo.IsTotemForm(s, form) && context is not EntityContext.Gen7) || FormInfo.IsLordForm(s, form, context))
                    continue;

                var valid = sav.GetRandomEncounter(s, form, cfg.SetShiny == true, cfg.SetAlpha, out PKM? pk);
                if (pk is null || !valid || pk.Species != s || (cfg.IncludeForms && pk.Form != form))
                    pk = TryGetCoreFallback(sav, s, form, cfg.IncludeForms);

                if (pk is null || pk.Species != s || (cfg.IncludeForms && pk.Form != form))
                    continue;

                forms.Add(cfg.IncludeForms ? form : pk.Form);
                if (!cfg.IncludeForms)
                    break;
            }

            if (forms.Count > 0)
                speciesDict.TryAdd(s, forms);
        }

        return cfg.IncludeForms ? speciesDict.Values.Sum(x => x.Count) : speciesDict.Count;
    }

    private static PKM? TryGetCoreFallback(ITrainerInfo sav, ushort species, byte form, bool requireExactForm)
    {
        var blank = EntityBlank.GetBlank(sav);
        var pk = sav.GetLivingEntry(blank, species, form, blank.GetType());
        if (pk is null || pk.Species != species || (requireExactForm && pk.Form != form))
            return null;

        if (pk is IHandlerUpdate handler)
            handler.UpdateHandler(sav);

        return new LegalityAnalysis(pk).Valid ? pk : null;
    }
}
