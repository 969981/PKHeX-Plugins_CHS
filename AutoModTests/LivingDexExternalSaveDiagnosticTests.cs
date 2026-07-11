using System.Collections.Generic;
using System.IO;
using System.Linq;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests;

[Trait("Category", "LongRunning")]
public class LivingDexExternalSaveDiagnosticTests
{
    private readonly ITestOutputHelper _output;

    public LivingDexExternalSaveDiagnosticTests(ITestOutputHelper output)
    {
        _output = output;
        TestUtil.InitializePKHeXEnvironment();
    }

    [Fact]
    public void DiagnoseKnownEmeraldSavePaths()
    {
        APILegality.Timeout = 15;
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;

        var paths = new[]
        {
            @"E:\BaiduNetdiskDownload\POKEMON_EMER_BPEE00.sav",
            @"E:\Calculate\Burner\ROM\HAN\POKEMON_EMER_BPEE00.sav",
            @"E:\Documents\WeChat Files\wxid_9mi2q2x0w1b622\FileStorage\File\2024-10\POKEMON_EMER_BPEE00.sav",
            @"E:\Game\vba-v24m-svn480.LRC4-xp140\POKEMON_EMER_BPEE00.sav",
            @"E:\Game\vba-v24m-svn480.LRC4-xp140\battery\POKEMON_EMER_BPEE00.sav",
            @"E:\Game\vba-v24m-svn480.LRC4-xp140\roms\rom_hh\POKEMON_EMER_BPEE00.sav",
        };

        var cfg = new LivingDexConfig { IncludeForms = false, SetShiny = false, SetAlpha = false };
        var found = 0;

        foreach (var path in paths.Where(File.Exists))
        {
            found++;
            if (!SaveUtil.TryGetSaveFile(path, out var save) || save is not SaveFile sav)
            {
                _output.WriteLine($"[SKIP] Could not parse save: {path}");
                continue;
            }

            if (sav.Version != GameVersion.E)
            {
                _output.WriteLine($"[SKIP] Not Emerald: {path} -> {sav.Version}");
                continue;
            }

            var generated = sav.GenerateLivingDex(sav.Personal, cfg).ToList();
            var generatedSet = generated.Select(z => ((ushort)z.Species, z.Form)).ToHashSet();
            var expectedSet = GetExpectedEntries(sav, cfg);
            var missing = expectedSet.Count - generatedSet.Count;

            _output.WriteLine($"[SAVE] {path}");
            _output.WriteLine($"  OT={sav.OT} TID={sav.TID16} SID={sav.SID16} Language={(LanguageID)sav.Language} Generation={sav.Generation} Version={sav.Version}");
            _output.WriteLine($"  Expected={expectedSet.Count} Generated={generated.Count} Distinct={generatedSet.Count} MissingDelta={missing}");
        }

        _output.WriteLine($"Scanned existing files: {found}");
    }

    [Fact]
    public void DiagnoseRabbitSave_ByGameVersionPriority()
    {
        const string path = @"E:\Calculate\Burner\ROM\HAN\POKEMON_EMER_BPEE00.sav";
        if (!File.Exists(path))
        {
            _output.WriteLine($"[SKIP] Save not found: {path}");
            return;
        }

        if (!SaveUtil.TryGetSaveFile(path, out var save) || save is not SaveFile sav || sav.Version != GameVersion.E)
        {
            _output.WriteLine($"[SKIP] Not a valid Emerald save: {path}");
            return;
        }

        APILegality.Timeout = 15;
        APILegality.UseTrainerData = true;
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        var cfg = new LivingDexConfig { IncludeForms = false, SetShiny = false, SetAlpha = false };

        foreach (var mode in new[]
                 {
                     GameVersionPriorityType.NewestFirst,
                     GameVersionPriorityType.NativeOnly,
                     GameVersionPriorityType.PriorityOrder,
                 })
        {
            APILegality.GameVersionPriority = mode;
            var count = sav.GenerateLivingDex(sav.Personal, cfg).Count();
            _output.WriteLine($"Priority={mode} => Generated={count}");
        }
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
                    continue;

                expected.Add((s, cfg.IncludeForms ? form : pk.Form));
                if (!cfg.IncludeForms)
                    break;
            }
        }

        return expected;
    }
}
