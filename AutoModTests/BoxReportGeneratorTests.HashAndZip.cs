using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests;

public class BoxReportGeneratorTests_HashAndZip(ITestOutputHelper output)
{
    [Fact]
    public void BinaryImageHash_UsesAll256BitsAndRejectsInvalidLengths()
    {
        var digest = SHA256.HashData(new byte[] { 1, 2, 3 });
        var original = ReportImageHash.FromDigest(digest);
        original.Should().Be(ReportImageHash.FromDigest(digest.ToArray()));
        var keys = new HashSet<ReportImageHash> { original };
        for (int bit = 0; bit < 256; bit++)
        {
            var changed = digest.ToArray();
            changed[bit / 8] ^= (byte)(1 << (bit % 8));
            keys.Add(ReportImageHash.FromDigest(changed)).Should().BeTrue();
        }
        keys.Should().HaveCount(257);
        Action shortDigest = () => ReportImageHash.FromDigest(new byte[31]);
        Action longDigest = () => ReportImageHash.FromDigest(new byte[33]);
        shortDigest.Should().Throw<ArgumentException>();
        longDigest.Should().Throw<ArgumentException>();
    }

    [ReportBenchmarkFact]
    public void CompareHashKeyAllocation()
    {
        const int count = 100_000;
        const int distinct = 4_096;
        var digests = Enumerable.Range(0, distinct).Select(i => SHA256.HashData(BitConverter.GetBytes(i))).ToArray();
        var resultsDir = Environment.GetEnvironmentVariable("BOX_REPORT_RESULTS") ?? Path.GetTempPath();
        Directory.CreateDirectory(resultsDir);
        var rows = new List<string> { "strategy,repeat,lookups,distinct,elapsed_ms,allocated_bytes" };

        int Run<T>(Func<byte[], T> key, int iterations) where T : notnull
        {
            var dictionary = new Dictionary<T, int>(distinct);
            for (int i = 0; i < iterations; i++)
            {
                var value = key(digests[i % distinct]);
                dictionary.TryGetValue(value, out int hits);
                dictionary[value] = hits + 1;
            }
            return dictionary.Values.Sum();
        }

        void Measure<T>(string name, int repeat, Func<byte[], T> key) where T : notnull
        {
            Run(key, distinct).Should().Be(distinct);
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            int hits = Run(key, count);
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            hits.Should().Be(count);
            var row = FormattableString.Invariant($"{name},{repeat},{count},{distinct},{ms:F3},{bytes}");
            rows.Add(row);
            output.WriteLine("HASH_KEY_BENCHMARK " + row);
        }

        for (int repeat = 1; repeat <= 3; repeat++)
        {
            Measure("hex", repeat, d => Convert.ToHexString(d));
            Measure("binary", repeat, d => ReportImageHash.FromDigest(d));
        }
        File.WriteAllLines(Path.Combine(resultsDir, "hash-key.csv"), rows);
    }

    [ReportBenchmarkFact]
    public void CompareOfficeZipCompression()
    {
        TestUtil.InitializePKHeXEnvironment();
        int count = int.Parse(Environment.GetEnvironmentVariable("BOX_REPORT_COUNT") ?? "1000",
            System.Globalization.CultureInfo.InvariantCulture);
        var resultsDir = Environment.GetEnvironmentVariable("BOX_REPORT_RESULTS") ?? Path.GetTempPath();
        Directory.CreateDirectory(resultsDir);
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportPDF = false, ExportDOCX = true, ExportExcel = true, ExcelIncludeImages = true,
                IncludeSprite = true, IncludeSummary = true, IncludeBasicInfo = true,
                IncludeMoves = true, IncludeRibbons = true, IncludeGameSpecific = true,
                IncludeLegalityReport = false, LanguageId = 2,
            };
            var input = Enumerable.Range(0, count).Select(i =>
            {
                var pk = new PK9 { Species = (ushort)(1 + i % 151), Version = GameVersion.SL, Gender = 0 };
                pk.CurrentLevel = 50;
                pk.OriginalTrainerName = "Benchmark";
                pk.SetNickname(SpeciesName.GetSpeciesName(pk.Species, 2));
                return (PKM)pk;
            }).ToList();
            var result = new BoxReportGenerator(options, directory.FullName).GenerateReport(input, new SAV9SV());
            result.ProcessedCount.Should().Be(count);
            result.FailedCount.Should().Be(0);
            result.GeneratedFiles.Should().HaveCount(2);
            var rows = new List<string> { "format,count,strategy,repeat,elapsed_ms,allocated_bytes,zip_bytes,entries,uncompressed_bytes,content_parity" };
            foreach (var sourcePath in result.GeneratedFiles)
            {
                var format = Path.GetExtension(sourcePath).TrimStart('.');
                using var source = ZipFile.OpenRead(sourcePath);
                var expected = GetManifest(source);
                expected.Count.Should().BePositive();
                source.Entries.Should().Contain(e => e.FullName.Contains("/media/"));
                long uncompressed = source.Entries.Sum(e => e.Length);
                foreach (var strategy in new[] { "Optimal", "Fastest", "OptimalXmlStorePng", "FastestXmlStorePng" })
                for (int repeat = 1; repeat <= 3; repeat++)
                {
                    var destination = Path.Combine(directory.FullName, $"repack-{format}-{strategy}-{repeat}.{format}");
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    using (var target = ZipFile.Open(destination, ZipArchiveMode.Create))
                    {
                        foreach (var entry in source.Entries)
                        {
                            var level = strategy.StartsWith("Optimal", StringComparison.Ordinal) ? CompressionLevel.Optimal : CompressionLevel.Fastest;
                            if (strategy.EndsWith("StorePng", StringComparison.Ordinal) && entry.FullName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                                level = CompressionLevel.NoCompression;
                            var copy = target.CreateEntry(entry.FullName, level);
                            using var from = entry.Open();
                            using var to = copy.Open();
                            from.CopyTo(to);
                        }
                    }
                    double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                    using (var verify = ZipFile.OpenRead(destination))
                        GetManifest(verify).Should().Equal(expected);
                    long size = new FileInfo(destination).Length;
                    var row = FormattableString.Invariant($"{format},{count},{strategy},{repeat},{ms:F3},{allocated},{size},{expected.Count},{uncompressed},true");
                    rows.Add(row);
                    output.WriteLine("OFFICE_ZIP_BENCHMARK " + row);
                    File.Delete(destination);
                }
            }
            File.WriteAllLines(Path.Combine(resultsDir, $"office-zip-{count}.csv"), rows);
        }
        finally { directory.Delete(true); }
    }

    private static SortedDictionary<string, string> GetManifest(ZipArchive archive)
    {
        var manifest = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in archive.Entries)
        {
            using var stream = entry.Open();
            manifest.Add(entry.FullName, Convert.ToHexString(SHA256.HashData(stream)));
        }
        return manifest;
    }
}
