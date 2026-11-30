using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using AutoModPlugins.GUI;
using FluentAssertions;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests;

public class BoxReportGeneratorTests_ExtremeAssets(ITestOutputHelper output)
{
    [Fact]
    public void StandaloneAssets_KeepOnlyScratchAndResolveSemanticAliases()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var red = new Bitmap(16, 16);
            using var copy = new Bitmap(16, 16);
            using (var graphics = Graphics.FromImage(red)) graphics.Clear(Color.Red);
            using (var graphics = Graphics.FromImage(copy)) graphics.Clear(Color.Red);
            var cache = new MarkdownAssetCache(dir.FullName);
            var first = cache.GetOrWrite(red, MarkdownAssetKind.Sprite, 0, "sprite.png");
            cache.GetOrWrite(copy, MarkdownAssetKind.Sprite, 0, "other.png").Should().Be(first);
            var item = cache.GetOrWrite(red, MarkdownAssetKind.Item, 1, "item.png");
            var ribbon = cache.GetOrWrite(copy, MarkdownAssetKind.Ribbon, 1, "ribbon.png");
            cache.StandaloneEncodingCount.Should().Be(2);
            cache.StandaloneUniqueContentCount.Should().Be(1);
            File.ReadAllBytes(item.FullPath).Should().Equal(File.ReadAllBytes(first.FullPath));
            File.ReadAllBytes(ribbon.FullPath).Should().Equal(File.ReadAllBytes(first.FullPath));
            Directory.GetFiles(dir.FullName).Should().HaveCount(3);
        }
        finally { dir.Delete(true); }
    }

    [ReportBenchmarkFact]
    public void StressUniqueAssets()
    {
        int count = int.Parse(Environment.GetEnvironmentVariable("BOX_REPORT_COUNT") ?? "10000", CultureInfo.InvariantCulture);
        var directory = Directory.CreateTempSubdirectory();
        var results = Environment.GetEnvironmentVariable("BOX_REPORT_RESULTS") ?? Path.GetTempPath();
        Directory.CreateDirectory(results);
        var images = new Bitmap[count];
        try
        {
            // Each image has its own deterministic pixel identity, not a repeated species fixture.
            for (int i = 0; i < count; i++)
            {
                var bitmap = new Bitmap(32, 32);
                using (var g = Graphics.FromImage(bitmap)) g.Clear(Color.FromArgb(255, i & 255, (i >> 8) & 255, (i >> 16) & 255));
                images[i] = bitmap;
            }
            var rows = new System.Collections.Generic.List<string> { "strategy,count,elapsed_ms,allocated_bytes,working_set_before,working_set_after,asset_bytes,retained_png_bytes,scratch_capacity" };
            foreach (bool shared in new[] { true, false })
            {
                var dir = Directory.CreateDirectory(Path.Combine(directory.FullName, shared ? "shared" : "standalone"));
                var encoding = shared ? new ReportImageEncodingCache() : null;
                var cache = new MarkdownAssetCache(dir.FullName, encoding);
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                using var process = Process.GetCurrentProcess();
                process.Refresh();
                long ws = process.WorkingSet64;
                long allocated = GC.GetTotalAllocatedBytes(true);
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < count; i++)
                    cache.GetOrWrite(images[i], MarkdownAssetKind.Sprite, 0, $"sprite_{i}.png");
                double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                allocated = GC.GetTotalAllocatedBytes(true) - allocated;
                process.Refresh();
                long after = process.WorkingSet64;
                var files = Directory.GetFiles(dir.FullName);
                files.Should().HaveCount(count);
                long bytes = files.Sum(path => new FileInfo(path).Length);
                long retained = encoding?.Media.Sum(png => (long)png.Length) ?? 0;
                if (shared) retained.Should().Be(bytes);
                else
                {
                    cache.StandaloneUniqueContentCount.Should().Be(count);
                    cache.StandaloneEncodingCount.Should().Be(count);
                    cache.StandaloneScratchCapacity.Should().BeLessThan(64 * 1024);
                }
                for (int i = 0; i < count; i++)
                {
                    var path = Path.Combine(dir.FullName, $"sprite_{i}.png");
                    if (!shared)
                    {
                        var baseline = Path.Combine(directory.FullName, "shared", $"sprite_{i}.png");
                        using var a = File.OpenRead(baseline);
                        using var b = File.OpenRead(path);
                        SHA256.HashData(a).Should().Equal(SHA256.HashData(b));
                    }
                }
                var row = FormattableString.Invariant($"{(shared ? "retained" : "disk-backed")},{count},{elapsed:F3},{allocated},{ws},{after},{bytes},{retained},{cache.StandaloneScratchCapacity}");
                output.WriteLine("EXTREME_ASSET_BENCHMARK " + row);
                rows.Add(row);
                GC.KeepAlive(cache);
            }
            File.WriteAllLines(Path.Combine(results, $"extreme-assets-{count}.csv"), rows);
        }
        finally
        {
            foreach (var image in images) image?.Dispose();
            directory.Delete(true);
        }
    }
}
