using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Xml.Linq;
using AutoModPlugins.GUI;
using FluentAssertions;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests;

public class BoxReportGeneratorTests_ExtremeStrings(ITestOutputHelper output)
{
    [Fact]
    public void SharedStrings_PreserveOrderEscapingAndWhitespace()
    {
        string[] values = ["", " hello ", "x&<>\"'y", "宝可梦", "\t\n", "\u00a0end", "😀", "a b", " hello ", "x&<>\"'y"];
        var sst = new SharedStringTable();
        var unique = values.Distinct(StringComparer.Ordinal).ToArray();
        foreach (var value in values)
            sst.GetIndex(value).Should().Be(Array.IndexOf(unique, value));
        var xml = XDocument.Parse(sst.ToXml(), LoadOptions.PreserveWhitespace);
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        xml.Root!.Attribute("count")!.Value.Should().Be(values.Length.ToString());
        xml.Root.Attribute("uniqueCount")!.Value.Should().Be(unique.Length.ToString());
        var nodes = xml.Descendants(ns + "t").ToArray();
        nodes.Select(x => x.Value).Should().Equal(unique);
        for (int i = 0; i < unique.Length; i++)
        {
            bool preserve = unique[i].Length != unique[i].Trim().Length;
            ((string?)nodes[i].Attribute(XNamespace.Xml + "space")).Should().Be(preserve ? "preserve" : null);
        }
        sst.ToXml().Should().Contain("x&amp;&lt;&gt;&quot;&apos;y");
    }

    [ReportBenchmarkFact]
    public void CompareSharedStringAllocation()
    {
        int count = int.Parse(Environment.GetEnvironmentVariable("BOX_REPORT_COUNT") ?? "1000000", CultureInfo.InvariantCulture);
        string dir = Environment.GetEnvironmentVariable("BOX_REPORT_RESULTS") ?? Path.GetTempPath();
        Directory.CreateDirectory(dir);
        // Equal inputs and insertion order; measure both lookup and XML serialization.
        string[] unique = Enumerable.Range(0, 25000).Select(i => i % 3 == 0 ? $" Pokémon & <{i}> " : $"Species-{i}").ToArray();
        var rows = new System.Collections.Generic.List<string> { "strategy,repeat,references,unique,elapsed_ms,allocated_bytes,xml_bytes,sha256" };
        string? signature = null;
        for (int repeat = 1; repeat <= 3; repeat++)
        foreach (bool optimized in repeat % 2 == 1 ? new[] { false, true } : new[] { true, false })
        {
            string path = Path.Combine(dir, $"sst-{optimized}-{repeat}.xml");
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                if (optimized)
                {
                    var sst = new SharedStringTable();
                    for (int i = 0; i < count; i++) sst.GetIndex(unique[i % unique.Length]);
                    sst.WriteXml(writer);
                }
                else
                {
                    var map = new System.Collections.Generic.Dictionary<string, int>();
                    var list = new System.Collections.Generic.List<string>();
                    for (int i = 0; i < count; i++)
                    {
                        var value = unique[i % unique.Length];
                        if (map.TryGetValue(value, out _)) continue;
                        map[value] = list.Count;
                        list.Add(value);
                    }
                    writer.WriteLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
                    writer.WriteLine($"""<sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" count="{count}" uniqueCount="{list.Count}">""");
                    foreach (var value in list)
                    {
                        var escaped = SecurityElement.Escape(value);
                        if (value.Length != value.Trim().Length)
                            writer.WriteLine($"""  <si><t xml:space="preserve">{escaped}</t></si>""");
                        else
                            writer.WriteLine($"""  <si><t>{escaped}</t></si>""");
                    }
                    writer.WriteLine("</sst>");
                }
            }
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            string hash;
            using (var stream = File.OpenRead(path))
                hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
            signature ??= hash;
            hash.Should().Be(signature);
            long bytes = new FileInfo(path).Length;
            var row = FormattableString.Invariant($"{(optimized ? "streamed" : "baseline")},{repeat},{count},{Math.Min(count, unique.Length)},{ms:F3},{allocated},{bytes},{hash}");
            rows.Add(row);
            output.WriteLine("EXTREME_SST_BENCHMARK " + row);
            File.Delete(path);
        }
        File.WriteAllLines(Path.Combine(dir, $"extreme-sst-{count}.csv"), rows);
    }
}
