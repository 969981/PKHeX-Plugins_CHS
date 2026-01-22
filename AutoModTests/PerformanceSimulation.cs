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
            var pkms = trainer.GenerateLivingDex(personal, cfg).ToList();
            sw.Stop();
            
            _output.WriteLine($"\n--- Results ---");
            _output.WriteLine($"Total Generated: {pkms.Count} Pokemon");
            _output.WriteLine($"Total Time: {sw.ElapsedMilliseconds} ms ({sw.Elapsed.TotalSeconds:F2} seconds)");
            _output.WriteLine($"Average per Pokemon: {(pkms.Count > 0 ? sw.ElapsedMilliseconds / (double)pkms.Count : 0):F2} ms");
            
            // Count shiny
            int shinyCount = pkms.Count(p => p.IsShiny);
            _output.WriteLine($"Shiny Count: {shinyCount}/{pkms.Count}");
            
            // Count unique forms
            var uniqueForms = pkms.GroupBy(p => (p.Species, p.Form)).Count();
            _output.WriteLine($"Unique Species/Form combinations: {uniqueForms}");
            
            Assert.True(pkms.Count > 1000, $"Expected >1000 Pokemon, got {pkms.Count}");
        }
    }
}
