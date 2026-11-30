using System.Diagnostics;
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

    public static IEnumerable<object[]> GetSupportedMainlineVersions()
    {
        var selected = System.Environment.GetEnvironmentVariable("CHS_LIVING_DEX_MATRIX_GENERATION");
        var versions = SupportedMainlineVersions.AsEnumerable();
        if (byte.TryParse(selected, out var generation))
            versions = versions.Where(version => version.Generation == generation);
        return versions.Select(version => new object[] { version });
    }

    [Fact]
    public static void ClassicMystryFiniteSeedDomainPreservesCorrelation()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(R, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        var mew = new EncounterGift3((ushort)Species.Mew, 10, R)
        {
            Moves = new(1, 144, 0, 0), Method = PIDType.BACD_M,
            ID32 = 6930, Shiny = Shiny.Never, OriginalTrainerName = "MYSTRY",
            OriginalTrainerGender = GiftGender3.RandD3, Language = (int)LanguageID.English,
            FatefulEncounter = true,
        };
        var baseMew = mew.ConvertToPKM(sav, EncounterCriteria.Unrestricted);
        var seeds = new HashSet<uint>();
        var natures = new HashSet<Nature>();
        int invalidMew = 0;
        var watch = Stopwatch.StartNew();
        for (int rootIndex = 0; rootIndex < 86; rootIndex++)
        {
            uint root = MystryMew.GetSeed(rootIndex);
            uint seed = root;
            for (int subIndex = 0; subIndex < 5; subIndex++, seed = LCRNG.Next5(seed))
            {
                if (!MystryMew.IsValidSeed(root, subIndex))
                    continue;
                seeds.Add(seed).Should().BeTrue();
                var candidate = (PK3)baseMew.Clone();
                mew.GenerateSeed32(candidate, seed).Should().BeTrue();
                candidate.OriginalTrainerGender = (byte)CommonEvent3.GetGenderBit0(LCRNG.Next5(seed) >> 16);
                candidate.RefreshAbility((int)(candidate.PID & 1));
                candidate.RefreshChecksum();
                candidate.IsShiny.Should().BeFalse();
                natures.Add(candidate.Nature);
                var analysis = new LegalityAnalysis(candidate);
                if (!analysis.Valid || analysis.EncounterOriginal is not EncounterGift3 { Method: PIDType.BACD_M })
                {
                    invalidMew++;
                    System.Console.WriteLine($"BACD MYSTRY invalid {seed:X8}: {analysis.Report()}");
                }
            }
        }
        var defaultSeeds = new HashSet<uint>();
        for (uint random = 0; random < 172; random++)
            defaultSeeds.Add(MystryMew.GetSeed(random));
        System.Console.WriteLine($"BACD MYSTRY domain={seeds.Count} default={defaultSeeds.Count} natures={natures.Count} invalid={invalidMew} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
        seeds.Should().HaveCount(426);
        defaultSeeds.Should().HaveCount(171);
        natures.Should().HaveCount(25);
        invalidMew.Should().Be(0);

    }

    [Fact]
    public static void ClassicMystryFastPathAllNaturesAndExactIVs()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(R, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        var gift = new EncounterGift3((ushort)Species.Mew, 10, R)
        {
            Moves = new(1, 144, 0, 0), Method = PIDType.BACD_M,
            ID32 = 6930, Shiny = Shiny.Never, OriginalTrainerName = "MYSTRY",
            OriginalTrainerGender = GiftGender3.RandD3, Language = (int)LanguageID.English,
            FatefulEncounter = true,
        };
        var criteria = EncounterCriteria.Unrestricted with { Shiny = Shiny.Never };
        var template = (PK3)gift.ConvertToPKM(sav, criteria);
        int exact = 0, totalCandidates = 0, maxCandidates = 0;
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < 25; i++)
        {
            var nature = (Nature)i;
            var result = APILegality.TryGenerateClassicMystry(gift, sav, criteria with { Nature = nature }, out int searched);
            result.Should().NotBeNull();
            result!.Nature.Should().Be(nature);
            result.IsShiny.Should().BeFalse();
            searched.Should().BeInRange(1, 426);
            new LegalityAnalysis(result).Valid.Should().BeTrue();
        }
        for (int rootIndex = 0; rootIndex < 86; rootIndex++)
        {
            uint root = MystryMew.GetSeed(rootIndex);
            uint seed = root;
            for (int sibling = 0; sibling < 5; sibling++, seed = LCRNG.Next5(seed))
            {
                if (!MystryMew.IsValidSeed(root, sibling))
                    continue;
                var expected = (PK3)template.Clone();
                gift.GenerateSeed32(expected, seed).Should().BeTrue();
                var request = criteria with
                {
                    Nature = expected.Nature,
                    IV_HP = (sbyte)expected.IV_HP, IV_ATK = (sbyte)expected.IV_ATK,
                    IV_DEF = (sbyte)expected.IV_DEF, IV_SPE = (sbyte)expected.IV_SPE,
                    IV_SPA = (sbyte)expected.IV_SPA, IV_SPD = (sbyte)expected.IV_SPD,
                };
                var result = APILegality.TryGenerateClassicMystry(gift, sav, request, out int searched);
                result.Should().NotBeNull($"seed {seed:X8} is in the verified domain");
                result!.Nature.Should().Be(expected.Nature);
                (result.IV32 & 0x3FFFFFFF).Should().Be(expected.IV32 & 0x3FFFFFFF);
                result.IsShiny.Should().BeFalse();
                new LegalityAnalysis(result).Valid.Should().BeTrue();
                searched.Should().BeInRange(1, 426);
                totalCandidates += searched;
                maxCandidates = System.Math.Max(maxCandidates, searched);
                exact++;
            }
        }
        exact.Should().Be(426);
        var shiny = APILegality.TryGenerateClassicMystry(gift, sav, criteria with { Shiny = Shiny.Always }, out int rejected);
        shiny.Should().BeNull();
        rejected.Should().Be(0);
        var impossible = criteria with { IV_HP = 31, IV_ATK = 31, IV_DEF = 31, IV_SPE = 31, IV_SPA = 31, IV_SPD = 31 };
        APILegality.TryGenerateClassicMystry(gift, sav, impossible, out int exhausted).Should().BeNull();
        exhausted.Should().Be(426);
        System.Console.WriteLine($"Classic MYSTRY fast path: natures=25 exact={exact} candidates={totalCandidates} max={maxCandidates} exhausted={exhausted} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
    }

    [Fact]
    public static void ClassicBerryFixFastPathHonorsCoreLegality()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(R, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        foreach (bool japanese in new[] { false, true })
        foreach (int gender in new[] { 0, 1 })
        {
            var gift = new EncounterGift3((ushort)Species.Zigzagoon, 5, S)
            {
                Moves = new(33, 45, 39, 0), Method = PIDType.BACD_RBCD,
                ID32 = japanese ? 21121u : 30317u, Shiny = Shiny.Always,
                OriginalTrainerName = japanese ? (gender == 0 ? "サファイア" : "ルビー") : (gender == 0 ? "SAPHIRE" : "RUBY"),
                OriginalTrainerGender = gender == 0 ? GiftGender3.RandD3_0 : GiftGender3.RandD3_1,
                Language = (byte)(japanese ? LanguageID.Japanese : LanguageID.English),
            };
            var template = gift.ConvertToPKM(sav, EncounterCriteria.Unrestricted);
            var criteria = EncounterCriteria.Unrestricted with { Shiny = Shiny.Always };
            var natures = new HashSet<Nature>();
            int domain = 0, valid = 0, rejected = 0;
            var watch = Stopwatch.StartNew();
            for (uint seed = 0; seed < 214; seed++)
            {
                if (CommonEvent3.GetGenderBit0(LCRNG.Next6(seed) >> 16) != (uint)gender)
                    continue;
                domain++;
                var expected = (PK3)template.Clone();
                gift.GenerateSeed32(expected, seed).Should().BeTrue();
                expected.OriginalTrainerGender = (byte)gender;
                expected.RefreshAbility((int)(expected.PID & 1));
                expected.RefreshChecksum();
                var analysis = new LegalityAnalysis(expected);
                var request = criteria with
                {
                    Nature = expected.Nature,
                    IV_HP = (sbyte)expected.IV_HP, IV_ATK = (sbyte)expected.IV_ATK,
                    IV_DEF = (sbyte)expected.IV_DEF, IV_SPE = (sbyte)expected.IV_SPE,
                    IV_SPA = (sbyte)expected.IV_SPA, IV_SPD = (sbyte)expected.IV_SPD,
                };
                var actual = APILegality.TryGenerateClassicBerryFix(gift, sav, request, out int searched);
                searched.Should().BeInRange(1, 214);
                if (analysis.Valid)
                {
                    valid++;
                    natures.Add(expected.Nature);
                    actual.Should().NotBeNull($"legal seed {seed:X8}");
                }
                else
                {
                    rejected++;
                    System.Console.WriteLine($"Berry Fix rejected jpn={japanese} gender={gender} seed={seed:X8}: {analysis.Report()}");
                }
                if (actual is not null)
                {
                    actual.IsShiny.Should().BeTrue();
                    actual.Nature.Should().Be(expected.Nature);
                    (actual.IV32 & 0x3FFFFFFF).Should().Be(expected.IV32 & 0x3FFFFFFF);
                    actual.OriginalTrainerGender.Should().Be((byte)gender);
                    new LegalityAnalysis(actual).Valid.Should().BeTrue();
                }
            }
            domain.Should().Be(gender == 0 ? 103 : 111);
            valid.Should().BeGreaterThan(0);
            for (int i = 0; i < 25; i++)
            {
                var nature = (Nature)i;
                var actual = APILegality.TryGenerateClassicBerryFix(gift, sav, criteria with { Nature = nature }, out int searched);
                if (natures.Contains(nature))
                {
                    actual.Should().NotBeNull();
                    actual!.Nature.Should().Be(nature);
                    new LegalityAnalysis(actual).Valid.Should().BeTrue();
                }
                else
                {
                    actual.Should().BeNull();
                    searched.Should().Be(214);
                }
            }
            APILegality.TryGenerateClassicBerryFix(gift, sav, criteria with { Shiny = Shiny.Never }, out int locked).Should().BeNull();
            locked.Should().Be(0);
            System.Console.WriteLine($"Berry Fix jpn={japanese} gender={gender} domain={domain} valid={valid} rejected={rejected} natures={natures.Count} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
        }
    }

    [Fact]
    public static void ClassicRestrictedAntiFastPathAllGenderRules()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(R, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        // All 114 BACD_R_A declarations in pinned upstream EncountersWC3.cs
        // (bfe89c74a3f5265805e364b79bc04ad38ebbc5ea).
        var gifts = new EncounterGift3[]
        {
            new(385, 5, R) { Moves = new(273,93,156,0), Method = PIDType.BACD_R_A, ID32 = 40707, Shiny = Shiny.Never, OriginalTrainerName = "タナバタ", OriginalTrainerGender = GiftGender3.Only1, Language = (byte)LanguageID.Japanese },
            new(25, 10, R) { Moves = new(19,84,39,86), Method = PIDType.BACD_R_A, ID32 = 41205, Shiny = Shiny.Never, OriginalTrainerName = "ＡＮＡ", OriginalTrainerGender = GiftGender3.Only0, Language = (byte)LanguageID.Japanese },
            new(52, 5, R) { Moves = new(10,45,0,0), Method = PIDType.BACD_R_A, ID32 = 50318, Shiny = Shiny.Never, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.Only0, Language = (byte)LanguageID.Japanese },
            new(25, 10, R) { Moves = new(84,45,86,57), Method = PIDType.BACD_R_A, ID32 = 50319, Shiny = Shiny.Never, OriginalTrainerName = "ヨコハマ", OriginalTrainerGender = GiftGender3.Only0, Language = (byte)LanguageID.Japanese },
            new(151, 10, R) { Moves = new(1,144,0,0), Method = PIDType.BACD_R_A, ID32 = 50716, Shiny = Shiny.Never, OriginalTrainerName = "ハドウ", OriginalTrainerGender = GiftGender3.RandD3, Language = (byte)LanguageID.Japanese, FatefulEncounter = true },
            new(25, 10, R) { Moves = new(45,39,86,19), Method = PIDType.BACD_R_A, ID32 = 50425, Shiny = Shiny.Never, OriginalTrainerName = "ＧＷ", OriginalTrainerGender = GiftGender3.RandS3, Language = (byte)LanguageID.Japanese },
            new(25, 10, R) { Moves = new(45,39,86,19), Method = PIDType.BACD_R_A, ID32 = 50701, Shiny = Shiny.Never, OriginalTrainerName = "サッポロ", OriginalTrainerGender = GiftGender3.Only0, Language = (byte)LanguageID.Japanese },
            new(385, 5, R) { Moves = new(273,93,156,0), Method = PIDType.BACD_R_A, ID32 = 50707, Shiny = Shiny.Never, OriginalTrainerName = "タナバタ", OriginalTrainerGender = GiftGender3.Only1, Language = (byte)LanguageID.Japanese },
            new(375, 30, R) { Moves = new(36,93,232,287), Method = PIDType.BACD_R_A, ID32 = 2005, Shiny = Shiny.Never, OriginalTrainerName = "フェスタ", OriginalTrainerGender = GiftGender3.Only0, Language = (byte)LanguageID.Japanese, RibbonNational = true },
            new(202, 5, R) { Moves = new(68,243,219,194), Method = PIDType.BACD_R_A, ID32 = 50701, Shiny = Shiny.Never, OriginalTrainerName = "サンデー", OriginalTrainerGender = GiftGender3.RandS3, Language = (byte)LanguageID.Japanese },
            new(377, 40, R) { Moves = new(174,276,246,63), Method = PIDType.BACD_R_A, ID32 = 50901, Shiny = Shiny.Never, OriginalTrainerName = "ハドウ", OriginalTrainerGender = GiftGender3.RandSG15, Language = (byte)LanguageID.Japanese },
            new(378, 40, R) { Moves = new(174,276,246,63), Method = PIDType.BACD_R_A, ID32 = 50901, Shiny = Shiny.Never, OriginalTrainerName = "ハドウ", OriginalTrainerGender = GiftGender3.RandSG15, Language = (byte)LanguageID.Japanese },
            new(379, 40, R) { Moves = new(174,276,246,63), Method = PIDType.BACD_R_A, ID32 = 50901, Shiny = Shiny.Never, OriginalTrainerName = "ハドウ", OriginalTrainerGender = GiftGender3.RandSG15, Language = (byte)LanguageID.Japanese },
            new(151, 30, R) { Moves = new(1,144,5,118), Method = PIDType.BACD_R_A, ID32 = 60510, Shiny = Shiny.Never, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.RandD3, Language = (byte)LanguageID.Japanese, FatefulEncounter = true },
            new(251, 30, R) { Moves = new(215,219,246,248), Method = PIDType.BACD_R_A, ID32 = 60623, Shiny = Shiny.Never, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Japanese },
            new(385, 5, R) { Moves = new(273,93,156,0), Method = PIDType.BACD_R_A, ID32 = 60707, Shiny = Shiny.Never, OriginalTrainerName = "タナバタ", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Japanese },
            new(251, 10, R) { Moves = new(73,105,215,219), Method = PIDType.BACD_R_A, ID32 = 60720, Shiny = Shiny.Never, OriginalTrainerName = "ミツリン", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Japanese },
            new(385, 30, R) { Moves = new(273,94,270,156), Method = PIDType.BACD_R_A, ID32 = 60731, Shiny = Shiny.Never, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.RandD3, Language = (byte)LanguageID.Japanese },
            new(385, 30, R) { Moves = new(273,94,270,156), Method = PIDType.BACD_R_A, ID32 = 60830, Shiny = Shiny.Never, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.RandD3, Language = (byte)LanguageID.Japanese },
            new(6, 70, R) { Moves = new(17,163,82,83), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(25, 70, R) { Moves = new(85,97,87,113), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(144, 70, R) { Moves = new(97,170,58,115), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(243, 70, R) { Moves = new(98,209,115,242), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(244, 70, R) { Moves = new(83,23,53,207), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(245, 70, R) { Moves = new(16,62,54,243), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(249, 70, R) { Moves = new(105,56,240,129), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(250, 70, R) { Moves = new(105,126,241,129), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(380, 70, R) { Moves = new(296,94,105,204), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(381, 70, R) { Moves = new(295,94,105,349), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(6, 70, R) { Moves = new(17,163,82,83), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.French },
            new(25, 70, R) { Moves = new(85,97,87,113), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.French },
            new(144, 70, R) { Moves = new(97,170,58,115), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.French },
            new(243, 70, R) { Moves = new(98,209,115,242), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.French },
            new(244, 70, R) { Moves = new(83,23,53,207), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.French },
            new(245, 70, R) { Moves = new(16,62,54,243), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.French },
            new(249, 70, R) { Moves = new(105,56,240,129), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.French },
            new(250, 70, R) { Moves = new(105,126,241,129), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.French },
            new(380, 70, R) { Moves = new(296,94,105,204), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.French },
            new(381, 70, R) { Moves = new(295,94,105,349), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.French },
            new(6, 70, R) { Moves = new(17,163,82,83), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10JAHRE", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.German },
            new(25, 70, R) { Moves = new(85,97,87,113), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10JAHRE", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.German },
            new(144, 70, R) { Moves = new(97,170,58,115), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10JAHRE", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.German },
            new(243, 70, R) { Moves = new(98,209,115,242), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10JAHRE", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.German },
            new(244, 70, R) { Moves = new(83,23,53,207), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10JAHRE", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.German },
            new(245, 70, R) { Moves = new(16,62,54,243), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10JAHRE", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.German },
            new(249, 70, R) { Moves = new(105,56,240,129), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10JAHRE", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.German },
            new(250, 70, R) { Moves = new(105,126,241,129), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10JAHRE", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.German },
            new(380, 70, R) { Moves = new(296,94,105,204), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10JAHRE", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.German },
            new(381, 70, R) { Moves = new(295,94,105,349), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10JAHRE", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.German },
            new(6, 70, R) { Moves = new(17,163,82,83), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNI", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Italian },
            new(25, 70, R) { Moves = new(85,97,87,113), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNI", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Italian },
            new(144, 70, R) { Moves = new(97,170,58,115), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNI", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Italian },
            new(243, 70, R) { Moves = new(98,209,115,242), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNI", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Italian },
            new(244, 70, R) { Moves = new(83,23,53,207), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNI", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Italian },
            new(245, 70, R) { Moves = new(16,62,54,243), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNI", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Italian },
            new(249, 70, R) { Moves = new(105,56,240,129), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNI", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Italian },
            new(250, 70, R) { Moves = new(105,126,241,129), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNI", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Italian },
            new(380, 70, R) { Moves = new(296,94,105,204), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNI", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Italian },
            new(381, 70, R) { Moves = new(295,94,105,349), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANNI", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Italian },
            new(6, 70, R) { Moves = new(17,163,82,83), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Spanish },
            new(25, 70, R) { Moves = new(85,97,87,113), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Spanish },
            new(144, 70, R) { Moves = new(97,170,58,115), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Spanish },
            new(243, 70, R) { Moves = new(98,209,115,242), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Spanish },
            new(244, 70, R) { Moves = new(83,23,53,207), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Spanish },
            new(245, 70, R) { Moves = new(16,62,54,243), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Spanish },
            new(249, 70, R) { Moves = new(105,56,240,129), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Spanish },
            new(250, 70, R) { Moves = new(105,126,241,129), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Spanish },
            new(380, 70, R) { Moves = new(296,94,105,204), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Spanish },
            new(381, 70, R) { Moves = new(295,94,105,349), Method = PIDType.BACD_R_A, ID32 = 6227, Shiny = Shiny.Never, OriginalTrainerName = "10ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.Spanish },
            new(151, 10, R) { Moves = new(1,144,0,0), Method = PIDType.BACD_R_A, ID32 = 20078, Shiny = Shiny.Never, OriginalTrainerName = "Aura", OriginalTrainerGender = GiftGender3.RandS7, FatefulEncounter = true },
            new(375, 30, R) { Moves = new(36,93,232,287), Method = PIDType.BACD_R_A, ID32 = 2005, Shiny = Shiny.Never, OriginalTrainerName = "ROCKS", OriginalTrainerGender = GiftGender3.Only0, Language = (byte)LanguageID.English, RibbonNational = true },
            new(386, 70, R) { Moves = new(322,105,354,63), Method = PIDType.BACD_R_A, ID32 = 28606, Shiny = Shiny.Never, OriginalTrainerName = "DOEL", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English, FatefulEncounter = true },
            new(386, 70, R) { Moves = new(322,105,354,63), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "SPACE C", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English, FatefulEncounter = true },
            new(1, 70, R) { Moves = new(230,74,76,235), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(6, 70, R) { Moves = new(17,163,82,83), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(9, 70, R) { Moves = new(182,240,130,56), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(25, 70, R) { Moves = new(85,87,113,19), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(65, 70, R) { Moves = new(248,347,94,271), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(144, 70, R) { Moves = new(97,170,58,115), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(145, 70, R) { Moves = new(97,197,65,268), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(146, 70, R) { Moves = new(97,203,53,219), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(149, 70, R) { Moves = new(97,219,17,200), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(157, 70, R) { Moves = new(98,172,129,53), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(196, 70, R) { Moves = new(60,244,94,234), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(197, 70, R) { Moves = new(185,212,103,236), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(243, 70, R) { Moves = new(98,209,115,242), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(244, 70, R) { Moves = new(83,23,53,207), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(245, 70, R) { Moves = new(16,62,54,243), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(248, 70, R) { Moves = new(37,184,242,89), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(257, 70, R) { Moves = new(299,163,119,327), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(359, 70, R) { Moves = new(104,163,248,195), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(380, 70, R) { Moves = new(296,94,105,204), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(381, 70, R) { Moves = new(295,94,105,349), Method = PIDType.BACD_R_A, ID32 = 6808, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(1, 70, R) { Moves = new(230,74,76,235), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(6, 70, R) { Moves = new(17,163,82,83), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(9, 70, R) { Moves = new(182,240,130,56), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(25, 70, R) { Moves = new(85,97,87,113), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(65, 70, R) { Moves = new(248,347,94,271), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(144, 70, R) { Moves = new(97,170,58,115), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(145, 70, R) { Moves = new(97,197,65,268), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(146, 70, R) { Moves = new(97,203,53,219), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(149, 70, R) { Moves = new(97,219,17,200), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(157, 70, R) { Moves = new(98,172,129,53), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(196, 70, R) { Moves = new(60,244,94,234), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(197, 70, R) { Moves = new(185,212,103,236), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(243, 70, R) { Moves = new(98,209,115,242), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(244, 70, R) { Moves = new(83,23,53,207), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(245, 70, R) { Moves = new(16,62,54,243), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(248, 70, R) { Moves = new(37,184,242,89), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(251, 70, R) { Moves = new(246,248,226,195), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(257, 70, R) { Moves = new(299,163,119,327), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(359, 70, R) { Moves = new(104,163,248,195), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(380, 70, R) { Moves = new(296,94,105,204), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
            new(381, 70, R) { Moves = new(295,94,105,349), Method = PIDType.BACD_R_A, ID32 = 10, Shiny = Shiny.Never, OriginalTrainerName = "10 ANIV", OriginalTrainerGender = GiftGender3.RandS7, Language = (byte)LanguageID.English },
        };
        gifts.Length.Should().Be(114);
        var criteria = EncounterCriteria.Unrestricted with { Shiny = Shiny.Never };
        foreach (var gift in gifts)
        {
            var watch = Stopwatch.StartNew();
            int exact = 0, rejected = 0;
            for (int i = 0; i < 25; i++)
            {
                var nature = (Nature)i;
                var actual = APILegality.TryGenerateClassicRestrictedAnti(gift, sav, criteria with { Nature = nature }, out int searched);
                actual.Should().NotBeNull($"gift {gift.ID32}, nature {nature}");
                actual!.Nature.Should().Be(nature);
                actual.IsShiny.Should().BeFalse();
                searched.Should().BeInRange(1, 65536);
                new LegalityAnalysis(actual).Valid.Should().BeTrue();
            }
            var template = gift.ConvertToPKM(sav, EncounterCriteria.Unrestricted);
            uint idXor = (gift.ID32 & 0xFFFF) ^ (gift.ID32 >> 16);
            // Keep the original 32 boundary/interior samples per template,
            // plus one actual anti-shiny correction seed if present.
            var samples = new HashSet<uint>();
            for (int i = 0; i < 32; i++)
                samples.Add((uint)(i * 65535 / 31));
            for (uint seed = 0; seed < 65536; seed++)
            {
                uint regularState = seed, antiState = seed;
                if (CommonEvent3.GetRegular(ref regularState) != CommonEvent3.GetRegularAntishiny(ref antiState, idXor))
                {
                    samples.Add(seed);
                    break;
                }
            }
            foreach (uint seed in samples)
            {
                var expected = (PK3)template.Clone();
                gift.GenerateSeed32(expected, seed).Should().BeTrue();
                uint state = LCRNG.Next4(seed);
                uint gender5 = LCRNG.Next(state) >> 16;
                uint gender6 = LCRNG.Next2(state) >> 16;
                expected.OriginalTrainerGender = (byte)(gift.OriginalTrainerGender switch
                {
                    GiftGender3.Only0 => 0u, GiftGender3.Only1 => 1u,
                    GiftGender3.RandD3 => (gender5 / 3) & 1,
                    GiftGender3.RandS3 => (gender5 >> 3) & 1,
                    GiftGender3.RandS7 => ((gender5 >> 7) & 1) ^ 1,
                    GiftGender3.RandSG15 => (gender6 >> 15) & 1,
                    _ => 0u,
                });
                expected.RefreshAbility((int)(expected.PID & 1));
                expected.RefreshChecksum();
                var analysis = new LegalityAnalysis(expected);
                var request = criteria with
                {
                    Nature = expected.Nature,
                    IV_HP = (sbyte)expected.IV_HP, IV_ATK = (sbyte)expected.IV_ATK,
                    IV_DEF = (sbyte)expected.IV_DEF, IV_SPE = (sbyte)expected.IV_SPE,
                    IV_SPA = (sbyte)expected.IV_SPA, IV_SPD = (sbyte)expected.IV_SPD,
                };
                var actual = APILegality.TryGenerateClassicRestrictedAnti(gift, sav, request, out int searched);
                searched.Should().BeInRange(1, 65536);
                if (analysis.Valid)
                {
                    exact++;
                    actual.Should().NotBeNull($"gift {gift.ID32}, seed {seed:X4}");
                }
                else
                    rejected++;
                if (actual is not null)
                {
                    actual.IsShiny.Should().BeFalse();
                    actual.Nature.Should().Be(expected.Nature);
                    (actual.IV32 & 0x3FFFFFFF).Should().Be(expected.IV32 & 0x3FFFFFFF);
                    new LegalityAnalysis(actual).Valid.Should().BeTrue();
                }
            }
            exact.Should().BeGreaterThan(0);
            APILegality.TryGenerateClassicRestrictedAnti(gift, sav, criteria with { Shiny = Shiny.Always }, out int locked).Should().BeNull();
            locked.Should().Be(0);
            // Independently check that perfect IVs are unavailable before asserting exhaustion.
            bool perfect = false;
            for (uint seed = 0; seed < 65536; seed++)
            {
                uint state = seed;
                CommonEvent3.GetRegularAntishiny(ref state, idXor);
                if (ClassicEraRNG.GetSequentialIVs(ref state) == 0x3FFFFFFF)
                    perfect = true;
            }
            perfect.Should().BeFalse();
            var impossible = criteria with { IV_HP = 31, IV_ATK = 31, IV_DEF = 31, IV_SPE = 31, IV_SPA = 31, IV_SPD = 31 };
            APILegality.TryGenerateClassicRestrictedAnti(gift, sav, impossible, out int exhausted).Should().BeNull();
            exhausted.Should().Be(65536);
            System.Console.WriteLine($"BACD_R_A gift={gift.ID32} species={gift.Species} OT={gift.OriginalTrainerName} language={gift.Language} gender={gift.OriginalTrainerGender} natures=25 samples={samples.Count} exact={exact} rejected={rejected} exhausted={exhausted} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
        }
    }

    [Fact]
    public static void ClassicRestrictedEventEggNativeAndHatchedAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(R, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        var hatchTrainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        // All 15 PokePark BACD_R event egg declarations in pinned Core.
        var gifts = new EncounterGift3[]
        {
            new(54, 5, R, true, 5) { Moves = new(346,10,39,300), Method = PIDType.BACD_R, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.Only0, ID32 = 50318 },
            new(172, 5, R, true, 5) { Moves = new(84,204,266,0), Method = PIDType.BACD_R, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.Only0, ID32 = 50318 },
            new(174, 5, R, true, 5) { Moves = new(47,204,111,321), Method = PIDType.BACD_R, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.Only0, ID32 = 50318 },
            new(222, 5, R, true, 5) { Moves = new(33,300,0,0), Method = PIDType.BACD_R, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.Only0, ID32 = 50318 },
            new(276, 5, R, true, 5) { Moves = new(64,45,116,297), Method = PIDType.BACD_R, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.Only0, ID32 = 50318 },
            new(283, 5, R, true, 5) { Moves = new(145,300,0,0), Method = PIDType.BACD_R, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.Only0, ID32 = 50318 },
            new(293, 5, R, true, 5) { Moves = new(1,253,298,0), Method = PIDType.BACD_R, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.Only0, ID32 = 50318 },
            new(300, 5, R, true, 5) { Moves = new(45,33,39,205), Method = PIDType.BACD_R, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.Only0, ID32 = 50318 },
            new(311, 5, R, true, 5) { Moves = new(45,86,346,0), Method = PIDType.BACD_R, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.Only0, ID32 = 50318 },
            new(312, 5, R, true, 5) { Moves = new(45,86,300,0), Method = PIDType.BACD_R, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.Only0, ID32 = 50318 },
            new(325, 5, R, true, 5) { Moves = new(150,253,0,0), Method = PIDType.BACD_R, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.Only0, ID32 = 50318 },
            new(327, 5, R, true, 5) { Moves = new(33,253,47,0), Method = PIDType.BACD_R, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.Only0, ID32 = 50318 },
            new(331, 5, R, true, 5) { Moves = new(40,43,71,227), Method = PIDType.BACD_R, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.Only0, ID32 = 50318 },
            new(341, 5, R, true, 5) { Moves = new(145,346,0,0), Method = PIDType.BACD_R, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.Only0, ID32 = 50318 },
            new(360, 5, R, true, 5) { Moves = new(150,204,227,321), Method = PIDType.BACD_R, OriginalTrainerName = "ポケパーク", OriginalTrainerGender = GiftGender3.Only0, ID32 = 50318 },
        };
        gifts.Length.Should().Be(15);
        var noNative = new List<ushort>();
        var noHatch = new List<ushort>();
        int totalNative = 0, totalHatch = 0, totalSamples = 0, totalHatchLegal = 0, totalEggFlagCleared = 0;
        int nativeSolved = 0, hatchSolved = 0, ambiguousHatch = 0;
        foreach (var gift in gifts)
        {
            var egg = gift.ConvertToPKM(sav, EncounterCriteria.Unrestricted);
            var hatched = gift.ConvertToPKM(hatchTrainer, EncounterCriteria.Unrestricted);
            egg.IsEgg.Should().BeTrue();
            egg.Language.Should().Be((int)LanguageID.Japanese);
            egg.ID32.Should().Be(50318u);
            egg.OriginalTrainerGender.Should().Be(0);
            hatched.IsEgg.Should().BeFalse();
            hatched.ID32.Should().Be(hatchTrainer.ID32);
            hatched.OriginalTrainerName.Should().Be(hatchTrainer.OT);
            hatched.OriginalTrainerGender.Should().Be(hatchTrainer.Gender);
            int nativeValid = 0, hatchValid = 0, nativeShiny = 0, hatchShiny = 0;
            int nativeRejected = 0, hatchRejected = 0, hatchLegal = 0, eggFlagCleared = 0;
            var watch = Stopwatch.StartNew();
            // Stratified seeds plus the first actually shiny seed for each
            // trainer identity, when present. The same PID can change shiny state.
            var samples = new HashSet<uint>();
            for (int i = 0; i < 32; i++)
                samples.Add((uint)(i * 65535 / 31));
            bool foundNativeShiny = false, foundHatchShiny = false;
            for (uint seed = 0; seed < 65536 && (!foundNativeShiny || !foundHatchShiny); seed++)
            {
                uint state = seed;
                uint pid = CommonEvent3.GetRegular(ref state);
                if (!foundNativeShiny && ShinyUtil.GetIsShiny3(egg.ID32, pid))
                {
                    samples.Add(seed);
                    foundNativeShiny = true;
                }
                if (!foundHatchShiny && ShinyUtil.GetIsShiny3(hatched.ID32, pid))
                {
                    samples.Add(seed);
                    foundHatchShiny = true;
                }
            }
            foreach (uint seed in samples)
            {
                uint state = seed;
                uint pid = CommonEvent3.GetRegular(ref state);
                uint iv32 = ClassicEraRNG.GetSequentialIVs(ref state);
                var native = (PK3)egg.Clone();
                var hatch = (PK3)hatched.Clone();
                gift.GenerateSeed32(native, seed).Should().BeTrue();
                gift.GenerateSeed32(hatch, seed).Should().BeTrue();
                // PK3 IV32 also stores IsEgg at bit 30 and AbilityBit at bit 31.
                // GenerateSeed32 replaces the full word with 30-bit IV data.
                if (!native.IsEgg) eggFlagCleared++;
                native.IsEgg = true;
                native.IsEgg.Should().BeTrue();
                native.FlagIsEgg.Should().BeTrue();
                hatch.IsEgg.Should().BeFalse();
                foreach (var pk in new[] { native, hatch })
                {
                    pk.RefreshAbility((int)(pk.PID & 1));
                    pk.RefreshChecksum();
                    pk.PID.Should().Be(pid);
                    (pk.IV32 & 0x3FFFFFFF).Should().Be(iv32);
                }
                native.IsEgg.Should().BeTrue();
                native.FlagIsEgg.Should().BeTrue();
                native.OriginalTrainerName.Should().Be(egg.OriginalTrainerName);
                native.ID32.Should().Be(egg.ID32);
                hatch.IsEgg.Should().BeFalse();
                hatch.ID32.Should().Be(hatched.ID32);
                if (native.IsShiny) nativeShiny++;
                if (hatch.IsShiny) hatchShiny++;
                var n = new LegalityAnalysis(native);
                var h = new LegalityAnalysis(hatch);
                if (h.Valid) hatchLegal++;
                var nativeRequest = EncounterCriteria.Unrestricted with
                {
                    Nature = native.Nature, Shiny = native.IsShiny ? Shiny.Always : Shiny.Never,
                    IV_HP = (sbyte)native.IV_HP, IV_ATK = (sbyte)native.IV_ATK,
                    IV_DEF = (sbyte)native.IV_DEF, IV_SPE = (sbyte)native.IV_SPE,
                    IV_SPA = (sbyte)native.IV_SPA, IV_SPD = (sbyte)native.IV_SPD,
                };
                var solved = APILegality.TryGenerateClassicRestrictedEventEgg(gift, sav, nativeRequest, out int searched);
                solved.Should().NotBeNull($"native species {gift.Species}, seed {seed:X4}");
                solved!.IsEgg.Should().BeTrue();
                solved.FlagIsEgg.Should().BeTrue();
                solved.IsShiny.Should().Be(native.IsShiny);
                solved.Nature.Should().Be(native.Nature);
                (solved.IV32 & 0x3FFFFFFF).Should().Be(iv32);
                new LegalityAnalysis(solved).Valid.Should().BeTrue();
                searched.Should().BeInRange(1, 65536);
                nativeSolved++;
                var hatchRequest = nativeRequest with { Shiny = hatch.IsShiny ? Shiny.Always : Shiny.Never };
                var solvedHatch = APILegality.TryGenerateClassicRestrictedEventEgg(gift, hatchTrainer, hatchRequest, out int hatchSearched);
                if (gift.Species == (ushort)Species.Skitty)
                {
                    solvedHatch.Should().BeNull();
                    hatchSearched.Should().Be(0);
                    h.Valid.Should().BeTrue();
                    h.EncounterOriginal.Should().BeOfType<EncounterGift3>();
                    var overlapping = (EncounterGift3)h.EncounterOriginal;
                    overlapping.Method.Should().Be(PIDType.BACD_U);
                    overlapping.OriginalTrainerName.Should().Be("ＡＺＵＳＡ");
                    ambiguousHatch++;
                }
                else
                {
                    solvedHatch.Should().NotBeNull($"hatched species {gift.Species}, seed {seed:X4}");
                    solvedHatch!.IsEgg.Should().BeFalse();
                    solvedHatch.ID32.Should().Be(hatched.ID32);
                    solvedHatch.IsShiny.Should().Be(hatch.IsShiny);
                    solvedHatch.Nature.Should().Be(hatch.Nature);
                    (solvedHatch.IV32 & 0x3FFFFFFF).Should().Be(iv32);
                    new LegalityAnalysis(solvedHatch).Valid.Should().BeTrue();
                    hatchSearched.Should().BeInRange(1, 65536);
                    hatchSolved++;
                }
                if (n.Valid && n.EncounterOriginal is EncounterGift3 { Method: PIDType.BACD_R, IsEgg: true }) nativeValid++;
                else
                {
                    nativeRejected++;
                    if (nativeRejected == 1)
                    {
                        var match = n.EncounterOriginal;
                        System.Console.WriteLine($"BACD_R egg native rejected species={gift.Species} seed={seed:X4} enc={match.GetType().Name} version={match.Version} moves={native.Move1},{native.Move2},{native.Move3},{native.Move4} id={native.ID32} OT={native.OriginalTrainerName} lang={native.Language} met={native.MetLocation}/{native.MetLevel}: {n.Report()}");
                        if (match is EncounterGift3 g)
                            System.Console.WriteLine($"BACD_R egg native match method={g.Method} id={g.ID32} OT={g.OriginalTrainerName} moves={g.Moves} egg={g.IsEgg}");
                    }
                }
                if (h.Valid && h.EncounterOriginal is EncounterGift3 { Method: PIDType.BACD_R, IsEgg: true }) hatchValid++;
                else
                {
                    hatchRejected++;
                    if (hatchRejected == 1)
                    {
                        var match = h.EncounterOriginal;
                        System.Console.WriteLine($"BACD_R egg hatched rejected species={gift.Species} seed={seed:X4} enc={match.GetType().Name} version={match.Version} moves={hatch.Move1},{hatch.Move2},{hatch.Move3},{hatch.Move4} id={hatch.ID32} OT={hatch.OriginalTrainerName} lang={hatch.Language} met={hatch.MetLocation}/{hatch.MetLevel}: {h.Report()}");
                        if (match is EncounterGift3 g)
                            System.Console.WriteLine($"BACD_R egg hatched match method={g.Method} id={g.ID32} OT={g.OriginalTrainerName} moves={g.Moves} egg={g.IsEgg}");
                    }
                }
            }
            if (nativeValid == 0) noNative.Add(gift.Species);
            if (hatchValid == 0) noHatch.Add(gift.Species);
            totalNative += nativeValid;
            totalHatch += hatchValid;
            totalHatchLegal += hatchLegal;
            totalEggFlagCleared += eggFlagCleared;
            totalSamples += samples.Count;
            System.Console.WriteLine($"BACD_R egg species={gift.Species} samples={samples.Count} eggFlagCleared={eggFlagCleared} nativeValid={nativeValid} nativeRejected={nativeRejected} hatchLegal={hatchLegal} hatchValid={hatchValid} hatchRejected={hatchRejected} nativeShiny={nativeShiny} hatchShiny={hatchShiny} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
        }
        System.Console.WriteLine($"BACD_R egg totals templates={gifts.Length} samples={totalSamples} eggFlagCleared={totalEggFlagCleared} nativeValid={totalNative} hatchLegal={totalHatchLegal} hatchValid={totalHatch} noNative={string.Join(",", noNative)} noHatch={string.Join(",", noHatch)}");
        // Preserve the original acceptance gate, but report all templates before
        // failing. Do not treat a move-verifier failure as a legal output.
        totalEggFlagCleared.Should().Be(totalSamples, "Core seed writer overwrites PK3 egg metadata");
        totalHatchLegal.Should().Be(totalSamples, "all hatched samples must remain legal");
        noNative.Should().BeEmpty("all native templates must match their exact distribution");
        noHatch.Should().Equal(new ushort[] { 300 });
        totalNative.Should().Be(totalSamples);
        totalHatch.Should().Be(totalSamples - ambiguousHatch);
        nativeSolved.Should().Be(totalSamples);
        hatchSolved.Should().Be(totalHatch);
        System.Console.WriteLine($"BACD_R egg solver native={nativeSolved} hatch={hatchSolved} ambiguous={ambiguousHatch}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public static void ClassicRestrictedEventEggPublicDispatch(bool shiny)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(R, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        // Restrict the encounter, not just the species: a normal bred Psyduck
        // cannot prove that the event-egg production dispatch was exercised.
        var text = "Psyduck\nLevel: 5\nEgg: Yes\nShiny: " + (shiny ? "Yes" : "No") +
            "\n~=ID32=50318\n~=Method=BACD_R\n- Water Sport\n- Scratch\n- Tail Whip\n- Mud Sport";
        var set = new RegenTemplate(new ShowdownSet(text), sav.Generation);
        set.Regen.EncounterFilters.Count.Should().Be(2);
        var result = sav.GetLegalFromTemplateTimeout(EntityBlank.GetBlank(sav), set);
        result.Status.Should().Be(LegalizationResult.Regenerated);
        result.Created.Should().BeOfType<PK3>();
        var egg = (PK3)result.Created;
        egg.IsEgg.Should().BeTrue();
        egg.FlagIsEgg.Should().BeTrue();
        egg.IsShiny.Should().Be(shiny);
        egg.ID32.Should().Be(50318u);
        egg.Language.Should().Be((int)LanguageID.Japanese);
        egg.OriginalTrainerName.Should().Be("ポケパーク");
        var analysis = new LegalityAnalysis(egg);
        analysis.Valid.Should().BeTrue(analysis.Report());
        analysis.EncounterOriginal.Should().BeOfType<EncounterGift3>();
        var gift = (EncounterGift3)analysis.EncounterOriginal;
        gift.Method.Should().Be(PIDType.BACD_R);
        gift.ID32.Should().Be(50318u);
        System.Console.WriteLine($"BACD_R public egg shiny={shiny} pid={egg.PID:X8} iv={egg.IV32 & 0x3FFFFFFF:X8} legal={analysis.Valid}");
    }

    [Fact]
    public static void ClassicFifthAnniversaryTableCompleteDomain()
    {
        // Exact independent enumeration of the fixed upstream weighted table.
        var expected = new int[] { 6557, 1638, 6551, 1646, 8195, 8190, 8189, 8192, 8190, 8188 };
        var counts = new int[10];
        ushort[] species = { 172, 371, 359, 280 };
        for (uint origin = 0; origin < 65536; origin++)
        {
            uint state = origin;
            uint first = LCRNG.Next16(ref state), second = LCRNG.Next16(ref state);
            uint a = ((first << 2) & 0xFFFF) + first;
            uint b = (second << 1) + (a >> 16);
            b += first + (b >> 16);
            uint weight = (1000 * (b & 0xFFFF)) >> 16;
            uint entry = weight / 125;
            uint index = entry >> 1;
            bool wish = (entry & 1) != 0;
            bool shiny = index == 0 && weight % 125 >= 100;
            var result = PCJPFifthAnniversary.GetResult((ushort)origin);
            result.Index.Should().Be(index);
            result.Wish.Should().Be(wish);
            result.Shiny.Should().Be(shiny);
            PCJPFifthAnniversary.IsMatch(species[index], shiny, wish, (ushort)origin).Should().BeTrue();
            LCRNG.Prev2(state).Should().Be(origin);
            int bucket = index == 0 ? (wish ? 2 : 0) + (shiny ? 1 : 0) : (int)(entry + 2);
            counts[bucket]++;
        }
        counts.Should().Equal(expected);
        System.Console.WriteLine($"BACD table domain counts={string.Join(",", counts)} total={counts.Sum()}");
    }

    [Fact]
    public static void ClassicNegaiBoshiTableSeedFastPath()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(R, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        var gift = new EncounterGift3(385, 5, R)
        {
            Moves = new(273,93,156,0), Method = PIDType.BACD_TA, ID32 = 30719,
            OriginalTrainerName = "ネガイボシ", OriginalTrainerGender = GiftGender3.Only0,
            Language = (byte)LanguageID.Japanese, Shiny = Shiny.Never,
        };
        var criteria = EncounterCriteria.Unrestricted with { Shiny = Shiny.Never };
        var template = gift.ConvertToPKM(sav, criteria);
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < 25; i++)
        {
            var nature = (Nature)i;
            var candidate = APILegality.TryGenerateClassicNegaiBoshi(gift, sav, criteria with { Nature = nature }, out int searched);
            candidate.Should().NotBeNull($"nature {nature}");
            candidate!.Nature.Should().Be(nature);
            candidate.IsShiny.Should().BeFalse();
            searched.Should().BeInRange(1, 65536);
            new LegalityAnalysis(candidate).Valid.Should().BeTrue();
        }
        var samples = new HashSet<uint>();
        for (int i = 0; i < 32; i++)
            samples.Add((uint)(i * 65535 / 31));
        for (uint origin = 0; origin < 65536; origin++)
        {
            uint regular = LCRNG.Next2(origin), anti = regular;
            if (CommonEvent3.GetRegular(ref regular) != CommonEvent3.GetRegularAntishiny(ref anti, 30719))
            {
                samples.Add(origin);
                break;
            }
        }
        int accepted = 0, rejected = 0;
        foreach (uint origin in samples)
        {
            var expected = (PK3)template.Clone();
            gift.GenerateSeed32(expected, LCRNG.Next2(origin)).Should().BeTrue();
            expected.OriginalTrainerGender = 0;
            expected.RefreshAbility((int)(expected.PID & 1));
            expected.RefreshChecksum();
            var analysis = new LegalityAnalysis(expected);
            var request = criteria with
            {
                Nature = expected.Nature,
                IV_HP = (sbyte)expected.IV_HP, IV_ATK = (sbyte)expected.IV_ATK,
                IV_DEF = (sbyte)expected.IV_DEF, IV_SPE = (sbyte)expected.IV_SPE,
                IV_SPA = (sbyte)expected.IV_SPA, IV_SPD = (sbyte)expected.IV_SPD,
            };
            var actual = APILegality.TryGenerateClassicNegaiBoshi(gift, sav, request, out int searched);
            searched.Should().BeInRange(1, 65536);
            if (analysis.Valid && analysis.EncounterOriginal is EncounterGift3 { Method: PIDType.BACD_TA, ID32: 30719 })
            {
                actual.Should().NotBeNull($"origin {origin:X4}");
                accepted++;
            }
            else
                rejected++;
            if (actual is not null)
            {
                actual.IsShiny.Should().BeFalse();
                actual.Nature.Should().Be(expected.Nature);
                (actual.IV32 & 0x3FFFFFFF).Should().Be(expected.IV32 & 0x3FFFFFFF);
                new LegalityAnalysis(actual).Valid.Should().BeTrue();
            }
        }
        accepted.Should().BeGreaterThan(0);
        APILegality.TryGenerateClassicNegaiBoshi(gift, sav, criteria with { Shiny = Shiny.Always }, out int locked).Should().BeNull();
        locked.Should().Be(0);
        System.Console.WriteLine($"BACD_TA Negai Boshi natures=25 samples={samples.Count} accepted={accepted} rejected={rejected} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
    }

    [Fact]
    public static void ClassicFifthAnniversaryEggNativeSolverAndHatchAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(R, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        var hatchTrainer = new SimpleTrainerInfo(GameVersion.SW) { OT = "ALMUT" };
        var gifts = new EncounterGift3[]
        {
            new(172,5,R,true) { Moves = new(84,204,298,0), Method = PIDType.BACD_TS, Shiny = Shiny.Always, OriginalTrainerName = "オヤＮＡＭＥ", OriginalTrainerGender = GiftGender3.Only0 },
            new(172,5,R,true) { Moves = new(84,204,273,0), Method = PIDType.BACD_TS, Shiny = Shiny.Always, OriginalTrainerName = "オヤＮＡＭＥ", OriginalTrainerGender = GiftGender3.Only0 },
            new(172,5,R,true) { Moves = new(84,204,298,0), Method = PIDType.BACD_TA, OriginalTrainerName = "オヤＮＡＭＥ", OriginalTrainerGender = GiftGender3.Only0 },
            new(172,5,R,true) { Moves = new(84,204,273,0), Method = PIDType.BACD_TA, OriginalTrainerName = "オヤＮＡＭＥ", OriginalTrainerGender = GiftGender3.Only0 },
            new(280,5,R,true) { Moves = new(45,204,0,0), Method = PIDType.BACD_TA, OriginalTrainerName = "オヤＮＡＭＥ", OriginalTrainerGender = GiftGender3.Only0 },
            new(280,5,R,true) { Moves = new(45,273,0,0), Method = PIDType.BACD_TA, OriginalTrainerName = "オヤＮＡＭＥ", OriginalTrainerGender = GiftGender3.Only0 },
            new(359,5,R,true) { Moves = new(10,43,180,0), Method = PIDType.BACD_TA, OriginalTrainerName = "オヤＮＡＭＥ", OriginalTrainerGender = GiftGender3.Only0 },
            new(359,5,R,true) { Moves = new(10,43,273,0), Method = PIDType.BACD_TA, OriginalTrainerName = "オヤＮＡＭＥ", OriginalTrainerGender = GiftGender3.Only0 },
            new(371,5,R,true) { Moves = new(99,44,334,0), Method = PIDType.BACD_TA, OriginalTrainerName = "オヤＮＡＭＥ", OriginalTrainerGender = GiftGender3.Only0 },
            new(371,5,R,true) { Moves = new(99,44,273,0), Method = PIDType.BACD_TA, OriginalTrainerName = "オヤＮＡＭＥ", OriginalTrainerGender = GiftGender3.Only0 },
        };
        int tsCount = 0, totalLegal = 0, totalSolved = 0;
        foreach (var gift in gifts)
        {
            bool forced = gift.Method == PIDType.BACD_TS;
            bool wish = gift.Moves.Contains((ushort)Move.Wish);
            var origins = new List<uint>();
            for (uint origin = 0; origin < 65536; origin++)
                if (PCJPFifthAnniversary.IsMatch(gift.Species, forced, wish, (ushort)origin))
                    origins.Add(origin);
            var native = gift.ConvertToPKM(sav, EncounterCriteria.Unrestricted);
            var hatch = gift.ConvertToPKM(hatchTrainer, EncounterCriteria.Unrestricted);
            native.IsEgg.Should().BeTrue();
            hatch.IsEgg.Should().BeFalse();
            int nativeLegal = 0, exact = 0, solved = 0, rejected = 0, hatchLegal = 0, hatchExact = 0, hatchShiny = 0;
            int samples = forced ? origins.Count : 32;
            if (forced) tsCount += samples;
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < samples; i++)
            {
                uint origin = origins[forced ? i : i * (origins.Count - 1) / 31];
                uint seed = LCRNG.Next2(origin);
                var pk = (PK3)native.Clone();
                gift.GenerateSeed32(pk, seed).Should().BeTrue();
                pk.IsEgg = true;
                pk.RefreshAbility((int)(pk.PID & 1));
                pk.RefreshChecksum();
                if (forced) pk.IsShiny.Should().BeTrue();
                var la = new LegalityAnalysis(pk);
                if (la.Valid) nativeLegal++;
                bool attributed = la.Valid && la.EncounterOriginal is EncounterGift3 g &&
                    g.Method == gift.Method && g.IsEgg && g.OriginalTrainerName == gift.OriginalTrainerName && g.Moves.Equals(gift.Moves);
                if (attributed)
                {
                    exact++;
                    var criteria = EncounterCriteria.Unrestricted with
                    {
                        Nature = pk.Nature, Shiny = pk.IsShiny ? Shiny.Always : Shiny.Never,
                        IV_HP = (sbyte)pk.IV_HP, IV_ATK = (sbyte)pk.IV_ATK,
                        IV_DEF = (sbyte)pk.IV_DEF, IV_SPE = (sbyte)pk.IV_SPE,
                        IV_SPA = (sbyte)pk.IV_SPA, IV_SPD = (sbyte)pk.IV_SPD,
                    };
                    var actual = APILegality.TryGenerateClassicFifthAnniversaryEgg(gift, sav, criteria, out int searched);
                    actual.Should().NotBeNull($"species {gift.Species} wish {wish} origin {origin:X4}");
                    actual!.IsEgg.Should().BeTrue();
                    actual.FlagIsEgg.Should().BeTrue();
                    actual.IsShiny.Should().Be(pk.IsShiny);
                    actual.Nature.Should().Be(pk.Nature);
                    (actual.IV32 & 0x3FFFFFFF).Should().Be(pk.IV32 & 0x3FFFFFFF);
                    new LegalityAnalysis(actual).Valid.Should().BeTrue();
                    searched.Should().BeInRange(1, origins.Count);
                    solved++;
                }
                else
                {
                    rejected++;
                    // Both tested Core modes attribute the single Wish TS
                    // origin 7975 to the earlier Teeter Dance encounter.
                    forced.Should().BeTrue();
                    wish.Should().BeTrue();
                    origin.Should().Be(0x7975u);
                    la.Valid.Should().BeFalse();
                    if (rejected == 1)
                        System.Console.WriteLine($"PCJP egg rejected species={gift.Species} wish={wish} forced={forced} origin={origin:X4} match={la.EncounterOriginal}: {la.Report()}");
                }
                // Simulate the same PID/IV after the egg is hatched by a
                // different trainer. Never regenerate the PID for that ID.
                if (!forced || i % 53 == 0)
                {
                    var h = (PK3)hatch.Clone();
                    h.PID = pk.PID;
                    h.IV32 = pk.IV32 & 0x3FFFFFFF;
                    h.IsEgg = false;
                    h.RefreshAbility((int)(h.PID & 1));
                    h.RefreshChecksum();
                    h.ID32.Should().Be(hatchTrainer.ID32);
                    var hl = new LegalityAnalysis(h);
                    if (hl.Valid) hatchLegal++;
                    else if (forced && i == 0)
                        System.Console.WriteLine($"PCJP TS hatch rejected wish={wish} origin={origin:X4} nativeID={pk.ID32} hatchID={h.ID32} PID={h.PID:X8}: {hl.Report()}");
                    if (hl.Valid && hl.EncounterOriginal is EncounterGift3 hg && hg.Method == gift.Method && hg.Moves.Equals(gift.Moves)) hatchExact++;
                    if (h.IsShiny) hatchShiny++;
                }
            }
            totalLegal += nativeLegal;
            totalSolved += solved;
            exact.Should().BeGreaterThan(0);
            solved.Should().Be(exact);
            rejected.Should().Be(forced && wish ? 1 : 0);
            if (!forced) hatchExact.Should().Be(32);
            if (forced)
            {
                APILegality.TryGenerateClassicFifthAnniversaryEgg(gift, sav, EncounterCriteria.Unrestricted with { Shiny = Shiny.Never }, out int locked).Should().BeNull();
                locked.Should().Be(0);
            }
            System.Console.WriteLine($"PCJP egg species={gift.Species} wish={wish} forced={forced} domain={origins.Count} samples={samples} legal={nativeLegal} exact={exact} solved={solved} rejected={rejected} hatchLegal={hatchLegal} hatchExact={hatchExact} hatchShiny={hatchShiny} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
        }
        tsCount.Should().Be(3284);
        totalLegal.Should().Be(3539);
        totalSolved.Should().Be(3539);
        System.Console.WriteLine($"PCJP egg totals TS={tsCount} legal={totalLegal} solved={totalSolved}");
    }

    [Theory]
    [InlineData("Pichu", "Thunder Shock\n- Charm\n- Teeter Dance", 298, false)]
    [InlineData("Pichu", "Thunder Shock\n- Charm\n- Wish", 273, false)]
    [InlineData("Pichu", "Thunder Shock\n- Charm\n- Teeter Dance", 298, true)]
    [InlineData("Pichu", "Thunder Shock\n- Charm\n- Wish", 273, true)]
    [InlineData("Ralts", "Growl\n- Charm", 204, false)]
    [InlineData("Ralts", "Growl\n- Wish", 273, false)]
    [InlineData("Absol", "Scratch\n- Leer\n- Spite", 180, false)]
    [InlineData("Absol", "Scratch\n- Leer\n- Wish", 273, false)]
    [InlineData("Bagon", "Rage\n- Bite\n- Iron Defense", 334, false)]
    [InlineData("Bagon", "Rage\n- Bite\n- Wish", 273, false)]
    public static void ClassicFifthAnniversaryEggPublicDispatch(string species, string moves, int eventMove, bool shiny)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(R, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        var method = shiny ? PIDType.BACD_TS : PIDType.BACD_TA;
        var text = $"{species}\nLevel: 5\nEgg: Yes\nShiny: {(shiny ? "Yes" : "No")}\n~=Method={method}\n~=IsEgg=True\n- {moves}";
        var set = new RegenTemplate(new ShowdownSet(text), sav.Generation);
        set.Regen.EncounterFilters.Count.Should().Be(2);
        var result = sav.GetLegalFromTemplateTimeout(EntityBlank.GetBlank(sav), set);
        result.Status.Should().Be(LegalizationResult.Regenerated, text);
        result.Created.Should().BeOfType<PK3>();
        var egg = (PK3)result.Created;
        egg.IsEgg.Should().BeTrue();
        egg.FlagIsEgg.Should().BeTrue();
        egg.IsShiny.Should().Be(shiny);
        egg.Language.Should().Be((int)LanguageID.Japanese);
        var analysis = new LegalityAnalysis(egg);
        analysis.Valid.Should().BeTrue(analysis.Report());
        analysis.EncounterOriginal.Should().BeOfType<EncounterGift3>();
        var gift = (EncounterGift3)analysis.EncounterOriginal;
        gift.Method.Should().Be(method);
        gift.OriginalTrainerName.Should().Be("オヤＮＡＭＥ");
        gift.Moves.Contains((ushort)eventMove).Should().BeTrue();
        System.Console.WriteLine($"PCJP public species={species} move={eventMove} method={method} shiny={shiny} legal={analysis.Valid}");
    }

    [Fact]
    public static void ClassicNegaiBoshiAntiXExactReversal()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var gift = new EncounterGift3(385,5,RS)
        {
            Moves = new(273,93,156,0), Method = PIDType.BACD_U_AX, ID32 = 30719,
            OriginalTrainerName = "ネガイボシ", OriginalTrainerGender = GiftGender3.Recipient,
            Language = (byte)LanguageID.Japanese, Shiny = Shiny.Never,
        };
        var watch = Stopwatch.StartNew();
        int total = 0, accepted = 0, rejected = 0, skippedA = 0, maxSearched = 0;
        foreach (byte gender in new byte[] { 0, 1 })
        {
            var trainer = new SimpleTrainerInfo(R) { OT = "ALMUT", Gender = gender };
            var template = gift.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
            System.Span<uint> states = stackalloc uint[LCRNG.MaxCountSeedsIV];
            // Include boundary origins and cases with a rejected first A.
            var origins = new HashSet<uint> { 0, uint.MaxValue };
            for (uint i = 0; i < 128; i++)
                origins.Add(unchecked(i * 0x9E3779B9u));
            for (uint a16 = 0; a16 < 8; a16++)
                origins.Add(LCRNG.Prev(a16 << 16));
            foreach (uint origin in origins)
            {
                uint state = origin;
                uint pid = CommonEvent3.GetAntishiny(ref state, 30719);
                uint preIV = state;
                uint iv32 = ClassicEraRNG.GetSequentialIVs(ref state);
                int n = LCRNGReversal.GetSeedsIVs(states,
                    (iv32 & 0x7FFF) << 16, ((iv32 >> 15) & 0x7FFF) << 16);
                n.Should().BeInRange(1, 6);
                bool found = false;
                for (int i = 0; i < n; i++)
                    if (states[i] == preIV) found = true;
                found.Should().BeTrue();
                uint normalized = LCRNG.Prev2(preIV);
                if ((LCRNG.Next(origin) >> 16) < 8) skippedA++;
                (LCRNG.Next(normalized) >> 16).Should().BeGreaterThanOrEqualTo(8u);
                uint replay = normalized;
                CommonEvent3.GetAntishiny(ref replay, 30719).Should().Be(pid);
                ClassicEraRNG.GetSequentialIVs(ref replay).Should().Be(iv32);
                var expected = (PK3)template.Clone();
                gift.GenerateSeed32(expected, origin).Should().BeTrue();
                expected.RefreshAbility((int)(expected.PID & 1));
                expected.RefreshChecksum();
                expected.IsShiny.Should().BeFalse();
                expected.OriginalTrainerGender.Should().Be(gender);
                expected.PID.Should().Be(pid);
                (expected.IV32 & 0x3FFFFFFF).Should().Be(iv32);
                var la = new LegalityAnalysis(expected);
                var request = EncounterCriteria.Unrestricted with
                {
                    Shiny = Shiny.Never, Nature = expected.Nature,
                    IV_HP = (sbyte)expected.IV_HP, IV_ATK = (sbyte)expected.IV_ATK,
                    IV_DEF = (sbyte)expected.IV_DEF, IV_SPE = (sbyte)expected.IV_SPE,
                    IV_SPA = (sbyte)expected.IV_SPA, IV_SPD = (sbyte)expected.IV_SPD,
                };
                var actual = APILegality.TryGenerateClassicNegaiBoshiAntiXExact(gift, trainer, request, out int searched);
                searched.Should().BeInRange(1, 6);
                maxSearched = System.Math.Max(maxSearched, searched);
                total++;
                if (la.Valid && la.EncounterOriginal is EncounterGift3 { Method: PIDType.BACD_U_AX, ID32: 30719 })
                {
                    accepted++;
                    actual.Should().NotBeNull($"origin {origin:X8}, recipient gender {gender}");
                }
                else
                {
                    rejected++;
                    if (rejected == 1)
                        System.Console.WriteLine($"BACD_U_AX rejected origin={origin:X8}: {la.Report()}");
                }
                if (actual is not null)
                {
                    actual.Nature.Should().Be(expected.Nature);
                    (actual.IV32 & 0x3FFFFFFF).Should().Be(iv32);
                    actual.OriginalTrainerGender.Should().Be(gender);
                    actual.IsShiny.Should().BeFalse();
                    new LegalityAnalysis(actual).Valid.Should().BeTrue();
                }
                APILegality.TryGenerateClassicNegaiBoshiAntiXExact(gift, trainer, request with { Shiny = Shiny.Always }, out int locked).Should().BeNull();
                locked.Should().Be(0);
            }
        }
        accepted.Should().BeGreaterThan(0);
        skippedA.Should().BeGreaterThanOrEqualTo(16);
        System.Console.WriteLine($"BACD_U_AX reversal total={total} accepted={accepted} rejected={rejected} skippedA={skippedA} maxSearched={maxSearched} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
    }

    [Fact]
    public static void ClassicNegaiBoshiAntiXBestIVAllNatures()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var gift = new EncounterGift3(385, 5, RS)
        {
            Moves = new(273,93,156,0), Method = PIDType.BACD_U_AX, ID32 = 30719,
            OriginalTrainerName = "ネガイボシ", OriginalTrainerGender = GiftGender3.Recipient,
            Language = (byte)LanguageID.Japanese, Shiny = Shiny.Never,
        };
        var all31 = EncounterCriteria.Unrestricted with
        {
            Shiny = Shiny.Never, IV_HP = 31, IV_ATK = 31, IV_DEF = 31,
            IV_SPA = 31, IV_SPD = 31, IV_SPE = 31,
        };
        // Independent exhaustive raw-RNG enumeration of the 6V/5V domain.
        int[] expectedDeficits = [1,2,1,1,0,2,1,3,1,1,1,3,0,1,2,1,1,1,1,0,2,2,0,1,1];
        uint[] perfectOrigins = [0x7B0448D1,0x469FB838,0xD694C91C,0xFB0448D1,0xC69FB838,0x5694C91C];
        int[] perfectNatures = [19,12,22,12,19,4];
        int total = 0, sixV = 0, fiveV = 0, maxPatterns = 0, maxCandidates = 0;
        var watch = Stopwatch.StartNew();
        foreach (byte gender in new byte[] { 0, 1 })
        {
            var trainer = new SimpleTrainerInfo(R) { OT = "ALMUT", Gender = gender };
            var template = (PK3)gift.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
            for (int i = 0; i < perfectOrigins.Length; i++)
            {
                var candidate = (PK3)template.Clone();
                gift.GenerateSeed32(candidate, perfectOrigins[i]).Should().BeTrue();
                candidate.RefreshAbility((int)(candidate.PID & 1));
                candidate.RefreshChecksum();
                candidate.Nature.Should().Be((Nature)perfectNatures[i]);
                (candidate.IV32 & 0x3FFFFFFF).Should().Be(0x3FFFFFFFu);
                candidate.OriginalTrainerGender.Should().Be(gender);
                candidate.IsShiny.Should().BeFalse();
                var legality = new LegalityAnalysis(candidate);
                legality.Valid.Should().BeTrue(legality.Report());
                legality.EncounterOriginal.Should().BeOfType<EncounterGift3>().Which.Method.Should().Be(PIDType.BACD_U_AX);
            }
            for (int n = 0; n < 25; n++)
            {
                var candidate = APILegality.TryGenerateClassicNegaiBoshiAntiXBestIV(gift, trainer,
                    all31 with { Nature = (Nature)n }, out int patterns, out int searched);
                candidate.Should().NotBeNull($"nature {(Nature)n} gender {gender}");
                var pk = candidate!;
                pk.Nature.Should().Be((Nature)n);
                pk.OriginalTrainerGender.Should().Be(gender);
                pk.IsShiny.Should().BeFalse();
                var ivs = new[] { pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE };
                int deficit = 186 - ivs.Sum();
                deficit.Should().Be(expectedDeficits[n]);
                ivs.Count(iv => iv == 31).Should().Be(deficit == 0 ? 6 : 5);
                var legality = new LegalityAnalysis(pk);
                legality.Valid.Should().BeTrue(legality.Report());
                legality.EncounterOriginal.Should().BeOfType<EncounterGift3>().Which.Method.Should().Be(PIDType.BACD_U_AX);
                patterns.Should().BeInRange(1, 19);
                searched.Should().BeInRange(1, patterns * 6);
                maxPatterns = System.Math.Max(maxPatterns, patterns);
                maxCandidates = System.Math.Max(maxCandidates, searched);
                total++;
                if (deficit == 0) sixV++; else fiveV++;
                System.Console.WriteLine($"BACD_U_AX best nature={pk.Nature} gender={gender} deficit={deficit} IVs={string.Join("/", ivs)} patterns={patterns} candidates={searched}");
            }
            APILegality.TryGenerateClassicNegaiBoshiAntiXBestIV(gift, trainer, all31 with { IV_ATK = 0 }, out int skipped, out int none).Should().BeNull();
            skipped.Should().Be(0);
            none.Should().Be(0);
            APILegality.TryGenerateClassicNegaiBoshiAntiXBestIV(gift, trainer, all31 with { Shiny = Shiny.Always }, out skipped, out none).Should().BeNull();
            skipped.Should().Be(0);
            none.Should().Be(0);
        }
        sixV.Should().Be(8);
        fiveV.Should().Be(42);
        System.Console.WriteLine($"BACD_U_AX best total={total} sixV={sixV} fiveV={fiveV} maxPatterns={maxPatterns} maxCandidates={maxCandidates} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
    }

    [Fact]
    public static void ClassicNegaiBoshiAntiXCompetitiveIVAllNatures()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var gift = new EncounterGift3(385, 5, RS)
        {
            Moves = new(273,93,156,0), Method = PIDType.BACD_U_AX, ID32 = 30719,
            OriginalTrainerName = "ネガイボシ", OriginalTrainerGender = GiftGender3.Recipient,
            Language = (byte)LanguageID.Japanese, Shiny = Shiny.Never,
        };
        int[][] deficits =
        [
            [2,1,0,1,0,1,1,4,1,0,1,0,2,3,1,1,1,1,2,3,4,1,1,1,1],
            [1,1,2,2,0,2,1,1,1,2,1,0,2,2,1,1,4,1,1,6,3,2,1,4,1],
            [1,1,0,1,3,1,4,1,2,2,3,2,4,4,2,2,1,1,2,1,0,1,3,1,1],
        ];
        var watch = Stopwatch.StartNew();
        int total = 0, maxPatterns = 0, maxCandidates = 0;
        foreach (byte gender in new byte[] { 0, 1 })
        {
            var trainer = new SimpleTrainerInfo(R) { OT = "ALMUT", Gender = gender };
            for (int mask = 1; mask <= 3; mask++)
            {
                int zeros = mask == 3 ? 2 : 1;
                var target = EncounterCriteria.Unrestricted with
                {
                    Shiny = Shiny.Never, IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
                    IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31),
                    IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
                };
                for (int n = 0; n < 25; n++)
                {
                    var pk = APILegality.TryGenerateClassicNegaiBoshiAntiXCompetitiveIV(gift, trainer,
                        target with { Nature = (Nature)n }, out int patterns, out int searched);
                    pk.Should().NotBeNull($"mask {mask} nature {(Nature)n} gender {gender}");
                    var result = pk!;
                    result.Nature.Should().Be((Nature)n);
                    result.OriginalTrainerGender.Should().Be(gender);
                    result.IsShiny.Should().BeFalse();
                    if ((mask & 1) != 0) result.IV_ATK.Should().Be(0);
                    if ((mask & 2) != 0) result.IV_SPE.Should().Be(0);
                    var ivs = new[] { result.IV_HP, result.IV_ATK, result.IV_DEF, result.IV_SPA, result.IV_SPD, result.IV_SPE };
                    int deficit = (6 - zeros) * 31 - ivs.Sum();
                    deficit.Should().Be(deficits[mask - 1][n]);
                    ivs.Count(iv => iv == 31).Should().Be(6 - zeros - (deficit == 0 ? 0 : 1));
                    var legality = new LegalityAnalysis(result);
                    legality.Valid.Should().BeTrue(legality.Report());
                    legality.EncounterOriginal.Should().BeOfType<EncounterGift3>().Which.Method.Should().Be(PIDType.BACD_U_AX);
                    patterns.Should().BeInRange(1, 1 + (6 - zeros) * 6);
                    searched.Should().BeInRange(1, patterns * 6);
                    maxPatterns = System.Math.Max(maxPatterns, patterns);
                    maxCandidates = System.Math.Max(maxCandidates, searched);
                    total++;
                    System.Console.WriteLine($"BACD_U_AX competitive mask={mask} nature={result.Nature} gender={gender} deficit={deficit} IVs={string.Join("/", ivs)} patterns={patterns} candidates={searched}");
                }
                APILegality.TryGenerateClassicNegaiBoshiAntiXCompetitiveIV(gift, trainer, target with { Shiny = Shiny.Always }, out int skipped, out int none).Should().BeNull();
                skipped.Should().Be(0);
                none.Should().Be(0);
                APILegality.TryGenerateClassicNegaiBoshiAntiXCompetitiveIV(gift, trainer, target with { IV_HP = 30 }, out skipped, out none).Should().BeNull();
                skipped.Should().Be(0);
                none.Should().Be(0);
            }
        }
        total.Should().Be(150);
        System.Console.WriteLine($"BACD_U_AX competitive total={total} maxPatterns={maxPatterns} maxCandidates={maxCandidates} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
    }

    [Theory]
    [InlineData(0, 31, 31, 185, 5)]
    [InlineData(1, 0, 31, 154, 4)]
    [InlineData(2, 31, 0, 154, 4)]
    [InlineData(3, 0, 0, 122, 3)]
    public static void ClassicNegaiBoshiAntiXBestIVPublicDispatch(int mask, int atk, int spe, int expectedSum, int perfect)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes;
        var sav = BlankSaveFile.Get(R, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        var text = $"Jirachi\nLevel: 5\nShiny: No\nModest Nature\nIVs: 31 HP / {atk} Atk / 31 Def / 31 SpA / 31 SpD / {spe} Spe\n~=Method=BACD_U_AX\n- Wish\n- Confusion\n- Rest";
        var set = new RegenTemplate(new ShowdownSet(text), sav.Generation);
        var result = sav.GetLegalFromTemplateTimeout(EntityBlank.GetBlank(sav), set);
        result.Status.Should().Be(LegalizationResult.Regenerated, text);
        result.Created.Should().BeOfType<PK3>();
        var pk = (PK3)result.Created;
        pk.Nature.Should().Be(Nature.Modest);
        pk.IsShiny.Should().BeFalse();
        if ((mask & 1) != 0) pk.IV_ATK.Should().Be(0);
        if ((mask & 2) != 0) pk.IV_SPE.Should().Be(0);
        var ivs = new[] { pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE };
        ivs.Sum().Should().Be(expectedSum);
        ivs.Count(iv => iv == 31).Should().Be(perfect);
        var la = new LegalityAnalysis(pk);
        la.Valid.Should().BeTrue(la.Report());
        la.EncounterOriginal.Should().BeOfType<EncounterGift3>().Which.Method.Should().Be(PIDType.BACD_U_AX);
        System.Console.WriteLine($"BACD_U_AX public best mask={mask} nature={pk.Nature} IVs={string.Join("/", ivs)} sum={ivs.Sum()}");
    }

    [Fact]
    public static void ClassicNegaiBoshiAntiXExactPublicDispatch()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(R, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        var gift = new EncounterGift3(385, 5, RS)
        {
            Moves = new(273,93,156,0), Method = PIDType.BACD_U_AX, ID32 = 30719,
            OriginalTrainerName = "ネガイボシ", OriginalTrainerGender = GiftGender3.Recipient,
            Language = (byte)LanguageID.Japanese, Shiny = Shiny.Never,
        };
        var expected = (PK3)gift.ConvertToPKM(sav, EncounterCriteria.Unrestricted);
        gift.GenerateSeed32(expected, 0x9E3779B9u).Should().BeTrue();
        expected.RefreshAbility((int)(expected.PID & 1));
        expected.RefreshChecksum();
        new LegalityAnalysis(expected).Valid.Should().BeTrue();
        var ivLine = $"IVs: {expected.IV_HP} HP / {expected.IV_ATK} Atk / {expected.IV_DEF} Def / {expected.IV_SPA} SpA / {expected.IV_SPD} SpD / {expected.IV_SPE} Spe";
        var request = EncounterCriteria.Unrestricted with
        {
            Shiny = Shiny.Never, Nature = expected.Nature,
            IV_HP = (sbyte)expected.IV_HP, IV_ATK = (sbyte)expected.IV_ATK,
            IV_DEF = (sbyte)expected.IV_DEF, IV_SPE = (sbyte)expected.IV_SPE,
            IV_SPA = (sbyte)expected.IV_SPA, IV_SPD = (sbyte)expected.IV_SPD,
        };
        string Text(Nature nature) => $"Jirachi\nLevel: 5\nShiny: No\n{nature} Nature\n{ivLine}\n~=Method=BACD_U_AX\n- Wish\n- Confusion\n- Rest";
        var set = new RegenTemplate(new ShowdownSet(Text(expected.Nature)), sav.Generation);
        set.Regen.EncounterFilters.Count.Should().Be(1);
        var result = sav.GetLegalFromTemplateTimeout(EntityBlank.GetBlank(sav), set);
        result.Status.Should().Be(LegalizationResult.Regenerated);
        result.Created.Should().BeOfType<PK3>();
        var actual = (PK3)result.Created;
        actual.Nature.Should().Be(expected.Nature);
        (actual.IV32 & 0x3FFFFFFF).Should().Be(expected.IV32 & 0x3FFFFFFF);
        actual.IsShiny.Should().BeFalse();
        var la = new LegalityAnalysis(actual);
        la.Valid.Should().BeTrue(la.Report());
        la.EncounterOriginal.Should().BeOfType<EncounterGift3>().Which.Method.Should().Be(PIDType.BACD_U_AX);
        // At most six candidate PID natures can match these IVs. Find a
        // provably unavailable nature and require failure, not timeout or relaxation.
        var unavailable = Enumerable.Range(0, 25).Select(i => (Nature)i).First(n =>
            APILegality.TryGenerateClassicNegaiBoshiAntiXExact(gift, sav, request with { Nature = n }, out _) is null);
        var impossible = new RegenTemplate(new ShowdownSet(Text(unavailable)), sav.Generation);
        var rejected = sav.GetLegalFromTemplateTimeout(EntityBlank.GetBlank(sav), impossible);
        rejected.Status.Should().Be(LegalizationResult.Failed);
        System.Console.WriteLine($"BACD_U_AX public exact={actual.Nature} IV32={actual.IV32 & 0x3FFFFFFF:X8} impossible={unavailable} status={rejected.Status}");
    }

    [Fact]
    public static void ClassicFifthAnniversaryTsHatchIdentityAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(R, "ALMUT");
        var gift = new EncounterGift3(172, 5, R, true)
        {
            Moves = new(84,204,298,0), Method = PIDType.BACD_TS,
            Shiny = Shiny.Always, OriginalTrainerName = "オヤＮＡＭＥ", OriginalTrainerGender = GiftGender3.Only0,
        };
        var native = gift.ConvertToPKM(sav, EncounterCriteria.Unrestricted);
        uint origin = 0x81;
        PCJPFifthAnniversary.IsMatch(172, true, false, (ushort)origin).Should().BeTrue();
        gift.GenerateSeed32(native, LCRNG.Next2(origin)).Should().BeTrue();
        native.IsEgg = true;
        native.RefreshAbility((int)(native.PID & 1));
        native.RefreshChecksum();
        native.IsShiny.Should().BeTrue();
        native.ID32.Should().Be(0u);
        new LegalityAnalysis(native).Valid.Should().BeTrue();
        foreach (var recipient in new[]
        {
            new SimpleTrainerInfo(SW) { OT = "ALMUT", TID16 = 0, SID16 = 0 },
            new SimpleTrainerInfo(SW) { OT = "ALMUT", TID16 = 12345, SID16 = 12345 },
            new SimpleTrainerInfo(SW) { OT = "ALMUT", TID16 = 12345, SID16 = 12344 },
            new SimpleTrainerInfo(SW) { OT = "ALMUT", TID16 = 12345, SID16 = 12347 },
            new SimpleTrainerInfo(SW) { OT = "ALMUT", TID16 = 12345, SID16 = 12346 },
            new SimpleTrainerInfo(SW) { OT = "ALMUT", TID16 = 12345, SID16 = 12349 },
            new SimpleTrainerInfo(SW) { OT = "ALMUT", TID16 = 12345, SID16 = 12348 },
            new SimpleTrainerInfo(SW) { OT = "ALMUT", TID16 = 12345, SID16 = 12351 },
            new SimpleTrainerInfo(SW) { OT = "ALMUT", TID16 = 12345, SID16 = 12350 },
            new SimpleTrainerInfo(SW) { OT = "ALMUT", TID16 = 12345, SID16 = 12337 },
            new SimpleTrainerInfo(SW) { OT = "ALMUT", TID16 = 12345, SID16 = 0 },
        })
        {
            var hatch = gift.ConvertToPKM(recipient, EncounterCriteria.Unrestricted);
            hatch.PID = native.PID;
            hatch.IV32 = native.IV32 & 0x3FFFFFFF;
            hatch.IsEgg = false;
            hatch.RefreshAbility((int)(hatch.PID & 1));
            hatch.RefreshChecksum();
            hatch.ID32.Should().Be(recipient.ID32);
            hatch.PID.Should().Be(native.PID);
            uint xor = (uint)(recipient.TID16 ^ recipient.SID16) ^ (native.PID >> 16) ^ (native.PID & 0xFFFF);
            hatch.IsShiny.Should().Be(xor < 8);
            var la = new LegalityAnalysis(hatch);
            la.Valid.Should().Be(xor < 8, la.Report());
            if (la.Valid)
                la.EncounterOriginal.Should().BeOfType<EncounterGift3>().Which.Method.Should().Be(PIDType.BACD_TS);
            System.Console.WriteLine($"PCJP TS hatch identity TID={recipient.TID16} SID={recipient.SID16} xor={xor} shiny={hatch.IsShiny} legal={la.Valid} match={la.EncounterOriginal}: {la.Report()}");
        }
    }

    [Fact]
    public static void ClassicFifthAnniversaryTsFullHatchDomainAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(R, "ALMUT");
        int[] identityXors = [0,1,2,3,4,5,6,7,8,12345];
        var watch = Stopwatch.StartNew();
        int total = 0, allOrigins = 0, nativeExactTotal = 0;
        foreach (bool wish in new[] { false, true })
        {
            var gift = new EncounterGift3(172, 5, R, true)
            {
                Moves = wish ? new(84,204,273,0) : new(84,204,298,0),
                Method = PIDType.BACD_TS, Shiny = Shiny.Always,
                OriginalTrainerName = "オヤＮＡＭＥ", OriginalTrainerGender = GiftGender3.Only0,
            };
            var nativeTemplate = (PK3)gift.ConvertToPKM(sav, EncounterCriteria.Unrestricted);
            var recipients = identityXors.Select(x => new SimpleTrainerInfo(SW)
            {
                OT = "ALMUT", TID16 = 12345, SID16 = (ushort)(12345 ^ x),
            }).ToArray();
            var hatchTemplates = recipients.Select(r => (PK3)gift.ConvertToPKM(r, EncounterCriteria.Unrestricted)).ToArray();
            int[] legal = new int[identityXors.Length], exact = new int[identityXors.Length],
                alternate = new int[identityXors.Length], invalid = new int[identityXors.Length];
            bool[] logged = new bool[identityXors.Length];
            int origins = 0, nativeExact = 0, nativeRejected = 0;
            for (uint origin = 0; origin <= ushort.MaxValue; origin++)
            {
                if (!PCJPFifthAnniversary.IsMatch(172, true, wish, (ushort)origin))
                    continue;
                origins++;
                var native = (PK3)nativeTemplate.Clone();
                gift.GenerateSeed32(native, LCRNG.Next2(origin)).Should().BeTrue();
                native.IsEgg = true;
                native.RefreshAbility((int)(native.PID & 1));
                native.RefreshChecksum();
                native.ID32.Should().Be(0u);
                native.IsShiny.Should().BeTrue();
                var nla = new LegalityAnalysis(native);
                if (nla.Valid && nla.EncounterOriginal is EncounterGift3 ng &&
                    ng.Method == PIDType.BACD_TS && ng.IsEgg && ng.Moves.Equals(gift.Moves))
                    nativeExact++;
                else
                {
                    nativeRejected++;
                    wish.Should().BeTrue();
                    origin.Should().Be(0x7975u);
                    System.Console.WriteLine($"PCJP TS full native rejection wish={wish} origin={origin:X4}: {nla.Report()}");
                }

                // Include the previously rejected native origin as an audit
                // row, rather than hiding potential hatch attribution changes.
                for (int i = 0; i < identityXors.Length; i++)
                {
                    var hatch = (PK3)hatchTemplates[i].Clone();
                    hatch.PID = native.PID;
                    hatch.IV32 = native.IV32 & 0x3FFFFFFF;
                    hatch.IsEgg = false;
                    hatch.RefreshAbility((int)(hatch.PID & 1));
                    hatch.RefreshChecksum();
                    hatch.ID32.Should().Be(recipients[i].ID32);
                    hatch.PID.Should().Be(native.PID);
                    (hatch.IV32 & 0x3FFFFFFF).Should().Be(native.IV32 & 0x3FFFFFFF);
                    hatch.IsShiny.Should().Be(identityXors[i] < 8);
                    var la = new LegalityAnalysis(hatch);
                    bool attributed = la.Valid && la.EncounterOriginal is EncounterGift3 hg &&
                        hg.Method == PIDType.BACD_TS && hg.IsEgg &&
                        hg.OriginalTrainerName == gift.OriginalTrainerName && hg.Moves.Equals(gift.Moves);
                    if (la.Valid) legal[i]++;
                    if (attributed) exact[i]++;
                    else if (la.Valid) alternate[i]++;
                    else invalid[i]++;
                    if (identityXors[i] >= 8)
                        attributed.Should().BeFalse("the forced-shiny source cannot accept a nonshiny hatch");
                    if (!logged[i] && (identityXors[i] < 8 ? !attributed : la.Valid))
                    {
                        logged[i] = true;
                        System.Console.WriteLine($"PCJP TS full diagnostic wish={wish} origin={origin:X4} idXor={identityXors[i]} shiny={hatch.IsShiny} legal={la.Valid} exact={attributed} match={la.EncounterOriginal}: {la.Report()}");
                    }
                    total++;
                }
            }
            origins.Should().Be(wish ? 1646 : 1638);
            nativeRejected.Should().Be(wish ? 1 : 0);
            nativeExact.Should().Be(origins - nativeRejected);
            allOrigins += origins;
            nativeExactTotal += nativeExact;
            for (int i = 0; i < identityXors.Length; i++)
            {
                (exact[i] + alternate[i] + invalid[i]).Should().Be(origins);
                (exact[i] + alternate[i]).Should().Be(legal[i]);
                if (identityXors[i] < 8)
                    exact[i].Should().BeGreaterThan(0);
                else
                    exact[i].Should().Be(0);
                System.Console.WriteLine($"PCJP TS full wish={wish} idXor={identityXors[i]} origins={origins} nativeExact={nativeExact} legal={legal[i]} exact={exact[i]} alternate={alternate[i]} invalid={invalid[i]}");
            }
        }
        allOrigins.Should().Be(3284);
        nativeExactTotal.Should().Be(3283);
        total.Should().Be(32840);
        System.Console.WriteLine($"PCJP TS full totals origins={allOrigins} nativeExact={nativeExactTotal} hatchChecks={total} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
    }

    [Fact]
    public static void Gen4StaticMethod1ExactReversalAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        // Real native encounter definitions from the pinned Core data.
        var encounters = new[]
        {
            new EncounterStatic4(DPPt) { Species = 480, Level = 50, Location = 89, GroundTile = GroundTileAllowed.Cave },
            new EncounterStatic4(DPPt) { Species = 482, Level = 50, Location = 88, GroundTile = GroundTileAllowed.Cave },
            new EncounterStatic4(HGSS) { Species = 150, Level = 70, Location = 199, GroundTile = GroundTileAllowed.Cave },
            new EncounterStatic4(HG) { Species = 250, Level = 45, Location = 205, GroundTile = GroundTileAllowed.Building },
        };
        int total = 0, maxSearched = 0, negative = 0;
        var watch = Stopwatch.StartNew();
        foreach (var enc in encounters)
        {
            var version = enc.Version == DPPt ? Pt : HG;
            for (uint i = 0; i < 64; i++)
            {
                uint seed = unchecked(0x9E3779B9u * i + 0x12345678u);
                var state = seed;
                uint pid = ClassicEraRNG.GetSequentialPID(ref state);
                uint iv = ClassicEraRNG.GetSequentialIVs(ref state);
                foreach (bool shiny in new[] { false, true })
                {
                    // Synthetic test identities chosen to exercise both branches.
                    const ushort tid = 12345;
                    ushort sid = (ushort)(tid ^ (pid >> 16) ^ (pid & 0xFFFF) ^ (shiny ? 0u : 8u));
                    var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = tid, SID16 = sid };
                    var request = EncounterCriteria.Unrestricted with
                    {
                        Shiny = shiny ? Shiny.Always : Shiny.Never, Nature = (Nature)(pid % 25),
                        IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                        IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                        IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
                    };
                    var candidate = APILegality.TryGenerateGen4StaticMethod1Exact(enc, trainer, request, out int searched);
                    candidate.Should().NotBeNull($"species {enc.Species} seed {seed:X8} shiny {shiny}");
                    var pk = candidate!;
                    pk.IsShiny.Should().Be(shiny);
                    pk.ID32.Should().Be(trainer.ID32);
                    pk.Nature.Should().Be(request.Nature);
                    (pk.IV32 & 0x3FFFFFFF).Should().Be(iv);
                    MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
                    var legality = new LegalityAnalysis(pk);
                    legality.Valid.Should().BeTrue(legality.Report());
                    var matched = legality.EncounterOriginal.Should().BeOfType<EncounterStatic4>().Which;
                    matched.Location.Should().Be(enc.Location);
                    matched.Species.Should().Be(enc.Species);
                    searched.Should().BeInRange(1, 6);
                    maxSearched = System.Math.Max(maxSearched, searched);
                    total++;
                    if (i == 0)
                    {
                        // At most six states: there must be a missing nature.
                        var unavailable = Enumerable.Range(0,25).Select(n => (Nature)n).First(n =>
                            APILegality.TryGenerateGen4StaticMethod1Exact(enc, trainer, request with { Nature = n }, out _) is null);
                        APILegality.TryGenerateGen4StaticMethod1Exact(enc, trainer, request with { Nature = unavailable }, out int exhausted).Should().BeNull();
                        exhausted.Should().BeInRange(1,6);
                        negative++;
                    }
                }
            }
        }
        total.Should().Be(512);
        negative.Should().Be(8);
        System.Console.WriteLine($"Gen4 Method1 static exact total={total} negative={negative} maxSearched={maxSearched} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
    }

    [Fact]
    public static void Gen4StaticMethod1FixedIdentityBestShinyAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var enc = new EncounterStatic4(HGSS) { Species = 150, Level = 70, Location = 199, GroundTile = GroundTileAllowed.Cave };
        var trainer = new SimpleTrainerInfo(HG) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
        Nature[] natures = [Nature.Modest, Nature.Quiet, Nature.Timid];
        // Independent exhaustive enumeration of the fixed ID's raw shiny PID
        // space. Rows: all31, 0 Atk, 0 Spe, both zeroes. Columns: natures above.
        int[][] expected = [[936,937,936],[650,881,629],[621,659,643],[337,105,332]];
        int total = 0, maxStates = 0;
        var watch = Stopwatch.StartNew();
        for (int mask = 0; mask < 4; mask++)
        {
            for (int n = 0; n < natures.Length; n++)
            {
                var target = EncounterCriteria.Unrestricted with
                {
                    Shiny = Shiny.Always, Nature = natures[n],
                    IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
                    IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31),
                    IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
                };
                var candidate = APILegality.TryGenerateGen4StaticMethod1BestShiny(enc, trainer, target, out int keys, out int states);
                candidate.Should().NotBeNull($"mask {mask} nature {natures[n]}");
                var pk = candidate!;
                pk.IsShiny.Should().BeTrue();
                pk.ID32.Should().Be(trainer.ID32);
                pk.Nature.Should().Be(natures[n]);
                if ((mask & 1) != 0) pk.IV_ATK.Should().Be(0);
                if ((mask & 2) != 0) pk.IV_SPE.Should().Be(0);
                var ivs = new[] { pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE };
                int score = ivs.Count(x => x == 31) * 256 + ivs.Sum();
                score.Should().Be(expected[mask][n]);
                MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
                var la = new LegalityAnalysis(pk);
                la.Valid.Should().BeTrue(la.Report());
                var matched = la.EncounterOriginal.Should().BeOfType<EncounterStatic4>().Which;
                matched.Species.Should().Be(enc.Species);
                matched.Location.Should().Be(enc.Location);
                keys.Should().Be(524288);
                states.Should().BeGreaterThan(0);
                maxStates = System.Math.Max(maxStates, states);
                total++;
                System.Console.WriteLine($"Gen4 Method1 fixed shiny mask={mask} nature={pk.Nature} IVs={string.Join("/", ivs)} score={score} keys={keys} states={states}");
            }
        }
        total.Should().Be(12);
        System.Console.WriteLine($"Gen4 Method1 fixed shiny total={total} maxStates={maxStates} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
    }

    [Fact]
    public static void Gen4StaticMethod1ShinyIndexAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var enc = new EncounterStatic4(HGSS) { Species = 150, Level = 70, Location = 199, GroundTile = GroundTileAllowed.Cave };
        var other = new EncounterStatic4(DPPt) { Species = 480, Level = 50, Location = 89, GroundTile = GroundTileAllowed.Cave };
        var trainer = new SimpleTrainerInfo(HG) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
        var shared = new SimpleTrainerInfo(Pt) { OT = "ALMUT2", TID16 = 22222, SID16 = (ushort)(22222 ^ 12345 ^ 54321) };
        var different = new SimpleTrainerInfo(HG) { OT = "ALMUT", TID16 = 12345, SID16 = 12345 };
        int[][] expected =
        [
            [936,931,926,930,923,918,917,931,929,1200,936,1186,931,935,1200,936,1186,937,935,926,936,931,937,930,923],
            [624,634,879,628,887,629,634,879,619,647,629,882,881,637,649,650,882,881,637,649,650,663,641,628,887],
            [636,643,616,625,887,643,624,650,641,887,643,634,650,641,640,621,884,659,636,640,631,884,659,633,637],
            [340,343,334,322,582,338,308,606,322,582,332,323,606,353,612,337,357,105,585,612,340,357,334,585,349],
        ];
        var target = EncounterCriteria.Unrestricted with
        {
            Shiny = Shiny.Always, Nature = Nature.Modest,
            IV_HP = 31, IV_ATK = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31, IV_SPE = 31,
        };
        // Warm a different key so the following first query is a guaranteed miss.
        APILegality.TryGenerateGen4StaticMethod1BestShinyIndexed(enc, different, target, out _, out _, out _).Should().NotBeNull();
        var watch = Stopwatch.StartNew();
        int total = 0, hits = 0, scans = 0;
        for (int mask = 0; mask < 4; mask++)
        {
            for (int n = 0; n < 25; n++)
            {
                var request = target with
                {
                    Nature = (Nature)n,
                    IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31),
                    IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
                };
                var pk = APILegality.TryGenerateGen4StaticMethod1BestShinyIndexed(enc, trainer, request,
                    out bool hit, out bool indexed, out int keys);
                pk.Should().NotBeNull();
                indexed.Should().BeTrue();
                hit.Should().Be(total != 0);
                keys.Should().Be(total == 0 ? 524288 : 0);
                var result = pk!;
                result.ID32.Should().Be(trainer.ID32);
                result.IsShiny.Should().BeTrue();
                result.Nature.Should().Be((Nature)n);
                if ((mask & 1) != 0) result.IV_ATK.Should().Be(0);
                if ((mask & 2) != 0) result.IV_SPE.Should().Be(0);
                var ivs = new[] { result.IV_HP, result.IV_ATK, result.IV_DEF, result.IV_SPA, result.IV_SPD, result.IV_SPE };
                (ivs.Count(x => x == 31) * 256 + ivs.Sum()).Should().Be(expected[mask][n]);
                var la = new LegalityAnalysis(result);
                la.Valid.Should().BeTrue(la.Report());
                la.EncounterOriginal.Should().BeOfType<EncounterStatic4>().Which.Species.Should().Be(enc.Species);
                total++;
                if (hit) hits++;
                scans += keys;
            }
        }
        var reused = APILegality.TryGenerateGen4StaticMethod1BestShinyIndexed(other, shared, target,
            out bool sharedHit, out bool sharedIndexed, out int sharedKeys);
        reused.Should().NotBeNull();
        sharedHit.Should().BeTrue();
        sharedIndexed.Should().BeTrue();
        sharedKeys.Should().Be(0);
        reused!.ID32.Should().Be(shared.ID32);
        reused.Species.Should().Be(other.Species);
        var sharedLa = new LegalityAnalysis(reused);
        sharedLa.Valid.Should().BeTrue(sharedLa.Report());
        sharedLa.EncounterOriginal.Should().BeOfType<EncounterStatic4>().Which.Location.Should().Be(other.Location);

        var changed = APILegality.TryGenerateGen4StaticMethod1BestShinyIndexed(enc, different, target,
            out bool changedHit, out _, out int changedKeys);
        changed.Should().NotBeNull();
        changedHit.Should().BeFalse();
        changedKeys.Should().Be(524288);
        var reference = APILegality.TryGenerateGen4StaticMethod1BestShiny(enc, different, target, out _, out _);
        reference.Should().NotBeNull();
        (changed!.IV32 & 0x3FFFFFFF).Should().Be(reference!.IV32 & 0x3FFFFFFF);
        changed.ID32.Should().Be(different.ID32);
        total.Should().Be(100);
        hits.Should().Be(99);
        scans.Should().Be(524288);
        System.Console.WriteLine($"Gen4 Method1 shiny index total={total} hits={hits} keys={scans} sameXor={sharedHit} differentXor={changedHit} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
    }

    [Theory]
    [InlineData(0, 31, 31, 936)]
    [InlineData(1, 0, 31, 650)]
    [InlineData(2, 31, 0, 621)]
    [InlineData(3, 0, 0, 337)]
    public static void Gen4StaticMethod1ShinyPublicDispatch(int mask, int atk, int spe, int expected)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes;
        var sav = BlankSaveFile.Get(HG, "ALMUT");
        sav.TID16 = 12345;
        sav.SID16 = 54321;
        RecentTrainerCache.SetRecentTrainer(sav);
        var text = $"Mewtwo\nLevel: 70\nShiny: Yes\nModest Nature\nIVs: 31 HP / {atk} Atk / 31 Def / 31 SpA / 31 SpD / {spe} Spe\n~=Location=199";
        var set = new RegenTemplate(new ShowdownSet(text), sav.Generation);
        var enc = new EncounterStatic4(HGSS) { Species = 150, Level = 70, Location = 199, GroundTile = GroundTileAllowed.Cave };
        // Capture the complete dispatch path, even when a candidate is
        // rejected before being assigned to the public result.
        PKM result;
        LegalizationResult status;
        var audit = new System.Collections.Generic.List<string>();
        APILegality.Gen4ShinyDispatchAudit.Value = audit.Add;
        try
        {
            result = sav.GetLegalFromTemplate(EntityBlank.GetBlank(sav), set, out status, enc, sav, rejectFixedTrainer: true);
        }
        finally
        {
            APILegality.Gen4ShinyDispatchAudit.Value = null;
            foreach (var line in audit)
                System.Console.WriteLine(line);
        }
        status.Should().Be(LegalizationResult.Regenerated, $"{text}\n{string.Join("\n", audit)}\nReturned: {new LegalityAnalysis(result).Report()}");
        result.Should().BeOfType<PK4>();
        var pk = (PK4)result;
        pk.ID32.Should().Be(sav.ID32);
        pk.Nature.Should().Be(Nature.Modest);
        pk.IsShiny.Should().BeTrue();
        pk.Gender.Should().Be(2);
        audit.Any(line => line.Contains("Gen4 dispatch final valid=True") && line.Contains("gender=2") && line.Contains("sameID=True")).Should().BeTrue("the optimized route itself must pass final legality");
        if ((mask & 1) != 0) pk.IV_ATK.Should().Be(0);
        if ((mask & 2) != 0) pk.IV_SPE.Should().Be(0);
        var ivs = new[] { pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE };
        (ivs.Count(x => x == 31) * 256 + ivs.Sum()).Should().Be(expected);
        MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
        var la = new LegalityAnalysis(pk);
        la.Valid.Should().BeTrue(la.Report());
        la.EncounterOriginal.Should().BeOfType<EncounterStatic4>().Which.Location.Should().Be(199);
        System.Console.WriteLine($"Gen4 Method1 public shiny mask={mask} nature={pk.Nature} IVs={string.Join("/", ivs)} score={expected}");
    }

    [Theory]
    [InlineData(0, 31, 31, 1722)]
    [InlineData(1, 0, 31, 1175)]
    [InlineData(2, 31, 0, 1178)]
    [InlineData(3, 0, 0, 887)]
    public static void Gen4StaticMethod1NonshinyPublicDispatch(int mask, int atk, int spe, int expected)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes;
        var sav = BlankSaveFile.Get(HG, "ALMUT");
        sav.TID16 = 12345;
        sav.SID16 = 54321;
        RecentTrainerCache.SetRecentTrainer(sav);
        var text = $"Mewtwo\nLevel: 70\nShiny: No\nModest Nature\nIVs: 31 HP / {atk} Atk / 31 Def / 31 SpA / 31 SpD / {spe} Spe\n~=Location=199";
        var set = new RegenTemplate(new ShowdownSet(text), sav.Generation);
        var enc = new EncounterStatic4(HGSS) { Species = 150, Level = 70, Location = 199, GroundTile = GroundTileAllowed.Cave };
        // Capture the complete dispatch path, even when a candidate is
        // rejected before being assigned to the public result.
        PKM result;
        LegalizationResult status;
        var audit = new System.Collections.Generic.List<string>();
        APILegality.Gen4ShinyDispatchAudit.Value = audit.Add;
        try
        {
            result = sav.GetLegalFromTemplate(EntityBlank.GetBlank(sav), set, out status, enc, sav, rejectFixedTrainer: true);
        }
        finally
        {
            APILegality.Gen4ShinyDispatchAudit.Value = null;
            foreach (var line in audit)
                System.Console.WriteLine(line);
        }
        status.Should().Be(LegalizationResult.Regenerated, $"{text}\n{string.Join("\n", audit)}\nReturned: {new LegalityAnalysis(result).Report()}");
        result.Should().BeOfType<PK4>();
        var pk = (PK4)result;
        pk.ID32.Should().Be(sav.ID32);
        pk.Nature.Should().Be(Nature.Modest);
        pk.IsShiny.Should().BeFalse();
        pk.Gender.Should().Be(2);
        audit.Any(line => line.Contains("Gen4 dispatch final valid=True") && line.Contains("shiny=False") && line.Contains("gender=2") && line.Contains("sameID=True")).Should().BeTrue("the optimized route itself must pass final legality");
        if ((mask & 1) != 0) pk.IV_ATK.Should().Be(0);
        if ((mask & 2) != 0) pk.IV_SPE.Should().Be(0);
        var ivs = new[] { pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE };
        (ivs.Count(x => x == 31) * 256 + ivs.Sum()).Should().Be(expected);
        MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
        var la = new LegalityAnalysis(pk);
        la.Valid.Should().BeTrue(la.Report());
        la.EncounterOriginal.Should().BeOfType<EncounterStatic4>().Which.Location.Should().Be(199);
        System.Console.WriteLine($"Gen4 Method1 public nonshiny mask={mask} nature={pk.Nature} IVs={string.Join("/", ivs)} score={expected}");
    }

    [Fact]
    public static void Gen4StaticMethod1BestNonshinyAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var enc = new EncounterStatic4(HGSS) { Species = 150, Level = 70, Location = 199, GroundTile = GroundTileAllowed.Cave };
        var trainer = new SimpleTrainerInfo(HG) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
        int[][] expected =
        [
            [1464,1463,1464,1464,1464,1465,1722,1465,1463,1464,1722,1465,1465,1465,1465,1722,1465,1463,1464,1464,1722,1465,1465,1465,1464],
            [1178,1178,1176,1177,1435,1178,1178,1177,1178,1178,1178,1176,1177,1178,1177,1175,1175,1177,1177,1178,1435,1177,1178,1177,1435],
            [1175,1178,1174,1178,1178,1435,1178,1177,1177,1178,1174,1178,1176,1178,1435,1178,1178,1178,1178,1178,1178,1175,1176,1178,1177],
            [891,891,890,891,1148,891,890,891,891,889,891,890,890,890,889,887,891,889,890,891,888,891,890,890,1148],
        ];
        int total = 0, maxPatterns = 0, maxStates = 0;
        var watch = Stopwatch.StartNew();
        for (int mask = 0; mask < 4; mask++)
        for (int n = 0; n < 25; n++)
        {
            var request = EncounterCriteria.Unrestricted with
            {
                Shiny = Shiny.Never, Nature = (Nature)n,
                IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
                IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31),
                IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
            };
            var candidate = APILegality.TryGenerateGen4StaticMethod1BestNonshiny(enc, trainer, request, out int patterns, out int searched);
            candidate.Should().NotBeNull($"mask {mask} nature {(Nature)n}");
            var pk = candidate!;
            pk.ID32.Should().Be(trainer.ID32);
            pk.IsShiny.Should().BeFalse();
            pk.Gender.Should().Be(2);
            pk.Nature.Should().Be((Nature)n);
            if ((mask & 1) != 0) pk.IV_ATK.Should().Be(0);
            if ((mask & 2) != 0) pk.IV_SPE.Should().Be(0);
            var ivs = new[] { pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE };
            (ivs.Count(x => x == 31) * 256 + ivs.Sum()).Should().Be(expected[mask][n]);
            MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
            var la = new LegalityAnalysis(pk);
            la.Valid.Should().BeTrue(la.Report());
            la.EncounterOriginal.Should().BeOfType<EncounterStatic4>().Which.Location.Should().Be(199);
            patterns.Should().BeInRange(1, mask == 0 ? 187 : mask == 3 ? 125 : 156);
            searched.Should().BeInRange(1, patterns * 6);
            maxPatterns = System.Math.Max(maxPatterns, patterns);
            maxStates = System.Math.Max(maxStates, searched);
            total++;
            System.Console.WriteLine($"Gen4 Method1 best nonshiny mask={mask} nature={pk.Nature} IVs={string.Join("/", ivs)} score={expected[mask][n]} patterns={patterns} states={searched}");
        }
        total.Should().Be(100);
        System.Console.WriteLine($"Gen4 Method1 best nonshiny total={total} maxPatterns={maxPatterns} maxStates={maxStates} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
        var invalid = EncounterCriteria.Unrestricted with { Shiny = Shiny.Always, Nature = Nature.Modest,
            IV_HP = 31, IV_ATK = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31, IV_SPE = 31 };
        APILegality.TryGenerateGen4StaticMethod1BestNonshiny(enc, trainer, invalid, out int rejected, out int rejectedStates).Should().BeNull();
        rejected.Should().Be(0);
        rejectedStates.Should().Be(0);
    }

    [Fact]
    public static void Gen4GrassMethodJKExactReversalAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        int total = 0, negatives = 0, maxStates = 0;
        var watch = Stopwatch.StartNew();
        foreach (var version in new[] { Pt, HG })
        {
            ushort species = version == Pt ? (ushort)399 : (ushort)16;
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
            var enc = EncounterMovesetGenerator.GenerateEncounters(search, trainer, System.ReadOnlyMemory<ushort>.Empty, version)
                .OfType<EncounterSlot4>()
                .First(e => e.Type == SlotType4.Grass && e.LevelMin == e.LevelMax && e.FixedBall == Ball.None &&
                    !e.IsRerollMinimum31 && e.Form == 0 &&
                    (version == HG ? !MethodK.IsLevelRand(e) : !MethodJ.IsLevelRand(e)));
            var pi = PersonalTable.HGSS[species];
            for (uint i = 0; i < 32; i++)
            {
                var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                uint seed = unchecked(0x9E3779B9u * i + 0x12345678u);
                // Existing Core's ordinary forward generator supplies a
                // known attainable frame; independent reverse must recover
                // the exact build without an unbounded exact random search.
                if (version == HG)
                    enc.SetRandomK(source, pi, EncounterCriteria.Unrestricted, seed);
                else
                    enc.SetRandomJ(source, pi, EncounterCriteria.Unrestricted, seed);
                source.RefreshAbility((int)(source.PID & 1));
                source.RefreshChecksum();
                var sourceLa = new LegalityAnalysis(source);
                sourceLa.Valid.Should().BeTrue(sourceLa.Report());
                uint iv = source.IV32 & 0x3FFFFFFF;
                var request = EncounterCriteria.Unrestricted with
                {
                    Shiny = source.IsShiny ? Shiny.Always : Shiny.Never, Nature = source.Nature,
                    Gender = (Gender)source.Gender,
                    Ability = (source.PID & 1) == 0 ? AbilityPermission.OnlyFirst : AbilityPermission.OnlySecond,
                    IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                    IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                    IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
                };
                var candidate = APILegality.TryGenerateGen4GrassMethodJKExact(enc, trainer, request, out int states);
                candidate.Should().NotBeNull($"version {version} seed {seed:X8}");
                var pk = candidate!;
                pk.ID32.Should().Be(trainer.ID32);
                pk.IsShiny.Should().Be(source.IsShiny);
                pk.Gender.Should().Be(source.Gender);
                pk.Nature.Should().Be(source.Nature);
                (pk.PID & 1).Should().Be(source.PID & 1);
                (pk.IV32 & 0x3FFFFFFF).Should().Be(iv);
                MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
                var la = new LegalityAnalysis(pk);
                la.Valid.Should().BeTrue(la.Report());
                var matched = la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which;
                matched.Location.Should().Be(enc.Location);
                matched.Version.Should().Be(version);
                states.Should().BeInRange(1,6);
                maxStates = System.Math.Max(maxStates, states);
                total++;
                if (i == 0)
                {
                    var impossible = Enumerable.Range(0,25).Select(n => (Nature)n).First(n =>
                        APILegality.TryGenerateGen4GrassMethodJKExact(enc, trainer, request with { Nature = n }, out _) is null);
                    APILegality.TryGenerateGen4GrassMethodJKExact(enc, trainer, request with { Nature = impossible }, out int exhausted).Should().BeNull();
                    exhausted.Should().BeInRange(1,6);
                    negatives++;
                }
            }
            System.Console.WriteLine($"Gen4 grass JK version={version} species={species} location={enc.Location} slot={enc.SlotNumber} level={enc.LevelMin}");
        }
        total.Should().Be(64);
        negatives.Should().Be(2);
        System.Console.WriteLine($"Gen4 grass JK exact total={total} negative={negatives} maxStates={maxStates} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
    }

    [Fact]
    public static void Gen4GrassMethodJKCompetitiveAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var watch = Stopwatch.StartNew();
        int positive = 0, rejected = 0, optimum = 0, misses = 0, maxPatterns = 0, maxStates = 0;
        foreach (var version in new[] { Pt, HG })
        {
            ushort species = version == Pt ? (ushort)399 : (ushort)16;
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
            var enc = EncounterMovesetGenerator.GenerateEncounters(search, trainer, System.ReadOnlyMemory<ushort>.Empty, version)
                .OfType<EncounterSlot4>()
                .First(e => e.Type == SlotType4.Grass && e.LevelMin == e.LevelMax && e.FixedBall == Ball.None &&
                    !e.IsRerollMinimum31 && e.Form == 0 &&
                    (version == HG ? !MethodK.IsLevelRand(e) : !MethodJ.IsLevelRand(e)));
            var pi = PersonalTable.HGSS[species];
            for (uint i = 0; i < 16; i++)
            {
                var source = enc.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
                uint seed = unchecked(0x9E3779B9u * i + 0x12345678u);
                if (version == HG)
                    enc.SetRandomK(source, pi, EncounterCriteria.Unrestricted, seed);
                else
                    enc.SetRandomJ(source, pi, EncounterCriteria.Unrestricted, seed);
                uint iv = source.IV32 & 0x3FFFFFFF;
                int hp = HiddenPower.GetType(iv);
                // Synthetic test identities deliberately make the same known
                // raw PID shiny or nonshiny; the solver must retain each ID.
                foreach (bool shiny in new[] { false, true })
                {
                    const ushort tid = 12345;
                    ushort sid = (ushort)(tid ^ (source.PID >> 16) ^ (source.PID & 0xFFFF) ^ (shiny ? 0u : 8u));
                    var identity = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = tid, SID16 = sid };
                    var request = EncounterCriteria.Unrestricted with
                    {
                        Shiny = shiny ? Shiny.Always : Shiny.Never, Nature = source.Nature,
                        Gender = (Gender)source.Gender,
                        Ability = (source.PID & 1) == 0 ? AbilityPermission.OnlyFirst : AbilityPermission.OnlySecond,
                        HiddenPowerType = (sbyte)hp,
                        IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                        IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                        IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
                    };
                    var result = APILegality.TryGenerateGen4GrassMethodJKExact(enc, identity, request, out int states);
                    result.Should().NotBeNull($"version {version} seed {seed:X8} shiny {shiny}");
                    var pk = result!;
                    pk.ID32.Should().Be(identity.ID32);
                    pk.IsShiny.Should().Be(shiny);
                    pk.Nature.Should().Be(source.Nature);
                    pk.Gender.Should().Be(source.Gender);
                    (pk.PID & 1).Should().Be(source.PID & 1);
                    (pk.IV32 & 0x3FFFFFFF).Should().Be(iv);
                    HiddenPower.GetType(pk.IV32).Should().Be(hp);
                    MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
                    var la = new LegalityAnalysis(pk);
                    la.Valid.Should().BeTrue(la.Report());
                    la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which.Location.Should().Be(enc.Location);
                    states.Should().BeInRange(1,6);
                    positive++;
                    APILegality.TryGenerateGen4GrassMethodJKExact(enc, identity,
                        request with { HiddenPowerType = (sbyte)((hp + 1) % 16) }, out int exhausted).Should().BeNull();
                    exhausted.Should().BeInRange(1,6);
                    rejected++;
                }
            }
            int versionFound = 0, versionMiss = 0;
            for (int mask = 0; mask < 4; mask++)
            for (int n = 0; n < 25; n++)
            {
                var request = EncounterCriteria.Unrestricted with
                {
                    Shiny = Shiny.Never, Nature = (Nature)n,
                    IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
                    IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31),
                    IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
                };
                // Exhaustively score the same bounded domain in a different
                // order (stat first, value second). This is an ordering
                // oracle using the already tested exact helper, not an
                // independent proof of the underlying Core frame algorithm.
                int expected = Score(APILegality.TryGenerateGen4GrassMethodJKExact(enc, trainer, request, out _));
                for (int stat = 0; stat < 6; stat++)
                {
                    if (stat == 1 && request.IV_ATK == 0 || stat == 3 && request.IV_SPE == 0)
                        continue;
                    for (sbyte v = 0; v < 31; v++)
                    {
                        var probe = stat switch
                        {
                            0 => request with { IV_HP = v }, 1 => request with { IV_ATK = v },
                            2 => request with { IV_DEF = v }, 3 => request with { IV_SPE = v },
                            4 => request with { IV_SPA = v }, _ => request with { IV_SPD = v },
                        };
                        expected = System.Math.Max(expected, Score(APILegality.TryGenerateGen4GrassMethodJKExact(enc, trainer, probe, out _)));
                    }
                }
                var candidate = APILegality.TryGenerateGen4GrassMethodJKBestNonshiny(enc, trainer, request, out int patterns, out int searched);
                Score(candidate).Should().Be(expected, $"version {version}, mask {mask}, nature {(Nature)n}");
                patterns.Should().BeInRange(1, mask == 0 ? 187 : mask == 3 ? 125 : 156);
                searched.Should().BeInRange(0, patterns * 6);
                maxPatterns = System.Math.Max(maxPatterns, patterns);
                maxStates = System.Math.Max(maxStates, searched);
                if (candidate is null)
                {
                    misses++;
                    versionMiss++;
                    continue;
                }
                candidate.ID32.Should().Be(trainer.ID32);
                candidate.IsShiny.Should().BeFalse();
                candidate.Nature.Should().Be((Nature)n);
                if ((mask & 1) != 0) candidate.IV_ATK.Should().Be(0);
                if ((mask & 2) != 0) candidate.IV_SPE.Should().Be(0);
                var la = new LegalityAnalysis(candidate);
                la.Valid.Should().BeTrue(la.Report());
                la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which.Location.Should().Be(enc.Location);
                optimum++;
                versionFound++;
            }
            versionFound.Should().BeGreaterThan(0);
            System.Console.WriteLine($"Gen4 grass JK competitive version={version} found={versionFound} boundedMiss={versionMiss}");
        }
        positive.Should().Be(64);
        rejected.Should().Be(64);
        (optimum + misses).Should().Be(200);
        System.Console.WriteLine($"Gen4 grass JK competitive exact={positive} rejected={rejected} optimum={optimum} boundedMiss={misses} maxPatterns={maxPatterns} maxStates={maxStates} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");

        static int Score(PK4? pk)
        {
            if (pk is null) return -1;
            int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
            return ivs.Count(x => x == 31) * 256 + ivs.Sum();
        }
    }

    [Fact]
    public static void Gen4GrassMethodJKFixedIdentityShinyAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var watch = Stopwatch.StartNew();
        int total = 0, found = 0, misses = 0, maxStates = 0;
        foreach (var version in new[] { Pt, HG })
        {
            ushort species = version == Pt ? (ushort)399 : (ushort)16;
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
            var enc = EncounterMovesetGenerator.GenerateEncounters(search, trainer, System.ReadOnlyMemory<ushort>.Empty, version)
                .OfType<EncounterSlot4>()
                .First(e => e.Type == SlotType4.Grass && e.LevelMin == e.LevelMax && e.FixedBall == Ball.None &&
                    !e.IsRerollMinimum31 && e.Form == 0 &&
                    (version == HG ? !MethodK.IsLevelRand(e) : !MethodJ.IsLevelRand(e)));
            foreach (var nature in new[] { Nature.Modest, Nature.Timid })
            for (int mask = 0; mask < 4; mask++)
            {
                var target = EncounterCriteria.Unrestricted with
                {
                    Shiny = Shiny.Always, Nature = nature,
                    IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
                    IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31),
                    IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
                };
                var candidate = APILegality.TryGenerateGen4GrassMethodJKBestShiny(enc, trainer, target, out int keys, out int states);
                keys.Should().Be(524288);
                states.Should().BeGreaterThan(0);
                maxStates = System.Math.Max(maxStates, states);

                // Ordering oracle: enumerate IV vectors without encounter
                // frame pruning, then try them in descending score order.
                // Shares pinned reversal and exact legality, not independent
                // evidence for the native J/K frame implementation.
                var raw = new HashSet<uint>();
                uint xor = (uint)(trainer.TID16 ^ trainer.SID16);
                var seeds = new uint[LCRNG.MaxCountSeedsIV];
                for (uint low = 0; low < 65536; low++)
                for (uint x = 0; x < 8; x++)
                {
                    uint high = low ^ xor ^ x;
                    uint pid = (high << 16) | low;
                    if (pid % 25 != (uint)nature)
                        continue;
                    int count = LCRNGReversal.GetSeeds(seeds, low << 16, high << 16);
                    for (int i = 0; i < count; i++)
                    {
                        uint state = seeds[i];
                        if (ClassicEraRNG.GetSequentialPID(ref state) != pid)
                            continue;
                        uint iv = ClassicEraRNG.GetSequentialIVs(ref state);
                        if ((mask & 1) != 0 && ((iv >> 5) & 31) != 0 ||
                            (mask & 2) != 0 && ((iv >> 15) & 31) != 0)
                            continue;
                        raw.Add(iv);
                    }
                }
                int expected = -1;
                foreach (uint iv in raw.OrderByDescending(Score))
                {
                    var request = target with
                    {
                        IV_HP = (sbyte)(iv & 31), IV_ATK = (sbyte)((iv >> 5) & 31),
                        IV_DEF = (sbyte)((iv >> 10) & 31), IV_SPE = (sbyte)((iv >> 15) & 31),
                        IV_SPA = (sbyte)((iv >> 20) & 31), IV_SPD = (sbyte)((iv >> 25) & 31),
                    };
                    var pk = APILegality.TryGenerateGen4GrassMethodJKExact(enc, trainer, request, out _);
                    if (pk is null)
                        continue;
                    expected = Score(iv);
                    break;
                }
                (candidate is null ? -1 : Score(candidate.IV32)).Should().Be(expected, $"version {version} nature {nature} mask {mask}");
                total++;
                if (candidate is null)
                {
                    misses++;
                    System.Console.WriteLine($"Gen4 grass JK fixed shiny version={version} nature={nature} mask={mask} noLegalFrame raw={raw.Count}");
                    continue;
                }
                candidate.ID32.Should().Be(trainer.ID32);
                candidate.IsShiny.Should().BeTrue();
                candidate.Nature.Should().Be(nature);
                if ((mask & 1) != 0) candidate.IV_ATK.Should().Be(0);
                if ((mask & 2) != 0) candidate.IV_SPE.Should().Be(0);
                MethodFinder.Analyze(candidate).Type.Should().Be(PIDType.Method_1);
                var la = new LegalityAnalysis(candidate);
                la.Valid.Should().BeTrue(la.Report());
                la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which.Location.Should().Be(enc.Location);
                found++;
                System.Console.WriteLine($"Gen4 grass JK fixed shiny version={version} nature={nature} mask={mask} score={expected} raw={raw.Count} states={states}");
            }
        }
        total.Should().Be(16);
        found.Should().BeGreaterThan(0);
        (found + misses).Should().Be(total);
        System.Console.WriteLine($"Gen4 grass JK fixed shiny total={total} found={found} misses={misses} maxStates={maxStates} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");

        static int Score(uint iv)
        {
            int score = 0;
            for (int stat = 0; stat < 6; stat++)
            {
                int value = (int)((iv >> (stat * 5)) & 31);
                score += value + (value == 31 ? 256 : 0);
            }
            return score;
        }
    }

    [Fact]
    public static void Gen4GrassMethodJKShinyIndexAudit()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var watch = Stopwatch.StartNew();
        int total = 0, hits = 0, scanned = 0, maxVectors = 0;
        int[][] expected =
        [
            [936,621,621,337,936,629,643,332],
            [936,617,617,337,936,629,643,332],
        ];
        var target = EncounterCriteria.Unrestricted with
        {
            Shiny = Shiny.Always, Nature = Nature.Modest,
            IV_HP = 31, IV_ATK = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31, IV_SPE = 31,
        };
        int game = 0;
        foreach (var version in new[] { Pt, HG })
        {
            ushort species = version == Pt ? (ushort)399 : (ushort)16;
            var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 54321 };
            var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
            var enc = EncounterMovesetGenerator.GenerateEncounters(search, trainer, System.ReadOnlyMemory<ushort>.Empty, version)
                .OfType<EncounterSlot4>()
                .First(e => e.Type == SlotType4.Grass && e.LevelMin == e.LevelMax && e.FixedBall == Ball.None &&
                    !e.IsRerollMinimum31 && e.Form == 0 &&
                    (version == HG ? !MethodK.IsLevelRand(e) : !MethodJ.IsLevelRand(e)));
            var other = new SimpleTrainerInfo(version) { OT = "ALMUT", TID16 = 12345, SID16 = 12345 };
            if (game == 0)
            {
                // Start from empty state, then preload the other XOR.
                APILegality.ClearGen4WildShinyIndexCacheForAudit();
                APILegality.TryGenerateGen4GrassMethodJKBestShinyIndexed(enc, other, target, out bool preloadedHit, out int preloadedKeys, out _);
                preloadedHit.Should().BeFalse();
                preloadedKeys.Should().Be(524288);
                watch.Restart();
            }
            int row = 0;
            foreach (var nature in new[] { Nature.Modest, Nature.Timid })
            for (int mask = 0; mask < 4; mask++)
            {
                var request = target with
                {
                    Nature = nature,
                    IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31),
                    IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
                };
                var pk = APILegality.TryGenerateGen4GrassMethodJKBestShinyIndexed(enc, trainer, request,
                    out bool hit, out int keys, out int vectors);
                pk.Should().NotBeNull();
                hit.Should().Be(total != 0);
                keys.Should().Be(total == 0 ? 524288 : 0);
                Score(pk).Should().Be(expected[game][row++]);
                Verify(pk!, trainer, enc, request);
                vectors.Should().BeGreaterThan(0);
                if (hit) hits++;
                scanned += keys;
                maxVectors = System.Math.Max(maxVectors, vectors);
                total++;
            }
            var sameXor = new SimpleTrainerInfo(version)
            {
                OT = "ALMUT2", TID16 = 22222, SID16 = (ushort)(22222 ^ 12345 ^ 54321),
            };
            var reused = APILegality.TryGenerateGen4GrassMethodJKBestShinyIndexed(enc, sameXor, target,
                out bool reusedHit, out int reusedKeys, out _);
            reused.Should().NotBeNull();
            reusedHit.Should().BeTrue();
            reusedKeys.Should().Be(0);
            Score(reused).Should().Be(expected[game][0]);
            Verify(reused!, sameXor, enc, target);
            // Explicit constraints must be checked afresh, not inferred
            // from a raw cache entry. Compare to the full scan reference.
            var constrained = target with { Gender = Gender.Female, Ability = AbilityPermission.OnlySecond, HiddenPowerType = 8 };
            var filtered = APILegality.TryGenerateGen4GrassMethodJKBestShinyIndexed(enc, trainer, constrained,
                out bool filteredHit, out int filteredKeys, out _);
            filteredHit.Should().BeTrue();
            filteredKeys.Should().Be(0);
            var reference = APILegality.TryGenerateGen4GrassMethodJKBestShiny(enc, trainer, constrained, out _, out _);
            Score(filtered).Should().Be(Score(reference));
            if (filtered is not null)
                Verify(filtered, trainer, enc, constrained);
            if (game == 1)
            {
                var changed = APILegality.TryGenerateGen4GrassMethodJKBestShinyIndexed(enc, other, target,
                    out bool changedHit, out int changedKeys, out _);
                changedHit.Should().BeTrue();
                changedKeys.Should().Be(0);
                var changedReference = APILegality.TryGenerateGen4GrassMethodJKBestShiny(enc, other, target, out _, out _);
                Score(changed).Should().Be(Score(changedReference));
                if (changed is not null)
                    Verify(changed, other, enc, target);
            }
            game++;
        }
        total.Should().Be(16);
        hits.Should().Be(15);
        scanned.Should().Be(524288);
        System.Console.WriteLine($"Gen4 grass JK shiny index total={total} hits={hits} keys={scanned} maxVectors={maxVectors} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");

        static int Score(PK4? pk)
        {
            if (pk is null) return -1;
            int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
            return ivs.Count(x => x == 31) * 256 + ivs.Sum();
        }
        static void Verify(PK4 pk, ITrainerInfo trainer, EncounterSlot4 enc, EncounterCriteria criteria)
        {
            pk.ID32.Should().Be(trainer.ID32);
            pk.IsShiny.Should().BeTrue();
            pk.Nature.Should().Be(criteria.Nature);
            if (criteria.IV_ATK == 0) pk.IV_ATK.Should().Be(0);
            if (criteria.IV_SPE == 0) pk.IV_SPE.Should().Be(0);
            if (criteria.IsSpecifiedGender()) criteria.IsSatisfiedGender(pk.Gender).Should().BeTrue();
            if (criteria.IsSpecifiedAbility()) criteria.IsSatisfiedAbility((int)(pk.PID & 1)).Should().BeTrue();
            if (criteria.IsSpecifiedHiddenPower()) criteria.IsSatisfiedHiddenPower(pk.IV32).Should().BeTrue();
            MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
            var la = new LegalityAnalysis(pk);
            la.Valid.Should().BeTrue(la.Report());
            la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which.Location.Should().Be(enc.Location);
        }
    }

    [Theory]
    [InlineData(B, 504, false, 0)]
    [InlineData(B, 504, false, 1)]
    [InlineData(B, 504, false, 2)]
    [InlineData(B, 504, false, 3)]
    [InlineData(B, 504, true, 0)]
    [InlineData(B, 504, true, 1)]
    [InlineData(B, 504, true, 2)]
    [InlineData(B, 504, true, 3)]
    [InlineData(B, 506, false, 0)]
    [InlineData(B, 506, false, 1)]
    [InlineData(B, 506, false, 2)]
    [InlineData(B, 506, false, 3)]
    [InlineData(B, 506, true, 0)]
    [InlineData(B, 506, true, 1)]
    [InlineData(B, 506, true, 2)]
    [InlineData(B, 506, true, 3)]
    [InlineData(W, 504, false, 0)]
    [InlineData(W, 504, false, 1)]
    [InlineData(W, 504, false, 2)]
    [InlineData(W, 504, false, 3)]
    [InlineData(W, 504, true, 0)]
    [InlineData(W, 504, true, 1)]
    [InlineData(W, 504, true, 2)]
    [InlineData(W, 504, true, 3)]
    [InlineData(W, 506, false, 0)]
    [InlineData(W, 506, false, 1)]
    [InlineData(W, 506, false, 2)]
    [InlineData(W, 506, false, 3)]
    [InlineData(W, 506, true, 0)]
    [InlineData(W, 506, true, 1)]
    [InlineData(W, 506, true, 2)]
    [InlineData(W, 506, true, 3)]
    [InlineData(B2, 504, false, 0)]
    [InlineData(B2, 504, false, 1)]
    [InlineData(B2, 504, false, 2)]
    [InlineData(B2, 504, false, 3)]
    [InlineData(B2, 504, true, 0)]
    [InlineData(B2, 504, true, 1)]
    [InlineData(B2, 504, true, 2)]
    [InlineData(B2, 504, true, 3)]
    [InlineData(B2, 506, false, 0)]
    [InlineData(B2, 506, false, 1)]
    [InlineData(B2, 506, false, 2)]
    [InlineData(B2, 506, false, 3)]
    [InlineData(B2, 506, true, 0)]
    [InlineData(B2, 506, true, 1)]
    [InlineData(B2, 506, true, 2)]
    [InlineData(B2, 506, true, 3)]
    [InlineData(W2, 504, false, 0)]
    [InlineData(W2, 504, false, 1)]
    [InlineData(W2, 504, false, 2)]
    [InlineData(W2, 504, false, 3)]
    [InlineData(W2, 504, true, 0)]
    [InlineData(W2, 504, true, 1)]
    [InlineData(W2, 504, true, 2)]
    [InlineData(W2, 504, true, 3)]
    [InlineData(W2, 506, false, 0)]
    [InlineData(W2, 506, false, 1)]
    [InlineData(W2, 506, false, 2)]
    [InlineData(W2, 506, false, 3)]
    [InlineData(W2, 506, true, 0)]
    [InlineData(W2, 506, true, 1)]
    [InlineData(W2, 506, true, 2)]
    [InlineData(W2, 506, true, 3)]
    public static void Gen5OrdinaryWildPublicDispatch(GameVersion version, int speciesID, bool shiny, int mask)
    {
        void Trace(string stage)
        {
            string? file = System.Environment.GetEnvironmentVariable("GEN5_DISPATCH_TRACE");
            if (!string.IsNullOrWhiteSpace(file))
                System.IO.File.AppendAllText(file, $"{System.DateTime.UtcNow:O} Wild {version}/{speciesID}/{shiny}/{mask} {stage}{System.Environment.NewLine}");
        }
        Trace("enter");
        using var settings = APILegality.EnterSettingsScope();
        Trace("scope-acquired");
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        Trace("settings-ready");
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes;
        APILegality.GameVersionPriority = GameVersionPriorityType.PriorityOrder;
        APILegality.PriorityOrder = [version];
        Trace("blank-save-start");
        var sav = BlankSaveFile.Get(version, "ALMUT");
        Trace("blank-save-ready");
        sav.TID16 = 12345;
        sav.SID16 = 54321;
        RecentTrainerCache.SetRecentTrainer(sav);
        Trace("trainer-ready");
        APILegality.IsNativeGen5Destination(version, sav.Version).Should().BeTrue();
        ushort species = (ushort)speciesID;
        var enc = EncounterMovesetGenerator.GenerateEncounters(new PK5 { Species = species, Version = version, CurrentLevel = 100 },
            sav, System.ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterSlot5>()
            .First(e => e.Species == species && e.Version == version && APILegality.IsVerifiedGen5OrdinaryWildSlot(e));
        Trace("encounter-selected");
        var target = EncounterCriteria.Unrestricted with
        {
            Nature = Nature.Modest, Gender = Gender.Male, Shiny = shiny ? Shiny.Always : Shiny.Never, Mutations = 0,
            IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
            IV_ATK = (sbyte)((mask & 1) == 0 ? 31 : 0), IV_SPE = (sbyte)((mask & 2) == 0 ? 31 : 0),
            HiddenPowerType = 0,
        };
        APILegality.TryGetGen5OrdinaryWildOptimumIV(target, out uint iv).Should().BeTrue();
        string name = species == 504 ? "Patrat" : "Lillipup";
        string text = $"{name} (M)\nLevel: 100\nShiny: {(shiny ? "Yes" : "No")}\nModest Nature\nIVs: 31 HP / {target.IV_ATK} Atk / 31 Def / 31 SpA / 31 SpD / {target.IV_SPE} Spe\n- Hidden Power [Fighting]\n~=Location={enc.Location}\n~=LevelMin={enc.LevelMin}\n~=LevelMax={enc.LevelMax}";
        Trace("template-parse-start");
        var set = new RegenTemplate(new ShowdownSet(text), sav.Generation);
        Trace("template-parse-ready");
        set.HiddenPowerType.Should().Be((sbyte)0);
        var parsed = EncounterCriteria.GetCriteria(set, PersonalTable.B2W2[species], 0);
        APILegality.GetGen5OrdinaryWildOptimumCriteria(parsed).IV_HP.Should().Be((sbyte)31);
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.StrictRequestedIVs;
        APILegality.GetGen5OrdinaryWildOptimumCriteria(parsed).Should().Be(parsed);
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes;
        var audit = new System.Collections.Generic.List<string>();
        PKM result;
        LegalizationResult status;
        APILegality.Gen5WildDispatchAudit.Value = line => { audit.Add(line); Trace(line); System.Console.WriteLine(line); };
        try
        {
            Trace("blank-entity-start");
            var blank = EntityBlank.GetBlank(sav);
            Trace($"blank-entity-ready species={blank.Species} ratio={blank.PersonalInfo.Gender} requestedGender={set.Gender} targetRatio={PersonalTable.B2W2[species].Gender}");
            set.Gender.Should().Be((byte)0);
            Trace("dispatch-start");
            result = sav.GetLegalFromTemplate(blank, set, out status, enc, sav, rejectFixedTrainer: true);
        }
        finally { APILegality.Gen5WildDispatchAudit.Value = null; }
        Trace($"dispatch-returned {status}");
        set.Gender.Should().Be((byte)0, "initial gender normalization must use the requested species, not blank personal data");
        status.Should().Be(LegalizationResult.Regenerated, $"{text}\n{string.Join("\n", audit)}\n{new LegalityAnalysis(result).Report()}");
        var pk = result.Should().BeOfType<PK5>().Which;
        pk.ID32.Should().Be(sav.ID32);
        pk.IsShiny.Should().Be(shiny);
        pk.Nature.Should().Be(Nature.Modest);
        pk.Gender.Should().Be((byte)0);
        (pk.IV32 & 0x3FFFFFFF).Should().Be(iv);
        MonochromeRNG.GetBitXor(pk, pk.PID).Should().Be(0u);
        var la = new LegalityAnalysis(pk);
        la.Valid.Should().BeTrue(la.Report());
        var matched = la.EncounterOriginal.Should().BeOfType<EncounterSlot5>().Which;
        matched.Version.Should().Be(version);
        matched.Location.Should().Be(enc.Location);
        matched.Type.Should().Be(enc.Type);
        audit.Any(x => x.Contains("Gen5 wild accepted valid=True")).Should().BeTrue("native optimized route must actually be accepted");
        System.Console.WriteLine($"Gen5 wild public version={version} species={species} shiny={shiny} mask={mask} iv={iv:X8}");
    }

    [Theory]
    [InlineData(B, 590, false, 0)]
    [InlineData(B, 590, false, 1)]
    [InlineData(B, 590, false, 2)]
    [InlineData(B, 590, false, 3)]
    [InlineData(B, 590, true, 0)]
    [InlineData(B, 590, true, 1)]
    [InlineData(B, 590, true, 2)]
    [InlineData(B, 590, true, 3)]
    [InlineData(B, 591, false, 0)]
    [InlineData(B, 591, false, 1)]
    [InlineData(B, 591, false, 2)]
    [InlineData(B, 591, false, 3)]
    [InlineData(B, 591, true, 0)]
    [InlineData(B, 591, true, 1)]
    [InlineData(B, 591, true, 2)]
    [InlineData(B, 591, true, 3)]
    [InlineData(B, 637, false, 0)]
    [InlineData(B, 637, false, 1)]
    [InlineData(B, 637, false, 2)]
    [InlineData(B, 637, false, 3)]
    [InlineData(B, 637, true, 0)]
    [InlineData(B, 637, true, 1)]
    [InlineData(B, 637, true, 2)]
    [InlineData(B, 637, true, 3)]
    [InlineData(W, 590, false, 0)]
    [InlineData(W, 590, false, 1)]
    [InlineData(W, 590, false, 2)]
    [InlineData(W, 590, false, 3)]
    [InlineData(W, 590, true, 0)]
    [InlineData(W, 590, true, 1)]
    [InlineData(W, 590, true, 2)]
    [InlineData(W, 590, true, 3)]
    [InlineData(W, 591, false, 0)]
    [InlineData(W, 591, false, 1)]
    [InlineData(W, 591, false, 2)]
    [InlineData(W, 591, false, 3)]
    [InlineData(W, 591, true, 0)]
    [InlineData(W, 591, true, 1)]
    [InlineData(W, 591, true, 2)]
    [InlineData(W, 591, true, 3)]
    [InlineData(W, 637, false, 0)]
    [InlineData(W, 637, false, 1)]
    [InlineData(W, 637, false, 2)]
    [InlineData(W, 637, false, 3)]
    [InlineData(W, 637, true, 0)]
    [InlineData(W, 637, true, 1)]
    [InlineData(W, 637, true, 2)]
    [InlineData(W, 637, true, 3)]
    [InlineData(B2, 590, false, 0)]
    [InlineData(B2, 590, false, 1)]
    [InlineData(B2, 590, false, 2)]
    [InlineData(B2, 590, false, 3)]
    [InlineData(B2, 590, true, 0)]
    [InlineData(B2, 590, true, 1)]
    [InlineData(B2, 590, true, 2)]
    [InlineData(B2, 590, true, 3)]
    [InlineData(B2, 591, false, 0)]
    [InlineData(B2, 591, false, 1)]
    [InlineData(B2, 591, false, 2)]
    [InlineData(B2, 591, false, 3)]
    [InlineData(B2, 591, true, 0)]
    [InlineData(B2, 591, true, 1)]
    [InlineData(B2, 591, true, 2)]
    [InlineData(B2, 591, true, 3)]
    [InlineData(B2, 637, false, 0)]
    [InlineData(B2, 637, false, 1)]
    [InlineData(B2, 637, false, 2)]
    [InlineData(B2, 637, false, 3)]
    [InlineData(B2, 637, true, 0)]
    [InlineData(B2, 637, true, 1)]
    [InlineData(B2, 637, true, 2)]
    [InlineData(B2, 637, true, 3)]
    [InlineData(W2, 590, false, 0)]
    [InlineData(W2, 590, false, 1)]
    [InlineData(W2, 590, false, 2)]
    [InlineData(W2, 590, false, 3)]
    [InlineData(W2, 590, true, 0)]
    [InlineData(W2, 590, true, 1)]
    [InlineData(W2, 590, true, 2)]
    [InlineData(W2, 590, true, 3)]
    [InlineData(W2, 591, false, 0)]
    [InlineData(W2, 591, false, 1)]
    [InlineData(W2, 591, false, 2)]
    [InlineData(W2, 591, false, 3)]
    [InlineData(W2, 591, true, 0)]
    [InlineData(W2, 591, true, 1)]
    [InlineData(W2, 591, true, 2)]
    [InlineData(W2, 591, true, 3)]
    [InlineData(W2, 637, false, 0)]
    [InlineData(W2, 637, false, 1)]
    [InlineData(W2, 637, false, 2)]
    [InlineData(W2, 637, false, 3)]
    [InlineData(W2, 637, true, 0)]
    [InlineData(W2, 637, true, 1)]
    [InlineData(W2, 637, true, 2)]
    [InlineData(W2, 637, true, 3)]
    public static void Gen5OrdinaryStaticPublicDispatch(GameVersion version, int speciesID, bool shiny, int mask)
    {
        void Trace(string stage)
        {
            string? file = System.Environment.GetEnvironmentVariable("GEN5_DISPATCH_TRACE");
            if (!string.IsNullOrWhiteSpace(file))
                System.IO.File.AppendAllText(file, $"{System.DateTime.UtcNow:O} Static {version}/{speciesID}/{shiny}/{mask} {stage}{System.Environment.NewLine}");
        }
        Trace("enter");
        using var settings = APILegality.EnterSettingsScope();
        Trace("scope-acquired");
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        Trace("settings-ready");
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes;
        APILegality.GameVersionPriority = GameVersionPriorityType.PriorityOrder;
        APILegality.PriorityOrder = [version];
        Trace("blank-save-start");
        var sav = BlankSaveFile.Get(version, "ALMUT");
        Trace("blank-save-ready");
        sav.TID16 = 12345;
        sav.SID16 = 54321;
        RecentTrainerCache.SetRecentTrainer(sav);
        Trace("trainer-ready");
        APILegality.IsNativeGen5Destination(version, sav.Version).Should().BeTrue();
        ushort species = (ushort)speciesID;
        bool sequel = version is GameVersion.B2 or GameVersion.W2;
        int location = species == 590 ? 19 : species == 591 ? sequel ? 24 : 23 : 35;
        var enc = EncounterMovesetGenerator.GenerateEncounters(new PK5 { Species = species, Version = version, CurrentLevel = 100 },
            sav, System.ReadOnlyMemory<ushort>.Empty, version).OfType<EncounterStatic5>()
            .First(e => e.Species == species && e.Form == 0 && e.Location == location &&
                e.IsWildCorrelationPID && !e.IsEgg && !e.IsRoaming &&
                e.FixedBall == Ball.None && e.Gender == FixedGenderUtil.GenderRandom &&
                e.Ability == AbilityPermission.Any12);
        Trace("encounter-selected");
        var target = EncounterCriteria.Unrestricted with
        {
            Nature = Nature.Modest, Gender = Gender.Male, Shiny = shiny ? Shiny.Always : Shiny.Never, Mutations = 0,
            IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
            IV_ATK = (sbyte)((mask & 1) == 0 ? 31 : 0), IV_SPE = (sbyte)((mask & 2) == 0 ? 31 : 0),
            HiddenPowerType = 0,
        };
        APILegality.TryGetGen5OrdinaryWildOptimumIV(target, out uint iv).Should().BeTrue();
        string name = species == 590 ? "Foongus" : species == 591 ? "Amoonguss" : "Volcarona";
        string text = $"{name} (M)\nLevel: 100\nShiny: {(shiny ? "Yes" : "No")}\nModest Nature\nIVs: 31 HP / {target.IV_ATK} Atk / 31 Def / 31 SpA / 31 SpD / {target.IV_SPE} Spe\n- Hidden Power [Fighting]\n~=Location={enc.Location}\n~=Level={enc.Level}";
        Trace("template-parse-start");
        var set = new RegenTemplate(new ShowdownSet(text), sav.Generation);
        Trace("template-parse-ready");
        set.HiddenPowerType.Should().Be((sbyte)0);
        var parsed = EncounterCriteria.GetCriteria(set, PersonalTable.B2W2[species], 0);
        APILegality.GetGen5OrdinaryWildOptimumCriteria(parsed).IV_HP.Should().Be((sbyte)31);
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.StrictRequestedIVs;
        APILegality.GetGen5OrdinaryWildOptimumCriteria(parsed).Should().Be(parsed);
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes;
        var audit = new System.Collections.Generic.List<string>();
        PKM result;
        LegalizationResult status;
        APILegality.Gen5WildDispatchAudit.Value = line => { audit.Add(line); Trace(line); System.Console.WriteLine(line); };
        try
        {
            Trace("blank-entity-start");
            var blank = EntityBlank.GetBlank(sav);
            Trace($"blank-entity-ready species={blank.Species} ratio={blank.PersonalInfo.Gender} requestedGender={set.Gender} targetRatio={PersonalTable.B2W2[species].Gender}");
            set.Gender.Should().Be((byte)0);
            Trace("dispatch-start");
            result = sav.GetLegalFromTemplate(blank, set, out status, enc, sav, rejectFixedTrainer: true);
        }
        finally { APILegality.Gen5WildDispatchAudit.Value = null; }
        Trace($"dispatch-returned {status}");
        set.Gender.Should().Be((byte)0, "initial gender normalization must use the requested species, not blank personal data");
        status.Should().Be(LegalizationResult.Regenerated, $"{text}\n{string.Join("\n", audit)}\n{new LegalityAnalysis(result).Report()}");
        var pk = result.Should().BeOfType<PK5>().Which;
        pk.ID32.Should().Be(sav.ID32);
        pk.IsShiny.Should().Be(shiny);
        pk.Nature.Should().Be(Nature.Modest);
        pk.Gender.Should().Be((byte)0);
        (pk.IV32 & 0x3FFFFFFF).Should().Be(iv);
        MonochromeRNG.GetBitXor(pk, pk.PID).Should().Be(0u);
        var la = new LegalityAnalysis(pk);
        la.Valid.Should().BeTrue(la.Report());
        var matched = la.EncounterOriginal.Should().BeOfType<EncounterStatic5>().Which;
        pk.Version.Should().Be(version);
        matched.Location.Should().Be(enc.Location);
        matched.Level.Should().Be(enc.Level);
        matched.IsWildCorrelationPID.Should().BeTrue();
        audit.Any(x => x.Contains("Gen5 static accepted valid=True")).Should().BeTrue("native optimized route must actually be accepted");
        System.Console.WriteLine($"Gen5 static public version={version} species={species} shiny={shiny} mask={mask} iv={iv:X8}");
    }

    [Theory]
    [InlineData(D, SlotType4.Grass, 0, 0, false)]
    [InlineData(D, SlotType4.Grass, 0, 0, true)]
    [InlineData(D, SlotType4.Grass, 1, 0, false)]
    [InlineData(D, SlotType4.Grass, 1, 0, true)]
    [InlineData(D, SlotType4.Grass, 2, 3, false)]
    [InlineData(D, SlotType4.Grass, 2, 3, true)]
    [InlineData(D, SlotType4.Grass, 3, 0, false)]
    [InlineData(D, SlotType4.Grass, 3, 0, true)]
    [InlineData(D, SlotType4.Grass, 3, 1, false)]
    [InlineData(D, SlotType4.Grass, 3, 1, true)]
    [InlineData(D, SlotType4.Surf, 0, 0, false)]
    [InlineData(D, SlotType4.Surf, 0, 0, true)]
    [InlineData(D, SlotType4.Surf, 1, 0, false)]
    [InlineData(D, SlotType4.Surf, 1, 0, true)]
    [InlineData(D, SlotType4.Surf, 2, 3, false)]
    [InlineData(D, SlotType4.Surf, 2, 3, true)]
    [InlineData(D, SlotType4.Surf, 3, 0, false)]
    [InlineData(D, SlotType4.Surf, 3, 0, true)]
    [InlineData(D, SlotType4.Surf, 3, 1, false)]
    [InlineData(D, SlotType4.Surf, 3, 1, true)]
    [InlineData(P, SlotType4.Grass, 0, 0, false)]
    [InlineData(P, SlotType4.Grass, 0, 0, true)]
    [InlineData(P, SlotType4.Grass, 1, 0, false)]
    [InlineData(P, SlotType4.Grass, 1, 0, true)]
    [InlineData(P, SlotType4.Grass, 2, 3, false)]
    [InlineData(P, SlotType4.Grass, 2, 3, true)]
    [InlineData(P, SlotType4.Grass, 3, 0, false)]
    [InlineData(P, SlotType4.Grass, 3, 0, true)]
    [InlineData(P, SlotType4.Grass, 3, 1, false)]
    [InlineData(P, SlotType4.Grass, 3, 1, true)]
    [InlineData(P, SlotType4.Surf, 0, 0, false)]
    [InlineData(P, SlotType4.Surf, 0, 0, true)]
    [InlineData(P, SlotType4.Surf, 1, 0, false)]
    [InlineData(P, SlotType4.Surf, 1, 0, true)]
    [InlineData(P, SlotType4.Surf, 2, 3, false)]
    [InlineData(P, SlotType4.Surf, 2, 3, true)]
    [InlineData(P, SlotType4.Surf, 3, 0, false)]
    [InlineData(P, SlotType4.Surf, 3, 0, true)]
    [InlineData(P, SlotType4.Surf, 3, 1, false)]
    [InlineData(P, SlotType4.Surf, 3, 1, true)]
    [InlineData(Pt, SlotType4.Grass, 0, 0, false)]
    [InlineData(Pt, SlotType4.Grass, 0, 0, true)]
    [InlineData(Pt, SlotType4.Grass, 1, 0, false)]
    [InlineData(Pt, SlotType4.Grass, 1, 0, true)]
    [InlineData(Pt, SlotType4.Grass, 2, 3, false)]
    [InlineData(Pt, SlotType4.Grass, 2, 3, true)]
    [InlineData(Pt, SlotType4.Grass, 3, 0, false)]
    [InlineData(Pt, SlotType4.Grass, 3, 0, true)]
    [InlineData(Pt, SlotType4.Grass, 3, 1, false)]
    [InlineData(Pt, SlotType4.Grass, 3, 1, true)]
    [InlineData(Pt, SlotType4.Surf, 0, 0, false)]
    [InlineData(Pt, SlotType4.Surf, 0, 0, true)]
    [InlineData(Pt, SlotType4.Surf, 1, 0, false)]
    [InlineData(Pt, SlotType4.Surf, 1, 0, true)]
    [InlineData(Pt, SlotType4.Surf, 2, 3, false)]
    [InlineData(Pt, SlotType4.Surf, 2, 3, true)]
    [InlineData(Pt, SlotType4.Surf, 3, 0, false)]
    [InlineData(Pt, SlotType4.Surf, 3, 0, true)]
    [InlineData(Pt, SlotType4.Surf, 3, 1, false)]
    [InlineData(Pt, SlotType4.Surf, 3, 1, true)]
    [InlineData(HG, SlotType4.Grass, 0, 0, false)]
    [InlineData(HG, SlotType4.Grass, 0, 0, true)]
    [InlineData(HG, SlotType4.Grass, 1, 0, false)]
    [InlineData(HG, SlotType4.Grass, 1, 0, true)]
    [InlineData(HG, SlotType4.Grass, 2, 3, false)]
    [InlineData(HG, SlotType4.Grass, 2, 3, true)]
    [InlineData(HG, SlotType4.Grass, 3, 0, false)]
    [InlineData(HG, SlotType4.Grass, 3, 0, true)]
    [InlineData(HG, SlotType4.Grass, 3, 1, false)]
    [InlineData(HG, SlotType4.Grass, 3, 1, true)]
    [InlineData(HG, SlotType4.Surf, 0, 0, false)]
    [InlineData(HG, SlotType4.Surf, 0, 0, true)]
    [InlineData(HG, SlotType4.Surf, 1, 0, false)]
    [InlineData(HG, SlotType4.Surf, 1, 0, true)]
    [InlineData(HG, SlotType4.Surf, 2, 3, false)]
    [InlineData(HG, SlotType4.Surf, 2, 3, true)]
    [InlineData(HG, SlotType4.Surf, 3, 0, false)]
    [InlineData(HG, SlotType4.Surf, 3, 0, true)]
    [InlineData(HG, SlotType4.Surf, 3, 1, false)]
    [InlineData(HG, SlotType4.Surf, 3, 1, true)]
    [InlineData(SS, SlotType4.Grass, 0, 0, false)]
    [InlineData(SS, SlotType4.Grass, 0, 0, true)]
    [InlineData(SS, SlotType4.Grass, 1, 0, false)]
    [InlineData(SS, SlotType4.Grass, 1, 0, true)]
    [InlineData(SS, SlotType4.Grass, 2, 3, false)]
    [InlineData(SS, SlotType4.Grass, 2, 3, true)]
    [InlineData(SS, SlotType4.Grass, 3, 0, false)]
    [InlineData(SS, SlotType4.Grass, 3, 0, true)]
    [InlineData(SS, SlotType4.Grass, 3, 1, false)]
    [InlineData(SS, SlotType4.Grass, 3, 1, true)]
    [InlineData(SS, SlotType4.Surf, 0, 0, false)]
    [InlineData(SS, SlotType4.Surf, 0, 0, true)]
    [InlineData(SS, SlotType4.Surf, 1, 0, false)]
    [InlineData(SS, SlotType4.Surf, 1, 0, true)]
    [InlineData(SS, SlotType4.Surf, 2, 3, false)]
    [InlineData(SS, SlotType4.Surf, 2, 3, true)]
    [InlineData(SS, SlotType4.Surf, 3, 0, false)]
    [InlineData(SS, SlotType4.Surf, 3, 0, true)]
    [InlineData(SS, SlotType4.Surf, 3, 1, false)]
    [InlineData(SS, SlotType4.Surf, 3, 1, true)]
    [InlineData(D, SlotType4.Super_Rod, 0, 0, false)]
    [InlineData(D, SlotType4.Super_Rod, 0, 0, true)]
    [InlineData(D, SlotType4.Super_Rod, 1, 0, false)]
    [InlineData(D, SlotType4.Super_Rod, 1, 0, true)]
    [InlineData(D, SlotType4.Super_Rod, 2, 3, false)]
    [InlineData(D, SlotType4.Super_Rod, 2, 3, true)]
    [InlineData(D, SlotType4.Super_Rod, 3, 0, false)]
    [InlineData(D, SlotType4.Super_Rod, 3, 0, true)]
    [InlineData(D, SlotType4.Super_Rod, 3, 1, false)]
    [InlineData(D, SlotType4.Super_Rod, 3, 1, true)]
    [InlineData(P, SlotType4.Super_Rod, 0, 0, false)]
    [InlineData(P, SlotType4.Super_Rod, 0, 0, true)]
    [InlineData(P, SlotType4.Super_Rod, 1, 0, false)]
    [InlineData(P, SlotType4.Super_Rod, 1, 0, true)]
    [InlineData(P, SlotType4.Super_Rod, 2, 3, false)]
    [InlineData(P, SlotType4.Super_Rod, 2, 3, true)]
    [InlineData(P, SlotType4.Super_Rod, 3, 0, false)]
    [InlineData(P, SlotType4.Super_Rod, 3, 0, true)]
    [InlineData(P, SlotType4.Super_Rod, 3, 1, false)]
    [InlineData(P, SlotType4.Super_Rod, 3, 1, true)]
    public static void Gen4WildHiddenPowerPublicDispatch(GameVersion version, SlotType4 kind, int mask, int hp, bool shiny)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes;
        APILegality.GameVersionPriority = GameVersionPriorityType.PriorityOrder;
        APILegality.PriorityOrder = [version];
        var sav = BlankSaveFile.Get(version, "ALMUT");
        sav.TID16 = 12345;
        sav.SID16 = 54321;
        RecentTrainerCache.SetRecentTrainer(sav);
        bool hgss = version is HG or SS;
        ushort species = kind == SlotType4.Grass ? (hgss ? (ushort)16 : (ushort)399) :
            kind == SlotType4.Surf ? (ushort)72 : (ushort)120;
        var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
        var enc = EncounterMovesetGenerator.GenerateEncounters(search, sav, System.ReadOnlyMemory<ushort>.Empty, version)
            .OfType<EncounterSlot4>().First(e => e.Species == species && e.Version == version && e.Type == kind &&
                e.FixedBall == Ball.None && !e.IsRerollMinimum31 && e.Form == 0 &&
                (kind == SlotType4.Grass
                    ? e.Location == (hgss ? 149 : 16) && e.SlotNumber == (hgss ? 0 : 1) && e.LevelMin == 2 && e.LevelMax == 2
                    : kind == SlotType4.Surf
                        ? e.Location == (hgss ? 126 : 7) && e.SlotNumber == 0 && e.LevelMin < e.LevelMax
                        : APILegality.IsVerifiedGen4FishingSlot(e)));
        var target = EncounterCriteria.Unrestricted with
        {
            Shiny = shiny ? Shiny.Always : Shiny.Never, Nature = Nature.Modest, Gender = species == 120 ? Gender.Genderless : Gender.Male,
            IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
            IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31), IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
            HiddenPowerType = (sbyte)hp, Mutations = 0,
        };
        PK4? reference = null;
        // A fixed trainer can have no shiny frame for a particular native
        // slot. Choose a deterministic identity with a proven solution for
        // this positive dispatch test; full-domain audits cover misses.
        int identityAttempts = 0;
        foreach (ushort sid in new ushort[] { 54321, 0, 12345, 65535, 52006, 11111, 22222, 33333 })
        {
            sav.SID16 = sid;
            identityAttempts++;
            reference = !shiny
                ? APILegality.TryGenerateGen4WildBestNonshinyFourDeficit(enc, sav, target, out _, out _)
                : kind switch
                {
                    SlotType4.Grass => APILegality.TryGenerateGen4GrassMethodJKBestShinyIndexed(enc, sav, target, out _, out _, out _),
                    SlotType4.Surf => APILegality.TryGenerateGen4SurfMethodJKBestShinyIndexed(enc, sav, target, out _, out _, out _),
                    _ => APILegality.TryGenerateGen4FishingMethodJKBestShinyIndexed(enc, sav, target, out _, out _, out _),
                };
            if (reference is not null || !shiny)
                break;
        }
        reference.Should().NotBeNull("positive dispatch requires a native frame for at least one fixed identity");
        RecentTrainerCache.SetRecentTrainer(sav);
        string name = species == 16 ? "Pidgey (M)" : species == 399 ? "Bidoof (M)" :
            species == 72 ? "Tentacool (M)" : "Staryu";
        string hpName = hp == 0 ? "Fighting" : hp == 1 ? "Flying" : "Ground";
        string text = $"{name}\nLevel: 100\nShiny: {(shiny ? "Yes" : "No")}\nModest Nature\nIVs: 31 HP / {target.IV_ATK} Atk / 31 Def / 31 SpA / 31 SpD / {target.IV_SPE} Spe\n- Hidden Power [{hpName}]\n~=Location={enc.Location}\n~=SlotNumber={enc.SlotNumber}\n~=LevelMin={enc.LevelMin}\n~=LevelMax={enc.LevelMax}";
        var showdown = new ShowdownSet(text);
        showdown.HiddenPowerType.Should().Be((sbyte)hp, "Showdown must retain the explicit Hidden Power type");
        var set = new RegenTemplate(showdown, sav.Generation);
        set.HiddenPowerType.Should().Be((sbyte)hp, "RegenTemplate must retain the explicit Hidden Power type");
        var parsed = EncounterCriteria.GetCriteria(set, PersonalTable.HGSS[species], 0);
        parsed.IsSatisfiedHiddenPower((uint)(set.IVs[0] | set.IVs[1] << 5 | set.IVs[2] << 10 | set.IVs[3] << 15 | set.IVs[4] << 20 | set.IVs[5] << 25)).Should().BeTrue();
        var normalized = APILegality.GetGen4WildOptimumCriteria(parsed);
        normalized.IV_HP.Should().Be((sbyte)31);
        normalized.IV_ATK.Should().Be(target.IV_ATK);
        normalized.IV_DEF.Should().Be((sbyte)31);
        normalized.IV_SPE.Should().Be(target.IV_SPE);
        normalized.IV_SPA.Should().Be((sbyte)31);
        normalized.IV_SPD.Should().Be((sbyte)31);
        normalized.HiddenPowerType.Should().Be((sbyte)hp);
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.StrictRequestedIVs;
        APILegality.GetGen4WildOptimumCriteria(parsed).Should().Be(parsed);
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes;
        PKM result;
        LegalizationResult status;
        var audit = new System.Collections.Generic.List<string>();
        APILegality.Gen4ShinyDispatchAudit.Value = line => { audit.Add(line); System.Console.WriteLine(line); };
        try
        {
            result = sav.GetLegalFromTemplate(EntityBlank.GetBlank(sav), set, out status, enc, sav, rejectFixedTrainer: true);
        }
        finally
        {
            APILegality.Gen4ShinyDispatchAudit.Value = null;
        }
        status.Should().Be(LegalizationResult.Regenerated, $"{text}\n{string.Join("\n", audit)}\nReturned: {new LegalityAnalysis(result).Report()}");
        result.Should().BeOfType<PK4>();
        var pk = (PK4)result;
        pk.ID32.Should().Be(sav.ID32);
        pk.IsShiny.Should().Be(shiny);
        pk.Nature.Should().Be(Nature.Modest);
        pk.Gender.Should().Be(species == 120 ? (byte)2 : (byte)0);
        if ((mask & 1) != 0) pk.IV_ATK.Should().Be(0);
        if ((mask & 2) != 0) pk.IV_SPE.Should().Be(0);
        target.IsSatisfiedHiddenPower(pk.IV32 & 0x3FFFFFFF).Should().BeTrue();
        Score(pk).Should().Be(Score(reference!));
        MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
        var la = new LegalityAnalysis(pk);
        la.Valid.Should().BeTrue(la.Report());
        var matched = la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which;
        matched.Location.Should().Be(enc.Location);
        matched.Type.Should().Be(kind);
        matched.Version.Should().Be(version);
        pk.MetLevel.Should().BeInRange(enc.LevelMin, enc.LevelMax);
        string domain = kind == SlotType4.Grass ? "grass" : kind == SlotType4.Surf ? "surf" : "fishing";
        audit.Any(line => line.Contains($"Gen4 {domain} dispatch accepted valid=True") && line.Contains("sameID=True")).Should().BeTrue("the optimized route itself must be accepted");
        System.Console.WriteLine($"Gen4 HP public version={version} type={kind} mask={mask} hp={hp} shiny={shiny} sid={sav.SID16} identityAttempts={identityAttempts} score={Score(pk)} reference={Score(reference!)}");

        static int Score(PK4 pk)
        {
            int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
            return ivs.Count(x => x == 31) * 256 + ivs.Sum();
        }
    }

    [Theory]
    [InlineData(Pt, true, 0)]
    [InlineData(Pt, true, 3)]
    [InlineData(Pt, false, 0)]
    [InlineData(Pt, false, 3)]
    [InlineData(HG, true, 0)]
    [InlineData(HG, true, 3)]
    [InlineData(HG, false, 0)]
    [InlineData(HG, false, 3)]
    public static void Gen4GrassMethodJKPublicDispatch(GameVersion version, bool shiny, int mask)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes;
        // This test is for one native slot, not an all-version optimization.
        // The prior unscoped request could enumerate unoptimized foreign slots.
        APILegality.GameVersionPriority = GameVersionPriorityType.PriorityOrder;
        APILegality.PriorityOrder = [version];
        var sav = BlankSaveFile.Get(version, "ALMUT");
        sav.TID16 = 12345;
        sav.SID16 = 54321;
        RecentTrainerCache.SetRecentTrainer(sav);
        ushort species = version == Pt ? (ushort)399 : (ushort)16;
        var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
        var enc = EncounterMovesetGenerator.GenerateEncounters(search, sav, System.ReadOnlyMemory<ushort>.Empty, version)
            .OfType<EncounterSlot4>()
            .First(e => e.Type == SlotType4.Grass && e.LevelMin == e.LevelMax && e.FixedBall == Ball.None &&
                !e.IsRerollMinimum31 && e.Form == 0 &&
                (version == HG ? !MethodK.IsLevelRand(e) : !MethodJ.IsLevelRand(e)));
        var target = EncounterCriteria.Unrestricted with
        {
            Shiny = shiny ? Shiny.Always : Shiny.Never, Nature = Nature.Modest, Gender = Gender.Male,
            IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
            IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31),
            IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
        };
        var reference = shiny
            ? APILegality.TryGenerateGen4GrassMethodJKBestShinyIndexed(enc, sav, target, out _, out _, out _)
            : APILegality.TryGenerateGen4GrassMethodJKBestNonshiny(enc, sav, target, out _, out _);
        reference.Should().NotBeNull();
        string name = version == Pt ? "Bidoof" : "Pidgey";
        string text = $"{name} (M)\nLevel: 2\nShiny: {(shiny ? "Yes" : "No")}\nModest Nature\nIVs: 31 HP / {target.IV_ATK} Atk / 31 Def / 31 SpA / 31 SpD / {target.IV_SPE} Spe\n~=Location={enc.Location}\n~=SlotNumber={enc.SlotNumber}\n~=LevelMin=2\n~=LevelMax=2";
        var set = new RegenTemplate(new ShowdownSet(text), sav.Generation);
        PKM result;
        LegalizationResult status;
        var audit = new System.Collections.Generic.List<string>();
        APILegality.Gen4ShinyDispatchAudit.Value = audit.Add;
        try
        {
            result = sav.GetLegalFromTemplate(EntityBlank.GetBlank(sav), set, out status, enc, sav, rejectFixedTrainer: true);
        }
        finally
        {
            APILegality.Gen4ShinyDispatchAudit.Value = null;
            foreach (var line in audit)
                System.Console.WriteLine(line);
        }
        status.Should().Be(LegalizationResult.Regenerated, $"{text}\n{string.Join("\n", audit)}\nReturned: {new LegalityAnalysis(result).Report()}");
        result.Should().BeOfType<PK4>();
        var pk = (PK4)result;
        pk.ID32.Should().Be(sav.ID32);
        pk.IsShiny.Should().Be(shiny);
        pk.Nature.Should().Be(Nature.Modest);
        pk.Gender.Should().Be(0);
        if ((mask & 1) != 0) pk.IV_ATK.Should().Be(0);
        if ((mask & 2) != 0) pk.IV_SPE.Should().Be(0);
        Score(pk).Should().BeGreaterThanOrEqualTo(Score(reference!));
        MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
        var la = new LegalityAnalysis(pk);
        la.Valid.Should().BeTrue(la.Report());
        la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which.Location.Should().Be(enc.Location);
        audit.Any(line => line.Contains("Gen4 grass dispatch accepted valid=True") && line.Contains("sameID=True")).Should().BeTrue("the optimized route itself must be accepted");
        System.Console.WriteLine($"Gen4 grass JK public version={version} shiny={shiny} mask={mask} score={Score(pk)} reference={Score(reference!)}");

        static int Score(PK4 pk)
        {
            int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
            return ivs.Count(x => x == 31) * 256 + ivs.Sum();
        }
    }

    [Theory]
    [InlineData(D, true, 0)]
    [InlineData(D, true, 1)]
    [InlineData(D, true, 2)]
    [InlineData(D, true, 3)]
    [InlineData(D, false, 0)]
    [InlineData(D, false, 1)]
    [InlineData(D, false, 2)]
    [InlineData(D, false, 3)]
    [InlineData(P, true, 0)]
    [InlineData(P, true, 1)]
    [InlineData(P, true, 2)]
    [InlineData(P, true, 3)]
    [InlineData(P, false, 0)]
    [InlineData(P, false, 1)]
    [InlineData(P, false, 2)]
    [InlineData(P, false, 3)]
    [InlineData(Pt, true, 0)]
    [InlineData(Pt, true, 1)]
    [InlineData(Pt, true, 2)]
    [InlineData(Pt, true, 3)]
    [InlineData(Pt, false, 0)]
    [InlineData(Pt, false, 1)]
    [InlineData(Pt, false, 2)]
    [InlineData(Pt, false, 3)]
    [InlineData(HG, true, 0)]
    [InlineData(HG, true, 1)]
    [InlineData(HG, true, 2)]
    [InlineData(HG, true, 3)]
    [InlineData(HG, false, 0)]
    [InlineData(HG, false, 1)]
    [InlineData(HG, false, 2)]
    [InlineData(HG, false, 3)]
    [InlineData(SS, true, 0)]
    [InlineData(SS, true, 1)]
    [InlineData(SS, true, 2)]
    [InlineData(SS, true, 3)]
    [InlineData(SS, false, 0)]
    [InlineData(SS, false, 1)]
    [InlineData(SS, false, 2)]
    [InlineData(SS, false, 3)]
    public static void Gen4SurfMethodJKPublicDispatch(GameVersion version, bool shiny, int mask)
    {
        System.Console.WriteLine($"Gen4 surf public begin version={version} shiny={shiny} mask={mask}");
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes;
        // This test is for one native slot, not an all-version optimization.
        // The prior unscoped request could enumerate unoptimized foreign slots.
        APILegality.GameVersionPriority = GameVersionPriorityType.PriorityOrder;
        APILegality.PriorityOrder = [version];
        var sav = BlankSaveFile.Get(version, "ALMUT");
        sav.TID16 = 12345;
        sav.SID16 = 54321;
        if (version is D or P)
            sav.Version.Should().Be(GameVersion.DP);
        APILegality.IsNativeGen4SurfDestination(version, sav.Version).Should().BeTrue();
        System.Console.WriteLine($"Gen4 surf public destination requested={version} actual={sav.Version}");
        RecentTrainerCache.SetRecentTrainer(sav);
        ushort species = 72;
        var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
        var enc = EncounterMovesetGenerator.GenerateEncounters(search, sav, System.ReadOnlyMemory<ushort>.Empty, version)
            .OfType<EncounterSlot4>()
            .First(e => e.Species == species && e.Version == version && e.Type == SlotType4.Surf && e.SlotNumber == 0 &&
                e.Location == (version is D or P or Pt ? 7 : 126) && e.LevelMin < e.LevelMax && e.FixedBall == Ball.None &&
                !e.IsRerollMinimum31 && e.Form == 0 &&
                (version is HG or SS ? MethodK.IsLevelRand(e) && !MethodK.IsEncounterCheckApplicable(e.Type) : MethodJ.IsLevelRand(e) && !MethodJ.IsEncounterCheckApplicable(e.Type)));
        var target = EncounterCriteria.Unrestricted with
        {
            Shiny = shiny ? Shiny.Always : Shiny.Never, Nature = Nature.Modest, Gender = Gender.Male,
            IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
            IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31),
            IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
        };
        System.Console.WriteLine($"Gen4 surf public reference begin version={version} shiny={shiny} mask={mask} location={enc.Location} slot={enc.SlotNumber}");
        var reference = shiny
            ? APILegality.TryGenerateGen4SurfMethodJKBestShinyIndexed(enc, sav, target, out _, out _, out _)
            : APILegality.TryGenerateGen4SurfMethodJKBestNonshinyTwoDeficit(enc, sav, target, out _, out _);
        System.Console.WriteLine($"Gen4 surf public reference end version={version} shiny={shiny} mask={mask} found={reference is not null}");
        reference.Should().NotBeNull();
        string name = "Tentacool";
        string text = $"{name} (M)\nLevel: 100\nShiny: {(shiny ? "Yes" : "No")}\nModest Nature\nIVs: 31 HP / {target.IV_ATK} Atk / 31 Def / 31 SpA / 31 SpD / {target.IV_SPE} Spe\n~=Location={enc.Location}\n~=SlotNumber={enc.SlotNumber}\n~=LevelMin={enc.LevelMin}\n~=LevelMax={enc.LevelMax}";
        var set = new RegenTemplate(new ShowdownSet(text), sav.Generation);
        PKM result;
        LegalizationResult status;
        var audit = new System.Collections.Generic.List<string>();
        APILegality.Gen4ShinyDispatchAudit.Value = line => { audit.Add(line); System.Console.WriteLine(line); };
        try
        {
            System.Console.WriteLine($"Gen4 surf public dispatch begin version={version} shiny={shiny} mask={mask}");
            result = sav.GetLegalFromTemplate(EntityBlank.GetBlank(sav), set, out status, enc, sav, rejectFixedTrainer: true);
        }
        finally
        {
            APILegality.Gen4ShinyDispatchAudit.Value = null;
            System.Console.WriteLine($"Gen4 surf public dispatch end version={version} shiny={shiny} mask={mask}");
        }
        status.Should().Be(LegalizationResult.Regenerated, $"{text}\n{string.Join("\n", audit)}\nReturned: {new LegalityAnalysis(result).Report()}");
        result.Should().BeOfType<PK4>();
        var pk = (PK4)result;
        pk.ID32.Should().Be(sav.ID32);
        pk.IsShiny.Should().Be(shiny);
        pk.Nature.Should().Be(Nature.Modest);
        pk.Gender.Should().Be(0);
        if ((mask & 1) != 0) pk.IV_ATK.Should().Be(0);
        if ((mask & 2) != 0) pk.IV_SPE.Should().Be(0);
        Score(pk).Should().BeGreaterThanOrEqualTo(Score(reference!));
        MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
        var la = new LegalityAnalysis(pk);
        la.Valid.Should().BeTrue(la.Report());
        var matched = la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which;
        matched.Location.Should().Be(enc.Location);
        matched.Type.Should().Be(SlotType4.Surf);
        matched.Version.Should().Be(version);
        pk.MetLevel.Should().BeInRange(enc.LevelMin, enc.LevelMax);
        audit.Any(line => line.Contains("Gen4 surf dispatch accepted valid=True") && line.Contains("sameID=True")).Should().BeTrue("the optimized route itself must be accepted");
        System.Console.WriteLine($"Gen4 surf JK public version={version} shiny={shiny} mask={mask} score={Score(pk)} reference={Score(reference!)}");

        static int Score(PK4 pk)
        {
            int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
            return ivs.Count(x => x == 31) * 256 + ivs.Sum();
        }
    }

    [Theory]
    [InlineData(D, SlotType4.Old_Rod, true, 0)]
    [InlineData(D, SlotType4.Old_Rod, true, 1)]
    [InlineData(D, SlotType4.Old_Rod, true, 2)]
    [InlineData(D, SlotType4.Old_Rod, true, 3)]
    [InlineData(D, SlotType4.Old_Rod, false, 0)]
    [InlineData(D, SlotType4.Old_Rod, false, 1)]
    [InlineData(D, SlotType4.Old_Rod, false, 2)]
    [InlineData(D, SlotType4.Old_Rod, false, 3)]
    [InlineData(D, SlotType4.Good_Rod, true, 0)]
    [InlineData(D, SlotType4.Good_Rod, true, 1)]
    [InlineData(D, SlotType4.Good_Rod, true, 2)]
    [InlineData(D, SlotType4.Good_Rod, true, 3)]
    [InlineData(D, SlotType4.Good_Rod, false, 0)]
    [InlineData(D, SlotType4.Good_Rod, false, 1)]
    [InlineData(D, SlotType4.Good_Rod, false, 2)]
    [InlineData(D, SlotType4.Good_Rod, false, 3)]
    [InlineData(D, SlotType4.Super_Rod, true, 0)]
    [InlineData(D, SlotType4.Super_Rod, true, 1)]
    [InlineData(D, SlotType4.Super_Rod, true, 2)]
    [InlineData(D, SlotType4.Super_Rod, true, 3)]
    [InlineData(D, SlotType4.Super_Rod, false, 0)]
    [InlineData(D, SlotType4.Super_Rod, false, 1)]
    [InlineData(D, SlotType4.Super_Rod, false, 2)]
    [InlineData(D, SlotType4.Super_Rod, false, 3)]
    [InlineData(P, SlotType4.Old_Rod, true, 0)]
    [InlineData(P, SlotType4.Old_Rod, true, 1)]
    [InlineData(P, SlotType4.Old_Rod, true, 2)]
    [InlineData(P, SlotType4.Old_Rod, true, 3)]
    [InlineData(P, SlotType4.Old_Rod, false, 0)]
    [InlineData(P, SlotType4.Old_Rod, false, 1)]
    [InlineData(P, SlotType4.Old_Rod, false, 2)]
    [InlineData(P, SlotType4.Old_Rod, false, 3)]
    [InlineData(P, SlotType4.Good_Rod, true, 0)]
    [InlineData(P, SlotType4.Good_Rod, true, 1)]
    [InlineData(P, SlotType4.Good_Rod, true, 2)]
    [InlineData(P, SlotType4.Good_Rod, true, 3)]
    [InlineData(P, SlotType4.Good_Rod, false, 0)]
    [InlineData(P, SlotType4.Good_Rod, false, 1)]
    [InlineData(P, SlotType4.Good_Rod, false, 2)]
    [InlineData(P, SlotType4.Good_Rod, false, 3)]
    [InlineData(P, SlotType4.Super_Rod, true, 0)]
    [InlineData(P, SlotType4.Super_Rod, true, 1)]
    [InlineData(P, SlotType4.Super_Rod, true, 2)]
    [InlineData(P, SlotType4.Super_Rod, true, 3)]
    [InlineData(P, SlotType4.Super_Rod, false, 0)]
    [InlineData(P, SlotType4.Super_Rod, false, 1)]
    [InlineData(P, SlotType4.Super_Rod, false, 2)]
    [InlineData(P, SlotType4.Super_Rod, false, 3)]
    [InlineData(Pt, SlotType4.Old_Rod, true, 0)]
    [InlineData(Pt, SlotType4.Old_Rod, true, 1)]
    [InlineData(Pt, SlotType4.Old_Rod, true, 2)]
    [InlineData(Pt, SlotType4.Old_Rod, true, 3)]
    [InlineData(Pt, SlotType4.Old_Rod, false, 0)]
    [InlineData(Pt, SlotType4.Old_Rod, false, 1)]
    [InlineData(Pt, SlotType4.Old_Rod, false, 2)]
    [InlineData(Pt, SlotType4.Old_Rod, false, 3)]
    [InlineData(Pt, SlotType4.Good_Rod, true, 0)]
    [InlineData(Pt, SlotType4.Good_Rod, true, 1)]
    [InlineData(Pt, SlotType4.Good_Rod, true, 2)]
    [InlineData(Pt, SlotType4.Good_Rod, true, 3)]
    [InlineData(Pt, SlotType4.Good_Rod, false, 0)]
    [InlineData(Pt, SlotType4.Good_Rod, false, 1)]
    [InlineData(Pt, SlotType4.Good_Rod, false, 2)]
    [InlineData(Pt, SlotType4.Good_Rod, false, 3)]
    [InlineData(Pt, SlotType4.Super_Rod, true, 0)]
    [InlineData(Pt, SlotType4.Super_Rod, true, 1)]
    [InlineData(Pt, SlotType4.Super_Rod, true, 2)]
    [InlineData(Pt, SlotType4.Super_Rod, true, 3)]
    [InlineData(Pt, SlotType4.Super_Rod, false, 0)]
    [InlineData(Pt, SlotType4.Super_Rod, false, 1)]
    [InlineData(Pt, SlotType4.Super_Rod, false, 2)]
    [InlineData(Pt, SlotType4.Super_Rod, false, 3)]
    [InlineData(HG, SlotType4.Old_Rod, true, 0)]
    [InlineData(HG, SlotType4.Old_Rod, true, 1)]
    [InlineData(HG, SlotType4.Old_Rod, true, 2)]
    [InlineData(HG, SlotType4.Old_Rod, true, 3)]
    [InlineData(HG, SlotType4.Old_Rod, false, 0)]
    [InlineData(HG, SlotType4.Old_Rod, false, 1)]
    [InlineData(HG, SlotType4.Old_Rod, false, 2)]
    [InlineData(HG, SlotType4.Old_Rod, false, 3)]
    [InlineData(HG, SlotType4.Good_Rod, true, 0)]
    [InlineData(HG, SlotType4.Good_Rod, true, 1)]
    [InlineData(HG, SlotType4.Good_Rod, true, 2)]
    [InlineData(HG, SlotType4.Good_Rod, true, 3)]
    [InlineData(HG, SlotType4.Good_Rod, false, 0)]
    [InlineData(HG, SlotType4.Good_Rod, false, 1)]
    [InlineData(HG, SlotType4.Good_Rod, false, 2)]
    [InlineData(HG, SlotType4.Good_Rod, false, 3)]
    [InlineData(HG, SlotType4.Super_Rod, true, 0)]
    [InlineData(HG, SlotType4.Super_Rod, true, 1)]
    [InlineData(HG, SlotType4.Super_Rod, true, 2)]
    [InlineData(HG, SlotType4.Super_Rod, true, 3)]
    [InlineData(HG, SlotType4.Super_Rod, false, 0)]
    [InlineData(HG, SlotType4.Super_Rod, false, 1)]
    [InlineData(HG, SlotType4.Super_Rod, false, 2)]
    [InlineData(HG, SlotType4.Super_Rod, false, 3)]
    [InlineData(SS, SlotType4.Old_Rod, true, 0)]
    [InlineData(SS, SlotType4.Old_Rod, true, 1)]
    [InlineData(SS, SlotType4.Old_Rod, true, 2)]
    [InlineData(SS, SlotType4.Old_Rod, true, 3)]
    [InlineData(SS, SlotType4.Old_Rod, false, 0)]
    [InlineData(SS, SlotType4.Old_Rod, false, 1)]
    [InlineData(SS, SlotType4.Old_Rod, false, 2)]
    [InlineData(SS, SlotType4.Old_Rod, false, 3)]
    [InlineData(SS, SlotType4.Good_Rod, true, 0)]
    [InlineData(SS, SlotType4.Good_Rod, true, 1)]
    [InlineData(SS, SlotType4.Good_Rod, true, 2)]
    [InlineData(SS, SlotType4.Good_Rod, true, 3)]
    [InlineData(SS, SlotType4.Good_Rod, false, 0)]
    [InlineData(SS, SlotType4.Good_Rod, false, 1)]
    [InlineData(SS, SlotType4.Good_Rod, false, 2)]
    [InlineData(SS, SlotType4.Good_Rod, false, 3)]
    [InlineData(SS, SlotType4.Super_Rod, true, 0)]
    [InlineData(SS, SlotType4.Super_Rod, true, 1)]
    [InlineData(SS, SlotType4.Super_Rod, true, 2)]
    [InlineData(SS, SlotType4.Super_Rod, true, 3)]
    [InlineData(SS, SlotType4.Super_Rod, false, 0)]
    [InlineData(SS, SlotType4.Super_Rod, false, 1)]
    [InlineData(SS, SlotType4.Super_Rod, false, 2)]
    [InlineData(SS, SlotType4.Super_Rod, false, 3)]
    public static void Gen4FishingMethodJKPublicDispatch(GameVersion version, SlotType4 rod, bool shiny, int mask)
    {
        System.Console.WriteLine($"Gen4 fishing public begin version={version} shiny={shiny} rod={rod} mask={mask}");
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes;
        // This test is for one native slot, not an all-version optimization.
        // The prior unscoped request could enumerate unoptimized foreign slots.
        APILegality.GameVersionPriority = GameVersionPriorityType.PriorityOrder;
        APILegality.PriorityOrder = [version];
        var sav = BlankSaveFile.Get(version, "ALMUT");
        sav.TID16 = 12345;
        sav.SID16 = 54321;
        if (version is D or P)
            sav.Version.Should().Be(GameVersion.DP);
        APILegality.IsNativeGen4SurfDestination(version, sav.Version).Should().BeTrue();
        System.Console.WriteLine($"Gen4 fishing public destination requested={version} actual={sav.Version}");
        RecentTrainerCache.SetRecentTrainer(sav);
        ushort species = rod == SlotType4.Super_Rod && version is D or P ? (ushort)120 : (ushort)129;
        var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
        var enc = EncounterMovesetGenerator.GenerateEncounters(search, sav, System.ReadOnlyMemory<ushort>.Empty, version)
            .OfType<EncounterSlot4>()
            .First(e => e.Species == species && e.Version == version && e.Type == rod &&
                APILegality.IsVerifiedGen4FishingSlot(e));
        var target = EncounterCriteria.Unrestricted with
        {
            Shiny = shiny ? Shiny.Always : Shiny.Never, Nature = Nature.Modest, Gender = species == 120 ? Gender.Genderless : Gender.Male,
            IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
            IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31),
            IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
        };
        System.Console.WriteLine($"Gen4 fishing public reference begin version={version} shiny={shiny} rod={rod} mask={mask} location={enc.Location} slot={enc.SlotNumber}");
        var reference = shiny
            ? APILegality.TryGenerateGen4FishingMethodJKBestShinyIndexed(enc, sav, target, out _, out _, out _)
            : APILegality.TryGenerateGen4FishingMethodJKBestNonshinyTwoDeficit(enc, sav, target, out _, out _);
        System.Console.WriteLine($"Gen4 fishing public reference end version={version} shiny={shiny} rod={rod} mask={mask} found={reference is not null}");
        reference.Should().NotBeNull();
        string name = species == 120 ? "Staryu" : "Magikarp (M)";
        string text = $"{name}\nLevel: 100\nShiny: {(shiny ? "Yes" : "No")}\nModest Nature\nIVs: 31 HP / {target.IV_ATK} Atk / 31 Def / 31 SpA / 31 SpD / {target.IV_SPE} Spe\n~=Location={enc.Location}\n~=SlotNumber={enc.SlotNumber}\n~=LevelMin={enc.LevelMin}\n~=LevelMax={enc.LevelMax}";
        var set = new RegenTemplate(new ShowdownSet(text), sav.Generation);
        PKM result;
        LegalizationResult status;
        var audit = new System.Collections.Generic.List<string>();
        APILegality.Gen4ShinyDispatchAudit.Value = line => { audit.Add(line); System.Console.WriteLine(line); };
        try
        {
            System.Console.WriteLine($"Gen4 fishing public dispatch begin version={version} shiny={shiny} rod={rod} mask={mask}");
            result = sav.GetLegalFromTemplate(EntityBlank.GetBlank(sav), set, out status, enc, sav, rejectFixedTrainer: true);
        }
        finally
        {
            APILegality.Gen4ShinyDispatchAudit.Value = null;
            System.Console.WriteLine($"Gen4 fishing public dispatch end version={version} shiny={shiny} rod={rod} mask={mask}");
        }
        status.Should().Be(LegalizationResult.Regenerated, $"{text}\n{string.Join("\n", audit)}\nReturned: {new LegalityAnalysis(result).Report()}");
        result.Should().BeOfType<PK4>();
        var pk = (PK4)result;
        pk.ID32.Should().Be(sav.ID32);
        pk.IsShiny.Should().Be(shiny);
        pk.Nature.Should().Be(Nature.Modest);
        pk.Gender.Should().Be(species == 120 ? (byte)2 : (byte)0);
        if ((mask & 1) != 0) pk.IV_ATK.Should().Be(0);
        if ((mask & 2) != 0) pk.IV_SPE.Should().Be(0);
        Score(pk).Should().BeGreaterThanOrEqualTo(Score(reference!));
        MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
        var la = new LegalityAnalysis(pk);
        la.Valid.Should().BeTrue(la.Report());
        var matched = la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which;
        matched.Location.Should().Be(enc.Location);
        matched.Type.Should().Be(rod);
        matched.Version.Should().Be(version);
        pk.MetLevel.Should().BeInRange(enc.LevelMin, enc.LevelMax);
        audit.Any(line => line.Contains("Gen4 fishing dispatch accepted valid=True") && line.Contains("sameID=True")).Should().BeTrue("the optimized route itself must be accepted");
        System.Console.WriteLine($"Gen4 fishing JK public version={version} shiny={shiny} rod={rod} mask={mask} score={Score(pk)} reference={Score(reference!)}");

        static int Score(PK4 pk)
        {
            int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
            return ivs.Count(x => x == 31) * 256 + ivs.Sum();
        }
    }

    [Theory]
    [InlineData(D, 399, "Bidoof", true, 0)]
    [InlineData(D, 399, "Bidoof", true, 3)]
    [InlineData(D, 399, "Bidoof", false, 0)]
    [InlineData(D, 399, "Bidoof", false, 3)]
    [InlineData(D, 396, "Starly", true, 0)]
    [InlineData(D, 396, "Starly", true, 3)]
    [InlineData(D, 396, "Starly", false, 0)]
    [InlineData(D, 396, "Starly", false, 3)]
    [InlineData(D, 403, "Shinx", true, 0)]
    [InlineData(D, 403, "Shinx", true, 3)]
    [InlineData(D, 403, "Shinx", false, 0)]
    [InlineData(D, 403, "Shinx", false, 3)]
    [InlineData(D, 401, "Kricketot", true, 0)]
    [InlineData(D, 401, "Kricketot", true, 3)]
    [InlineData(D, 401, "Kricketot", false, 0)]
    [InlineData(D, 401, "Kricketot", false, 3)]
    [InlineData(P, 399, "Bidoof", true, 0)]
    [InlineData(P, 399, "Bidoof", true, 3)]
    [InlineData(P, 399, "Bidoof", false, 0)]
    [InlineData(P, 399, "Bidoof", false, 3)]
    [InlineData(P, 396, "Starly", true, 0)]
    [InlineData(P, 396, "Starly", true, 3)]
    [InlineData(P, 396, "Starly", false, 0)]
    [InlineData(P, 396, "Starly", false, 3)]
    [InlineData(P, 403, "Shinx", true, 0)]
    [InlineData(P, 403, "Shinx", true, 3)]
    [InlineData(P, 403, "Shinx", false, 0)]
    [InlineData(P, 403, "Shinx", false, 3)]
    [InlineData(P, 401, "Kricketot", true, 0)]
    [InlineData(P, 401, "Kricketot", true, 3)]
    [InlineData(P, 401, "Kricketot", false, 0)]
    [InlineData(P, 401, "Kricketot", false, 3)]
    [InlineData(Pt, 399, "Bidoof", true, 0)]
    [InlineData(Pt, 399, "Bidoof", true, 3)]
    [InlineData(Pt, 399, "Bidoof", false, 0)]
    [InlineData(Pt, 399, "Bidoof", false, 3)]
    [InlineData(Pt, 396, "Starly", true, 0)]
    [InlineData(Pt, 396, "Starly", true, 3)]
    [InlineData(Pt, 396, "Starly", false, 0)]
    [InlineData(Pt, 396, "Starly", false, 3)]
    [InlineData(Pt, 403, "Shinx", true, 0)]
    [InlineData(Pt, 403, "Shinx", true, 3)]
    [InlineData(Pt, 403, "Shinx", false, 0)]
    [InlineData(Pt, 403, "Shinx", false, 3)]
    [InlineData(Pt, 401, "Kricketot", true, 0)]
    [InlineData(Pt, 401, "Kricketot", true, 3)]
    [InlineData(Pt, 401, "Kricketot", false, 0)]
    [InlineData(Pt, 401, "Kricketot", false, 3)]
    [InlineData(HG, 16, "Pidgey", true, 0)]
    [InlineData(HG, 16, "Pidgey", true, 3)]
    [InlineData(HG, 16, "Pidgey", false, 0)]
    [InlineData(HG, 16, "Pidgey", false, 3)]
    [InlineData(HG, 19, "Rattata", true, 0)]
    [InlineData(HG, 19, "Rattata", true, 3)]
    [InlineData(HG, 19, "Rattata", false, 0)]
    [InlineData(HG, 19, "Rattata", false, 3)]
    [InlineData(HG, 161, "Sentret", true, 0)]
    [InlineData(HG, 161, "Sentret", true, 3)]
    [InlineData(HG, 161, "Sentret", false, 0)]
    [InlineData(HG, 161, "Sentret", false, 3)]
    [InlineData(HG, 163, "Hoothoot", true, 0)]
    [InlineData(HG, 163, "Hoothoot", true, 3)]
    [InlineData(HG, 163, "Hoothoot", false, 0)]
    [InlineData(HG, 163, "Hoothoot", false, 3)]
    [InlineData(SS, 16, "Pidgey", true, 0)]
    [InlineData(SS, 16, "Pidgey", true, 3)]
    [InlineData(SS, 16, "Pidgey", false, 0)]
    [InlineData(SS, 16, "Pidgey", false, 3)]
    [InlineData(SS, 19, "Rattata", true, 0)]
    [InlineData(SS, 19, "Rattata", true, 3)]
    [InlineData(SS, 19, "Rattata", false, 0)]
    [InlineData(SS, 19, "Rattata", false, 3)]
    [InlineData(SS, 161, "Sentret", true, 0)]
    [InlineData(SS, 161, "Sentret", true, 3)]
    [InlineData(SS, 161, "Sentret", false, 0)]
    [InlineData(SS, 161, "Sentret", false, 3)]
    [InlineData(SS, 163, "Hoothoot", true, 0)]
    [InlineData(SS, 163, "Hoothoot", true, 3)]
    [InlineData(SS, 163, "Hoothoot", false, 0)]
    [InlineData(SS, 163, "Hoothoot", false, 3)]
    public static void Gen4GrassMethodJKPublicDispatchExpanded(GameVersion version, int speciesID, string name, bool shiny, int mask)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes;
        // This test is for one native slot, not an all-version optimization.
        // The prior unscoped request could enumerate unoptimized foreign slots.
        APILegality.GameVersionPriority = GameVersionPriorityType.PriorityOrder;
        APILegality.PriorityOrder = [version];
        var sav = BlankSaveFile.Get(version, "ALMUT");
        sav.TID16 = 12345;
        sav.SID16 = 54321;
        RecentTrainerCache.SetRecentTrainer(sav);
        ushort species = (ushort)speciesID;
        var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
        var enc = EncounterMovesetGenerator.GenerateEncounters(search, sav, System.ReadOnlyMemory<ushort>.Empty, version)
            .OfType<EncounterSlot4>()
            .Where(e => e.Species == species && e.Version == version && e.Type == SlotType4.Grass && e.LevelMin == e.LevelMax && e.FixedBall == Ball.None &&
                !e.IsRerollMinimum31 && e.Form == 0 &&
                (version is HG or SS ? !MethodK.IsLevelRand(e) : !MethodJ.IsLevelRand(e)))
            .GroupBy(e => e.Location).Select(g => g.First()).Take(2).Last();
        var target = EncounterCriteria.Unrestricted with
        {
            Shiny = shiny ? Shiny.Always : Shiny.Never, Nature = Nature.Modest, Gender = Gender.Male,
            IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
            IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31),
            IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
        };
        var reference = shiny
            ? APILegality.TryGenerateGen4GrassMethodJKBestShinyIndexed(enc, sav, target, out _, out _, out _)
            : APILegality.TryGenerateGen4GrassMethodJKBestNonshiny(enc, sav, target, out _, out _);
        reference.Should().NotBeNull();
        string text = $"{name} (M)\nLevel: {enc.LevelMin}\nShiny: {(shiny ? "Yes" : "No")}\nModest Nature\nIVs: 31 HP / {target.IV_ATK} Atk / 31 Def / 31 SpA / 31 SpD / {target.IV_SPE} Spe\n~=Location={enc.Location}\n~=SlotNumber={enc.SlotNumber}\n~=LevelMin={enc.LevelMin}\n~=LevelMax={enc.LevelMax}";
        var set = new RegenTemplate(new ShowdownSet(text), sav.Generation);
        PKM result;
        LegalizationResult status;
        var audit = new System.Collections.Generic.List<string>();
        APILegality.Gen4ShinyDispatchAudit.Value = audit.Add;
        try
        {
            result = sav.GetLegalFromTemplate(EntityBlank.GetBlank(sav), set, out status, enc, sav, rejectFixedTrainer: true);
        }
        finally
        {
            APILegality.Gen4ShinyDispatchAudit.Value = null;
            foreach (var line in audit)
                System.Console.WriteLine(line);
        }
        status.Should().Be(LegalizationResult.Regenerated, $"{text}\n{string.Join("\n", audit)}\nReturned: {new LegalityAnalysis(result).Report()}");
        result.Should().BeOfType<PK4>();
        var pk = (PK4)result;
        pk.ID32.Should().Be(sav.ID32);
        pk.IsShiny.Should().Be(shiny);
        pk.Nature.Should().Be(Nature.Modest);
        pk.Gender.Should().Be(0);
        if ((mask & 1) != 0) pk.IV_ATK.Should().Be(0);
        if ((mask & 2) != 0) pk.IV_SPE.Should().Be(0);
        Score(pk).Should().BeGreaterThanOrEqualTo(Score(reference!));
        MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
        var la = new LegalityAnalysis(pk);
        la.Valid.Should().BeTrue(la.Report());
        la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which.Location.Should().Be(enc.Location);
        audit.Any(line => line.Contains("Gen4 grass dispatch accepted valid=True") && line.Contains("sameID=True")).Should().BeTrue("the optimized route itself must be accepted");
        System.Console.WriteLine($"Gen4 grass JK expanded public version={version} species={species} shiny={shiny} mask={mask} score={Score(pk)} reference={Score(reference!)}");

        static int Score(PK4 pk)
        {
            int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
            return ivs.Count(x => x == 31) * 256 + ivs.Sum();
        }
    }

    [Theory]
    [InlineData(Pt, true, 3)]
    [InlineData(Pt, false, 3)]
    [InlineData(Pt, false, 0)]
    [InlineData(HG, true, 3)]
    [InlineData(HG, false, 3)]
    [InlineData(HG, false, 0)]
    public static void Gen4GrassMethodJKCrossVersionDispatch(GameVersion version, bool shiny, int mask)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        APILegality.ConstrainedIVStrategy = CorrelationConstrainedIVStrategy.PreferHighestLegalIVsPreserveCompetitiveZeroes;
        // Search the entire corresponding Gen4 game family, rather than
        // silently restricting the original failing cross-version request.
        APILegality.GameVersionPriority = GameVersionPriorityType.PriorityOrder;
        APILegality.PriorityOrder = version == Pt ? [Pt, D, P] : [HG, SS];
        var sav = BlankSaveFile.Get(version, "ALMUT");
        sav.TID16 = 12345;
        sav.SID16 = 54321;
        RecentTrainerCache.SetRecentTrainer(sav);
        ushort species = version == Pt ? (ushort)399 : (ushort)16;
        var search = new PK4 { Species = species, Version = version, CurrentLevel = 100 };
        var enc = EncounterMovesetGenerator.GenerateEncounters(search, sav, System.ReadOnlyMemory<ushort>.Empty, version)
            .OfType<EncounterSlot4>()
            .First(e => e.Type == SlotType4.Grass && e.LevelMin == e.LevelMax && e.FixedBall == Ball.None &&
                !e.IsRerollMinimum31 && e.Form == 0 &&
                (version == HG ? !MethodK.IsLevelRand(e) : !MethodJ.IsLevelRand(e)));
        var target = EncounterCriteria.Unrestricted with
        {
            Shiny = shiny ? Shiny.Always : Shiny.Never, Nature = Nature.Modest, Gender = Gender.Male,
            IV_HP = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31,
            IV_ATK = (sbyte)((mask & 1) != 0 ? 0 : 31),
            IV_SPE = (sbyte)((mask & 2) != 0 ? 0 : 31),
        };
        var reference = shiny
            ? APILegality.TryGenerateGen4GrassMethodJKBestShinyIndexed(enc, sav, target, out _, out _, out _)
            : APILegality.TryGenerateGen4GrassMethodJKBestNonshiny(enc, sav, target, out _, out _);
        reference.Should().NotBeNull();
        string name = version == Pt ? "Bidoof" : "Pidgey";
        string text = $"{name} (M)\nLevel: 2\nShiny: {(shiny ? "Yes" : "No")}\nModest Nature\nIVs: 31 HP / {target.IV_ATK} Atk / 31 Def / 31 SpA / 31 SpD / {target.IV_SPE} Spe\n~=Location={enc.Location}\n~=SlotNumber={enc.SlotNumber}\n~=LevelMin=2\n~=LevelMax=2";
        var set = new RegenTemplate(new ShowdownSet(text), sav.Generation);
        APILegality.GetConstrainedIVScoreUpperBound(set).Should().Be(mask == 0 ? 1722 : 21148);
        PKM result;
        LegalizationResult status;
        var audit = new System.Collections.Generic.List<string>();
        APILegality.Gen4ShinyDispatchAudit.Value = audit.Add;
        try
        {
            result = sav.GetLegalFromTemplate(EntityBlank.GetBlank(sav), set, out status, enc, sav, rejectFixedTrainer: true);
        }
        finally
        {
            APILegality.Gen4ShinyDispatchAudit.Value = null;
            foreach (var line in audit)
                System.Console.WriteLine(line);
        }
        status.Should().Be(LegalizationResult.Regenerated, $"{text}\n{string.Join("\n", audit)}\nReturned: {new LegalityAnalysis(result).Report()}");
        result.Should().BeOfType<PK4>();
        var pk = (PK4)result;
        pk.ID32.Should().Be(sav.ID32);
        pk.IsShiny.Should().Be(shiny);
        pk.Nature.Should().Be(Nature.Modest);
        pk.Gender.Should().Be(0);
        if ((mask & 1) != 0) pk.IV_ATK.Should().Be(0);
        if ((mask & 2) != 0) pk.IV_SPE.Should().Be(0);
        Score(pk).Should().BeGreaterThanOrEqualTo(Score(reference!));
        MethodFinder.Analyze(pk).Type.Should().Be(PIDType.Method_1);
        var la = new LegalityAnalysis(pk);
        la.Valid.Should().BeTrue(la.Report());
        la.EncounterOriginal.Should().BeOfType<EncounterSlot4>().Which.Location.Should().Be(enc.Location);
        audit.Any(line => line.Contains("Gen4 grass dispatch accepted valid=True") && line.Contains("sameID=True")).Should().BeTrue("the optimized route itself must be accepted");
        if (!shiny && mask == 0)
            audit.Any(line => line.Contains("Gen4 grass dispatch ceiling=1722")).Should().BeTrue("an actual global score ceiling must terminate the search");
        System.Console.WriteLine($"Gen4 grass JK cross-version version={version} shiny={shiny} mask={mask} score={Score(pk)} reference={Score(reference!)}");

        static int Score(PK4 pk)
        {
            int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
            return ivs.Count(x => x == 31) * 256 + ivs.Sum();
        }
    }

    [Fact]
    public static void ClassicWishmkrShinySeedTablePreservesCorrelation()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(R, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        var gift = new EncounterGift3((ushort)Species.Jirachi, 5, R)
        {
            Moves = new(273, 93, 156, 0), Method = PIDType.BACD_R,
            ID32 = Wishmkr.TrainerID, Shiny = Shiny.Random, OriginalTrainerName = "WISHMKR",
            OriginalTrainerGender = GiftGender3.Only0, Language = (int)LanguageID.English,
        };
        var seen = new HashSet<ushort>();
        int unavailable = 0;
        for (int i = 0; i < 25; i++)
        {
            var nature = (Nature)i;
            // Independent expected mapping: calculate PID from each Core seed,
            // rather than using the faulty fixed-nature index.
            ushort seed = 0;
            foreach (var possible in Wishmkr.All9)
            {
                uint state = possible;
                if (CommonEvent3.GetRegular(ref state) % 25 == (uint)nature)
                    seed = possible;
            }
            var criteria = EncounterCriteria.Unrestricted with { Shiny = Shiny.Always, Nature = nature };
            var watch = Stopwatch.StartNew();
            var pk = APILegality.TryGenerateClassicWishmkrShiny(gift, sav, criteria, out int searched);
            watch.Stop();
            searched.Should().BeInRange(1, 9);
            if (seed == 0)
            {
                unavailable++;
                pk.Should().BeNull();
                searched.Should().Be(9);
                continue;
            }
            seen.Add(seed).Should().BeTrue();
            pk.Should().NotBeNull();
            if (pk is null)
                throw new System.InvalidOperationException("Missing supported WISHMKR seed");
            pk.IsShiny.Should().BeTrue();
            pk.Nature.Should().Be(nature);
            pk.TID16.Should().Be(Wishmkr.TrainerID);
            pk.SID16.Should().Be(0);
            pk.OriginalTrainerName.Should().Be("WISHMKR");
            pk.HeldItem.Should().Be(Wishmkr.GetHeldItemFromSeed(seed));
            var expected = (PK3)pk.Clone();
            EncounterGift3.GenerateWishmkr(expected, seed);
            pk.PID.Should().Be(expected.PID);
            pk.IV32.Should().Be(expected.IV32);
            var analysis = new LegalityAnalysis(pk);
            analysis.Valid.Should().BeTrue(analysis.Report());
            analysis.EncounterOriginal.Should().BeOfType<EncounterGift3>().Which.ID32.Should().Be((uint)Wishmkr.TrainerID);
            var exact = criteria with { IV_ATK = (sbyte)pk.IV_ATK };
            var matched = APILegality.TryGenerateClassicWishmkrShiny(gift, sav, exact, out _);
            matched.Should().NotBeNull();
            matched!.PID.Should().Be(pk.PID);
            var impossible = criteria with { IV_ATK = (sbyte)((pk.IV_ATK + 1) % 32) };
            APILegality.TryGenerateClassicWishmkrShiny(gift, sav, impossible, out int exhausted).Should().BeNull();
            exhausted.Should().Be(9);
            System.Console.WriteLine($"Classic WISHMKR {nature}: seed={seed:X4} candidates={searched} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
        }
        seen.Should().HaveCount(9);
        unavailable.Should().Be(16);
        foreach (var seed in Wishmkr.All9)
            seen.Should().Contain(seed);
    }

    [Fact]
    public static void ClassicChannelShinyAllNaturesPreserveCorrelation()
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(R, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        // Core EncountersWC3.Common: original CHANNEL distribution template.
        var gift = new EncounterGift3((ushort)Species.Jirachi, 5, RS, false, met: 0)
        {
            Moves = new(273, 93, 156, 0), Method = PIDType.Channel,
            TID16 = 40122, Shiny = Shiny.Random, OriginalTrainerName = "CHANNEL",
            OriginalTrainerGender = GiftGender3.RandAlgo,
        };
        for (int i = 0; i < 25; i++)
        {
            var nature = (Nature)i;
            var criteria = EncounterCriteria.Unrestricted with { Shiny = Shiny.Always, Nature = nature };
            var watch = Stopwatch.StartNew();
            var pk = APILegality.TryGenerateClassicChannelShiny(gift, sav, criteria, out int searched);
            pk.Should().NotBeNull();
            searched.Should().BeInRange(1, 1 << 24);
            pk!.IsShiny.Should().BeTrue();
            pk.Nature.Should().Be(nature);
            pk.TID16.Should().Be(40122);
            pk.OriginalTrainerName.Should().Be("CHANNEL");
            pk.Version.Should().BeOneOf(R, S);
            var analysis = new LegalityAnalysis(pk);
            analysis.Valid.Should().BeTrue(analysis.Report());
            analysis.EncounterOriginal.Should().BeOfType<EncounterGift3>().Which.Method.Should().Be(PIDType.Channel);
            System.Console.WriteLine($"Classic CHANNEL {nature}: candidates={searched} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
        }
        // Explicit IV requests remain on the original Core solver.
        var constrained = EncounterCriteria.Unrestricted with { Shiny = Shiny.Always, IV_ATK = 0 };
        APILegality.TryGenerateClassicChannelShiny(gift, sav, constrained, out int skipped).Should().BeNull();
        skipped.Should().Be(0);
    }

    [Theory]
    [InlineData(E)]
    [InlineData(Pt)]
    public static void ClassicShinyWurmpleBranchAndEggTelemetry(GameVersion version)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(version, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        IEncounterable enc = version.Generation == 3
            ? new EncounterEgg3((ushort)Species.Wurmple, version)
            : new EncounterEgg4((ushort)Species.Wurmple, version);
        var criteria = EncounterCriteria.Unrestricted with { Shiny = Shiny.Always, Nature = Nature.Adamant };
        foreach (var branch in new[] { WurmpleEvolution.Silcoon, WurmpleEvolution.Cascoon })
        {
            int candidates = 0;
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < 64; i++)
            {
                var pk = APILegality.TryGenerateClassicShinyEgg(enc, sav, criteria, out int searched, branch);
                pk.Should().NotBeNull();
                searched.Should().BeInRange(1, 8192);
                pk!.IsShiny.Should().BeTrue();
                pk.Nature.Should().Be(Nature.Adamant);
                WurmpleUtil.GetWurmpleEvoVal(pk.PID).Should().Be(branch);
                new LegalityAnalysis(pk).Valid.Should().BeTrue();
                candidates += searched;
            }
            System.Console.WriteLine($"Classic Wurmple {version} {branch}: hits=64/64 candidates={candidates} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
        }

        foreach (var species in new ushort[] { 265, 266, 267, 268, 269 })
        {
            var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(version), species);
            var generated = new List<PKM>();
            var cfg = new LivingDexConfig { IncludeForms = false, SetShiny = true };
            var report = sav.GenerateLivingDex(personal, cfg, generated.Add, CancellationToken.None);
            report.FailedTargets.Should().BeEmpty();
            var pk = generated.Should().ContainSingle().Subject;
            pk.IsShiny.Should().BeTrue();
            pk.Species.Should().Be(species);
            new LegalityAnalysis(pk).Valid.Should().BeTrue();
            if (species != (ushort)Species.Wurmple)
                WurmpleUtil.GetWurmpleEvoVal(pk.PID).Should().Be(WurmpleUtil.GetWurmpleEvoGroup(species));
            var stats = report.TargetResults.Should().ContainSingle().Subject.EggSearch;
            stats.Attempts.Should().Be(stats.Hits + stats.FallbackCalls);
            stats.CandidatePids.Should().BeLessThanOrEqualTo(stats.Attempts * 8192);
            System.Console.WriteLine($"Classic Wurmple dex {version} {species}: attempts={stats.Attempts} hits={stats.Hits} candidates={stats.CandidatePids} fallback={stats.FallbackCalls}");
        }
    }

    [Theory]
    [InlineData(E, (ushort)Species.Treecko)]
    [InlineData(E, (ushort)Species.Torchic)]
    [InlineData(FR, (ushort)Species.Omanyte)]
    [InlineData(Pt, (ushort)Species.Turtwig)]
    [InlineData(Pt, (ushort)Species.Cranidos)]
    [InlineData(HG, (ushort)Species.NidoranF)]
    [InlineData(HG, (ushort)Species.NidoranM)]
    [InlineData(E, (ushort)Species.NidoranF)]
    [InlineData(E, (ushort)Species.NidoranM)]
    [InlineData(E, (ushort)Species.Volbeat)]
    [InlineData(E, (ushort)Species.Illumise)]
    [InlineData(HG, (ushort)Species.Volbeat)]
    [InlineData(HG, (ushort)Species.Illumise)]
    public static void ClassicShinyEggFastPathDirectlySatisfiesCriteria(GameVersion version, ushort species)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(version, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        IEncounterable enc = version.Generation == 3
            ? new EncounterEgg3(species, version)
            : new EncounterEgg4(species, version);
        var criteria = EncounterCriteria.Unrestricted with
        {
            Shiny = Shiny.Always, Nature = Nature.Adamant,
            IV_HP = 31, IV_ATK = 31, IV_DEF = 31,
            IV_SPE = 31, IV_SPA = 0, IV_SPD = 31,
        };
        int total = 0;
        var watch = Stopwatch.StartNew();
        int repeats = Breeding.IsGenderSpeciesDetermination(species) ? 64 : 16;
        for (int i = 0; i < repeats; i++)
        {
            var pk = APILegality.TryGenerateClassicShinyEgg(enc, sav, criteria, out int searched);
            searched.Should().BeInRange(1, 8192);
            pk.Should().NotBeNull("direct fast path must not depend on random fallback");
            pk!.IsShiny.Should().BeTrue();
            pk.Nature.Should().Be(Nature.Adamant);
            pk.Species.Should().Be(species);
            if (Breeding.IsGenderSpeciesDetermination(species))
                Breeding.IsValidSpeciesBit34(pk.PID, pk.Gender).Should().BeTrue();
            pk.IV_HP.Should().Be(31);
            pk.IV_ATK.Should().Be(31);
            pk.IV_DEF.Should().Be(31);
            pk.IV_SPE.Should().Be(31);
            pk.IV_SPA.Should().Be(0);
            pk.IV_SPD.Should().Be(31);
            new LegalityAnalysis(pk).Valid.Should().BeTrue();
            total += searched;
        }
        System.Console.WriteLine($"Classic egg direct {version} {species}: hits={repeats}/{repeats} candidates={total} elapsed={watch.Elapsed.TotalMilliseconds:F3}ms");
    }

    [Theory]
    [InlineData(E, (ushort)Species.Treecko)]
    [InlineData(E, (ushort)Species.Torchic)]
    [InlineData(E, (ushort)Species.Mudkip)]
    [InlineData(FR, (ushort)Species.Omanyte)]
    [InlineData(FR, (ushort)Species.Kabuto)]
    [InlineData(Pt, (ushort)Species.Turtwig)]
    [InlineData(Pt, (ushort)Species.Chimchar)]
    [InlineData(Pt, (ushort)Species.Piplup)]
    [InlineData(Pt, (ushort)Species.Cranidos)]
    [InlineData(Pt, (ushort)Species.Shieldon)]
    [InlineData(HG, (ushort)Species.NidoranF)]
    [InlineData(HG, (ushort)Species.NidoranM)]
    public static void ClassicShinyEggGenerationPreservesLegality(GameVersion version, ushort species)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(version, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(version), species);
        for (int i = 0; i < 3; i++)
        {
            var cfg = new LivingDexConfig
            {
                IncludeForms = false, SetShiny = true,
                UseRecommendedBattleBuild = i != 0,
                UseRecommendedBattleNature = i != 0,
                UseRecommendedBattleIVs = i != 0,
            };
            var generated = new List<PKM>();
            var timer = Stopwatch.StartNew();
            var report = sav.GenerateLivingDex(personal, cfg, generated.Add, CancellationToken.None);
            timer.Stop();
            System.Console.WriteLine($"Classic shiny egg {version} {species} run={i+1}: {generated.Count} in {timer.Elapsed.TotalMilliseconds:F3}ms");
            report.FailedTargets.Should().BeEmpty();
            var pk = generated.Should().ContainSingle().Subject;
            pk.Species.Should().Be(species);
            pk.IsShiny.Should().BeTrue();
            new LegalityAnalysis(pk).Valid.Should().BeTrue();
        }
    }

    [Theory]
    [InlineData(FR)]
    [InlineData(LG)]
    [InlineData(Pt)]
    [InlineData(HG)]
    [InlineData(SS)]
    public static void ClassicNativeShinyUnownReverseGeneration(GameVersion version)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(version, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(version), (ushort)Species.Unown);
        for (int i = 0; i < 2; i++)
        {
            var cfg = new LivingDexConfig
            {
                IncludeForms = true, SetShiny = true,
                UseRecommendedBattleBuild = i != 0,
                UseRecommendedBattleNature = i != 0,
            };
            var generated = new List<PKM>();
            var timer = Stopwatch.StartNew();
            using var cancellation = new CancellationTokenSource(System.TimeSpan.FromMinutes(2));
            var report = sav.GenerateLivingDex(personal, cfg, generated.Add, cancellation.Token);
            timer.Stop();
            var reverse = report.TargetResults.Count(x => x.UnownSearch.AcceptedReverse);
            var slots = report.TargetResults.Sum(x => x.UnownSearch.ReverseSlots);
            var candidates = report.TargetResults.Sum(x => x.UnownSearch.CandidatePids);
            var fallback = report.TargetResults.Sum(x => x.UnownSearch.RandomFallbackCalls);
            System.Console.WriteLine($"Classic native shiny Unown {version} recommended={i != 0}: {generated.Count}/28 in {timer.ElapsedMilliseconds}ms; reverse={reverse}, slots={slots}, candidates={candidates}, fallback={fallback}");
            report.Cancelled.Should().BeFalse();
            report.FailedTargets.Should().BeEmpty();
            generated.Select(pk => pk.Form).Should().BeEquivalentTo(Enumerable.Range(0, 28).Select(x => (byte)x));
            generated.Should().OnlyContain(pk => pk.IsShiny && new LegalityAnalysis(pk).Valid);
            reverse.Should().BeGreaterThan(0);
            candidates.Should().BeLessThanOrEqualTo(slots * 32768);
        }
    }

    [Theory]
    [InlineData(E, (ushort)Species.Rayquaza)]
    [InlineData(E, (ushort)Species.Groudon)]
    [InlineData(FR, (ushort)Species.Mewtwo)]
    [InlineData(Pt, (ushort)Species.Darkrai)]
    [InlineData(Pt, (ushort)Species.Shaymin)]
    [InlineData(Pt, (ushort)Species.Giratina)]
    [InlineData(HG, (ushort)Species.HoOh)]
    public static void ClassicNativeShinyStaticGenerationRemainsLegal(GameVersion version, ushort species)
    {
        using var settings = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sav = BlankSaveFile.Get(version, "ALMUT");
        RecentTrainerCache.SetRecentTrainer(sav);
        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(version), species);
        var cfg = new LivingDexConfig { IncludeForms = false, SetShiny = true, UseRecommendedBattleBuild = true };
        for (int i = 0; i < 3; i++)
        {
            var generated = new List<PKM>();
            var timer = Stopwatch.StartNew();
            var report = sav.GenerateLivingDex(personal, cfg, generated.Add, CancellationToken.None);
            timer.Stop();
            System.Console.WriteLine($"Classic shiny static {version} {species} run={i+1}: {generated.Count} in {timer.ElapsedMilliseconds}ms");
            report.FailedTargets.Should().BeEmpty();
            var pk = generated.Should().ContainSingle().Subject;
            pk.Species.Should().Be(species);
            pk.IsShiny.Should().BeTrue();
            new LegalityAnalysis(pk).Valid.Should().BeTrue();
        }
    }

    [Theory]
    [InlineData(RD)]
    [InlineData(GN)]
    [InlineData(BU)]
    [InlineData(YW)]
    [InlineData(GD)]
    [InlineData(SI)]
    [InlineData(C)]
    public static void GBStarterShinyRequest_PreservesLegalityAndForm(GameVersion version)
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(version), (ushort)Species.Bulbasaur);
        for (int i = 0; i < 12; i++)
        {
            var generated = new List<PKM>();
            var report = trainer.GenerateLivingDex(personal, new LivingDexConfig { IncludeForms = true, SetShiny = true }, generated.Add, CancellationToken.None);
            report.FailedTargets.Should().BeEmpty($"iteration={i}; version={version}");
            generated.Should().ContainSingle();
            var pk = generated[0];
            pk.Species.Should().Be((ushort)Species.Bulbasaur);
            pk.Form.Should().Be(0);
            pk.IsShiny.Should().BeTrue($"iteration={i}; version={version}");
            new LegalityAnalysis(pk).Valid.Should().BeTrue();
        }
    }

    [Theory]
    [InlineData(R)]
    [InlineData(S)]
    [InlineData(E)]
    [InlineData(FR)]
    [InlineData(LG)]
    public static void Gen3JirachiShinyRequest_IsNotAffectedByFullDexSettings(GameVersion version)
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(version), (ushort)Species.Jirachi);
        var generated = new List<PKM>();

        var report = trainer.GenerateLivingDex(personal, new LivingDexConfig { SetShiny = true }, generated.Add, CancellationToken.None);

        report.Cancelled.Should().BeFalse();
        report.FailedTargets.Should().BeEmpty();
        generated.Should().ContainSingle();
        generated[0].IsShiny.Should().BeTrue("the shiny-capable Gen 3 WISHMKR encounter must honor the request");
        new LegalityAnalysis(generated[0]).Valid.Should().BeTrue();
    }

    [Fact]
    public static void ShinyArceusForm_FromBDSP_CanTransferIntoPLA()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var sourceTrainer = new SimpleTrainerInfo(BD) { OT = "ALMUT" };
        sourceTrainer.GetRandomEncounter((ushort)Species.Arceus, 1, true, false, out var source).Should().BeTrue();
        source.Should().NotBeNull();
        source!.Form.Should().Be(1);
        source.IsShiny.Should().BeTrue();
        new LegalityAnalysis(source).Valid.Should().BeTrue();

        var transferred = EntityConverter.ConvertToType(source, typeof(PA8), out _);
        transferred.Should().NotBeNull();
        transferred!.Form = 1;
        transferred.Form.Should().Be(1);
        transferred.IsShiny.Should().BeTrue();
        new LegalityAnalysis(transferred).Valid.Should().BeTrue();

        sourceTrainer.GetRandomEncounter((ushort)Species.Arceus, 0, true, false, out var normalSource).Should().BeTrue();
        var legendForm = EntityConverter.ConvertToType(normalSource!, typeof(PA8), out _);
        legendForm.Should().NotBeNull();
        legendForm!.Form = 18;
        legendForm.IsShiny.Should().BeTrue();
        new LegalityAnalysis(legendForm).Valid.Should().BeTrue();
    }

    [Fact]
    public static void ShinyGimmighoul_WithRecommendedBuildCanTransferIntoZA()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var trainer = new SimpleTrainerInfo(ZA) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(ZA), (ushort)Species.Gimmighoul);

        var generated = trainer.GenerateLivingDex(personal, new LivingDexConfig
        {
            IncludeForms = true,
            SetShiny = true,
            SetAlpha = false,
            UseRecommendedBattleBuild = true,
        }).ToArray();

        generated.Should().ContainSingle();
        generated[0].IsShiny.Should().BeTrue("a compatible shiny Scarlet/Violet source is available for Gimmighoul");
        new LegalityAnalysis(generated[0]).Valid.Should().BeTrue();
    }

    [Fact]
    public static void Gen7ZygardeShinyRequest_UsesTheDistributionEncounter()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var trainer = new SimpleTrainerInfo(UM) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(UM), (ushort)Species.Zygarde);

        var generated = trainer.GenerateLivingDex(personal, new LivingDexConfig { SetShiny = true }).ToArray();

        generated.Should().ContainSingle();
        generated[0].IsShiny.Should().BeTrue("a legal shiny Zygarde was distributed for Gen 7 games");
        new LegalityAnalysis(generated[0]).Valid.Should().BeTrue();
    }

    [Fact]
    public static void Gen7Zygarde_50PercentCanBeShinyBut10PercentIsLocked()
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var trainer = new SimpleTrainerInfo(UM) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(UM), (ushort)Species.Zygarde);
        var generated = trainer.GenerateLivingDex(personal, new LivingDexConfig
        {
            IncludeForms = true,
            SetShiny = true,
        }).ToArray();

        var fiftyPercent = generated.Single(pk => pk.Form == 0);
        var tenPercent = generated.Single(pk => pk.Form == 1);
        fiftyPercent.IsShiny.Should().BeTrue("the Gen 7 shiny Zygarde distribution is the 50% form");
        tenPercent.IsShiny.Should().BeFalse("the embedded legal distribution records do not provide a shiny 10% form");
        new LegalityAnalysis(fiftyPercent).Valid.Should().BeTrue();
        new LegalityAnalysis(tenPercent).Valid.Should().BeTrue();
    }

    [Theory]
    [InlineData((ushort)Species.Celebi, 1)]
    [InlineData((ushort)Species.Deoxys, 4)]
    [InlineData((ushort)Species.Darkrai, 1)]
    [InlineData((ushort)Species.Shaymin, 2)]
    [InlineData((ushort)Species.Genesect, 5)]
    public static void USUM_HistoricalShinySourcesRemainLegal(ushort species, int forms)
    {
        using var settings = APILegality.EnterSettingsScope();
        LivingDexPerformanceRegressionTests.ApplyActualRuntimeSettings();
        try
        {
            var sav = BlankSaveFile.Get(US, "ALMUT");
            RecentTrainerCache.SetRecentTrainer(sav);
            var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(US), species);
            var cfg = new LivingDexConfig
            {
                IncludeForms = true, SetShiny = true, UseRecommendedBattleBuild = true,
            };
            var generated = new List<PKM>();
            var report = sav.GenerateLivingDex(personal, cfg, generated.Add, CancellationToken.None);
            report.FailedTargets.Should().BeEmpty(string.Join(" | ", report.TargetResults.Where(z => !z.Succeeded).Select(z => z.FinalLegalityReport)));
            generated.Should().HaveCount(forms);
            generated.Select(pk => pk.Form).Should().BeEquivalentTo(System.Linq.Enumerable.Range(0, forms).Select(x => (byte)x));
            generated.Should().OnlyContain(pk => pk.IsShiny && new LegalityAnalysis(pk).Valid);
        }
        finally
        {
            TrainerSettings.Clear();
        }
    }

    [Theory]
    [InlineData(US)]
    [InlineData(UM)]
    public static void USUM_CrystalVCCelebiShinyTransferIsRepeatable(GameVersion version)
    {
        using var settings = APILegality.EnterSettingsScope();
        LivingDexPerformanceRegressionTests.ApplyActualRuntimeSettings();
        var originalLanguage = GameInfo.CurrentLanguage;
        GameInfo.CurrentLanguage = "zh-Hans";
        try
        {
            var sav = BlankSaveFile.Get(version, "ALMUT");
            RecentTrainerCache.SetRecentTrainer(sav);
            var personal = new SingleSpeciesPersonalTable(GameData.GetPersonal(version), (ushort)Species.Celebi);
            var cfg = new LivingDexConfig { IncludeForms = true, SetShiny = true, UseRecommendedBattleBuild = true };
            for (int iteration = 0; iteration < 8; iteration++)
            {
                var generated = new List<PKM>();
                var report = sav.GenerateLivingDex(personal, cfg, generated.Add, CancellationToken.None);
                report.FailedTargets.Should().BeEmpty(string.Join(" | ", report.TargetResults.Where(z => !z.Succeeded).Select(z => z.FinalLegalityReport)));
                generated.Should().ContainSingle();
                var pk = generated.Single();
                pk.Version.Should().Be(C);
                pk.IsShiny.Should().BeTrue();
                pk.Format.Should().Be(7);
                pk.FatefulEncounter.Should().BeTrue();
                pk.MetLocation.Should().Be(Locations.Transfer2);
                new LegalityAnalysis(pk).Valid.Should().BeTrue();
            }
        }
        finally
        {
            GameInfo.CurrentLanguage = originalLanguage;
            TrainerSettings.Clear();
        }
    }

    [Theory]
    [InlineData(US)]
    [InlineData(UM)]
    public static void USUM_FullRuntimeSettings_AllFormsShinyComplete(GameVersion version)
    {
        using var settings = APILegality.EnterSettingsScope();
        LivingDexPerformanceRegressionTests.ApplyActualRuntimeSettings();
        Legalizer.EnableEasterEggs = false;
        var originalLanguage = GameInfo.CurrentLanguage;
        GameInfo.CurrentLanguage = "zh-Hans";
        try
        {
            APILegality.PriorityOrder = [US, ZA, VL, SL, SP, BD, PLA, SH, SW, GE, GP, C, SI, GD, YW, BU, GN, RD, GO, UM, MN, SN, OR, AS, Y, X, B2, W2, B, W, BATREV, CXD, Pt, P, D, SS, HG, LG, FR, E, R, S, CP];
            EncounterMovesetGenerator.PriorityList = [EncounterTypeGroup.Egg, EncounterTypeGroup.Mystery, EncounterTypeGroup.Static, EncounterTypeGroup.Trade, EncounterTypeGroup.Slot];
            var sav = BlankSaveFile.Get(version, "ALMUT");
            RecentTrainerCache.SetRecentTrainer(sav);
            var config = new LivingDexConfig
            {
                IncludeForms = true, SetShiny = true, SetAlpha = true,
                TransferVersion = ZA, UseRecommendedBattleBuild = true,
                UseRecommendedBattleNature = true, UseRecommendedBattleIVs = true,
                UseRecommendedBattleEVs = true, UseRecommendedBattleMoves = true,
            };
            var generated = new List<PKM>();
            using var cancel = new CancellationTokenSource(System.TimeSpan.FromMinutes(8));
            var timer = Stopwatch.StartNew();
            var report = sav.GenerateLivingDex(sav.Personal, config, generated.Add, cancel.Token);
            timer.Stop();
            LivingDexAcceptanceAudit.Write(version, config, generated, report, timer.Elapsed);
            var expected = GetExpectedAllFormTargets(sav.Personal, sav.Context, sav.Generation);
            System.Console.WriteLine($"USUM full runtime {version}: expected={expected.Length}, generated={generated.Count}, failed={report.FailedTargets.Length}, elapsed={timer.ElapsedMilliseconds}ms, cancelled={report.Cancelled}");
            foreach (var result in report.TargetResults.OrderByDescending(z => z.ElapsedMilliseconds).Take(20))
                System.Console.WriteLine($"Slow target {result.Target.Species}:{result.Target.Form} {result.ElapsedMilliseconds:F2}ms success={result.Succeeded}");
            var failures = string.Join(" | ", report.TargetResults.Where(z => !z.Succeeded).Select(z => $"{z.Target.Species}:{z.Target.Form} {z.FailureReason} {z.FinalLegalityReport}"));
            report.Cancelled.Should().BeFalse();
            report.FailedTargets.Should().BeEmpty(failures);
            report.Generated.Should().Be(generated.Count);
            generated.Select(pk => (pk.Species, pk.Form, GetFormArgument(pk))).Should().BeEquivalentTo(expected);
            generated.Should().OnlyContain(pk => new LegalityAnalysis(pk).Valid);
            generated.Where(pk => !pk.IsShiny && !IsExpectedShinyPreferenceFallback(sav, pk)).Should().BeEmpty();
        }
        finally
        {
            GameInfo.CurrentLanguage = originalLanguage;
            TrainerSettings.Clear();
        }
    }

    [Theory]
    [MemberData(nameof(GetSupportedMainlineVersions))]
    public static void AllFormsLivingDex_IsCompleteAndLegalForEverySupportedMainlineVersion(GameVersion version)
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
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

        var timer = Stopwatch.StartNew();
        var report = trainer.GenerateLivingDex(personal, config, generated.Add, CancellationToken.None);
        timer.Stop();
        LivingDexAcceptanceAudit.Write(version, config, generated, report, timer.Elapsed);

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
        AssertSpeciesCoverage(generated, personal, version);

        var targetKeys = report.TargetResults
            .Select(result => (result.Target.Species, result.Target.Form, result.Target.FormArgument))
            .ToArray();
        targetKeys.Should().OnlyHaveUniqueItems();
        AssertAllFormTargets(targetKeys, personal, trainer.Context, trainer.Generation, version);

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
    public static void AllFormsShinyLivingDex_IsCompleteAndLegalForEverySupportedMainlineVersion(GameVersion version) =>
        VerifyShinyAllFormsLivingDex(version, false);

    private static readonly GameVersion[] RecommendedBuildRepresentativeVersions =
        [E, Pt, B2, X, UM, SW, ZA];

    public static IEnumerable<object[]> GetRecommendedBuildVersions() =>
        RecommendedBuildRepresentativeVersions.Select(version => new object[] { version });

    [Theory]
    [MemberData(nameof(GetRecommendedBuildVersions))]
    public static void AllFormsShinyRecommendedLivingDex_IsCompleteAndLegalForRepresentativeVersions(GameVersion version) =>
        VerifyShinyAllFormsLivingDex(version, true);
    private static void VerifyShinyAllFormsLivingDex(GameVersion version, bool useRecommendedBattleBuild)
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
        var trainer = new SimpleTrainerInfo(version) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = GameData.GetPersonal(version);
        var generated = new List<PKM>();
        var config = new LivingDexConfig
        {
            IncludeForms = true,
            SetShiny = true,
            SetAlpha = false,
            UseRecommendedBattleBuild = useRecommendedBattleBuild,
        };

        var timer = Stopwatch.StartNew();
        var report = trainer.GenerateLivingDex(personal, config, generated.Add, CancellationToken.None);
        timer.Stop();
        LivingDexAcceptanceAudit.Write(version, config, generated, report, timer.Elapsed);
        var eggAttempts = report.TargetResults.Sum(x => x.EggSearch.Attempts);
        var eggHits = report.TargetResults.Sum(x => x.EggSearch.Hits);
        var eggFallbacks = report.TargetResults.Sum(x => x.EggSearch.FallbackCalls);
        var eggCandidates = report.TargetResults.Sum(x => x.EggSearch.CandidatePids);
        eggAttempts.Should().Be(eggHits + eggFallbacks);
        eggCandidates.Should().BeLessThanOrEqualTo(eggAttempts * 8192);
        if (version.Generation is 3 or 4)
            eggHits.Should().BeGreaterThan(0, "full shiny dex must exercise the classic egg fast path");
        System.Console.WriteLine($"Classic egg matrix {version}: attempts={eggAttempts} hits={eggHits} candidates={eggCandidates} fallback={eggFallbacks}");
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
        AssertSpeciesCoverage(generated, personal, version);

        var targetKeys = report.TargetResults
            .Select(result => (result.Target.Species, result.Target.Form, result.Target.FormArgument))
            .ToArray();
        var generatedKeys = generated
            .Select(pk => (pk.Species, pk.Form, GetFormArgument(pk)))
            .ToArray();
        targetKeys.Should().OnlyHaveUniqueItems();
        generatedKeys.Should().OnlyHaveUniqueItems();
        AssertAllFormTargets(targetKeys, personal, trainer.Context, trainer.Generation, version);
        generatedKeys.Should().BeEquivalentTo(targetKeys,
            $"the streamed shiny entries must cover each persisted all-forms target for {version}");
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
            .BeEmpty($"all-forms shiny Living Dex should only relax shiny for locked or encounter-constrained targets in {version}");
    }

    [Theory]
    [InlineData(PLA)]
    [InlineData(ZA)]
    public static void AllFormsShinyAlphaLivingDex_IsCompleteAndLegalForAlphaVersions(GameVersion version)
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        ConfigureGeneration();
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

        var timer = Stopwatch.StartNew();
        var report = trainer.GenerateLivingDex(personal, config, generated.Add, CancellationToken.None);
        timer.Stop();
        LivingDexAcceptanceAudit.Write(version, config, generated, report, timer.Elapsed);

        report.Cancelled.Should().BeFalse();
        report.FailedTargets.Should().BeEmpty(
            $"every legal all-forms shiny Alpha target should resolve for {version}");
        report.TargetResults.Should().NotBeEmpty();
        report.TargetResults.Should().OnlyContain(result => result.Succeeded);
        report.Generated.Should().Be(generated.Count);
        AssertSpeciesCoverage(generated, personal, version);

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
        generated
            .Where(pk => !pk.IsShiny && !IsExpectedShinyPreferenceFallback(trainer, pk, allowPLAArceusAlpha: true))
            .Select(pk =>
            {
                var analysis = new LegalityAnalysis(pk);
                return $"{GameInfo.Strings.Species[pk.Species]}:{pk.Form} format={pk.Format} encounter={analysis.EncounterOriginal?.GetType().Name} encounterShiny={analysis.EncounterOriginal?.Shiny}";
            })
            .Should()
            .BeEmpty($"all-forms shiny Alpha Living Dex should only relax shiny for locked or encounter-constrained targets in {version}");
    }

    private static void AssertSpeciesCoverage(IEnumerable<PKM> generated, IPersonalTable personal, GameVersion version)
    {
        // Derive the species oracle from game data, independently of the generator's target report.
        var expectedSpecies = Enumerable.Range(1, personal.MaxSpeciesID)
            .Select(id => (ushort)id)
            .Where(personal.IsSpeciesInGame);
        generated.Select(pk => pk.Species).Distinct().Should().BeEquivalentTo(expectedSpecies,
            $"every available species must have a stored target in {version}");
    }
    private static uint GetFormArgument(PKM pk) =>
        pk.Species == (ushort)Species.Alcremie && pk is IFormArgument argument
            ? argument.FormArgument
            : 0;

    private static (ushort Species, byte Form, uint FormArgument)[] GetExpectedAllFormTargets(
        IPersonalTable personal,
        EntityContext context,
        byte generation)
    {
        const int alcremieDecorations = 7;
        var targets = new List<(ushort Species, byte Form, uint FormArgument)>();
        var strings = GameInfo.Strings;
        for (int id = 1; id <= personal.MaxSpeciesID; id++)
        {
            var species = (ushort)id;
            if (!personal.IsSpeciesInGame(species))
                continue;

            var formCount = (int)personal[species].FormCount;
            if (formCount == 1 && FormInfo.HasFormSelection(personal[species], species, generation))
                formCount = FormConverter.GetFormList(species, strings.types, strings.forms, GameInfo.GenderSymbolUnicode, context).Length;
            if (species == (ushort)Species.Alcremie)
                formCount *= alcremieDecorations;

            for (int index = 0; index < formCount; index++)
            {
                var form = (byte)index;
                uint formArgument = 0;
                if (species == (ushort)Species.Alcremie)
                {
                    form = (byte)(index / alcremieDecorations);
                    formArgument = (uint)(index % alcremieDecorations);
                }

                if (!personal.IsPresentInGame(species, form) || IsExcludedLivingDexForm(species, form, context, generation))
                    continue;

                targets.Add((species, form, formArgument));
            }
        }

        return [.. targets];
    }

    private static void AssertAllFormTargets(
        (ushort Species, byte Form, uint FormArgument)[] actual,
        IPersonalTable personal,
        EntityContext context,
        byte generation,
        GameVersion version)
    {
        var expected = GetExpectedAllFormTargets(personal, context, generation).ToHashSet();
        var found = actual.ToHashSet();
        var missing = expected.Except(found).Take(24).ToArray();
        var unexpected = found.Except(expected).Take(24).ToArray();
        missing.Should().BeEmpty($"the all-form generator omitted targets for {version}; missing={string.Join(", ", missing)}");
        unexpected.Should().BeEmpty($"the all-form generator emitted targets outside the game's stored forms for {version}; unexpected={string.Join(", ", unexpected)}");
    }

    private static bool IsExcludedLivingDexForm(ushort species, byte form, EntityContext context, byte generation)
    {
        if (FormInfo.IsLordForm(species, form, context) ||
            FormInfo.IsBattleOnlyForm(species, form, generation) ||
            FormInfo.IsFusedForm(species, form, generation) ||
            (FormInfo.IsTotemForm(species, form) && context is not EntityContext.Gen7))
            return true;

        return (Species)species switch
        {
            Species.Floette when form == 5 && context < EntityContext.Gen9a => true,
            Species.Shaymin or Species.Furfrou or Species.Hoopa when form != 0 && generation <= 6 => true,
            Species.Arceus when generation == 4 && form == 9 => true,
            Species.Greninja when context == EntityContext.Gen9a && form == 1 => true,
            Species.Scatterbug when context == EntityContext.Gen9a && form != 4 => true,
            Species.Spewpa or Species.Vivillon when context == EntityContext.Gen9a && form is not (4 or 8) => true,
            Species.Scatterbug or Species.Spewpa when form == 19 => true,
            Species.Zygarde when context == EntityContext.Gen9a && form is 0 or 1 => true,
            Species.Magearna when (context is EntityContext.Gen7 or EntityContext.Gen9a) && form == 1 => true,
            Species.Gimmighoul when context == EntityContext.Gen9a && form == 1 => true,
            Species.Koraidon or Species.Miraidon when form != 0 => true,
            _ => false,
        };
    }

    private sealed class SingleSpeciesPersonalTable(IPersonalTable inner, ushort species) : IPersonalTable
    {
        public ushort MaxSpeciesID => species;
        public int Count => inner.Count;
        public PersonalInfo this[int index] => inner[index];
        public PersonalInfo this[ushort requestedSpecies, byte form] => inner[requestedSpecies, form];
        public PersonalInfo GetFormEntry(ushort requestedSpecies, byte form) => inner.GetFormEntry(requestedSpecies, form);
        public int GetFormIndex(ushort requestedSpecies, byte form) => inner.GetFormIndex(requestedSpecies, form);
        public bool IsSpeciesInGame(ushort requestedSpecies) => requestedSpecies == species;
        public bool IsPresentInGame(ushort requestedSpecies, byte form) => requestedSpecies == species;
    }

    private static bool IsExpectedShinyPreferenceFallback(ITrainerInfo trainer, PKM pk, bool allowPLAArceusAlpha = false)
    {
        var analysis = new LegalityAnalysis(pk);
        if (!analysis.Valid)
            return false;

        if (SimpleEdits.IsShinyLockedSpeciesForm(pk.Species, pk.Form) ||
            (trainer.Context is EntityContext.Gen1 or EntityContext.Gen2) && pk.Species == (ushort)Species.Mew ||
            trainer.Context == EntityContext.Gen7b && pk.Species == (ushort)Species.Mew ||
            trainer.Context == EntityContext.Gen7 && pk.Species == (ushort)Species.Zeraora ||
            trainer.Context == EntityContext.Gen1 && pk.Species == (ushort)Species.Jynx ||
            trainer.Context == EntityContext.Gen2 && pk.Species == (ushort)Species.Unown && pk.Form is not (8 or 21) ||
            pk.Species == (ushort)Species.Vivillon && pk.Form is 18 or 19)
            return true;

        if (analysis.EncounterOriginal?.Shiny != Shiny.Never)
            return false;

        return (pk.Species == (ushort)Species.Celebi && pk.Format is >= 3 and <= 6) ||
            (trainer.Context == EntityContext.Gen5 && (pk.Species == (ushort)Species.Reshiram || pk.Species == (ushort)Species.Zekrom)) ||
            (trainer.Context == EntityContext.Gen6 && pk.Species == (ushort)Species.Zygarde) ||
            (trainer.Context == EntityContext.Gen7 && pk.Species == (ushort)Species.Zygarde && pk.Form == 1) ||
            (pk.Species == (ushort)Species.Arceus && pk.Format is 4 or 5) ||
            (pk.Species == (ushort)Species.Meloetta && pk.Format is >= 5 and <= 7) ||
            trainer.Context == EntityContext.Gen7 && FormInfo.IsTotemForm(pk.Species, pk.Form) ||
            trainer.Context == EntityContext.Gen7b && pk.Species == (ushort)Species.Pikachu && pk.Form == 8 ||
            trainer.Context == EntityContext.Gen7b && pk.Species == (ushort)Species.Eevee && pk.Form == 1 ||
            trainer.Context == EntityContext.Gen9a && (pk.Species == (ushort)Species.Floette && pk.Form == 5 || pk.Species == (ushort)Species.Meloetta) ||
            allowPLAArceusAlpha && trainer.Context == EntityContext.Gen8a && pk.Species == (ushort)Species.Arceus;
    }

    private static void ConfigureGeneration()
    {
        Legalizer.EnableEasterEggs = false;
        APILegality.SetAllLegalRibbons = false;
        APILegality.Timeout = 15;
    }
}
