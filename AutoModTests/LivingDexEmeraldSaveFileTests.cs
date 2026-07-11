using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

[Trait("Category", "LongRunning")]
public static class LivingDexEmeraldSaveFileTests
{
    static LivingDexEmeraldSaveFileTests() => TestUtil.InitializePKHeXEnvironment();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public static void EmeraldCleanSave_GenerateLivingDex_MatchesExpectedCount(bool useTrainerData)
    {
        APILegality.Timeout = 15;
        APILegality.UseTrainerData = useTrainerData;
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;

        var savePath = GetWorkspaceFile("PKHeX-Plugins", "PKHeXWC3Plugin", "Test", "data", "saves", "clean", "em_en.sav");
        File.Exists(savePath).Should().BeTrue($"Required test save file not found: {savePath}");

        var sav = new SAV3E(File.ReadAllBytes(savePath));
        var cfg = new LivingDexConfig { IncludeForms = false, SetShiny = false, SetAlpha = false };

        var expectedSet = GetExpectedEntries(sav, cfg);
        var generated = sav.GenerateLivingDex(sav.Personal, cfg).ToList();
        var generatedSet = generated.Select(z => ((ushort)z.Species, z.Form)).ToHashSet();

        var missing = expectedSet.Except(generatedSet).OrderBy(z => z.Item1).ThenBy(z => z.Item2).ToList();
        var extra = generatedSet.Except(expectedSet).OrderBy(z => z.Item1).ThenBy(z => z.Item2).ToList();

        generated.Count.Should().Be(expectedSet.Count,
            $"UseTrainerData={useTrainerData}; Missing={missing.Count}; Extra={extra.Count}; " +
            $"MissingTop20={string.Join(",", missing.Take(20).Select(x => $"{x.Item1}:{x.Item2}"))}; " +
            $"ExtraTop20={string.Join(",", extra.Take(20).Select(x => $"{x.Item1}:{x.Item2}"))}");

        APILegality.Timeout.Should().Be(15, "GenerateLivingDex must restore timeout after execution");
    }

    private static HashSet<(ushort Species, byte Form)> GetExpectedEntries(SaveFile sav, LivingDexConfig cfg)
    {
        var expected = new HashSet<(ushort, byte)>();
        var personal = sav.Personal;
        var context = sav.Context;
        var generation = sav.Generation;
        for (ushort s = 1; s <= personal.MaxSpeciesID; s++)
        {
            if (!personal.IsSpeciesInGame(s))
                continue;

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
                byte form = cfg.IncludeForms ? f : ModLogic.GetBaseForm((Species)s, f, sav);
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

                if (!personal.IsPresentInGame(s, form) ||
                    FormInfo.IsFusedForm(s, form, generation) ||
                    FormInfo.IsBattleOnlyForm(s, form, generation) ||
                    (FormInfo.IsTotemForm(s, form) && context is not EntityContext.Gen7) ||
                    FormInfo.IsLordForm(s, form, context))
                    continue;

                var valid = sav.GetRandomEncounter(s, form, cfg.SetShiny == true, cfg.SetAlpha, out PKM? pk);
                if (!valid || pk is null || pk.Species != s || (cfg.IncludeForms && pk.Form != form))
                    pk = TryGetCoreFallback(sav, s, form, cfg.IncludeForms);

                if (pk is null || pk.Species != s || (cfg.IncludeForms && pk.Form != form))
                    continue;

                expected.Add((s, cfg.IncludeForms ? form : pk.Form));
                if (!cfg.IncludeForms)
                    break;
            }
        }

        return expected;
    }

    private static PKM? TryGetCoreFallback(SaveFile sav, ushort species, byte form, bool requireExactForm)
    {
        var blank = EntityBlank.GetBlank(sav);
        var pk = sav.GetLivingEntry(blank, species, form, blank.GetType());
        if (pk is null || pk.Species != species || (requireExactForm && pk.Form != form))
            return null;

        if (pk is IHandlerUpdate handler)
            handler.UpdateHandler(sav);

        return new LegalityAnalysis(pk).Valid ? pk : null;
    }

    private static string GetWorkspaceFile(params string[] relativeSegments)
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current != null && !File.Exists(Path.Combine(current.FullName, "PKHeX.slnx")))
            current = current.Parent;

        if (current == null)
            throw new DirectoryNotFoundException("Unable to locate workspace root containing PKHeX.slnx");

        var parts = new List<string> { current.FullName };
        parts.AddRange(relativeSegments);
        return Path.Combine(parts.ToArray());
    }
}
