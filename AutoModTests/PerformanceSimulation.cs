using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace AutoModTests
{
    public class PerformanceSimulation
    {
        struct MockPKM { public ushort Species; public byte Form; }

        [Fact]
        public void CompareBagVsDictionary()
        {
            int N = 5000; // Simulate 5000 Pokemon (Living Dex with forms)
            var inputs = Enumerable.Range(1, N).Select(i => new MockPKM { Species = (ushort)i, Form = 0 }).ToList();
            
            // 1. O(N^2) Approach (ConcurrentBag + Any)
            // Warmup
            var bag = new ConcurrentBag<MockPKM>();
            
            var sw = Stopwatch.StartNew();
            Parallel.ForEach(inputs, pk => {
                // Determine if already exists (O(N) scan)
                if (bag.Any(x => x.Species == pk.Species && x.Form == pk.Form)) 
                    return;
                bag.Add(pk);
            });
            sw.Stop();
            long bagTime = sw.ElapsedMilliseconds;

            // 2. O(N) Approach (ConcurrentDictionary)
            var sw2 = Stopwatch.StartNew();
            var dict = new ConcurrentDictionary<(ushort, byte), MockPKM>();
            Parallel.ForEach(inputs, pk => {
                // O(1) lookup
                dict.TryAdd((pk.Species, pk.Form), pk);
            });
            sw2.Stop();
            long dictTime = sw2.ElapsedMilliseconds;

            Console.WriteLine($"\n--- Performance Simulation Results (N={N}) ---");
            Console.WriteLine($"Original (ConcurrentBag + Any): {bagTime} ms");
            Console.WriteLine($"Optimized (ConcurrentDictionary): {dictTime} ms");
            Console.WriteLine($"Speedup Factor: {bagTime / (double)dictTime:F2}x");
            
            // Assert substantial improvement (e.g. > 10x faster)
            Assert.True(dictTime < bagTime / 10, "Optimization should be at least 10x faster");
        }
    }
}
