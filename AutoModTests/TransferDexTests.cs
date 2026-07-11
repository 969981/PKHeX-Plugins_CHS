using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;
using static PKHeX.Core.GameVersion;

namespace AutoModTests;

[Collection(GlobalStateTestCollection.Name)]
[Trait("Category", "LongRunning")]
public static class TransferDexTests
{
    static TransferDexTests() => TestUtil.InitializePKHeXEnvironment();

    private static readonly GameVersion[] GetGameVersionsToTest =
    [
        RD,
        C,
        E,
        Pt,
        B,
        B2,
        X,
        OR,
        SN,
        US,
        SW,
        PLA,
        BD,
        SL,
    ];

    /// <summary>
    /// Runs a single transfer living dex generation test for a specific game version and configuration.
    /// 为特定的游戏版本和配置运行单个传送活体图鉴生成测试。
    /// </summary>
    /// <param name="s">The source game version. / 源游戏版本。</param>
    /// <param name="cfg">The living dex configuration. / 活体图鉴配置。</param>
    /// <returns>The result of the generation test. / 生成测试的结果。</returns>
    private static GenerateResult SingleSaveTest(this GameVersion s, LivingDexConfig cfg)
    {
        var sav = BlankSaveFile.Get(s, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        var expected = sav.GetExpectedDexCount(cfg);
        expected.Should().NotBe(0);

        var pkms = sav.GenerateTransferLivingDex(cfg).ToArray();
        var genned = pkms.Length;
        var val = new GenerateResult(genned == expected, expected, genned);
        return val;
    }

    /// <summary>
    /// Provides test data for transfer living dex verification.
    /// 提供传送活体图鉴验证的测试数据。
    /// </summary>
    /// <returns>An enumerable of test data arrays. / 测试数据数组的枚举。</returns>
    public static IEnumerable<object[]> GetLivingDexTestData()
    {
        var cfgs = new LivingDexConfig[16];
        for (int i = 0; i < 16; i++)
            cfgs[i] = new LivingDexConfig((byte)i);
        foreach (var ver in GetGameVersionsToTest)
        {
            for (int i = Array.IndexOf(GetGameVersionsToTest, ver) + 1; i < GetGameVersionsToTest.Length; i++)
            {
                foreach (var cf in cfgs)
                    yield return [ver, cf, GetGameVersionsToTest[i]];
            }
        }
    }

    /// <summary>
    /// Verifies that the transfer living dex generation produces the expected number of Pokémon.
    /// 验证传送活体图鉴生成是否产生预期数量的宝可梦。
    /// </summary>
    /// <param name="game">The source game version. / 源游戏版本。</param>
    /// <param name="cfg">The living dex configuration. / 活体图鉴配置。</param>
    /// <param name="dest">The destination game version. / 目标游戏版本。</param>
    [Theory]
    [MemberData(nameof(GetLivingDexTestData))]
    public static void VerifyDex(GameVersion game, LivingDexConfig cfg, GameVersion dest)
    {
        APILegality.Timeout = 99999;
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.EnableDevMode = true;
        cfg = cfg with { TransferVersion = dest };
        var res = game.SingleSaveTest(cfg);
        res.Success.Should().BeTrue($"GameVersion: {game}\n{cfg}\nExpected: {res.Expected}\nGenerated: {res.Generated}");
    }

    [Fact]
    public static void Gen2UnownPunctuationForm_IsRejectedWithoutSearchingForever()
    {
        var sav = BlankSaveFile.Get(C, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);

        var valid = sav.GetRandomEncounter((ushort)Species.Unown, 26, false, false, out var pk);

        valid.Should().BeFalse();
        pk.Should().BeNull();
    }

    [Fact]
    public static void GenerateTransferLivingDex_Gen2UnownFormsStayWithinSourceGameForms()
    {
        APILegality.Timeout = 99999;
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.EnableDevMode = true;

        var sav = BlankSaveFile.Get(C, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        var cfg = new LivingDexConfig { IncludeForms = true, TransferVersion = BD };

        var unownForms = sav.GenerateTransferLivingDex(cfg)
            .Where(z => z.Species == (ushort)Species.Unown)
            .Select(z => z.Form)
            .ToArray();

        unownForms.Should().NotBeEmpty();
        unownForms.Should().OnlyContain(z => z < 26);
    }

    [Fact]
    public static void GenerateTransferLivingDex_PlatinumToBlackShinyAllFormsUsesLegalFallbackCount()
    {
        APILegality.Timeout = 99999;
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.EnableDevMode = true;

        var sav = BlankSaveFile.Get(Pt, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        var cfg = new LivingDexConfig { IncludeForms = true, SetShiny = true, TransferVersion = B };

        var expected = sav.GetExpectedDexCount(cfg);
        var pkms = sav.GenerateTransferLivingDex(cfg).ToArray();

        pkms.Length.Should().Be(expected);
        pkms.Should().OnlyContain(pk => new LegalityAnalysis(pk).Valid);
        pkms.Should().Contain(pk => !pk.IsShiny, "finite fallback keeps legal shiny-locked or otherwise non-shiny-only transfer targets instead of dropping them");
    }

    [Fact]
    public static void SetShiny_Gen3PidSearchKeepsPidDerivedConstraints()
    {
        var trainer = new SimpleTrainerInfo(E) { OT = "ALMUT", TID16 = 54321, SID16 = 12345 };
        var pk = EntityBlank.GetBlank(trainer);
        pk.Species = (ushort)Species.Flygon;
        pk.Version = E;
        pk.TID16 = trainer.TID16;
        pk.SID16 = trainer.SID16;
        pk.PID = EntityPID.GetRandomPID(new Random(1), pk.Species, 0, pk.Version, Nature.Adamant, pk.Form, 0);
        var nature = pk.Nature;
        var gender = pk.Gender;
        var abilityBit = pk.PID & 1;

        pk.SetShiny();

        pk.IsShiny.Should().BeTrue();
        pk.Nature.Should().Be(nature);
        pk.Gender.Should().Be(gender);
        (pk.PID & 1).Should().Be(abilityBit);
    }

    private readonly record struct GenerateResult(bool Success, int Expected, int Generated);

    /// <summary>
    /// Calculates the expected number of Pokémon for a transfer living dex based on the source game and configuration.
    /// 根据源游戏和配置计算传送活体图鉴中预期的宝可梦数量。
    /// </summary>
    /// <param name="sav">The save file. / 存档文件。</param>
    /// <param name="cfg">The living dex configuration. / 活体图鉴配置。</param>
    /// <returns>The expected count. / 预期数量。</returns>
    private static int GetExpectedDexCount(this SaveFile sav, LivingDexConfig cfg)
    {
        Dictionary<ushort, List<byte>> speciesDict = [];
        var personal = sav.Personal;
        var destpersonal = BlankSaveFile.Get(cfg.TransferVersion, "ALM");
        var species = Enumerable.Range(1, sav.MaxSpeciesID).Select(x => (ushort)x);
        foreach (ushort s in species)
        {
            if (!personal.IsSpeciesInGame(s))
                continue;

            List<byte> forms = [];
            var formCount = personal[s].FormCount;
            var str = GameInfo.Strings;
            if (formCount == 1 && cfg.IncludeForms) // Validate through form lists
                formCount = (byte)FormConverter.GetFormList(s, str.types, str.forms, GameInfo.GenderSymbolUnicode, sav.Context).Length;

            for (byte f = 0; f < formCount; f++)
            {
                if (!personal.IsPresentInGame(s, f) || !destpersonal.Personal.IsPresentInGame(s, f) || FormInfo.IsFusedForm(s, f, sav.Generation) || FormInfo.IsBattleOnlyForm(s, f, sav.Generation) || (FormInfo.IsTotemForm(s, f) && sav.Context is not EntityContext.Gen7) || FormInfo.IsLordForm(s, f, sav.Context))
                    continue;

                var requestShiny = cfg.SetShiny == true;
                var valid = sav.GetRandomEncounter(s, f, requestShiny, cfg.SetAlpha, out PKM? pk);
                if ((pk is null || !valid || pk.Species != s || (cfg.IncludeForms && pk.Form != f)) &&
                    requestShiny)
                {
                    valid = sav.GetRandomEncounter(s, f, false, cfg.SetAlpha, out pk);
                }
                if (pk is null || !valid || pk.Species != s || (cfg.IncludeForms && pk.Form != f))
                    pk = TryGetCoreFallback(sav, s, f, cfg.IncludeForms);

                if (pk is not null && pk.Species == s && (!cfg.IncludeForms || pk.Form == f))
                {
                    var formToAdd = cfg.IncludeForms ? f : pk.Form;
                    if (!forms.Contains(formToAdd))
                        forms.Add(formToAdd);
                    if (!cfg.IncludeForms)
                        break;
                }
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
