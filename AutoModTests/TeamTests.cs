using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using System.Text;
using Xunit;
using static PKHeX.Core.GameVersion;

namespace AutoModTests;

/// <summary>
/// Class to test multiple large pastebins with a mix of legal/illegal mons
/// </summary>
[Trait("Category", "LongRunning")]
public static class TeamTests
{
    static TeamTests() => TestUtil.ResetMutableSettings();

    private static string TestPath => TestUtil.GetTestFolder("ShowdownSets");
    private static string LogDirectory => Path.Combine(Directory.GetCurrentDirectory(), "logs");

    // Archived team dumps intentionally contain a small set of requests that cannot be legalized
    // while MatchRequestedBuild is enabled: incompatible egg moves, unavailable event origins,
    // and transfer metadata that the destination format cannot represent. Keep their per-game
    // counts explicit. Counts are failed requests, not the number of diagnostics per request;
    // a single Pokémon can report multiple legality issues. Any count change must be reviewed.
    private static readonly Dictionary<(string Path, GameVersion Version), int> KnownUnlegalizableSetCounts = new()
    {
        [(AnubisPK3, US)] = 7,
        [(AnubisPK3, SN)] = 7,
        [(AnubisPK3, OR)] = 7,
        [(AnubisPK3, X)] = 7,
        [(AnubisPK3, B2)] = 7,
        [(AnubisPK3, B)] = 7,
        [(AnubisPK3, Pt)] = 7,
        [(AnubisPK3, E)] = 10,
        [(AnubisPK4, US)] = 2,
        [(AnubisPK4, SN)] = 2,
        [(AnubisPK4, OR)] = 2,
        [(AnubisPK4, X)] = 2,
        [(AnubisPK4, B2)] = 2,
        [(AnubisPK4, B)] = 2,
        [(AnubisPK4, Pt)] = 2,
        [(AnubisPK5, SW)] = 1,
        [(AnubisPK5, US)] = 3,
        [(AnubisPK5, SN)] = 3,
        [(AnubisPK5, OR)] = 3,
        [(AnubisPK5, X)] = 3,
        [(AnubisPK5, B2)] = 3,
        [(AnubisPA8, BD)] = 59,
        [(AnubisTPK8, SW)] = 1,
        [(RoCPA8, BD)] = 55,
        [(RoCPK5, SW)] = 4,
        [(RoCPK5, US)] = 4,
        [(RoCPK5, SN)] = 4,
        [(RoCPK5, OR)] = 4,
        [(RoCPK5, X)] = 4,
        [(RoCPK5, B2)] = 4,
    };

    private static int GetExpectedUnlegalizableSetCount(string path, GameVersion version) =>
        KnownUnlegalizableSetCounts.TryGetValue((path, version), out var count) ? count : 0;

    private static string[] GetKnownFailureDiagnostics(string path) => path switch
    {
        AnubisPK3 => ["These Egg Moves cannot be inherited in combination in this generation."],
        AnubisPK4 => ["These Egg Moves cannot be inherited in combination in this generation."],
        AnubisPK5 => ["Invalid Move 4: Invalid Move.", "Gift Encounter was never distributed with this language.", "These Egg Moves cannot be inherited in combination in this generation."],
        AnubisPA8 => ["Unable to match an encounter from origin game.", "Unable to match to a Mystery Gift in the database.", "Invalid Ribbons: Alpha Mark", "Invalid Ribbons: Birthday", "Should have at least 3 IVs = 31.", "Invalid Ribbons: Mightiest Mark"],
        AnubisTPK8 => ["Invalid Move 1: Invalid Move.", "Unable to match an encounter from origin game.", "PID should be equal to EC!", "Language ID should be <= KOR", "OT Name too short."],
        RoCPA8 => ["Unable to match an encounter from origin game.", "Unable to match to a Mystery Gift in the database.", "Invalid Ribbons: Alpha Mark"],
        RoCPK5 => ["Unable to match an encounter from origin game.", "Invalid Move", "Original Trainer Memory:", "Original Trainer Memory missing.", "PID should be equal to EC!", "Language ID should be <= KOR", "Nickname is empty.", "OT Name too short.", "Held item does not match Form.", "Country is not in 3DS region."],
        _ => [],
    };

