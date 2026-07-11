using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests
{
    [Trait("Category", "LongRunning")]
    public class PerformanceSimulation
    {
        private readonly ITestOutputHelper _output;

        public PerformanceSimulation(ITestOutputHelper output)
        {
            _output = output;
        }

        static PerformanceSimulation() => TestUtil.InitializePKHeXEnvironment();

        struct MockPKM { public ushort Species; public byte Form; }

        [Fact]
        public void CompareBagVsDictionary()
        {
            int N = 5000;
            var inputs = Enumerable.Range(1, N).Select(i => new MockPKM { Species = (ushort)i, Form = 0 }).ToList();
            
            var bag = new ConcurrentBag<MockPKM>();
            var sw = Stopwatch.StartNew();
            Parallel.ForEach(inputs, pk => {
                if (bag.Any(x => x.Species == pk.Species && x.Form == pk.Form)) return;
                bag.Add(pk);
            });
            sw.Stop();
            long bagTime = sw.ElapsedMilliseconds;

            var sw2 = Stopwatch.StartNew();
            var dict = new ConcurrentDictionary<(ushort, byte), MockPKM>();
            Parallel.ForEach(inputs, pk => {
                dict.TryAdd((pk.Species, pk.Form), pk);
            });
            sw2.Stop();
            long dictTime = sw2.ElapsedMilliseconds;

            _output.WriteLine($"\n--- Algorithm Comparison (N={N}) ---");
            _output.WriteLine($"ConcurrentBag + Any(): {bagTime} ms");
            _output.WriteLine($"ConcurrentDictionary: {dictTime} ms");
            _output.WriteLine($"Speedup: {(bagTime == 0 ? 0 : bagTime / (double)Math.Max(1, dictTime)):F2}x");
            
            Assert.True(dictTime <= bagTime, $"Dict={dictTime}ms should be <= Bag={bagTime}ms");
        }

        /// <summary>
        /// Benchmark: Violet Full Shiny All-Forms Living Dex
        /// 基准测试：紫版全闪光全形态活体图鉴
        /// </summary>
        [Fact]
        public void BenchmarkVioletFullShinyAllFormsLivingDex()
        {
            // Setup
            APILegality.Timeout = 99999;
            Legalizer.EnableEasterEggs = false;
            APILegality.SetAllLegalRibbons = false;
            
            var version = GameVersion.VL;
            var trainer = new SimpleTrainerInfo(version) { OT = "BenchTest", Language = (int)LanguageID.ChineseS };
            var personal = GameData.GetPersonal(version);
            RecentTrainerCache.SetRecentTrainer(trainer);
            
            var cfg = new LivingDexConfig 
            { 
                IncludeForms = true,  // 全形态
                SetShiny = true,      // 全闪光
                SetAlpha = false 
            };

            _output.WriteLine($"\n=== Violet Full Shiny All-Forms Living Dex Benchmark ===");
            _output.WriteLine($"MaxSpeciesID: {personal.MaxSpeciesID}");
            _output.WriteLine($"IncludeForms: {cfg.IncludeForms}, SetShiny: {cfg.SetShiny}");
            _output.WriteLine($"Starting generation...");
            
            var sw = Stopwatch.StartNew();
            var pkms = new List<PKM>();
            var report = trainer.GenerateLivingDex(personal, cfg, pkms.Add, System.Threading.CancellationToken.None);
            sw.Stop();
            
            _output.WriteLine($"\n--- Results ---");
            _output.WriteLine($"Total Generated: {pkms.Count} Pokemon");
            _output.WriteLine($"Processed Targets: {report.ProcessedTargets}");
            _output.WriteLine($"Failed Targets: {report.FailedTargets.Length}");
            foreach (var failure in report.FailedTargets.Take(40))
                _output.WriteLine($"Failed Target: {failure.Species}:{failure.Form} arg={failure.FormArgument}");
            _output.WriteLine($"Total Time: {sw.ElapsedMilliseconds} ms ({sw.Elapsed.TotalSeconds:F2} seconds)");
            _output.WriteLine($"Average per Pokemon: {(pkms.Count > 0 ? sw.ElapsedMilliseconds / (double)pkms.Count : 0):F2} ms");
            
            // Count shiny
            int shinyCount = pkms.Count(p => p.IsShiny);
            _output.WriteLine($"Shiny Count: {shinyCount}/{pkms.Count}");
            
            // Count unique forms
            var uniqueForms = pkms.GroupBy(p => (p.Species, p.Form)).Count();
            _output.WriteLine($"Unique Species/Form combinations: {uniqueForms}");
            
            Assert.Empty(report.FailedTargets);
            Assert.Equal(report.ProcessedTargets, pkms.Count);
            Assert.True(pkms.Count >= 995, $"Expected at least 995 current Violet all-form targets, got {pkms.Count}");
        }

        /// <summary>
        /// Benchmark: Verify skipping ShowdownSet string parsing works and is faster.
        /// 基准测试：验证跳过 ShowdownSet 字符串解析的性能和正确性。
        /// </summary>
        [Fact]
        public void BenchmarkShowdownSetOptimization()
        {
            // Simulate optimizing 5000 string parses
            int N = 5000;
            var blank = EntityBlank.GetBlank(EntityContext.Gen6); // Gen 6
            blank.Species = 25; // Pikachu
            
            // Method 1: Old String Approach
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < N; i++)
            {
                var setText = new ShowdownSet(blank).Text;
                setText += Environment.NewLine + "Shiny: Yes";
                var sset = new ShowdownSet(setText);
                var set = new RegenTemplate(sset);
            }
            sw.Stop();
            long oldTime = sw.ElapsedMilliseconds;

            // Method 2: New Object Approach
            var sw2 = Stopwatch.StartNew();
            for (int i = 0; i < N; i++)
            {
                var set = new RegenTemplate(blank, 6);
                set.Shiny = true;
                set.Regen.Extra.ShinyType = Shiny.Always;
            }
            sw2.Stop();
            long newTime = sw2.ElapsedMilliseconds;

            _output.WriteLine($"\n--- ShowdownSet Optimization (N={N}) ---");
            _output.WriteLine($"Old (String Parse): {oldTime} ms");
            _output.WriteLine($"New (Direct Obj): {newTime} ms");
            _output.WriteLine($"Speedup: {(oldTime == 0 ? 0 : oldTime / (double)Math.Max(1, newTime)):F2}x");
            
            
            Assert.True(newTime < oldTime, "Optimization should be faster");
        }

        /// <summary>
        /// Validation: Verify that the optimized object construction produces the same results as string parsing.
        /// 验证：验证优化的对象构造产生与字符串解析相同的结果。
        /// </summary>
        [Fact]
        public void VerifyShowdownSetOptimizationCorrectness()
        {
            var blank = EntityBlank.GetBlank(EntityContext.Gen8); // Gen 8
            blank.Species = 25; // Pikachu
            
            // Method 1: Old String Approach
            var setText = new ShowdownSet(blank).Text;
            setText += Environment.NewLine + "Shiny: Yes";
            var sset1 = new ShowdownSet(setText);
            var set1 = new RegenTemplate(sset1);

            // Method 2: New Object Approach
            var set2 = new RegenTemplate(blank, 8);
            set2.Shiny = true;
            set2.Regen.Extra.ShinyType = Shiny.Always;

            // Verify
            Assert.Equal(set1.Shiny, set2.Shiny);
            Assert.Equal(set1.Regen.Extra.ShinyType, set2.Regen.Extra.ShinyType);
            
            _output.WriteLine("Correctness verification passed: Optimized approach yields equivalent Shiny settings.");
        }
    }
}
