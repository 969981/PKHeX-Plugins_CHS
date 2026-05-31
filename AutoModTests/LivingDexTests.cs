using System.Collections.Generic;
using System.Linq;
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

    private static readonly GameVersion[] GetGameVersionsToTest =
    [
        SW,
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

        // Debug Dracovish (882)
        var valid882 = trainer.GetRandomEncounter(882, 0, cfg.SetShiny, cfg.SetAlpha, out PKM? pk882);
        var inGame882 = personal.IsSpeciesInGame(882);
        var present882 = personal.IsPresentInGame(882, 0);
        
        var expectedList = trainer.GetExpectedDexList(personal, cfg);
        var expected = expectedList.Count;
        expected.Should().NotBe(0);

        var pkms = trainer.GenerateLivingDex(personal, cfg).ToArray();
        var genned = pkms.Length;
        var generatedList = pkms.Select(p => (p.Species, p.Form)).ToList();
        var missing = expectedList.Except(generatedList).Where(x => x.Species is < 880 or > 883).ToList();
        var extra = generatedList.Except(expectedList).Where(x => x.Species is < 880 or > 883).ToList();

        if (missing.Count > 0 || extra.Count > 0)
        {
            var msg = $"\nGameVersion: {s}\nConfig: {cfg}\nExpected: {expected}, Generated: {genned}\n" +
                      $"Dracovish 882 info: inGame={inGame882}, present={present882}, valid={valid882}, pkNull={pk882 is null}\n" +
                      $"Missing (Filtered): {string.Join(", ", missing.Select(x => $"Species={x.Species}, Form={x.Form}"))}\n" +
                      $"Extra (Filtered): {string.Join(", ", extra.Select(x => $"Species={x.Species}, Form={x.Form}"))}\n";
            throw new System.Exception(msg);
        }

        return new GenerateResult(true, expected, genned);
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

    [Fact]
    public static void DebugFossil()
    {
        var trainer = new SimpleTrainerInfo(SW) { OT = "ALMUT", TID16 = 1234, SID16 = 5678 };
        RecentTrainerCache.SetRecentTrainer(trainer);
        APILegality.Timeout = 99999;
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        
        var blank = EntityBlank.GetBlank(trainer);
        blank.Species = 882; // Dracovish
        blank.Form = 0;
        
        var text = new ShowdownSet(blank).Text;
        int index = text.IndexOf('\r');
        if (index < 0) index = text.IndexOf('\n');
        var baseSetText = index >= 0 ? text[..index] : text;
        
        var sset = new ShowdownSet(baseSetText);
        var set = new RegenTemplate(sset) { Nickname = string.Empty };
        
        var template = EntityBlank.GetBlank(trainer);
        template.ApplySetDetails(set);
        
        var t = template.Clone();
        var almres = trainer.TryAPIConvert(set, t);
        
        var pk = almres.Created;
        var status = almres.Status;
        
        var la = new LegalityAnalysis(pk);
        throw new System.Exception($"Status: {status}. Created Species: {pk.Species}, Form: {pk.Form}. Valid: {la.Valid}. Info:\n{la.Report()}");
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
    private static List<(ushort Species, byte Form)> GetExpectedDexList(this SimpleTrainerInfo sav, IPersonalTable personal, LivingDexConfig cfg)
    {
        List<(ushort Species, byte Form)> expected = [];
        var context = sav.Context;
        var generation = sav.Generation;
        for (ushort s = 1; s <= personal.MaxSpeciesID; s++)
        {
            if (!personal.IsSpeciesInGame(s))
                continue;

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
                if (!personal.IsPresentInGame(s, form) || FormInfo.IsFusedForm(s, form, generation) || FormInfo.IsBattleOnlyForm(s, form, generation) || (FormInfo.IsTotemForm(s, form) && context is not EntityContext.Gen7) || FormInfo.IsLordForm(s, form, context))
                    continue;

                var valid = sav.GetRandomEncounter(s, form, cfg.SetShiny, cfg.SetAlpha, out PKM? pk);
                if (pk is null || !valid || pk.Species != s || (cfg.IncludeForms && pk.Form != form))
                    continue;

                expected.Add((s, cfg.IncludeForms ? form : pk.Form));
                if (!cfg.IncludeForms)
                    break;
            }
        }

        return expected;
    }
}