    /// <summary>
    /// Runs verification for a specific test file against multiple game versions, checking for valid/invalid sets.
    /// 对特定的测试文件和多个游戏版本运行验证，检查有效/无效配置。
    /// </summary>
    /// <param name="file">The full path to the test file. / 测试文件的完整路径。</param>
    /// <param name="saves">The list of game versions to test against. / 要测试的游戏版本列表。</param>
    /// <returns>A list of test results. / 测试结果列表。</returns>
    private static List<TestResult> RunVerification(string file, ReadOnlySpan<GameVersion> saves)
    {
        var results = new List<TestResult>(saves.Length);
        foreach (var s in saves)
        {
            var result = new TestResult(s);
            results.Add(result);
            var sav = BlankSaveFile.Get(s, "ALMUT");
            RecentTrainerCache.SetRecentTrainer(sav);

            var lines = File.ReadAllLines(file).Where(z => !z.StartsWith("====="));
            var sets = ShowdownParsing.GetShowdownSets(lines).ToList();

            bool paTransfer = file.Contains("pa8") && s is BD or SP;
            if (paTransfer)
            {
                // Edge case checks for transfers
                // Test PA8 files in BD without moves
                foreach (var set in sets)
                    Array.Clear(set.Moves);
                sets.RemoveAll(z => z is { Species: (ushort)Species.Giratina, Form: 1 });
            }

            // Filter sets based on if they are present in destination game
            var personal = sav.Personal;
            var filter = sets
                .Where(z => personal.IsPresentInGame(z.Species, z.Form))
                .DistinctBy(z => z.Text);

            sets = [.. filter];
            for (int i = 0; i < sets.Count; i++)
            {
                var set = sets[i];
                if (set.Species == 0)
                    continue;

                try
                {
                    Debug.Write($"Checking Set {i:000} [Species: {(Species)set.Species}] from File {file} using Save {s}: ");
                    var regen = new RegenTemplate(set, sav.Generation);
                    var almres = sav.GetLegalFromSet(regen);
                    var la = new LegalityAnalysis(almres.Created);
                    if (set.InvalidLines.Count > 0 && set.InvalidLines[0].Type != BattleTemplateParseErrorType.HiddenPowerIncompatibleIVs)
                    {
                        result.Failed.Add(new(regen, new LegalityAnalysis(almres.Created), almres.Status));
                        continue;
                    }
                    if (la.Valid)
                    {
                        Debug.WriteLine("Valid");
                        result.Legal.Add(regen);
                    }
                    else
                    {
                        result.Failed.Add(new(regen, la, almres.Status));
                        Debug.WriteLine($"Invalid Set for {(Species)set.Species} in file {file} with set: {regen.Text}");
                    }
                }
                catch
                {
                    Debug.WriteLine($"Exception for {(Species)set.Species} in file {file} with set: {set.Text}");
                }
            }
        }
        return results;
    }

