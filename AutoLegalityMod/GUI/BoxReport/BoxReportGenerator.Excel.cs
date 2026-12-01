using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AutoModPlugins.GUI;

public partial class BoxReportGenerator
{
    private const int ExcelStyleCentered = 1;
    private const int ExcelStyleHeader = 2;
    private const int ExcelStyleWrap = 4;
    private const int ExcelStyleShiny = 5;
    private const int ExcelStyleLegal = 6;
    private const int ExcelStyleIllegal = 7;
    // Bound both unique string count and retained UTF-16 payload, not the entire workbook.
    internal const int ExcelMaximumWorksheetRows = 1_048_576;
    internal int ExcelWorksheetRowLimit { get; set; } = ExcelMaximumWorksheetRows;
    internal bool UseMemoryExcelDrawingIndexForBenchmark { get; set; }
    internal int ExcelSharedStringLimit { get; set; } = 32768;
    internal long ExcelSharedStringCharLimit { get; set; } = 4 * 1024 * 1024;

    /// <summary>
    /// Generates an Excel (.xlsx) spreadsheet report using Open XML format.
    /// 使用 Open XML 格式生成 Excel (.xlsx) 电子表格报告。
    /// </summary>
    private void GenerateExcel(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
    {
        var includeImages = _options.ExcelIncludeImages && _options.IncludeSprite;
        var images = new Dictionary<int, int>(); // row index -> unique media ID
        using var imageCache = new ReportImageCache(_sharedReportImages, ReportImagePayloadBudget);

        if (includeImages)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e.SpriteImage != null)
                {
                    try
                    {
                        images[i] = imageCache.GetOrAdd(e.SpriteImage);
                    }
                    catch (Exception ex)
                    {
                        AddWarning($"Excel精灵图片导出失败（第 {i + 1} 行）: {ex.Message}");
                    }
                }
            }
        }

        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            // [Content_Types].xml
            WriteEntry(archive, "[Content_Types].xml", GetExcelContentTypes(summary != null, images.Count > 0));

            // _rels/.rels
            WriteEntry(archive, "_rels/.rels", GetExcelRootRels());

            // xl/_rels/workbook.xml.rels
            WriteEntry(archive, "xl/_rels/workbook.xml.rels", GetExcelWorkbookRels(summary != null));

            // xl/styles.xml
            WriteEntry(archive, "xl/styles.xml", GetExcelStyles());

            // xl/sharedStrings.xml + xl/worksheets/sheet1.xml (data sheet)
            var sharedStrings = new SharedStringTable(ExcelSharedStringLimit, ExcelSharedStringCharLimit);
            using (var writer = new StreamWriter(archive.CreateEntry("xl/worksheets/sheet1.xml").Open(), Encoding.UTF8))
                WriteExcelDataSheet(writer, entries, sharedStrings, images.Count > 0);

            // Images: drawing + media + rels
            if (images.Count > 0)
            {
                for (var i = 0; i < imageCache.Media.Count; i++)
                {
                    var imgEntry = archive.CreateEntry($"xl/media/image{i + 1}.png", CompressionLevel.NoCompression);
                    using var imgStream = imgEntry.Open();
                    imageCache.CopyMediaTo(i, imgStream);
                }

                using (var writer = new StreamWriter(archive.CreateEntry("xl/drawings/drawing1.xml").Open(), Encoding.UTF8))
                    WriteExcelDrawing(writer, images);
                using (var writer = new StreamWriter(archive.CreateEntry("xl/drawings/_rels/drawing1.xml.rels").Open(), Encoding.UTF8))
                    WriteExcelDrawingRels(writer, images.Values.Distinct());

                // sheet1 rels for drawing
                WriteEntry(archive, "xl/worksheets/_rels/sheet1.xml.rels", GetExcelSheet1Rels());
            }

            // Summary sheet
            if (summary != null)
            {
                var summarySheet = GenerateExcelSummarySheet(summary, sharedStrings);
                WriteEntry(archive, "xl/worksheets/sheet2.xml", summarySheet);
            }

            using (var writer = new StreamWriter(archive.CreateEntry("xl/sharedStrings.xml").Open(), Encoding.UTF8))
                sharedStrings.WriteXml(writer);

            // xl/workbook.xml
            WriteEntry(archive, "xl/workbook.xml", GetExcelWorkbook(summary != null, ReportText));
        }
    }

    private void GenerateStreamingExcel(IEnumerable<PokemonReportEntry> entries, string path,
        ReportSummary? summary, Action collectionCompleted, CancellationToken cancellationToken)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        using var imageCache = new ReportImageCache(_sharedReportImages, ReportImagePayloadBudget);
        bool includeImages = _options.ExcelIncludeImages && _options.IncludeSprite;
        using var images = new ExcelDrawingIndex(UseMemoryExcelDrawingIndexForBenchmark);
        var drawingSheets = new List<int>();
        var sharedStrings = new SharedStringTable(ExcelSharedStringLimit, ExcelSharedStringCharLimit);
        int dataSheets = 0, sequence = 1;
        int capacity = Math.Min(ExcelWorksheetRowLimit, ExcelMaximumWorksheetRows) - 1;
        if (capacity < 1)
            throw new InvalidOperationException("Excel worksheet row limit must allow a header and at least one data row.");

        WriteEntry(archive, "_rels/.rels", GetExcelRootRels());
        WriteEntry(archive, "xl/styles.xml", GetExcelStyles());

        void CollectImage(PokemonReportEntry entry, int index, int globalIndex)
        {
            if (!includeImages || entry.SpriteImage == null) return;
            int mediaId;
            try { mediaId = imageCache.GetOrAdd(entry.SpriteImage); }
            catch (Exception ex)
            {
                AddWarning($"Excel精灵图片导出失败（第 {globalIndex + 1} 行）: {ex.Message}");
                return;
            }
            // Index I/O failures must abort the workbook, not silently omit an image.
            images.Append(index, mediaId);
        }

        void WriteDrawings(int sheetId)
        {
            if (images.Count == 0) return;
            drawingSheets.Add(sheetId);
            using (var writer = new StreamWriter(archive.CreateEntry($"xl/drawings/drawing{sheetId}.xml").Open(), Encoding.UTF8))
                WriteExcelDrawing(writer, images.Read(cancellationToken));
            using (var writer = new StreamWriter(archive.CreateEntry($"xl/drawings/_rels/drawing{sheetId}.xml.rels").Open(), Encoding.UTF8))
                WriteExcelDrawingRels(writer, images.MediaIds);
            WriteEntry(archive, $"xl/worksheets/_rels/sheet{sheetId}.xml.rels", GetExcelSheet1Rels(sheetId));
            images.Clear();
        }

        if (_options.IncludeGameSpecific)
        {
            (sharedStrings, dataSheets) = WriteDynamicExcelWorksheets(archive, entries, sharedStrings,
                capacity, CollectImage, () => images.Count > 0, WriteDrawings, cancellationToken);
        }
        else
        {
            using var enumerator = entries.GetEnumerator();
            bool hasNext = enumerator.MoveNext();
            IEnumerable<PokemonReportEntry> ReadSheet()
            {
                for (int i = 0; i < capacity && hasNext; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var entry = enumerator.Current;
                    CollectImage(entry, i, sequence - 1 + i);
                    yield return entry;
                    hasNext = enumerator.MoveNext();
                }
            }

            do
            {
                cancellationToken.ThrowIfCancellationRequested();
                int sheetId = ExcelDataSheetId(++dataSheets);
                using (var writer = new StreamWriter(archive.CreateEntry($"xl/worksheets/sheet{sheetId}.xml").Open(), Encoding.UTF8))
                    WriteExcelDataSheetCore(writer, ReadSheet(), sharedStrings, false, false,
                        () => images.Count > 0, sequence);
                WriteDrawings(sheetId);
                if (hasNext) sequence = checked(sequence + capacity);
            } while (hasNext);
        }

        collectionCompleted();
        cancellationToken.ThrowIfCancellationRequested();
        for (int index = 0; index < imageCache.Media.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var destination = archive.CreateEntry($"xl/media/image{index + 1}.png", CompressionLevel.NoCompression).Open();
            imageCache.CopyMediaTo(index, destination);
        }
        if (summary != null)
            WriteEntry(archive, "xl/worksheets/sheet2.xml", GenerateExcelSummarySheet(summary, sharedStrings));
        using (var writer = new StreamWriter(archive.CreateEntry("xl/sharedStrings.xml").Open(), Encoding.UTF8))
            sharedStrings.WriteXml(writer);
        WriteEntry(archive, "[Content_Types].xml", GetExcelContentTypes(summary != null, drawingSheets.Count > 0, dataSheets, drawingSheets));
        WriteEntry(archive, "xl/_rels/workbook.xml.rels", GetExcelWorkbookRels(summary != null, dataSheets));
        WriteEntry(archive, "xl/workbook.xml", GetExcelWorkbook(summary != null, ReportText, dataSheets));
    }

    private static int ExcelDataSheetId(int sheet) => sheet == 1 ? 1 : checked(sheet + 1);
    private static int ExcelDataSheetRelationship(int sheet) => sheet == 1 ? 1 : checked(sheet + 11);

    private static void WriteEntry(ZipArchive archive, string entryName, string content)
    {
        var entry = archive.CreateEntry(entryName);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }

    private void WriteExcelDataSheet(TextWriter writer, List<PokemonReportEntry> entries, SharedStringTable sst, bool hasImages)
    {
        WriteExcelDataSheetCore(writer, entries, sst, hasImages,
            _options.IncludeGameSpecific && entries.Any(e => e.GenerationStats != null));
    }

    private void WriteExcelDataSheetCore(TextWriter writer, IEnumerable<PokemonReportEntry> entries,
        SharedStringTable sst, bool hasImages, bool generationColumns, Func<bool>? hasImagesAfterCollection = null, int sequenceStart = 1)
    {
        var sb = new StringBuilder();
        int headerCount = WriteExcelHeader(writer, sb, sst, generationColumns);
        int row = 2;
        foreach (var entry in entries)
            WriteExcelRow(writer, sb, sst, entry, row++, generationColumns, sequenceStart);
        WriteExcelFooter(writer, sb, headerCount, row, hasImagesAfterCollection?.Invoke() ?? hasImages);
    }

    // Spool two possible workbook-wide schemas until a successful entry has generation data.
    // Each spool contains consecutive complete XML parts; only the selected ranges are published.
    // Keeping two streams rather than one file per sheet bounds the number of open handles.
    private (SharedStringTable Strings, int Sheets) WriteDynamicExcelWorksheets(
        ZipArchive archive, IEnumerable<PokemonReportEntry> entries, SharedStringTable plainStrings,
        int capacity, Action<PokemonReportEntry, int, int> collectImage, Func<bool> hasImages,
        Action<int> writeDrawings, CancellationToken cancellationToken)
    {
        using var plain = OpenMarkdownScratch();
        using var extended = OpenMarkdownScratch();
        using var plainWriter = new StreamWriter(plain, new UTF8Encoding(false), 4096, leaveOpen: true);
        using var extendedWriter = new StreamWriter(extended, new UTF8Encoding(false), 4096, leaveOpen: true);
        var extendedStrings = new SharedStringTable(ExcelSharedStringLimit, ExcelSharedStringCharLimit);
        var plainParts = new List<long>();
        var extendedParts = new List<long>();
        var sb = new StringBuilder();
        bool useExtended = false;
        int sheets = 0, sequence = 1;
        using var input = entries.GetEnumerator();
        bool pending = input.MoveNext();
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            int sheetId = ExcelDataSheetId(++sheets);
            int plainColumns = useExtended ? 0 : WriteExcelHeader(plainWriter, sb, plainStrings, false);
            int extendedColumns = WriteExcelHeader(extendedWriter, sb, extendedStrings, true);
            int row = 2;
            for (int local = 0; local < capacity && pending; local++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var entry = input.Current;
                collectImage(entry, local, checked(sequence - 1 + local));
                if (entry.GenerationStats != null && !useExtended)
                {
                    useExtended = true;
                    plainWriter.Dispose();
                    plain.SetLength(0);
                    plainParts.Clear();
                    plainStrings = null!;
                }
                if (!useExtended)
                    WriteExcelRow(plainWriter, sb, plainStrings, entry, row, false, sequence);
                WriteExcelRow(extendedWriter, sb, extendedStrings, entry, row, true, sequence);
                row++;
                pending = input.MoveNext();
            }
            bool drawing = hasImages();
            if (!useExtended)
            {
                WriteExcelFooter(plainWriter, sb, plainColumns, row, drawing);
                sb.Clear();
                plainWriter.Flush();
                plainParts.Add(plain.Position);
            }
            WriteExcelFooter(extendedWriter, sb, extendedColumns, row, drawing);
            sb.Clear();
            extendedWriter.Flush();
            extendedParts.Add(extended.Position);
            writeDrawings(sheetId);
            if (pending) sequence = checked(sequence + capacity);
        } while (pending);

        var source = useExtended ? extended : plain;
        var parts = useExtended ? extendedParts : plainParts;
        source.Position = 0;
        byte[] buffer = new byte[64 * 1024];
        byte[] preamble = Encoding.UTF8.GetPreamble();
        long start = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var destination = archive.CreateEntry($"xl/worksheets/sheet{ExcelDataSheetId(i + 1)}.xml").Open();
            destination.Write(preamble);
            long remaining = parts[i] - start;
            while (remaining > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int length = (int)Math.Min(remaining, buffer.Length);
                source.ReadExactly(buffer.AsSpan(0, length));
                destination.Write(buffer, 0, length);
                remaining -= length;
            }
            start = parts[i];
        }
        return (useExtended ? extendedStrings : plainStrings, sheets);
    }

    private int WriteExcelHeader(TextWriter writer, StringBuilder sb, SharedStringTable sst, bool generationColumns)
    {
        var text = ReportText;
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">""");

        var includeImages = _options.ExcelIncludeImages && _options.IncludeSprite;

        var headerList = new List<string>();
        if (includeImages)
            headerList.Add(text.Image);
        var statLabels = GetReportStatLabels();
        headerList.AddRange([
            ExcelLabel("序号", "No."), ExcelLabel("编号", "Number"), ExcelLabel("种类", "Species"), ExcelLabel("形态", "Form"),
            ExcelLabel("等级", "Level"), text.Gender, text.Shiny, ExcelLabel("蛋", "Egg"),
            text.Nature, text.Characteristic, ExcelLabel("性格修正", "Nature Modifier"), ExcelLabel("能力性格", "Stat Nature"),
            text.Ability, ExcelLabel("特性编号", "Ability #"), text.HeldItem, text.Ball,
            $"{text.Type} 1", $"{text.Type} 2", text.IVs, text.EVs,
            $"{statLabels[0]} IV", $"{statLabels[1]} IV", $"{statLabels[2]} IV", $"{statLabels[3]} IV", $"{statLabels[4]} IV", $"{statLabels[5]} IV",
            $"{statLabels[0]} EV", $"{statLabels[1]} EV", $"{statLabels[2]} EV", $"{statLabels[3]} EV", $"{statLabels[4]} EV", $"{statLabels[5]} EV",
            text.Moves, text.Trainer, $"{text.Trainer} {text.Gender}", $"{text.Trainer} {text.Language}",
            text.OriginGame, text.MetLocation, text.MetLevel, text.MetDate, text.EggLocation, text.Friendship, text.FatefulEncounter,
            $"{text.TeraType} ({text.OriginGame})", $"{text.TeraType} ({text.Value})", text.DynamaxLevel, text.Gigantamax, text.Alpha, text.Scale, $"{text.HeightWeight} (H)", $"{text.HeightWeight} (W)",
            $"{text.Ribbons} ({text.Total})", text.Legality, $"{text.Legality} {text.Value}", text.Contents, text.Slot, text.Nickname, text.RelearnMoves
        ]);
        if (_options.Has(ReportAdvancedFields.Identity))
            headerList.AddRange(["PID", "EC", "TID", "SID", "TSV", text.HomeTracker]);
        if (_options.Has(ReportAdvancedFields.Rng))
            headerList.Add(text.PIDIVMethod);
        if (_options.Has(ReportAdvancedFields.Encounter))
            headerList.AddRange([text.EncounterName, text.EncounterType]);
        if (_options.VerboseLegalityReport || _options.Has(ReportAdvancedFields.DetailedLegality))
            headerList.Add(text.ExpandDetailedReport);
        if (generationColumns)
            headerList.AddRange(GenerationSpecificStats.GetColumnLabels(_languageId));
        var headers = headerList.ToArray();

        // Worksheet child order follows the SpreadsheetML schema: views and row defaults precede columns.
        sb.AppendLine("<sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/><selection pane=\"bottomLeft\" activeCell=\"A2\" sqref=\"A2\"/></sheetView></sheetViews>");
        sb.AppendLine("<sheetFormatPr defaultRowHeight=\"20\"/>");
        // Column widths are derived from the semantic column name so new fields do not silently drift.
        sb.AppendLine("<cols>");
        for (int i = 0; i < headers.Length; i++)
        {
            sb.AppendLine($"""<col min="{i + 1}" max="{i + 1}" width="{GetExcelColumnWidth(headers[i], i)}" customWidth="1"/>""");
        }
        sb.AppendLine("</cols>");

        sb.AppendLine("<sheetData>");

        // Header row: wrapped, centered and visually distinct.
        sb.Append("<row r=\"1\" ht=\"34\" customHeight=\"1\">");
        for (int c = 0; c < headers.Length; c++)
        {
            var col = GetColRef(c);
            sst.AppendCell(sb, col, 1, headers[c], ExcelStyleHeader);
        }
        sb.AppendLine("</row>");
        writer.Write(sb);
        sb.Clear();

        return headers.Length;
    }

    private void WriteExcelRow(TextWriter writer, StringBuilder sb, SharedStringTable sst,
        PokemonReportEntry e, int row, bool generationColumns, int sequenceStart = 1)
    {
        var text = ReportText;
        var includeImages = _options.ExcelIncludeImages && _options.IncludeSprite;
        ValidateExcelWorksheetRow(row, ExcelWorksheetRowLimit);
        int seq = checked(sequenceStart + row - 2);
        var rowHeight = includeImages ? 58 : 22;
        sb.Append($"<row r=\"{row}\" ht=\"{rowHeight}\" customHeight=\"1\">");
        int c = 0;

        // Image column (empty cell — image placed via drawing)
        if (includeImages)
        {
            AppendStrCell(sb, row, ref c, sst, "", ExcelStyleCentered);
        }
        // Sequence number
        AppendNumCell(sb, row, ref c, seq);
        // Species number
        AppendNumCell(sb, row, ref c, e.Species);
        // Species name
        AppendStrCell(sb, row, ref c, sst, e.SpeciesName, ExcelStyleWrap);
        // Form
        AppendStrCell(sb, row, ref c, sst, e.FormName);
        // Level
        AppendNumCell(sb, row, ref c, e.Level);
        // Gender
        AppendStrCell(sb, row, ref c, sst, e.Gender);
        // Shiny
        AppendStrCell(sb, row, ref c, sst, e.IsShiny ? $"★ {text.Shiny}" : "", e.IsShiny ? ExcelStyleShiny : ExcelStyleCentered);
        // Egg
        AppendStrCell(sb, row, ref c, sst, e.IsEgg ? text.Yes : "", e.IsEgg ? ExcelStyleShiny : ExcelStyleCentered);
        // Nature
        AppendStrCell(sb, row, ref c, sst, e.FieldCapabilities.Nature ? e.Nature : "");
        // Characteristic
        AppendStrCell(sb, row, ref c, sst, e.FieldCapabilities.Characteristic ? e.Characteristic : "");
        // Nature stat modifier
        AppendStrCell(sb, row, ref c, sst, e.FieldCapabilities.Nature ? e.NatureStatModifier : "");
        // Stat Nature
        AppendStrCell(sb, row, ref c, sst, e.FieldCapabilities.Nature && e.HasMintNature ? e.StatNature : "");
        // Ability
        AppendStrCell(sb, row, ref c, sst, e.FieldCapabilities.Ability ? e.Ability : "", ExcelStyleWrap);
        AppendOptionalNumCell(sb, row, ref c, e.FieldCapabilities.Ability, e.AbilityNumber);
        // Held Item
        AppendStrCell(sb, row, ref c, sst, e.HeldItem);
        // Ball
        AppendStrCell(sb, row, ref c, sst, e.Ball);
        // Types
        AppendStrCell(sb, row, ref c, sst, e.Type1Name);
        AppendStrCell(sb, row, ref c, sst, e.Type2Name);
        // IVs string
        AppendStrCell(sb, row, ref c, sst, e.FieldCapabilities.ModernIV ? e.IVs : "");
        // EVs string
        AppendStrCell(sb, row, ref c, sst, e.FieldCapabilities.ModernEV ? e.EVs : "");
        // IV individual
        AppendOptionalNumCell(sb, row, ref c, e.FieldCapabilities.ModernIV, e.IV_HP);
        AppendOptionalNumCell(sb, row, ref c, e.FieldCapabilities.ModernIV, e.IV_ATK);
        AppendOptionalNumCell(sb, row, ref c, e.FieldCapabilities.ModernIV, e.IV_DEF);
        AppendOptionalNumCell(sb, row, ref c, e.FieldCapabilities.ModernIV, e.IV_SPA);
        AppendOptionalNumCell(sb, row, ref c, e.FieldCapabilities.ModernIV, e.IV_SPD);
        AppendOptionalNumCell(sb, row, ref c, e.FieldCapabilities.ModernIV, e.IV_SPE);
        // EV individual
        AppendOptionalNumCell(sb, row, ref c, e.FieldCapabilities.ModernEV, e.EV_HP);
        AppendOptionalNumCell(sb, row, ref c, e.FieldCapabilities.ModernEV, e.EV_ATK);
        AppendOptionalNumCell(sb, row, ref c, e.FieldCapabilities.ModernEV, e.EV_DEF);
        AppendOptionalNumCell(sb, row, ref c, e.FieldCapabilities.ModernEV, e.EV_SPA);
        AppendOptionalNumCell(sb, row, ref c, e.FieldCapabilities.ModernEV, e.EV_SPD);
        AppendOptionalNumCell(sb, row, ref c, e.FieldCapabilities.ModernEV, e.EV_SPE);
        // Moves
        var movesText = e.Moves != null
            ? string.Join(" / ", e.Moves.Where(m => m.MoveId != 0).Select(m => m.Name))
            : "";
        AppendStrCell(sb, row, ref c, sst, movesText, ExcelStyleWrap);
        // Trainer info
        AppendStrCell(sb, row, ref c, sst, e.OT);
        AppendStrCell(sb, row, ref c, sst, e.OriginalTrainerGender);
        AppendStrCell(sb, row, ref c, sst, e.TrainerLanguageName);
        // Origin
        AppendStrCell(sb, row, ref c, sst, e.OriginGame);
        AppendStrCell(sb, row, ref c, sst, e.MetLocation, ExcelStyleWrap);
        AppendNumCell(sb, row, ref c, e.MetLevel);
        AppendStrCell(sb, row, ref c, sst, e.MetDate?.ToString("yyyy-MM-dd") ?? "");
        AppendStrCell(sb, row, ref c, sst, e.EggLocation, ExcelStyleWrap);
        AppendNumCell(sb, row, ref c, e.Friendship);
        AppendStrCell(sb, row, ref c, sst, e.FatefulEncounter ? text.Yes : "", e.FatefulEncounter ? ExcelStyleShiny : ExcelStyleCentered);
        AppendStrCell(sb, row, ref c, sst, e.TeraTypeOriginalName);
        AppendStrCell(sb, row, ref c, sst, e.TeraTypeCurrentName);
        AppendOptionalNumCell(sb, row, ref c, e.HasDynamaxLevel || e.DynamaxLevel > 0, e.DynamaxLevel);
        AppendStrCell(sb, row, ref c, sst, e.CanGigantamax ? text.Yes : "", e.CanGigantamax ? ExcelStyleShiny : ExcelStyleCentered);
        AppendStrCell(sb, row, ref c, sst, e.IsAlpha ? text.Yes : "", e.IsAlpha ? ExcelStyleShiny : ExcelStyleCentered);
        AppendOptionalNumCell(sb, row, ref c, e.HasScale || e.Scale > 0, e.Scale);
        AppendOptionalNumCell(sb, row, ref c, e.HasHeightWeight || e.HeightScalar > 0, e.HeightScalar);
        AppendOptionalNumCell(sb, row, ref c, e.HasHeightWeight || e.WeightScalar > 0, e.WeightScalar);
        AppendNumCell(sb, row, ref c, e.RibbonCount);
        // Legality
        AppendStrCell(sb, row, ref c, sst, e.IsLegal ? text.LegalStatus : text.IllegalStatus, e.IsLegal ? ExcelStyleLegal : ExcelStyleIllegal);
        AppendStrCell(sb, row, ref c, sst, e.IsLegal ? text.LegalStatus : text.IllegalStatus, ExcelStyleWrap);
        // Location
        AppendStrCell(sb, row, ref c, sst, e.BoxName);
        AppendNumCell(sb, row, ref c, e.SlotIndex >= 0 ? e.SlotIndex + 1 : 0);
        // Nickname
        var nick = (!string.IsNullOrEmpty(e.Nickname) && e.Nickname != e.SpeciesName) ? e.Nickname : "";
        AppendStrCell(sb, row, ref c, sst, nick);
        var relearnText = e.RelearnMoves != null ? string.Join(" / ", e.RelearnMoves.Where(m => !string.IsNullOrWhiteSpace(m) && m != "-")) : "";
        AppendStrCell(sb, row, ref c, sst, relearnText, ExcelStyleWrap);

        if (_options.Has(ReportAdvancedFields.Identity))
        {
            AppendStrCell(sb, row, ref c, sst, $"{e.PID:X8}");
            AppendStrCell(sb, row, ref c, sst, $"{e.EncryptionConstant:X8}");
            AppendNumCell(sb, row, ref c, e.TID);
            AppendNumCell(sb, row, ref c, e.SID);
            AppendNumCell(sb, row, ref c, (int)e.TSV);
            AppendStrCell(sb, row, ref c, sst, e.HomeTracker == 0 ? "" : e.HomeTracker.ToString());
        }
        if (_options.Has(ReportAdvancedFields.Rng))
            AppendStrCell(sb, row, ref c, sst, e.PIDIVMethod);
        if (_options.Has(ReportAdvancedFields.Encounter))
        {
            AppendStrCell(sb, row, ref c, sst, e.EncounterName, ExcelStyleWrap);
            AppendStrCell(sb, row, ref c, sst, e.EncounterType);
        }
        if (_options.VerboseLegalityReport || _options.Has(ReportAdvancedFields.DetailedLegality))
            AppendStrCell(sb, row, ref c, sst, e.LegalityReportVerbose, ExcelStyleWrap);
        if (generationColumns)
        {
            var values = e.GenerationStats?.GetColumnValues();
            for (int i = 0; i < GenerationSpecificStats.ColumnCount; i++)
                AppendStrCell(sb, row, ref c, sst, values?[i] ?? "", ExcelStyleWrap);
        }

        sb.AppendLine("</row>");
        writer.Write(sb);
        sb.Clear();
    }

    private static void WriteExcelFooter(TextWriter writer, StringBuilder sb, int headerCount, int row, bool hasImages)
    {
        sb.AppendLine("</sheetData>");
        // Auto filter on the header row
        sb.AppendLine($"""<autoFilter ref="A1:{GetColRef(headerCount - 1)}{row - 1}"/>""");
        // Drawing reference (images) — must appear after sheetData and autoFilter
        if (hasImages)
            sb.AppendLine("""<drawing r:id="rId1"/>""");
        sb.AppendLine("</worksheet>");
        writer.Write(sb);
    }

    internal static void ValidateExcelWorksheetRow(int row, int configuredLimit = ExcelMaximumWorksheetRows)
    {
        if (row < 1 || row > Math.Min(configuredLimit, ExcelMaximumWorksheetRows))
            throw new InvalidOperationException("Excel worksheet row limit exceeded (including the header). Split the input into multiple reports before exporting.");
    }

    private string GenerateExcelSummarySheet(ReportSummary summary, SharedStringTable sst)
    {
        var text = ReportText;
        var sb = new StringBuilder();
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        sb.AppendLine("<sheetViews><sheetView workbookViewId=\"0\"/></sheetViews>");
        sb.AppendLine("<sheetFormatPr defaultRowHeight=\"22\"/>");
        sb.AppendLine("<cols>");
        sb.AppendLine("""<col min="1" max="1" width="22" customWidth="1"/>""");
        sb.AppendLine("""<col min="2" max="2" width="28" customWidth="1"/>""");
        sb.AppendLine("""<col min="3" max="3" width="22" customWidth="1"/>""");
        sb.AppendLine("""<col min="4" max="4" width="28" customWidth="1"/>""");
        sb.AppendLine("</cols>");
        sb.AppendLine("<sheetData>");

        int row = 1;
        void AddTitle(string value)
        {
            sb.Append($"""<row r="{row}" ht="32" customHeight="1">""");
            sst.AppendCell(sb, "A", row, value, 8);
            sb.AppendLine("</row>");
            row++;
        }

        void AddPair(string leftLabel, string leftValue, string? rightLabel = null, string? rightValue = null)
        {
            // Preserve previous shared-string insertion order (right pair before left).
            var right = new StringBuilder();
            if (rightLabel is not null) sst.AppendCell(right, "C", row, rightLabel, 10);
            if (rightValue is not null) sst.AppendCell(right, "D", row, rightValue, 11);
            sb.Append($"<row r=\"{row}\">");
            sst.AppendCell(sb, "A", row, leftLabel, 10);
            sst.AppendCell(sb, "B", row, leftValue, 11);
            sb.Append(right);
            sb.AppendLine("</row>");
            row++;
        }

        void AddSection(string title)
        {
            sb.Append($"<row r=\"{row}\">");
            sst.AppendCell(sb, "A", row, title, 9);
            sb.AppendLine("</row>");
            row++;
        }

        AddTitle(text.SaveSummary);
        AddPair(text.Trainer, $"{summary.TrainerName} ({summary.TrainerGender})", text.GameVersion, summary.GameVersion);
        AddPair("TID / SID", $"{summary.TID16} / {summary.SID16}", text.Language, summary.Language);
        if (summary.TrainerTID7 > 0)
            AddPair(text.FullId, $"{summary.TrainerTID7} / {summary.TrainerSID7}", text.GeneratedAt, summary.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss"));
        else
            AddPair(text.GeneratedAt, summary.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss"));
        row++;
        AddSection(text.Statistics);
        AddPair(text.TotalPokemon, summary.TotalCount.ToString(), text.Shiny, summary.ShinyCount.ToString());
        AddPair($"{text.Male} / {text.Female} / {text.Genderless}", $"{summary.MaleCount} / {summary.FemaleCount} / {summary.GenderlessCount}", $"{text.Legal} / {text.Illegal}", $"{summary.LegalCount} / {summary.IllegalCount}");

        if (summary.OriginGameCounts.Count > 0)
        {
            row++;
            AddSection(text.OriginGameDistribution);
            foreach (var kvp in summary.OriginGameCounts.OrderByDescending(x => x.Value))
                AddPair(kvp.Key, kvp.Value.ToString());
        }

        sb.AppendLine("</sheetData>");
        sb.AppendLine("<mergeCells count=\"1\"><mergeCell ref=\"A1:D1\"/></mergeCells>");
        sb.AppendLine("</worksheet>");
        return sb.ToString();
    }

    #region Excel XML Helpers

    private static void AppendOptionalNumCell(StringBuilder sb, int row, ref int col, bool applicable, int value)
    {
        if (applicable)
            AppendNumCell(sb, row, ref col, value);
        else
        {
            sb.Append($"""<c r="{GetColRef(col)}{row}" s="{ExcelStyleCentered}"/>""");
            col++;
        }
    }

    private static void AppendNumCell(StringBuilder sb, int row, ref int col, int value, int style = ExcelStyleCentered)
    {
        sb.Append($"""<c r="{GetColRef(col)}{row}" s="{style}"><v>{value}</v></c>""");
        col++;
    }

    private static void AppendStrCell(StringBuilder sb, int row, ref int col, SharedStringTable sst, string value, int style = ExcelStyleWrap)
    {
        sst.AppendCell(sb, GetColRef(col), row, value, style);
        col++;
    }

    private static int GetExcelColumnWidth(string header, int index)
    {
        if (header == "图片") return 11;
        if (header is "种类" or "招式" or "合法性说明") return header == "招式" ? 32 : 28;
        if (header is "训练家" or "昵称" or "相遇地点" or "孵化地点") return 18;
        if (header is "能力性格" or "特性" or "携带物" or "精灵球" or "来源版本" or "盒子") return 16;
        if (header.Contains("IV") || header.Contains("EV") || header is "等级" or "性别" or "闪光" or "蛋") return 9;
        if (header.Contains("属性") || header.Contains("比例") || header is "性格" or "个性" or "性格修正") return 14;
        return 12;
    }

    private string ExcelLabel(string simplifiedChinese, string english) =>
        _languageId is 9 or 10 ? simplifiedChinese : english;

    // Current reports use fewer than 128 columns. Cache the common references once.
    private static readonly string[] ExcelColumnReferences = Enumerable.Range(0, 128)
        .Select(BuildExcelColumnReference).ToArray();

    internal static string GetColRef(int index)
    {
        if ((uint)index >= 16384)
            throw new ArgumentOutOfRangeException(nameof(index));
        return index < ExcelColumnReferences.Length ? ExcelColumnReferences[index] : BuildExcelColumnReference(index);
    }

    private static string BuildExcelColumnReference(int index)
    {
        Span<char> chars = stackalloc char[3];
        int start = chars.Length;
        int value = index + 1;
        do
        {
            value--;
            chars[--start] = (char)('A' + value % 26);
            value /= 26;
        } while (value != 0);
        return new string(chars[start..]);
    }

    private static string GetExcelContentTypes(bool hasSummary, bool hasImages, int dataSheets = 1, IReadOnlyList<int>? drawingSheets = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""");
        sb.AppendLine("""  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        sb.AppendLine("""  <Default Extension="xml" ContentType="application/xml"/>""");
        if (hasImages)
            sb.AppendLine("""  <Default Extension="png" ContentType="image/png"/>""");
        sb.AppendLine("""  <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>""");
        sb.AppendLine("""  <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
        if (hasSummary)
            sb.AppendLine("""  <Override PartName="/xl/worksheets/sheet2.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
        for (int i = 2; i <= dataSheets; i++)
            sb.AppendLine($"""  <Override PartName="/xl/worksheets/sheet{ExcelDataSheetId(i)}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
        sb.AppendLine("""  <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>""");
        sb.AppendLine("""  <Override PartName="/xl/sharedStrings.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml"/>""");
        if (hasImages)
            foreach (int sheetId in drawingSheets ?? new[] { 1 })
                sb.AppendLine($"""  <Override PartName="/xl/drawings/drawing{sheetId}.xml" ContentType="application/vnd.openxmlformats-officedocument.drawing+xml"/>""");
        sb.AppendLine("""</Types>""");
        return sb.ToString();
    }

    private static string GetExcelRootRels()
    {
        return """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
            </Relationships>
            """;
    }

    private static string GetExcelWorkbookRels(bool hasSummary, int dataSheets = 1)
    {
        var sb = new StringBuilder();
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine("""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
        sb.AppendLine("""  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>""");
        if (hasSummary)
            sb.AppendLine("""  <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet2.xml"/>""");
        for (int i = 2; i <= dataSheets; i++)
            sb.AppendLine($"""  <Relationship Id="rId{ExcelDataSheetRelationship(i)}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet{ExcelDataSheetId(i)}.xml"/>""");
        sb.AppendLine("""  <Relationship Id="rId10" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>""");
        sb.AppendLine("""  <Relationship Id="rId11" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/sharedStrings" Target="sharedStrings.xml"/>""");
        sb.AppendLine("""</Relationships>""");
        return sb.ToString();
    }

    private static string GetExcelWorkbook(bool hasSummary, BoxReportText text, int dataSheets = 1)
    {
        var sb = new StringBuilder();
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine("""<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">""");
        sb.AppendLine("""  <sheets>""");
        var dataSheetName = System.Security.SecurityElement.Escape(text.Title);
        var summarySheetName = System.Security.SecurityElement.Escape(text.SaveSummary);
        sb.AppendLine($"""    <sheet name="{dataSheetName}" sheetId="1" r:id="rId1"/>""");
        for (int i = 2; i <= dataSheets; i++)
        {
            string suffix = $" ({i})";
            string title = text.Title[..Math.Min(text.Title.Length, 31 - suffix.Length)] + suffix;
            string name = System.Security.SecurityElement.Escape(title)!;
            sb.AppendLine($"""    <sheet name="{name}" sheetId="{ExcelDataSheetId(i)}" r:id="rId{ExcelDataSheetRelationship(i)}"/>""");
        }
        if (hasSummary)
            sb.AppendLine($"""    <sheet name="{summarySheetName}" sheetId="2" r:id="rId2"/>""");
        sb.AppendLine("""  </sheets>""");
        sb.AppendLine("""</workbook>""");
        return sb.ToString();
    }

    private static string GetExcelStyles()
    {
        return """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
              <numFmts count="0"/>
              <fonts count="4">
                <font><sz val="10"/><name val="Aptos"/><family val="2"/></font>
                <font><b/><sz val="10"/><name val="Aptos"/><family val="2"/></font>
                <font><b/><sz val="10"/><color rgb="FFFFFFFF"/><name val="Aptos"/><family val="2"/></font>
                <font><b/><sz val="10"/><color rgb="FF9C0006"/><name val="Aptos"/><family val="2"/></font>
              </fonts>
              <fills count="7">
                <fill><patternFill patternType="none"/></fill>
                <fill><patternFill patternType="gray125"/></fill>
                <fill><patternFill patternType="solid"><fgColor rgb="FF1F4E78"/><bgColor indexed="64"/></patternFill></fill>
                <fill><patternFill patternType="solid"><fgColor rgb="FFEAF2F8"/><bgColor indexed="64"/></patternFill></fill>
                <fill><patternFill patternType="solid"><fgColor rgb="FFFFF2CC"/><bgColor indexed="64"/></patternFill></fill>
                <fill><patternFill patternType="solid"><fgColor rgb="FFE2F0D9"/><bgColor indexed="64"/></patternFill></fill>
                <fill><patternFill patternType="solid"><fgColor rgb="FFFCE4D6"/><bgColor indexed="64"/></patternFill></fill>
              </fills>
              <borders count="2">
                <border><left/><right/><top/><bottom/><diagonal/></border>
                <border><left style="thin"><color rgb="FFD9E2F3"/></left><right style="thin"><color rgb="FFD9E2F3"/></right><top style="thin"><color rgb="FFD9E2F3"/></top><bottom style="thin"><color rgb="FFD9E2F3"/></bottom><diagonal/></border>
              </borders>
              <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
              <cellXfs count="12">
                <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
                <xf numFmtId="0" fontId="0" fillId="0" borderId="1" xfId="0" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
                <xf numFmtId="0" fontId="2" fillId="2" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
                <xf numFmtId="0" fontId="1" fillId="2" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
                <xf numFmtId="0" fontId="0" fillId="0" borderId="1" xfId="0" applyBorder="1" applyAlignment="1"><alignment vertical="center" wrapText="1"/></xf>
                <xf numFmtId="0" fontId="1" fillId="4" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
                <xf numFmtId="0" fontId="1" fillId="5" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
                <xf numFmtId="0" fontId="3" fillId="6" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
                <xf numFmtId="0" fontId="2" fillId="2" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center"/></xf>
                <xf numFmtId="0" fontId="1" fillId="3" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center"/></xf>
                <xf numFmtId="0" fontId="1" fillId="3" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" wrapText="1"/></xf>
                <xf numFmtId="0" fontId="0" fillId="0" borderId="1" xfId="0" applyBorder="1" applyAlignment="1"><alignment vertical="center" wrapText="1"/></xf>
              </cellXfs>
            </styleSheet>
            """;
    }

    private static string GetExcelSheet1Rels(int sheetId = 1)
    {
        return $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/drawing" Target="../drawings/drawing{sheetId}.xml"/>
            </Relationships>
            """;
    }

    private static void WriteExcelDrawingRels(TextWriter writer, IEnumerable<int> mediaIds)
    {
        writer.WriteLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        writer.WriteLine("""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
        // One relationship per unique media part; every row still has its own drawing.
        foreach (var mediaId in mediaIds)
            writer.WriteLine($"""  <Relationship Id="rId{mediaId}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image" Target="../media/image{mediaId}.png"/>""");
        writer.WriteLine("""</Relationships>""");
    }

    /// <summary>
    /// Generates an Excel drawing XML that places sprite images in the dedicated image column (col 0) of each data row.
    /// 生成 Excel 绘图 XML，将精灵图片放置在每行数据的专用图片列。
    /// </summary>
    private static void WriteExcelDrawing(TextWriter writer, IEnumerable<KeyValuePair<int, int>> images)
    {
        writer.WriteLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        writer.WriteLine("""<xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">""");

        int imgIdx = 1;
        foreach (var kvp in images)
        {
            int dataRow = kvp.Key; // 0-based index in entries
            int excelRow = dataRow + 1; // +1 for header row (0-based in twoCellAnchor)
            // Place image in column 0 (A), spanning 1 column and 1 row
            // EMUs: sprite ≈ 68x56 pixels, 1 px = 9525 EMU
            long cx = 68 * 9525;
            long cy = 56 * 9525;
            writer.WriteLine($"""
  <xdr:twoCellAnchor editAs="oneCell">
    <xdr:from><xdr:col>0</xdr:col><xdr:colOff>19050</xdr:colOff><xdr:row>{excelRow}</xdr:row><xdr:rowOff>19050</xdr:rowOff></xdr:from>
    <xdr:to><xdr:col>0</xdr:col><xdr:colOff>{19050 + cx}</xdr:colOff><xdr:row>{excelRow}</xdr:row><xdr:rowOff>{19050 + cy}</xdr:rowOff></xdr:to>
    <xdr:pic>
      <xdr:nvPicPr>
        <xdr:cNvPr id="{imgIdx + 1}" name="sprite_{imgIdx}"/>
        <xdr:cNvPicPr><a:picLocks noChangeAspect="1"/></xdr:cNvPicPr>
      </xdr:nvPicPr>
      <xdr:blipFill>
        <a:blip xmlns:r1="http://schemas.openxmlformats.org/officeDocument/2006/relationships" r:embed="rId{kvp.Value}"/>
        <a:stretch><a:fillRect/></a:stretch>
      </xdr:blipFill>
      <xdr:spPr>
        <a:xfrm><a:off x="0" y="0"/><a:ext cx="{cx}" cy="{cy}"/></a:xfrm>
        <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
      </xdr:spPr>
    </xdr:pic>
    <xdr:clientData/>
  </xdr:twoCellAnchor>
""");
            imgIdx++;
        }

        writer.WriteLine("</xdr:wsDr>");
    }

    #endregion
}

/// <summary>
/// Shared string table for Excel Open XML format.
/// Excel Open XML 格式的共享字符串表。
/// </summary>
internal class SharedStringTable
{
    private readonly Dictionary<string, int> _map = [];
    private readonly List<string> _list = [];
    private long _referenceCount;
    private long _retainedChars;
    private readonly int _uniqueLimit;
    private readonly long _charLimit;

    internal SharedStringTable(int uniqueLimit = int.MaxValue, long charLimit = long.MaxValue)
    {
        if (uniqueLimit < 0) throw new ArgumentOutOfRangeException(nameof(uniqueLimit));
        if (charLimit < 0) throw new ArgumentOutOfRangeException(nameof(charLimit));
        _uniqueLimit = uniqueLimit;
        _charLimit = charLimit;
    }

    internal int UniqueCount => _list.Count;
    internal long RetainedChars => _retainedChars;

    public int GetIndex(string value)
    {
        // Used by the existing unbounded-table tests and microbenchmarks.
        if (!TryGetIndex(value, out int index))
            throw new InvalidOperationException("Shared string limit reached; use an inline cell.");
        return index;
    }

    private bool TryGetIndex(string value, out int index)
    {
        if (_list.Count >= _uniqueLimit || value.Length > _charLimit - _retainedChars)
        {
            if (!_map.TryGetValue(value, out index))
                return false;
        }
        else
        {
            ref int slot = ref CollectionsMarshal.GetValueRefOrAddDefault(_map, value, out bool exists);
            if (!exists)
            {
                slot = _list.Count;
                _list.Add(value);
                _retainedChars += value.Length;
            }
            index = slot;
        }
        _referenceCount++;
        return true;
    }

    internal void AppendCell(StringBuilder sb, string column, int row, string value, int style)
    {
        if (TryGetIndex(value, out int index))
        {
            sb.Append($"""<c r="{column}{row}" t="s" s="{style}"><v>{index}</v></c>""");
            return;
        }

        // SpreadsheetML inline strings do not consume shared-string indexes.
        sb.Append($"""<c r="{column}{row}" t="inlineStr" s="{style}"><is><t""");
        if (value.Length != 0 && (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1])))
            sb.Append(" xml:space=\"preserve\"");
        sb.Append('>');
        using (var writer = new StringWriter(sb, System.Globalization.CultureInfo.InvariantCulture))
            WriteEscaped(writer, value);
        sb.Append("</t></is></c>");
    }

    public string ToXml()
    {
        using var writer = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        WriteXml(writer);
        return writer.ToString();
    }

    internal void WriteXml(TextWriter writer)
    {
        writer.WriteLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        writer.WriteLine($"""<sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" count="{_referenceCount}" uniqueCount="{_list.Count}">""");
        foreach (var s in _list)
        {
            bool preserveSpace = s.Length != 0 && (char.IsWhiteSpace(s[0]) || char.IsWhiteSpace(s[^1]));
            writer.Write(preserveSpace ? """  <si><t xml:space="preserve">""" : "  <si><t>");
            WriteEscaped(writer, s);
            writer.WriteLine("</t></si>");
        }
        writer.WriteLine("</sst>");
    }

    // Stream unchanged spans directly, preserving the previous SecurityElement.Escape output.
    private static void WriteEscaped(TextWriter writer, ReadOnlySpan<char> text)
    {
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            string? entity = text[i] switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' => "&quot;",
                '\'' => "&apos;",
                _ => null,
            };
            if (entity is null)
                continue;
            writer.Write(text[start..i]);
            writer.Write(entity);
            start = i + 1;
        }
        writer.Write(text[start..]);
    }
}
