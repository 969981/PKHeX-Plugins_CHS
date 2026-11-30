using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using Xunit.Abstractions;

namespace AutoModTests;

public class BoxReportGeneratorTests_MarkdownBenchmark(ITestOutputHelper output)
{
    [ReportBenchmarkFact]
    public void CompareMarkdownAssetPipeline()
    {
        TestUtil.InitializePKHeXEnvironment();
        int count = int.Parse(Environment.GetEnvironmentVariable("BOX_REPORT_COUNT") ?? "1000", CultureInfo.InvariantCulture);
        string fixture = Environment.GetEnvironmentVariable("BOX_REPORT_FIXTURE") ?? "mixed";
        string version = Environment.GetEnvironmentVariable("BOX_REPORT_VERSION") ?? "candidate";
        string repeat = Environment.GetEnvironmentVariable("BOX_REPORT_REPEAT") ?? "1";
        string resultDir = Environment.GetEnvironmentVariable("BOX_REPORT_RESULTS") ?? Path.GetTempPath();
        Directory.CreateDirectory(resultDir);
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var input = Enumerable.Range(0, count).Select(i => CreatePokemon(i, fixture)).ToList();
            int types = input.Select(pk => pk.GetType()).Distinct().Count();
            int species = input.Select(pk => pk.Species).Distinct().Count();
            types.Should().Be(fixture == "mixed" ? 13 : 1);
            species.Should().Be(fixture == "mixed" ? 6 : 151);
            var options = new BoxReportOptions
            {
                ExportMarkdown = true, ExportPDF = false, ExportDOCX = false,
                ExportExcel = false, ExportPNG = false, IncludeSprite = true,
                IncludeSummary = false, IncludeBasicInfo = false, IncludeRibbons = false,
                IncludeMoves = false, IncludeGameSpecific = false, IncludeLegalityReport = false,
                LanguageId = 2,
            };
            var generator = new BoxReportGenerator(options, directory.FullName);
            var streaming = Environment.GetEnvironmentVariable("BOX_REPORT_STREAMING");
            if (streaming is not null)
            {
                // This source is also copied to historical versions without the new test seam.
                var toggle = typeof(BoxReportGenerator).GetProperty("DisableStreamingMarkdownForBenchmark",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                toggle.SetValue(generator, streaming == "materialized");
            }
            var sav = new SAV9SV();
            var warm = generator.GenerateReport(input.Take(156).ToList(), sav);
            warm.ProcessedCount.Should().Be(156);
            foreach (var file in warm.GeneratedFiles) File.Delete(file);
            foreach (var folder in Directory.GetDirectories(directory.FullName)) Directory.Delete(folder, true);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            using var process = Process.GetCurrentProcess();
            process.Refresh();
            long startWorkingSet = process.WorkingSet64;
            long peak = startWorkingSet;
            using var stop = new System.Threading.ManualResetEventSlim(false);
            var sampler = new System.Threading.Thread(() =>
            {
                using var sample = Process.GetCurrentProcess();
                while (!stop.Wait(20))
                {
                    sample.Refresh();
                    peak = Math.Max(peak, sample.WorkingSet64);
                }
            }) { IsBackground = true };
            sampler.Start();
            long before = GC.GetTotalAllocatedBytes(precise: true);
            var timer = Stopwatch.StartNew();
            BoxReportResult result;
            try { result = generator.GenerateReport(input, sav); }
            finally { timer.Stop(); stop.Set(); sampler.Join(); }
            double elapsed = timer.Elapsed.TotalMilliseconds;
            long allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
            process.Refresh();
            peak = Math.Max(peak, process.WorkingSet64);

            result.ProcessedCount.Should().Be(count);
            result.FailedCount.Should().Be(0);
            var markdown = result.GeneratedFiles.Single();
            var assets = Directory.GetDirectories(directory.FullName).Single();
            var files = Directory.GetFiles(assets, "*.png");
            files.Should().NotBeEmpty();
            var text = File.ReadAllText(markdown);
            var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            int references = 0;
            // Normalize only timestamp fields and the asset path, replacing each path by
            // the actual PNG hash. Repeated references must still occur in the same order.
            text = Regex.Replace(text, @"\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}", "<timestamp>");
            text = Regex.Replace(text, "src=\"([^\"]+\\.png)\"", match =>
            {
                references++;
                var relative = match.Groups[1].Value;
                if (!hashes.TryGetValue(relative, out var hash))
                {
                    var path = Path.Combine(directory.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
                    File.Exists(path).Should().BeTrue();
                    using var stream = File.OpenRead(path);
                    hash = Convert.ToHexString(SHA256.HashData(stream));
                    hashes.Add(relative, hash);
                }
                return "src=\"" + hash + "\"";
            });
            references.Should().Be(count);
            hashes.Count.Should().Be(files.Length, "every stored asset should be referenced");
            int uniqueContent = hashes.Values.Distinct(StringComparer.Ordinal).Count();
            if (version == "candidate") files.Length.Should().Be(uniqueContent);
            long assetBytes = files.Sum(p => new FileInfo(p).Length);
            long markdownBytes = new FileInfo(markdown).Length;
            string contentHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
            var row = FormattableString.Invariant($"{version},{fixture},{count},{repeat},{types},{species},{elapsed:F3},{allocated},{references},{files.Length},{uniqueContent},{assetBytes},{markdownBytes},{contentHash},{streaming ?? "default"},{startWorkingSet},{peak}");
            output.WriteLine("MARKDOWN_ASSET_BENCHMARK " + row);
            File.WriteAllText(Path.Combine(resultDir, $"{version}-{fixture}-{count}-{repeat}.csv"),
                "version,fixture,count,repeat,pkm_types,species,elapsed_ms,allocated_bytes,references,asset_files,unique_content,asset_bytes,markdown_bytes,content_sha256,strategy,start_working_set_bytes,sampled_peak_working_set_bytes\n" + row + "\n");
        }
        finally { directory.Delete(true); }
    }

    private static PKM CreatePokemon(int i, string fixture)
    {
        PKM pk = fixture == "mixed" ? (i % 13) switch
        {
            0 => new PK1(), 1 => new PK2(), 2 => new PK3(), 3 => new PK4(),
            4 => new PK5(), 5 => new PK6(), 6 => new PK7(), 7 => new PB7(),
            8 => new PK8(), 9 => new PB8(), 10 => new PA8(), 11 => new PK9(),
            _ => new PA9 { Version = GameVersion.ZA },
        } : new PK9 { Version = GameVersion.SL };
        ushort[] mixedSpecies = [25, 26, 65, 94, 130, 133];
        pk.Species = fixture == "mixed" ? mixedSpecies[(i / 13) % mixedSpecies.Length] : (ushort)(1 + i % 151);
        pk.CurrentLevel = 50;
        pk.PID = (uint)(1000 + i);
        pk.OriginalTrainerName = "Benchmark";
        pk.TID16 = 12345;
        pk.Move1 = (int)Move.Thunderbolt;
        pk.Move2 = (int)Move.QuickAttack;
        pk.SetNickname(SpeciesName.GetSpeciesName(pk.Species, 2));
        pk.HealPP();
        if (pk is IAwakened av) av.AV_HP = 200;
        if (pk is IGanbaru gv) gv.GV_HP = 7;
        if (pk is IHyperTrain ht && pk is not PA8) ht.HT_HP = true;
        if (pk is PA9 za) za.SetMovePlusFlag(0);
        return pk;
    }
}
