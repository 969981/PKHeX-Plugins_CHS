using System;
using System.Diagnostics;
using System.Linq;
using Xunit;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModTests
{
    [Trait("Category", "LongRunning")]
    public class LivingDexPerformanceTests
    {
        static LivingDexPerformanceTests() => TestUtil.InitializePKHeXEnvironment();

        [Fact]
        public void BenchmarkLivingDexGeneration()
        {
            // Use Scarlet/Violet as it has the most Pokemon
            var version = GameVersion.VL;
            var sav = new SimpleTrainerInfo(version);
            var personal = GameData.GetPersonal(version);
            var cfg = new LivingDexConfig { IncludeForms = true, SetShiny = false };

            var originalRibbons = APILegality.SetAllLegalRibbons;
            APILegality.SetAllLegalRibbons = false;
            try
            {
                Console.WriteLine($"Starting Living Dex Generation (Optimized)... MaxSpeciesID: {personal.MaxSpeciesID}");
                var sw = Stopwatch.StartNew();
                var pkms = sav.GenerateLivingDex(personal, cfg).ToList();
                sw.Stop();

                Console.WriteLine($"Generated {pkms.Count} PKMs in {sw.ElapsedMilliseconds} ms");
                Assert.True(pkms.Count > 0, "No Pokemon generated!");
            }
            finally
            {
                APILegality.SetAllLegalRibbons = originalRibbons;
            }
        }
    }
}
