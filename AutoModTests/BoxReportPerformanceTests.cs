using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Buffers.Binary;
using System.Xml.Linq;
using System.Linq;
using System.Reflection;
using System.Threading;
using AutoModPlugins.GUI;
using FluentAssertions;
using PKHeX.Core;
using Xunit;
using Xunit.Abstractions;

namespace AutoModTests;

public sealed class ReportBenchmarkFactAttribute : FactAttribute
{
    public ReportBenchmarkFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("BOX_REPORT_BENCHMARK") != "1")
            Skip = "Opt-in report performance benchmark";
    }
}

public class BoxReportPerformanceTests(ITestOutputHelper output)
{
    [ReportBenchmarkFact]
    public void MeasureExport()
    {
        TestUtil.InitializePKHeXEnvironment();
        var format = Environment.GetEnvironmentVariable("BOX_REPORT_FORMAT") ?? "pdf";
        var mode = Environment.GetEnvironmentVariable("BOX_REPORT_MODE") ?? "pipeline";
        var docxMode = Environment.GetEnvironmentVariable("BOX_REPORT_STREAMING_DOCX");
        bool imageExcel = format == "xlsx-images";
        bool pagedPng = format is "png-grid" or "png-single";
        bool extended = imageExcel || pagedPng;
        if (extended && mode != "pipeline")
            throw new ArgumentException("Extended image profiles require full pipeline mode");
        var layoutText = Environment.GetEnvironmentVariable("BOX_REPORT_PDF_LAYOUT");
        var layout = layoutText is null ? QuestPdfLayoutMode.Automatic : Enum.Parse<QuestPdfLayoutMode>(layoutText, true);
        var repeat = int.Parse(Environment.GetEnvironmentVariable("BOX_REPORT_REPEAT") ?? "1", CultureInfo.InvariantCulture);
        var strategyText = Environment.GetEnvironmentVariable("BOX_REPORT_PDF_STRATEGY");
        var strategy = strategyText is null ? PdfPerformanceStrategy.Automatic : Enum.Parse<PdfPerformanceStrategy>(strategyText, true);
        if (strategyText is not null && (format != "pdf" || mode != "pipeline" || layoutText is not null))
            throw new ArgumentException("User strategy benchmarks require the PDF pipeline without a layout override");
        if (layoutText is not null && (format != "pdf" || layout == QuestPdfLayoutMode.Automatic))
            throw new ArgumentException("Explicit layouts require PDF and a concrete strategy");
        var fixture = Environment.GetEnvironmentVariable("BOX_REPORT_FIXTURE");
        bool diverse = fixture == "diverse";
        bool mixed = fixture == "mixed";
        if (mixed && mode != "pipeline")
            throw new ArgumentException("Mixed generations require full pipeline mode");
        int count = int.Parse(Environment.GetEnvironmentVariable("BOX_REPORT_COUNT") ?? "30", CultureInfo.InvariantCulture);
        if (count <= 0 || mode is not ("pipeline" or "renderer"))
            throw new ArgumentException("Invalid benchmark parameters");
        var resultDir = Environment.GetEnvironmentVariable("BOX_REPORT_RESULTS") ?? Path.GetTempPath();
        Directory.CreateDirectory(resultDir);
        var directory = Directory.CreateTempSubdirectory();
        using var sprite = new Bitmap(68, 56);
        using (var graphics = Graphics.FromImage(sprite))
        {
            graphics.Clear(Color.Transparent);
            graphics.FillRectangle(Brushes.Gold, 10, 8, 40, 40);
        }
        try
        {
            var options = new BoxReportOptions
            {
                LanguageId = 2, ExportPDF = format == "pdf", ExportDOCX = format == "docx",
                PdfStrategy = strategy,
                ExportExcel = format == "xlsx" || imageExcel, ExportMarkdown = false, ExportPNG = pagedPng,
                ImageLayout = format == "png-single" ? ImageReportLayout.SingleColumn : ImageReportLayout.Grid,
                IncludeSprite = true, ExcelIncludeImages = imageExcel, IncludeSummary = true,
                IncludeBasicInfo = true, IncludeMoves = true, IncludeGameSpecific = true,
                IncludeRibbons = true, IncludeLegalityReport = true, VerboseLegalityReport = false,
                AdvancedFields = ReportAdvancedFields.Identity,
            };
            if (!extended && format is not ("pdf" or "docx" or "xlsx"))
                throw new ArgumentException("Unknown report format");

            bool rgb24 = pagedPng && Environment.GetEnvironmentVariable("BOX_REPORT_PNG_BITS") != "32";
            var generator = new BoxReportGenerator(options, directory.FullName)
            {
                PdfLayoutOverride = layout,
                UseRgb24PngForBenchmark = rgb24,
                DisableStreamingDocxForBenchmark = docxMode == "materialized",
            };
            var sav = new SAV9SV();
            List<PKM> input = [];
            List<PokemonReportEntry> entries = [];
            if (mode == "pipeline")
            {
                for (var i = 0; i < count; i++)
                    input.Add(mixed ? CreateMixedPokemon(i) : CreatePokemon(i, diverse));
                if (mixed)
                {
                    var groups = input.GroupBy(pk => pk.GetType().Name).OrderBy(g => g.Key).ToArray();
                    groups.Length.Should().Be(Math.Min(13, count));
                    output.WriteLine("MIXED_FIXTURE " + string.Join(" ", groups.Select(g => $"{g.Key}={g.Count()}")));
                }
            }
            else
            {
                for (var i = 0; i < count; i++)
                    entries.Add(CreateEntry(i, sprite));
            }

            // Warm up the same code path with one entry, outside the measured interval.
            var warmup = Path.Combine(directory.FullName, $"warmup.{format}");
            if (mode == "pipeline")
                generator.GenerateReport([input[0]], sav).GeneratedFiles.Should().ContainSingle();
            else
                Render(generator, format, [entries[0]], warmup, layout);

            double imageDrawMs = 0, imageEncodeMs = 0;
            int measuredImagePages = 0;
            if (pagedPng)
                generator.ImagePageMeasured = (draw, encode) =>
                {
                    imageDrawMs += draw.TotalMilliseconds;
                    imageEncodeMs += encode.TotalMilliseconds;
                    measuredImagePages++;
                };

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            using var process = Process.GetCurrentProcess();
            process.Refresh();
            long startWorkingSet = process.WorkingSet64;
            long sampledPeak = startWorkingSet;
            using var stop = new ManualResetEventSlim(false);
            var sampler = new Thread(() =>
            {
                using var sampledProcess = Process.GetCurrentProcess();
                while (!stop.Wait(20))
                {
                    sampledProcess.Refresh();
                    sampledPeak = Math.Max(sampledPeak, sampledProcess.WorkingSet64);
                }
            }) { IsBackground = true };
            sampler.Start();
            long allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
            var timer = Stopwatch.StartNew();
            List<string> paths;
            try
            {
                if (mode == "pipeline")
                {
                    var report = generator.GenerateReport(input, sav);
                    report.ProcessedCount.Should().Be(count);
                    report.FailedCount.Should().Be(0);
                    paths = report.GeneratedFiles.ToList();
                }
                else
                {
                    var path = Path.Combine(directory.FullName, $"report.{format}");
                    Render(generator, format, entries, path, layout);
                    paths = [path];
                }
            }
            finally
            {
                timer.Stop();
                stop.Set();
                sampler.Join();
            }
            long allocated = GC.GetTotalAllocatedBytes(precise: true) - allocatedBefore;
            process.Refresh();
            sampledPeak = Math.Max(sampledPeak, process.WorkingSet64);
            long lifetimePeak = process.PeakWorkingSet64;
            paths.Should().NotBeEmpty();
            long size = paths.Sum(p => new FileInfo(p).Length);
            size.Should().BeGreaterThan(0);
            int placements = 0, uniqueMedia = 0, maxWidth = 0, maxHeight = 0;
            long maxRawBitmap = 0, actualMaxRawBitmap = 0;
            int pdfPages = 0, pdfEntries = 0;
            string pdfContentHash = "";
            if (pagedPng)
            {
                int generationHeight = 0;
                if (mixed)
                {
                    var collector = new ReportDataCollector(2);
                    var examples = input.Take(13).Select(pk => collector.CollectPokemonData(pk, sav)).ToList();
                    generationHeight = generator.GetGenerationImageHeight(examples);
                }
                int capacity = generator.GetImagePageCapacity(options.IncludeSummary, generationHeight);
                paths.Should().HaveCount((count + capacity - 1) / capacity);
                measuredImagePages.Should().Be(paths.Count);
                imageDrawMs.Should().BePositive();
                imageEncodeMs.Should().BePositive();
                for (int i = 0; i < paths.Count; i++)
                {
                    if (paths.Count > 1)
                        paths[i].Should().EndWith($"_part{i + 1:D3}.png");
                    using var file = File.OpenRead(paths[i]);
                    var png = new byte[24];
                    file.ReadExactly(png);
                    png.Take(8).Should().Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
                    int width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4));
                    int height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4));
                    width.Should().BeInRange(1, BoxReportGenerator.ImageMaxDimension);
                    height.Should().BeInRange(1, BoxReportGenerator.ImageMaxDimension);
                    long raw = (long)width * height * 4;
                    raw.Should().BeLessThanOrEqualTo(BoxReportGenerator.ImageMaxBitmapBytes);
                    maxWidth = Math.Max(maxWidth, width);
                    maxHeight = Math.Max(maxHeight, height);
                    maxRawBitmap = Math.Max(maxRawBitmap, raw);
                    long stride = ((long)width * (rgb24 ? 3 : 4) + 3) & ~3L;
                    actualMaxRawBitmap = Math.Max(actualMaxRawBitmap, stride * height);
                }
            }
            else
            {
                var path = paths.Single();
                using var file = File.OpenRead(path);
                var header = new byte[4];
                file.ReadExactly(header);
                if (format == "pdf")
                {
                    System.Text.Encoding.ASCII.GetString(header).Should().Be("%PDF");
                    if (strategyText is not null)
                    {
                        // Validate outside the timed/peak-memory interval; strip only the dynamic timestamp.
                        using var pdf = UglyToad.PdfPig.PdfDocument.Open(path);
                        pdfPages = pdf.NumberOfPages;
                        var extracted = string.Join("\n", pdf.GetPages().Select(page =>
                            UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor.ContentOrderTextExtractor.GetText(page)));
                        var normalized = System.Text.RegularExpressions.Regex.Replace(extracted, @"\s+", "");
                        normalized = System.Text.RegularExpressions.Regex.Replace(normalized, @"\d{4}-\d{2}-\d{2}\d{2}:\d{2}:\d{2}", "<timestamp>");
                        var ids = System.Text.RegularExpressions.Regex.Matches(normalized, @"#(\d{4})(?=\D)")
                            .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToArray();
                        ids.Should().Equal(input.Select(pk => (int)pk.Species), "each report entry must appear once and in order");
                        pdfEntries = ids.Length;
                        pdfContentHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(normalized)));
                    }
                }
                else
                    header.Take(2).Should().Equal((byte)'P', (byte)'K');
                if (imageExcel)
                {
                    file.Position = 0;
                    using var archive = new ZipArchive(file, ZipArchiveMode.Read);
                    uniqueMedia = archive.Entries.Count(e => e.FullName.StartsWith("xl/media/") && e.Length > 0);
                    uniqueMedia.Should().BePositive();
                    using var drawing = archive.GetEntry("xl/drawings/drawing1.xml")!.Open();
                    var xml = XDocument.Load(drawing);
                    XNamespace xdr = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
                    placements = xml.Descendants(xdr + "pic").Count();
                    placements.Should().Be(count);
                    uniqueMedia.Should().BeLessThanOrEqualTo(placements);
                }
            }
            var csv = FormattableString.Invariant($"{format},{mode},{count},{timer.Elapsed.TotalMilliseconds:F3},{allocated},{startWorkingSet},{sampledPeak},{lifetimePeak},{size}");
            const string csvHeader = "format,mode,count,elapsed_ms,managed_allocated_bytes,start_working_set_bytes,sampled_peak_working_set_bytes,process_lifetime_peak_working_set_bytes,file_bytes";
            if (extended)
            {
                csv += FormattableString.Invariant($",{paths.Count},{placements},{uniqueMedia},{maxWidth},{maxHeight},{maxRawBitmap},{imageDrawMs:F3},{imageEncodeMs:F3},{(pagedPng ? (rgb24 ? 24 : 32) : 0)},{actualMaxRawBitmap}");
                output.WriteLine("IMAGE_REPORT_BENCHMARK " + csv);
                File.WriteAllText(Path.Combine(resultDir, $"{format}-{mode}-{count}.csv"),
                    csvHeader + ",files,image_placements,unique_media,max_width,max_height,max_raw_bitmap_bytes,image_draw_ms,image_encode_ms,bitmap_bits,actual_bitmap_bytes\n" + csv + "\n");
            }
            else if (docxMode is not null)
            {
                using var archive = ZipFile.OpenRead(paths.Single());
                var manifest = new List<string>();
                foreach (var part in archive.Entries.OrderBy(e => e.FullName, StringComparer.Ordinal))
                {
                    using var content = part.Open();
                    if (part.FullName == "word/document.xml")
                    {
                        // Normalize only the summary timestamp; stream the remaining lines into the digest.
                        using var reader = new StreamReader(content);
                        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
                        string? line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            line = System.Text.RegularExpressions.Regex.Replace(line, @"\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}", "<timestamp>");
                            hash.AppendData(System.Text.Encoding.UTF8.GetBytes(line + "\n"));
                        }
                        manifest.Add(part.FullName + ":" + Convert.ToHexString(hash.GetHashAndReset()));
                    }
                    else manifest.Add(part.FullName + ":" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(content)));
                }
                var signature = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", manifest))));
                csv += FormattableString.Invariant($",{docxMode},{repeat},{signature}");
                output.WriteLine("DOCX_STREAM_BENCHMARK " + csv);
                File.WriteAllText(Path.Combine(resultDir, $"docx-pipeline-{count}-{docxMode}-{repeat}.csv"), csvHeader + ",strategy,repeat,content_sha256\n" + csv + "\n");
            }
            else if (strategyText is not null)
            {
                csv += FormattableString.Invariant($",{strategy},{generator.ResolveQuestPdfLayout(count)},{repeat},{pdfPages},{pdfEntries},{pdfContentHash}");
                output.WriteLine("PDF_STRATEGY_BENCHMARK " + csv);
                File.WriteAllText(Path.Combine(resultDir, $"pdf-pipeline-{count}-{strategy}-{repeat}.csv"),
                    csvHeader + ",strategy,layout,repeat,pages,entries,content_sha256\n" + csv + "\n");
            }
            else if (layoutText is not null)
            {
                csv += FormattableString.Invariant($",{layout},{repeat}");
                output.WriteLine("PDF_LAYOUT_BENCHMARK " + csv);
                File.WriteAllText(Path.Combine(resultDir, $"{format}-{mode}-{count}-{layout}-{repeat}.csv"),
                    csvHeader + ",layout,repeat\n" + csv + "\n");
            }
            else
            {
                output.WriteLine("REPORT_BENCHMARK " + csv);
                File.WriteAllText(Path.Combine(resultDir, $"{format}-{mode}-{count}.csv"), csvHeader + "\n" + csv + "\n");
            }
        }
        finally { directory.Delete(true); }
    }

    [ReportBenchmarkFact]
    public void ComparePngPixelFormats()
    {
        TestUtil.InitializePKHeXEnvironment();
        using var sprite = new Bitmap(68, 56);
        using (var g = Graphics.FromImage(sprite))
        {
            g.Clear(Color.Transparent);
            g.FillEllipse(Brushes.Gold, 5, 5, 48, 40);
            using var translucent = new SolidBrush(Color.FromArgb(100, Color.Blue));
            g.FillEllipse(translucent, 20, 10, 40, 40);
        }
        var entries = new List<PokemonReportEntry> { CreateEntry(0, sprite), CreateEntry(1, sprite), CreateEntry(2, sprite) };
        entries[0].IsShiny = true;
        entries[1].IsLegal = false;
        entries[2].SpeciesName = "皮卡丘 ピカチュウ Pikachu";
        entries[2].GenerationStats = new GenerationSpecificStats { DVs = "0/15/15/15/15", CombatPower = 0 };
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var options = new BoxReportOptions { ExportPDF = false, ExportPNG = true, IncludeSummary = false,
                LanguageId = 2, IncludeSprite = true, IncludeBasicInfo = true, IncludeMoves = true,
                IncludeGameSpecific = true, IncludeLegalityReport = true };
            var generator = new BoxReportGenerator(options, directory.FullName);
            var method = typeof(BoxReportGenerator).GetMethod("GenerateImage", BindingFlags.Instance | BindingFlags.NonPublic)!;
            int extra = generator.GetGenerationImageHeight(entries);
            var path32 = Path.Combine(directory.FullName, "argb.png");
            generator.UseRgb24PngForBenchmark = false;
            var path24 = Path.Combine(directory.FullName, "rgb.png");
            method.Invoke(generator, [entries, path32, null, 0, entries.Count, false, extra, CancellationToken.None]);
            generator.UseRgb24PngForBenchmark = null; // Exercise the production PNG default.
            method.Invoke(generator, [entries, path24, null, 0, entries.Count, false, extra, CancellationToken.None]);
            // PNG IHDR color type 2 is truecolor without alpha (RGB).
            File.ReadAllBytes(path24)[25].Should().Be(2);
            using var a = new Bitmap(path32);
            using var b = new Bitmap(path24);
            a.Size.Should().Be(b.Size);
            long differences = 0, nonOpaque = 0, compared = 0;
            int maxDelta = 0;
            // Skip timestamp/header, compare all card pixels including transparency compositing.
            for (int y = 86; y < a.Height; y++)
                for (int x = 0; x < a.Width; x++)
                {
                    var p = a.GetPixel(x, y);
                    var q = b.GetPixel(x, y);
                    compared++;
                    if (p.A != 255 || q.A != 255) nonOpaque++;
                    if (p.ToArgb() != q.ToArgb()) differences++;
                    maxDelta = Math.Max(maxDelta, Math.Max(Math.Abs(p.R - q.R),
                        Math.Max(Math.Abs(p.G - q.G), Math.Abs(p.B - q.B))));
                }
            nonOpaque.Should().Be(0);
            compared.Should().BePositive();
            output.WriteLine($"PNG_PIXEL_PARITY compared={compared} differing={differences} max_rgb_delta={maxDelta} nonopaque={nonOpaque}");
            // Persist diagnostics before enforcing production pixel parity.
            var resultDir = Environment.GetEnvironmentVariable("BOX_REPORT_RESULTS") ?? Path.GetTempPath();
            Directory.CreateDirectory(resultDir);
            File.WriteAllText(Path.Combine(resultDir, "pixel-parity.csv"),
                $"compared,differing,max_rgb_delta,nonopaque\n{compared},{differences},{maxDelta},{nonOpaque}\n");
            differences.Should().Be(0);
            maxDelta.Should().Be(0);
        }
        finally { directory.Delete(true); }
    }

    private static void Render(BoxReportGenerator generator, string format, List<PokemonReportEntry> entries, string path,
        QuestPdfLayoutMode layout)
    {
        if (format == "pdf" && layout != QuestPdfLayoutMode.Automatic)
        {
            generator.GenerateQuestPdfWithLayout(entries, path, null, layout);
            return;
        }
        var name = format switch { "pdf" => "GeneratePDF", "docx" => "GenerateDOCX", _ => "GenerateExcel" };
        var method = typeof(BoxReportGenerator).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        method.Invoke(generator, [entries, path, null]);
    }

    private static readonly ushort[] MixedSpecies = [25, 26, 65, 94, 130, 133];

    private static PKM CreateMixedPokemon(int index)
    {
        PKM pk = (index % 13) switch
        {
            0 => new PK1(), 1 => new PK2(), 2 => new PK3(), 3 => new PK4(),
            4 => new PK5(), 5 => new PK6(), 6 => new PK7(), 7 => new PB7(),
            8 => new PK8(), 9 => new PB8(), 10 => new PA8(), 11 => new PK9(),
            _ => new PA9 { Version = GameVersion.ZA },
        };
        pk.Species = MixedSpecies[(index / 13) % MixedSpecies.Length];
        pk.CurrentLevel = 50;
        pk.PID = (uint)(1000 + index);
        pk.OriginalTrainerName = "Ash";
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

    private static PKM CreatePokemon(int index, bool diverse)
    {
        var pk = new PK9
        {
            Species = (int)Species.Pikachu, CurrentLevel = 50, PID = (uint)(1000 + index),
            Move1 = (int)Move.Thunderbolt, Move2 = (int)Move.QuickAttack,
            Move3 = (int)Move.IronTail, Move4 = (int)Move.VoltTackle,
            IV_HP = 31, IV_ATK = 31, IV_DEF = 31, IV_SPA = 31, IV_SPD = 31, IV_SPE = 31,
            OriginalTrainerName = "Ash", TID16 = 12345, SID16 = 54321,
            Nature = Nature.Timid, Ability = (int)Ability.Static, Gender = 0,
        };
        if (diverse)
        {
            // Synthetic SV-compatible species/form mix; not a legality certification.
            var fixtures = new (ushort Species, byte Form)[]
            {
                (25, 0), (133, 0), (6, 0), (1, 0), (4, 0), (7, 0),
                (94, 0), (149, 0), (479, 0), (479, 1), (479, 2), (479, 3),
                (479, 4), (479, 5), (741, 0), (741, 1), (741, 2), (741, 3),
                (585, 0), (585, 1), (585, 2), (585, 3), (700, 0), (908, 0),
            };
            var fixture = fixtures[index % fixtures.Length];
            pk.Species = fixture.Species;
            pk.Form = fixture.Form;
            pk.Gender = (byte)(index % 2);
            pk.HeldItem = index % 3 == 0 ? 234 : 0;
        }
        pk.SetNickname(SpeciesName.GetSpeciesName(pk.Species, 2));
        pk.HealPP();
        return pk;
    }

    private static PokemonReportEntry CreateEntry(int index, Bitmap sprite) => new()
    {
        Species = 25, SpeciesName = "Pikachu", Nickname = $"Pikachu {index:D4}", Level = 50,
        PID = (uint)(1000 + index), Type1Name = "Electric", Gender = "Male",
        Nature = "Timid", StatNature = "Timid", Ability = "Static", Ball = "Poke Ball",
        HeldItem = "Leftovers", IVs = "31/31/31/31/31/31", EVs = "0/0/0/252/4/252",
        OT = "Ash", OriginGame = "Scarlet", IsLegal = true, LegalityReportSimple = "Legal",
        SpriteImage = sprite, Type1Icon = sprite, BallIcon = sprite, HeldItemIcon = sprite,
        BaseStats = new StatSet { HP = 35, ATK = 55, DEF = 40, SPA = 50, SPD = 50, SPE = 90 },
        ActualStats = new StatSet { HP = 110, ATK = 67, DEF = 60, SPA = 102, SPD = 71, SPE = 156 },
        Moves = [new AutoModPlugins.GUI.MoveInfo { MoveId = 85, Name = "Thunderbolt", TypeIcon = sprite }],
    };
}