    [Theory]
    [InlineData(AnubisPA8, new[] { PLA, BD })]
    [InlineData(AnubisPB7, new[] { SW, GP })]
    [InlineData(AnubisPB8, new[] { BD })]
    [InlineData(AnubisPK2, new[] { C })]
    [InlineData(AnubisPK3, new[] { SW, US, SN, OR, X, B2, B, Pt, E })]
    [InlineData(AnubisPK4, new[] { SW, US, SN, OR, X, B2, B, Pt })]
    [InlineData(AnubisPK5, new[] { SW, US, SN, OR, X, B2 })]
    [InlineData(AnubisPK6, new[] { SW, US, SN, OR })]
    [InlineData(AnubisPK7, new[] { SW, US })]
    [InlineData(AnubisPK8, new[] { SW })]
    [InlineData(AnubisPK9, new[] { SL })]
    [InlineData(AnubisPA9, new[] { ZA })]
    [InlineData(AnubisNTPB7, new[] { GE })]
    [InlineData(AnubisTPK7, new[] { SW, US })]
    [InlineData(AnubisTPK8, new[] { SW })]
    [InlineData(AnubisVCPK7, new[] { SW, US })]
    [InlineData(RoCPA8, new[] { PLA, BD })]
    [InlineData(RoCPB7, new[] { SW, GP })]
    [InlineData(RoCPB8, new[] { BD })]
    [InlineData(RoCPK1, new[] { RD, C })]
    [InlineData(RoCPK2, new[] { C })]
    [InlineData(RoCPK3, new[] { SW, US, SN, OR, X, B2, B, Pt, E })]
    [InlineData(RoCPK4, new[] { SW, US, SN, OR, X, B2, B, Pt })]
    [InlineData(RoCPK5, new[] { SW, US, SN, OR, X, B2 })]
    [InlineData(RoCPK6, new[] { SW, US, SN, OR })]
    [InlineData(RoCPK7, new[] { SW, US })]
    [InlineData(RoCPK8, new[] { SW })]
    [InlineData(RoCPK9, new[] { SL })]
    [InlineData(RoCNTPK1, new[] { RD })]
    [InlineData(RoCNTPK3, new[] { E })]
    [InlineData(RoCNTPK4, new[] { Pt })]
    [InlineData(RoCNTPK5, new[] { B2, B })]
    [InlineData(RoCNTPK6, new[] { OR })]
    [InlineData(RoCNTPK7, new[] { US })]
    [InlineData(RoCVCPK7, new[] { SW, US })]
    [InlineData(UnderlevelPK1, new[] { RD, C })]
    [InlineData(UnderlevelPK2, new[] { C })]
    [InlineData(UnderlevelPK3, new[] { SW, US, SN, OR, X, B2, B, Pt, E })]
    [InlineData(UnderlevelPK4, new[] { SW, US, SN, OR, X, B2, B, Pt })]
    [InlineData(UnderlevelPK5, new[] { SW, US, SN, OR, X, B2 })]
    [InlineData(UnderlevelPK6, new[] { SW, US, SN, OR })]
    [InlineData(UnderlevelPK7, new[] { SW, US })]
    [InlineData(UnderlevelNTPK4, new[] { Pt })]
    [InlineData(UnderlevelVCPK7, new[] { SW, US })]
    /// <summary>
    /// Verifies that the sets in the specified file produce legal Pokémon for the given game versions.
    /// 验证指定文件中的配置是否能为给定的游戏版本生成合法的宝可梦。
    /// </summary>
    /// <param name="path">The relative path to the test file. / 测试文件的相对路径。</param>
    /// <param name="testversions">The array of game versions to test. / 要测试的游戏版本数组。</param>
    public static void VerifyFile(string path, GameVersion[] testversions)
    {
        using var settingsScope = APILegality.EnterSettingsScope();
        TestUtil.ResetMutableSettings();
        Directory.CreateDirectory(LogDirectory);
        var full = Path.Combine(TestPath, path);
        var dev = APILegality.EnableDevMode;
        APILegality.EnableDevMode = true;

        List<TestResult> res;
        try
        {
            res = RunVerification(full, testversions);
        }
        finally
        {
            APILegality.EnableDevMode = dev;
        }

        var error = new StringBuilder();
        foreach (var result in res)
        {
            if (result.Failed.Count == 0)
                continue;

            error.AppendLine($"=============== GameVersion: {result.Version} ===============");
            foreach (var failed in result.Failed)
            {
                error.AppendLine(failed.Set.Text);
                error.AppendLine(failed.Result.Report());
                error.AppendLine();
            }
        }

        if (error.Length != 0)
        {
            var fileName = $"{Path.GetFileName(path).Replace('.', '_')}{DateTime.Now:_yyyy-MM-dd-HH-mm-ss}.log";
            var dest = Path.Combine(LogDirectory, fileName);
            File.WriteAllText(dest, error.ToString());
        }

        foreach (var result in res)
        {
            var expectedCount = GetExpectedUnlegalizableSetCount(path, result.Version);
            var failedSetNames = result.Failed
                .Select(f => f.Set.Text.Split('\n')[0].Trim())
                .ToArray();
            failedSetNames.Should().HaveCount(expectedCount,
                $"only the audited, unsatisfiable source requests are expected for {result.Version}; failed sets: {string.Join(", ", failedSetNames)}");

            if (result.Failed.Count > 0)
                result.Failed.Should().OnlyContain(f => f.Status == LegalizationResult.Failed && !f.Result.Valid);
        }

        var reports = string.Join(Environment.NewLine, res.SelectMany(z => z.Failed).Select(z => z.Result.Report()));
        foreach (var diagnostic in GetKnownFailureDiagnostics(path))
            reports.Should().Contain(diagnostic, $"the audited failures for {Path.GetFileName(path)} should retain their known cause");
    }

