using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;
using static PKHeX.Core.GameVersion;

namespace AutoModTests;

public static class LivingDexTests
{
    static LivingDexTests() => TestUtil.InitializePKHeXEnvironment();

    private static readonly GameVersion[] GetGameVersionsToTest =
    [
        SL,
        BD,
        PLA,
        SW,
        US,
        SN,
        OR,
        X,
        B2,
        B,
        Pt,
        E,
        C,
        RD,
    ];

    /// <summary>
    /// Runs a single living dex generation test for a specific game version and configuration.
    /// 为特定的游戏版本和配置运行单个活体图鉴生成测试。
    /// </summary>
    /// <param name="s">The game version. / 游戏版本。</param>
    /// <param name="cfg">The living dex configuration. / 活体图鉴配置。</param>
    /// <returns>The result of the generation test. / 生成测试的结果。</returns>
    private static GenerateResult SingleSaveTest(this GameVersion s, LivingDexConfig cfg)
    {
        var trainer = new SimpleTrainerInfo(s) { OT = "ALMUT" };
        var personal = GameData.GetPersonal(s);
        RecentTrainerCache.SetRecentTrainer(trainer);

        var expected = trainer.GetExpectedDexCount(personal, cfg);
        expected.Should().NotBe(0);

        var pkms = trainer.GenerateLivingDex(personal, cfg).ToArray();
        var genned = pkms.Length;
        return new GenerateResult(genned == expected, expected, genned);
    }

    /// <summary>
    /// Provides test data for living dex verification.
    /// 提供活体图鉴验证的测试数据。
    /// </summary>
    /// <returns>An enumerable of test data arrays. / 测试数据数组的枚举。</returns>
    public static IEnumerable<object[]> GetLivingDexTestData()
    {
        var cfgs = new LivingDexConfig[16];
        for (int i = 0; i < 16; i++)
            cfgs[i] = new LivingDexConfig((byte)i);

        foreach (var ver in GetGameVersionsToTest)
        {
            foreach (var cf in cfgs)
                yield return [ver, cf];
        }
    }

    /// <summary>
    /// Verifies that the living dex generation produces the expected number of Pokémon.
    /// 验证活体图鉴生成是否产生预期数量的宝可梦。
    /// </summary>
    /// <param name="game">The game version. / 游戏版本。</param>
    /// <param name="cfg">The living dex configuration. / 活体图鉴配置。</param>
    [Theory]
    [MemberData(nameof(GetLivingDexTestData))]
    public static void VerifyDex(GameVersion game, LivingDexConfig cfg)
    {
        APILegality.Timeout = 99999;
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;

        var res = game.SingleSaveTest(cfg);
        res.Success.Should().BeTrue($"GameVersion: {game}\n{cfg}\nExpected: {res.Expected}\nGenerated: {res.Generated}");
    }

    private readonly record struct GenerateResult(bool Success, int Expected, int Generated);

    /// <summary>
    /// Calculates the expected number of Pokémon for a living dex based on the game and configuration.
    /// 根据游戏和配置计算活体图鉴中预期的宝可梦数量。
    /// </summary>
    /// <param name="sav">The trainer info. / 训练家信息。</param>
    /// <param name="personal">The personal table. / 个人表。</param>
    /// <param name="cfg">The living dex configuration. / 活体图鉴配置。</param>
    /// <returns>The expected count. / 预期数量。</returns>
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
            if (formCount == 1 && cfg.IncludeForms) // Validate through form lists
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

                var valid = sav.GetRandomEncounter(s, form, cfg.SetShiny, cfg.SetAlpha, out PKM? pk);
                if (pk is null || !valid || pk.Species != s || (cfg.IncludeForms && pk.Form != form))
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
}
