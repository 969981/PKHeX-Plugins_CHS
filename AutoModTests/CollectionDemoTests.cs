using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests
{
    /// <summary>
    /// 演示 ConcurrentBag 与 ConcurrentDictionary 的用法与性能差异
    /// Demo: Usage and Performance Comparison of ConcurrentBag vs ConcurrentDictionary
    /// </summary>
    public class CollectionDemoTests
    {
        private readonly ITestOutputHelper _output;

        public CollectionDemoTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void ConcurrentBag_Usage_Demo()
        {
            _output.WriteLine("=== ConcurrentBag 用法演示 ===");
            
            // 1. 初始化
            // ConcurrentBag 是一个无序集合，适合"生产者-消费者"场景
            var bag = new ConcurrentBag<int>();

            // 2. 并发添加 (Add)
            // 多个线程可以同时调用 Add，非常快 (几乎无锁)
            Parallel.For(0, 10, i => 
            {
                bag.Add(i);
                _output.WriteLine($"Thread {Task.CurrentId} added {i}");
            });

            // 3. 检查是否存在 (Any/Contains) - ❌ 性能陷阱
            // 为了检查是否存在，必须遍历整个集合！
            bool exists = bag.Contains(5);
            Assert.True(exists);

            // 4. 遍历
            // 遍历时会创建快照，这开销很大
            int count = bag.Count;
            Assert.Equal(10, count);
        }

        [Fact]
        public void ConcurrentDictionary_Usage_Demo()
        {
            _output.WriteLine("=== ConcurrentDictionary 用法演示 ===");

            // 1. 初始化
            // 字典是基于键值对 (Key-Value) 的，适合"唯一性检查"
            var dict = new ConcurrentDictionary<int, string>();

            // 2. 并发添加 (TryAdd)
            // 尝试添加 Key=i, Value=...
            Parallel.For(0, 10, i =>
            {
                bool success = dict.TryAdd(i, $"Value-{i}");
                if (success)
                    _output.WriteLine($"Thread {Task.CurrentId} added Key {i}");
                else
                    _output.WriteLine($"Thread {Task.CurrentId} failed to add Key {i} (Duplicate)");
            });

            // 3. 检查是否存在 (ContainsKey) - ✅ 高效
            // 基于哈希查找，不需要遍历，瞬间完成
            bool exists = dict.ContainsKey(5);
            Assert.True(exists);

            // 4. 获取值
            if (dict.TryGetValue(5, out var val))
            {
                Assert.Equal("Value-5", val);
            }
        }

        [Fact]
        public void Performance_Comparison_DuplicateCheck()
        {
            _output.WriteLine("=== 性能对比: 插入并去重 (Unique Insert) ===");
            int N = 10000;
            var data = Enumerable.Range(0, N).ToList();

            // 场景: 我们只想要唯一的元素
            
            // 1. ConcurrentBag 方案 (慢)
            var bag = new ConcurrentBag<int>();
            var sw1 = Stopwatch.StartNew();
            Parallel.ForEach(data, i =>
            {
                // 每次插入前都要扫描整个包！O(N) 操作
                if (!bag.Contains(i)) 
                {
                    bag.Add(i);
                }
            });
            sw1.Stop();
            _output.WriteLine($"ConcurrentBag 耗时: {sw1.ElapsedMilliseconds} ms (O(N^2))");

            // 2. ConcurrentDictionary 方案 (快)
            var dict = new ConcurrentDictionary<int, int>();
            var sw2 = Stopwatch.StartNew();
            Parallel.ForEach(data, i =>
            {
                // 既检查又插入，原子操作！O(1) 操作
                dict.TryAdd(i, i);
            });
            sw2.Stop();
            _output.WriteLine($"ConcurrentDictionary 耗时: {sw2.ElapsedMilliseconds} ms (O(N))");

            double speedup = sw1.Elapsed.TotalMilliseconds / Math.Max(1, sw2.Elapsed.TotalMilliseconds);
            _output.WriteLine($"提升倍数: {speedup:F2}x");

            Assert.True(sw2.ElapsedMilliseconds < sw1.ElapsedMilliseconds);
        }
    }
}