    // Anubis test file paths
    private const string AnubisPA8 = "Anubis Tests/Anubis - pa8.txt";
    private const string AnubisPB7 = "Anubis Tests/Anubis - pb7.txt";
    private const string AnubisPB8 = "Anubis Tests/Anubis - pb8.txt";
    private const string AnubisPK2 = "Anubis Tests/Anubis - pk2.txt";
    private const string AnubisPK3 = "Anubis Tests/Anubis - pk3.txt";
    private const string AnubisPK4 = "Anubis Tests/Anubis - pk4.txt";
    private const string AnubisPK5 = "Anubis Tests/Anubis - pk5.txt";
    private const string AnubisPK6 = "Anubis Tests/Anubis - pk6.txt";
    private const string AnubisPK7 = "Anubis Tests/Anubis - pk7.txt";
    private const string AnubisPK8 = "Anubis Tests/Anubis - pk8.txt";
    private const string AnubisPK9 = "Anubis Tests/Anubis - pk9.txt";
    private const string AnubisPA9 = "Anubis Tests/Anubis - pa9.txt";
    private const string AnubisNTPB7 = "Anubis Tests/Anubis notransfer - pb7.txt";
    private const string AnubisTPK7 = "Anubis Tests/Anubis transferred - pk7.txt";
    private const string AnubisTPK8 = "Anubis Tests/Anubis transferred - pk8.txt";
    private const string AnubisVCPK7 = "Anubis Tests/Anubis VC - pk7.txt";

    // RoC's PC test file paths
    private const string RoCPA8 = "RoCs-PC Tests/RoC - pa8.txt";
    private const string RoCPB7 = "RoCs-PC Tests/RoC - pb7.txt";
    private const string RoCPB8 = "RoCs-PC Tests/RoC - pb8.txt";
    private const string RoCPK1 = "RoCs-PC Tests/RoC - pk1.txt";
    private const string RoCPK2 = "RoCs-PC Tests/RoC - pk2.txt";
    private const string RoCPK3 = "RoCs-PC Tests/RoC - pk3.txt";
    private const string RoCPK4 = "RoCs-PC Tests/RoC - pk4.txt";
    private const string RoCPK5 = "RoCs-PC Tests/RoC - pk5.txt";
    private const string RoCPK6 = "RoCs-PC Tests/RoC - pk6.txt";
    private const string RoCPK7 = "RoCs-PC Tests/RoC - pk7.txt";
    private const string RoCPK8 = "RoCs-PC Tests/RoC - pk8.txt";
    private const string RoCPK9 = "RoCs-PC Tests/RoC - pk9.txt";
    private const string RoCNTPK1 = "RoCs-PC Tests/RoC notransfer - pk1.txt";
    private const string RoCNTPK3 = "RoCs-PC Tests/RoC notransfer - pk3.txt";
    private const string RoCNTPK4 = "RoCs-PC Tests/RoC notransfer - pk4.txt";
    private const string RoCNTPK5 = "RoCs-PC Tests/RoC notransfer - pk5.txt";
    private const string RoCNTPK6 = "RoCs-PC Tests/RoC notransfer - pk6.txt";
    private const string RoCNTPK7 = "RoCs-PC Tests/RoC notransfer - pk7.txt";
    private const string RoCVCPK7 = "RoCs-PC Tests/RoC VC - pk7.txt";

    // Underleveled test file paths
    private const string UnderlevelPK1 = "Underleveled Tests/Underlevel - pk1.txt";
    private const string UnderlevelPK2 = "Underleveled Tests/Underlevel - pk2.txt";
    private const string UnderlevelPK3 = "Underleveled Tests/Underlevel - pk3.txt";
    private const string UnderlevelPK4 = "Underleveled Tests/Underlevel - pk4.txt";
    private const string UnderlevelPK5 = "Underleveled Tests/Underlevel - pk5.txt";
    private const string UnderlevelPK6 = "Underleveled Tests/Underlevel - pk6.txt";
    private const string UnderlevelPK7 = "Underleveled Tests/Underlevel - pk7.txt";
    private const string UnderlevelNTPK4 = "Underleveled Tests/Underlevel notransfer - pk4.txt";
    private const string UnderlevelVCPK7 = "Underleveled Tests/Underlevel VC - pk7.txt";

    public record TestResult(GameVersion Version)
    {
        public readonly List<FailedTest> Failed = [];
        public readonly List<RegenTemplate> Legal = [];
    }

    public record FailedTest(RegenTemplate Set, LegalityAnalysis Result, LegalizationResult Status);
}
