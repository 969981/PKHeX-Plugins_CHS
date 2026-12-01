using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using Xunit;

namespace AutoModTests;

public class BoxReportGeneratorTests_JointStreaming
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Spool_ReplaysRichEntriesAndPreservesBorrowedImageIdentity(bool legacyText)
    {
        using var bitmap = new Bitmap(2, 2);
        var entry = new PokemonReportEntry
        {
            Species = 25, Nickname = "皮卡丘\nPikachu", HomeTracker = ulong.MaxValue,
            MetDate = new DateOnly(2026, 11, 30), SpriteImage = bitmap, Type1Icon = bitmap,
            FieldCapabilities = new(false, false, true, false, true),
            GenerationStats = new() { CombatPower = 0, DVs = "1/2/3/4/5" },
            Moves = [new AutoModPlugins.GUI.MoveInfo { MoveId = 85, Name = "Thunderbolt", TypeIcon = bitmap, CurrentPP = 15 }],
            RibbonInfos = [new AutoModPlugins.GUI.RibbonInfo { Name = "Ribbon", Icon = bitmap, IconPath = "r.png" }],
        };
        using var spool = new ReportEntrySpool(legacyText);
        spool.Append(entry);
        entry.Nickname = "second";
        spool.Append(entry);
        spool.Seal();
        spool.Count.Should().Be(2);
        spool.BitmapCount.Should().Be(1);
        spool.CompressedBytes.Should().BePositive();
        foreach (int pass in Enumerable.Range(0, 2))
        {
            var restored = spool.Replay().ToArray();
            restored.Select(x => x.Nickname).Should().Equal("皮卡丘\nPikachu", "second");
            restored[0].HomeTracker.Should().Be(ulong.MaxValue);
            restored[0].MetDate.Should().Be(new DateOnly(2026, 11, 30));
            restored[0].FieldCapabilities.Should().Be(entry.FieldCapabilities);
            restored[0].GenerationStats.Should().Be(entry.GenerationStats);
            restored[0].SpriteImage.Should().BeSameAs(bitmap);
            restored[0].Type1Icon.Should().BeSameAs(bitmap);
            restored[0].Moves![0].TypeIcon.Should().BeSameAs(bitmap);
            restored[0].RibbonInfos![0].Icon.Should().BeSameAs(bitmap);
            restored[0].RibbonInfos[0].IconPath.Should().Be("r.png");
        }
        spool.Dispose();
        bitmap.Width.Should().Be(2);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(12, false)]
    [InlineData(0, true)]
    [InlineData(12, true)]
    public void JointStreaming_MatchesMaterializedMarkdownExcelDocx(int count, bool diskImages)
    {
        TestUtil.InitializePKHeXEnvironment();
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportMarkdown = true, ExportDOCX = true, ExportExcel = true, ExportPDF = false, ExportPNG = false,
                IncludeSummary = true, IncludeSprite = true, ExcelIncludeImages = true, IncludeBasicInfo = true,
                IncludeGameSpecific = true, IncludeLegalityReport = true, IncludeMoves = true, IncludeRibbons = true,
                LanguageId = 2, AdvancedFields = ReportAdvancedFields.Identity,
            };
            var input = Enumerable.Range(0, count).Select(i =>
            {
                var pk = new PK9 { Species = (ushort)(i % 2 == 0 ? 25 : 133), Version = GameVersion.SL, PID = (uint)(123 + i) };
                pk.CurrentLevel = 50;
                pk.SetNickname($"N{i}");
                if (i == count - 1) pk.HT_HP = true;
                return (PKM)pk;
            }).ToList();

            string Normalize(string value) => Regex.Replace(value, @"\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}", "<timestamp>");
            Dictionary<string, string> Export(bool streaming)
            {
                options.StreamJointReports = streaming;
                var dir = Directory.CreateDirectory(Path.Combine(root.FullName, streaming ? "stream" : "baseline"));
                var generator = new BoxReportGenerator(options, dir.FullName)
                {
                    ReportImagePayloadBudget = 0, UseDiskJointImagesForBenchmark = streaming && diskImages,
                };
                int enumerations = 0;
                IEnumerable<PKM> Source()
                {
                    if (++enumerations != 1) throw new InvalidOperationException("Repeated input");
                    foreach (var pk in input) yield return pk;
                }
                var result = generator.GenerateReportFromSequence(Source(), new SAV9SV(), count);
                enumerations.Should().Be(1);
                result.ProcessedCount.Should().Be(count);
                result.FailedCount.Should().Be(0);
                result.GeneratedFiles.Count.Should().Be(3);
                result.JointSpoolBytes.HasValue.Should().Be(streaming);
                var manifest = new Dictionary<string, string>();
                foreach (var file in result.GeneratedFiles)
                {
                    string ext = Path.GetExtension(file);
                    if (ext == ".md")
                    {
                        var text = File.ReadAllText(file);
                        foreach (var folder in Directory.GetDirectories(dir.FullName))
                        foreach (var png in Directory.GetFiles(folder, "*.png"))
                            text = text.Replace(Path.GetFileName(folder) + "/" + Path.GetFileName(png),
                                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(png))), StringComparison.Ordinal);
                        manifest[ext] = Normalize(text);
                        continue;
                    }
                    using var zip = ZipFile.OpenRead(file);
                    foreach (var part in zip.Entries)
                    {
                        using var content = part.Open();
                        manifest[ext + part.FullName] = part.FullName.EndsWith(".png")
                            ? Convert.ToHexString(SHA256.HashData(content))
                            : Normalize(new StreamReader(content).ReadToEnd());
                    }
                }
                return manifest;
            }
            Export(true).Should().BeEquivalentTo(Export(false));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void JointStreaming_CancellationDuringCollectionPublishesNothing()
    {
        TestUtil.InitializePKHeXEnvironment();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var cts = new CancellationTokenSource();
            var options = new BoxReportOptions { ExportPDF = false, ExportMarkdown = true, ExportExcel = true,
                StreamJointReports = true, IncludeSummary = false, IncludeSprite = true };
            var pk = new PK9 { Species = 25, Version = GameVersion.SL };
            pk.CurrentLevel = 50;
            IEnumerable<PKM> Source()
            {
                yield return pk;
                cts.Cancel();
                yield return pk;
            }
            var generator = new BoxReportGenerator(options, dir.FullName);
            Action run = () => generator.GenerateReportFromSequence(Source(), new SAV9SV(), cancellationToken: cts.Token);
            run.Should().Throw<OperationCanceledException>();
            Directory.GetFileSystemEntries(dir.FullName).Should().BeEmpty();
        }
        finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void JointStreaming_AllFiveFormatsUseOneSourceAndPublishCompleteOutputs(bool diskImages)
    {
        TestUtil.InitializePKHeXEnvironment();
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportPDF = true, PdfVolumeEntryLimit = 2, ExportPNG = true, StreamImagePages = true,
                ExportMarkdown = true, ExportDOCX = true, ExportExcel = true, StreamJointReports = true,
                IncludeSummary = true, IncludeSprite = true, ExcelIncludeImages = true, IncludeLegalityReport = true,
            };
            int enumerations = 0;
            IEnumerable<PKM> Input()
            {
                if (++enumerations != 1) throw new InvalidOperationException("Repeated source");
                for (int i = 0; i < 3; i++)
                {
                    var pk = new PK9 { Species = 25, Version = GameVersion.SL, PID = (uint)i };
                    pk.CurrentLevel = 50;
                    yield return pk;
                }
            }
            var generator = new BoxReportGenerator(options, dir.FullName)
            {
                ReportImagePayloadBudget = 0, StreamingImagePageEntryLimit = 2,
                UseDiskJointImagesForBenchmark = diskImages,
            };
            var result = generator.GenerateReportFromSequence(Input(), new SAV9SV(), 3);
            enumerations.Should().Be(1);
            result.ProcessedCount.Should().Be(3);
            result.FailedCount.Should().Be(0);
            result.JointSpoolBytes.Should().BeGreaterThan(0);
            result.GeneratedFiles.Count.Should().Be(9);
            foreach (var file in result.GeneratedFiles)
            {
                File.Exists(file).Should().BeTrue();
                new FileInfo(file).Length.Should().BePositive();
            }
            result.GeneratedFiles.Count(f => f.EndsWith(".pdf")).Should().Be(3);
            result.GeneratedFiles.Count(f => f.EndsWith(".png")).Should().Be(3);
        }
        finally { dir.Delete(true); }
    }

    [ReportBenchmarkFact]
    public void ExtremeJointStreaming_CompareCompleteReportPipeline()
    {
        TestUtil.InitializePKHeXEnvironment();
        int count = int.Parse(Environment.GetEnvironmentVariable("BOX_REPORT_COUNT") ?? "10000");
        string mode = Environment.GetEnvironmentVariable("BOX_REPORT_JOINT_MODE") ?? "materialized";
        bool streaming = mode is "spool" or "spool-text" or "spool-brotli" or "spool-raw" or "spool-disk-images";
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions
            {
                ExportPDF = false, ExportPNG = false, ExportMarkdown = true, ExportDOCX = true, ExportExcel = true,
                StreamJointReports = streaming, IncludeSummary = true, IncludeSprite = true, ExcelIncludeImages = true,
                IncludeGameSpecific = true, IncludeBasicInfo = true, IncludeLegalityReport = true, LanguageId = 2,
            };
            IEnumerable<PKM> Input(int length)
            {
                for (int i = 0; i < length; i++)
                {
                    var pk = new PK9 { Species = (ushort)(1 + i % 151), Version = GameVersion.SL, PID = (uint)(100 + i) };
                    pk.CurrentLevel = 50;
                    pk.SetNickname($"N{i:D6}");
                    if (i == length - 1) pk.HT_HP = true;
                    yield return pk;
                }
            }
            var generator = new BoxReportGenerator(options, dir.FullName)
            {
                UseLegacyJointSpoolForBenchmark = mode == "spool-text",
                UseDiskJointImagesForBenchmark = mode == "spool-disk-images",
                JointSpoolCompressionForBenchmark = mode switch
                {
                    "spool-brotli" => ReportSpoolCompression.Brotli,
                    "spool-raw" => ReportSpoolCompression.None,
                    _ => ReportSpoolCompression.Gzip,
                },
            };
            generator.GenerateReportFromSequence(Input(3), new SAV9SV(), 3);
            foreach (var file in Directory.GetFiles(dir.FullName)) File.Delete(file);
            foreach (var folder in Directory.GetDirectories(dir.FullName)) Directory.Delete(folder, true);
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            process.Refresh();
            long initial = process.WorkingSet64, peak = initial;
            using var stop = new ManualResetEventSlim(false);
            var sampler = new Thread(() =>
            {
                using var sample = System.Diagnostics.Process.GetCurrentProcess();
                while (!stop.Wait(20)) { sample.Refresh(); peak = Math.Max(peak, sample.WorkingSet64); }
            }) { IsBackground = true };
            sampler.Start();
            long before = GC.GetTotalAllocatedBytes(true);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            BoxReportResult result;
            try { result = generator.GenerateReportFromSequence(Input(count), new SAV9SV(), count); }
            finally { timer.Stop(); stop.Set(); sampler.Join(); }
            process.Refresh();
            peak = Math.Max(peak, process.WorkingSet64);
            long allocated = GC.GetTotalAllocatedBytes(true) - before;
            result.ProcessedCount.Should().Be(count);
            result.FailedCount.Should().Be(0);
            result.GeneratedFiles.Count.Should().Be(3);
            result.JointSpoolBytes.HasValue.Should().Be(streaming);

            var manifest = new List<string>();
            var assets = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var folder in Directory.GetDirectories(dir.FullName))
            foreach (var png in Directory.GetFiles(folder, "*.png"))
                assets[Path.GetFileName(folder) + "/" + Path.GetFileName(png)] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(png)));
            string TextHash(Stream stream, bool markdown)
            {
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                using var reader = new StreamReader(stream);
                string? line;
                while ((line = reader.ReadLine()) != null)
                {
                    line = Regex.Replace(line, @"\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}", "<timestamp>");
                    if (markdown)
                        line = Regex.Replace(line, @"[^""\s<>]+_assets/[^""\s<>)]+\.png",
                            match => assets.TryGetValue(match.Value, out var value) ? value : match.Value);
                    hash.AppendData(System.Text.Encoding.UTF8.GetBytes(line + "\n"));
                }
                return Convert.ToHexString(hash.GetHashAndReset());
            }
            foreach (var file in result.GeneratedFiles)
            {
                string ext = Path.GetExtension(file);
                if (ext == ".md")
                {
                    using var stream = File.OpenRead(file);
                    manifest.Add(ext + ":" + TextHash(stream, true));
                    continue;
                }
                using var zip = ZipFile.OpenRead(file);
                foreach (var part in zip.Entries.OrderBy(x => x.FullName, StringComparer.Ordinal))
                {
                    using var content = part.Open();
                    string hash = part.FullName.EndsWith(".png") ? Convert.ToHexString(SHA256.HashData(content)) : TextHash(content, false);
                    manifest.Add(ext + part.FullName + ":" + hash);
                }
            }
            string signature = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", manifest))));
            string output = Environment.GetEnvironmentVariable("BOX_REPORT_RESULTS") ?? Path.GetTempPath();
            string repeat = Environment.GetEnvironmentVariable("BOX_REPORT_REPEAT") ?? "1";
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, $"joint-{count}-{mode}-{repeat}.csv"),
                "count,mode,elapsed_ms,allocated_bytes,start_working_set_bytes,sampled_peak_working_set_bytes,file_bytes,spool_bytes,bitmap_refs,content_sha256\n" +
                FormattableString.Invariant($"{count},{mode},{timer.Elapsed.TotalMilliseconds:F3},{allocated},{initial},{peak},{result.GeneratedFiles.Sum(f => new FileInfo(f).Length)},{result.JointSpoolBytes ?? 0},{result.JointSpoolBitmapCount ?? 0},{signature}\n"));
        }
        finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    public void Spool_HandlesLargeRecordAndEarlyReplayDisposal(bool legacyText, int codec)
    {
        using var spool = new ReportEntrySpool(legacyText, (ReportSpoolCompression)codec);
        string large = new string('宝', 100_000) + "\nUnicode 🌟";
        spool.Append(new PokemonReportEntry { Species = 1, Nickname = "small" });
        spool.Append(new PokemonReportEntry { Species = 2, Nickname = large });
        spool.Append(new PokemonReportEntry { Species = 3, Nickname = "tail" });
        spool.Seal();
        using (var read = spool.Replay().GetEnumerator())
        {
            read.MoveNext().Should().BeTrue();
            read.Current.Nickname.Should().Be("small");
            read.MoveNext().Should().BeTrue();
            read.Current.Nickname.Should().Be(large);
        }
        using var cts = new CancellationTokenSource();
        using (var read = spool.Replay(cts.Token).GetEnumerator())
        {
            read.MoveNext().Should().BeTrue();
            cts.Cancel();
            Action next = () => read.MoveNext();
            next.Should().Throw<OperationCanceledException>();
        }
        spool.Replay().Select(x => x.Nickname).Should().Equal("small", large, "tail");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Spool_EmptyAndRepeatedReplayAcrossCodecs(int codec)
    {
        using var spool = new ReportEntrySpool(compression: (ReportSpoolCompression)codec);
        spool.Seal();
        spool.Seal();
        spool.Replay().Should().BeEmpty();
        spool.Replay().Should().BeEmpty();
        Action append = () => spool.Append(new PokemonReportEntry());
        append.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ReplayBitmaps_PreserveAlphaPixelsAndOriginalEncodedMediaAfterEviction()
    {
        using var source = new Bitmap(8, 8, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        source.SetPixel(2, 3, Color.FromArgb(127, 220, 40, 90));
        using var other = new Bitmap(8, 8);
        other.SetPixel(0, 0, Color.Blue);
        using var media = new ReportImageEncodingCache(0);
        using var store = new ReportSpoolBitmapStore(media, 1);
        int first = store.Add(source), second = store.Add(other);
        first.Should().NotBe(second);
        var restored = store.Read(first);
        restored.Should().NotBeSameAs(source);
        restored.Size.Should().Be(source.Size);
        for (int y = 0; y < source.Height; y++)
            for (int x = 0; x < source.Width; x++)
                restored.GetPixel(x, y).ToArgb().Should().Be(source.GetPixel(x, y).ToArgb());
        var bytes = SHA256.HashData(media.ReadMedia(first - 1));
        media.GetOrAdd(restored).Should().Be(first);
        media.EncodingCount.Should().Be(2);
        store.Read(second).GetPixel(0, 0).ToArgb().Should().Be(Color.Blue.ToArgb());
        store.HotCount.Should().Be(1);
        // Eviction must not invalidate an image still held by a report entry.
        restored.GetPixel(2, 3).ToArgb().Should().Be(source.GetPixel(2, 3).ToArgb());
        store.Read(first).Should().BeSameAs(restored);
        SHA256.HashData(media.ReadMedia(first - 1)).Should().Equal(bytes);
        store.Dispose();
        source.Width.Should().Be(8);
        other.Width.Should().Be(8);
    }
}
