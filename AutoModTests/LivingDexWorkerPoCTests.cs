using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using FluentAssertions;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;

namespace AutoModTests;

public static class LivingDexWorkerPoCTests
{
    static LivingDexWorkerPoCTests() => TestUtil.InitializePKHeXEnvironment();

    [Fact]
    public static void BuildSpeciesRanges_CoversAllSpeciesWithoutOverlap()
    {
        const int maxSpecies = 1025;
        var ranges = ModLogic.BuildSpeciesRanges(maxSpecies, requestedWorkers: 8);
        ranges.Should().NotBeEmpty();

        var seen = new HashSet<int>();
        foreach (var (start, end) in ranges)
        {
            start.Should().BeGreaterThan(0);
            end.Should().BeGreaterThanOrEqualTo(start);
            for (int i = start; i <= end; i++)
                seen.Add(i).Should().BeTrue("species indices should not overlap across ranges");
        }

        seen.Count.Should().Be(maxSpecies);
        seen.Min().Should().Be(1);
        seen.Max().Should().Be(maxSpecies);
    }

    [Fact]
    public static void GenerateLivingDexRange_RespectsRequestedSpeciesBounds()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.SL) { OT = "ALMUT" };
        var personal = GameData.GetPersonal(GameVersion.SL);
        var cfg = new LivingDexConfig { IncludeForms = false, SetShiny = false, SetAlpha = false };
        const int start = 1;
        const int end = 250;

        var ranged = trainer.GenerateLivingDexRange(personal, cfg, start, end).ToArray();
        ranged.Should().NotBeEmpty();
        ranged.Select(z => (int)z.Species).Should().OnlyContain(s => s >= start && s <= end);
        for (int i = 1; i < ranged.Length; i++)
            (ranged[i - 1].Species <= ranged[i].Species).Should().BeTrue();
    }

    [Fact]
    public static void GenerateLivingDex_MissingWorkerFallsBackToSequential()
    {
        var trainer = new SimpleTrainerInfo(GameVersion.E) { OT = "ALMUT" };
        RecentTrainerCache.SetRecentTrainer(trainer);
        var personal = GameData.GetPersonal(GameVersion.E);

        var workerCfg = new LivingDexConfig
        {
            IncludeForms = false,
            SetShiny = false,
            SetAlpha = false,
            UseMultiProcessWorker = true,
            WorkerCount = 4,
            WorkerExecutablePath = @"Z:\this\path\does\not\exist\alm-worker.exe",
        };

        var fallback = trainer.GenerateLivingDex(personal, workerCfg).ToArray();
        fallback.Should().NotBeEmpty();
        for (int i = 1; i < fallback.Length; i++)
            (fallback[i - 1].Species <= fallback[i].Species).Should().BeTrue();
    }

    [Fact]
    public static void WorkerProcess_SmallRangeJob_ProducesResult()
    {
        var workerPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "PKHeX.Core.AutoMod.Worker", "bin", "Debug", "net10.0", "PKHeX.Core.AutoMod.Worker.dll"));
        if (!File.Exists(workerPath))
            return;

        var temp = Path.Combine(Path.GetTempPath(), $"alm_worker_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);
        try
        {
            var jobPath = Path.Combine(temp, "job.json");
            var resultPath = Path.Combine(temp, "result.json");
            var job = new
            {
                StartSpeciesInclusive = 1,
                EndSpeciesInclusive = 30,
                Config = new LivingDexConfig { IncludeForms = false, SetShiny = false, SetAlpha = false },
                Trainer = new
                {
                    Version = GameVersion.E,
                    OT = "ALMUT",
                    TID16 = (ushort)12345,
                    SID16 = (ushort)54321,
                    Gender = (byte)0,
                    Language = (int)LanguageID.English,
                    Generation = (byte)3,
                    Context = EntityContext.Gen3,
                },
            };
            File.WriteAllText(jobPath, JsonSerializer.Serialize(job));

            var psi = new ProcessStartInfo
            {
                FileName = "dotnet",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            };
            psi.ArgumentList.Add(workerPath);
            psi.ArgumentList.Add("--job");
            psi.ArgumentList.Add(jobPath);
            psi.ArgumentList.Add("--result");
            psi.ArgumentList.Add(resultPath);

            using var process = Process.Start(psi);
            process.Should().NotBeNull();
            process!.WaitForExit(90_000).Should().BeTrue();
            process.ExitCode.Should().Be(0);
            File.Exists(resultPath).Should().BeTrue();

            var json = File.ReadAllText(resultPath);
            using var doc = JsonDocument.Parse(json);
            doc.RootElement.GetProperty("Success").GetBoolean().Should().BeTrue();
            doc.RootElement.GetProperty("PokemonDataBase64").GetArrayLength().Should().BeGreaterThan(0);
        }
        finally
        {
            try { Directory.Delete(temp, true); } catch { }
        }
    }
}
