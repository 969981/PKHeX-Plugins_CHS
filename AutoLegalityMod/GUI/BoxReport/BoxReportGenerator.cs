using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using PKHeX.Core;
using PKHeX.Drawing.Misc;
using PKHeX.Drawing.PokeSprite;

namespace AutoModPlugins.GUI;

/// <summary>
/// Core logic for generating Pokémon box reports.
/// 宝可梦盒子报告生成器核心逻辑。
/// </summary>
public partial class BoxReportGenerator
{
    private readonly BoxReportOptions _options;
    private readonly string _outputFolder;
    private readonly GameStrings _strings;
    private readonly int _languageId;
    private readonly List<string> _warnings = [];
    private string? _assetsFolder;
    private TrainerReportSnapshot? _pdfTrainerSnapshot;
    // GenerateReport is sequential, and this state is cleared on success, cancellation and failure.
    private ReportImageEncodingCache? _sharedReportImages;
    // Bounds resident compressed PNG payloads; scratch/native resources and indexes are separate.
    internal long ReportImagePayloadBudget { get; set; } = 16L * 1024 * 1024;
    private MarkdownAssetCache? _markdownAssets;
    // Internal A/B comparison seam; production uses shared encodings by default.
    internal bool DisableSharedImageEncodingForBenchmark { get; set; }
    internal bool DisableStreamingMarkdownForBenchmark { get; set; }
    internal bool DisableStreamingDocxForBenchmark { get; set; }
    internal bool UseLegacyJointSpoolForBenchmark { get; set; }
    internal bool UseDiskJointImagesForBenchmark { get; set; }
    internal ReportSpoolCompression JointSpoolCompressionForBenchmark { get; set; } = ReportSpoolCompression.Gzip;
    internal bool DisableStreamingExcelForBenchmark { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="BoxReportGenerator"/> class.
    /// 初始化 <see cref="BoxReportGenerator"/> 类的新实例。
    /// </summary>
    public BoxReportGenerator(BoxReportOptions options, string outputFolder)
    {
        _options = options;
        _outputFolder = outputFolder;
        _languageId = NormalizeLanguageId(options.LanguageId);
        _strings = GameInfo.GetStrings(GetLanguageCode(_languageId));
    }

    /// <summary>
    /// Generates reports for the given list of Pokémon (without location info).
    /// 为给定的宝可梦列表生成报告（无位置信息）。
    /// </summary>
    public BoxReportResult GenerateReport(List<PKM> pkList, SaveFile sav, CancellationToken cancellationToken = default, IProgress<int>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(pkList);
        return GenerateReportCore(pkList.Select(pk => (pk, -1, -1)), pkList.Count, sav, cancellationToken, progress);
    }

    /// <summary>
    /// Generates reports for the given list of Pokémon.
    /// 为给定的宝可梦列表生成报告。
    /// </summary>
    /// <param name="pkListWithLocation">List of Pokémon with box/slot info.</param>
    /// <param name="sav">The save file context.</param>
    /// <returns>Result containing processed count and generated file paths.</returns>
    public BoxReportResult GenerateReport(
        List<(PKM pk, int boxIndex, int slotIndex)> pkListWithLocation,
        SaveFile sav,
        CancellationToken cancellationToken = default,
        IProgress<int>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(pkListWithLocation);
        return GenerateReportCore(pkListWithLocation, pkListWithLocation.Count, sav, cancellationToken, progress);
    }

    /// <summary>
    /// Enumerates the input exactly once. Streaming export profiles do not materialize
    /// the input sequence or the report-entry list. Other profiles retain report entries.
    /// totalCount is an optional progress hint, not an enumeration or a limit.
    /// </summary>
    public BoxReportResult GenerateReportFromSequence(IEnumerable<PKM> source, SaveFile sav,
        int? totalCount = null, CancellationToken cancellationToken = default, IProgress<int>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        return GenerateReportCore(source.Select(pk => (pk, -1, -1)), totalCount, sav, cancellationToken, progress);
    }

    /// <summary>Single-pass input with optional box and slot coordinates.</summary>
    public BoxReportResult GenerateReportFromLocatedSequence(IEnumerable<(PKM pk, int boxIndex, int slotIndex)> source,
        SaveFile sav, int? totalCount = null, CancellationToken cancellationToken = default, IProgress<int>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        return GenerateReportCore(source, totalCount, sav, cancellationToken, progress);
    }

    private BoxReportResult GenerateReportCore(IEnumerable<(PKM pk, int boxIndex, int slotIndex)> pkListWithLocation,
        int? totalCount, SaveFile sav, CancellationToken cancellationToken, IProgress<int>? progress)
    {
        if (totalCount < 0) throw new ArgumentOutOfRangeException(nameof(totalCount));
        if (_options.ExportPDF && _options.PdfVolumeEntryLimit < 0)
            throw new ArgumentOutOfRangeException(nameof(_options.PdfVolumeEntryLimit));
        cancellationToken.ThrowIfCancellationRequested();
        _warnings.Clear();
        _assetsFolder = null;
        Directory.CreateDirectory(_outputFolder);
        var result = new BoxReportResult();
        var reportStem = CreateReportStem();

        bool markdownPublished = false;
        try
        {
            // Markdown references external asset files for sprites, held items, and ribbon icons.
            var needsMarkdownAssets = _options.ExportMarkdown &&
                (_options.IncludeSprite || _options.IncludeRibbons || _options.IncludeBasicInfo);

            // Initialize before data collection: Markdown assets are written while building entries.
            int imageDocumentCount = (needsMarkdownAssets ? 1 : 0) + (_options.ExportPDF ? 1 : 0) +
                (_options.ExportDOCX ? 1 : 0) +
                (_options.ExportExcel && _options.ExcelIncludeImages && _options.IncludeSprite ? 1 : 0);
            if ((imageDocumentCount > 1 || UseDiskJointImagesForBenchmark) && !DisableSharedImageEncodingForBenchmark)
                _sharedReportImages = new ReportImageEncodingCache(ReportImagePayloadBudget);

            if (needsMarkdownAssets)
            {
                _assetsFolder = Path.Combine(_outputFolder, $"{reportStem}_assets");
                Directory.CreateDirectory(_assetsFolder);
                _markdownAssets = new MarkdownAssetCache(_assetsFolder, _sharedReportImages);
            }

            if (_options.ExportPDF && (_options.IncludeTrainerCurrency || _options.IncludeTrainerInventory))
                _pdfTrainerSnapshot = TrainerReportSnapshot.Capture(sav, _strings, _options.IncludeTrainerCurrency, _options.IncludeTrainerInventory);

            // Initialize data collector
            var resources = new ReportResourceCache();
            var collector = new ReportDataCollector(_languageId, resources);
            var collectionPlan = ReportCollectionPlan.ForOptions(_options);

            // Generate summary if enabled
            ReportSummary? summary = _options.IncludeSummary
                ? collector.GenerateSummary(Array.Empty<PKM>(), sav, countLegality: false)
                : null;
            var originCounts = new Dictionary<GameVersion, int>();

            // A single collector is used in both paths. Only successful entries receive output indexes.
            IEnumerable<PokemonReportEntry> CollectEntries()
            {
                int index = 0;
                int lastProgress = -1;
                using var input = pkListWithLocation.GetEnumerator();
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!input.MoveNext()) break;
                    var (pk, boxIndex, slotIndex) = input.Current;
                    if (summary != null)
                    {
                        // Match the original summary semantics: all input entries, including
                        // entries whose detailed collection subsequently fails.
                        summary.TotalCount++;
                        switch (pk.Gender)
                        {
                            case 0: summary.MaleCount++; break;
                            case 1: summary.FemaleCount++; break;
                            case 2: summary.GenderlessCount++; break;
                        }
                        if (pk.IsShiny) summary.ShinyCount++;
                        originCounts.TryGetValue(pk.Version, out int origins);
                        originCounts[pk.Version] = checked(origins + 1);
                    }
                    PokemonReportEntry? entry = null;
                    try
                    {
                        // Count every input slot even when detailed collection fails.
                        ReportDataCollector.ReportLegalityResult? legality = null;
                        if (summary != null)
                        {
                            legality = ReportDataCollector.AnalyzeLegality(pk);
                            ReportDataCollector.CountLegality(summary, legality.Value);
                        }
                        entry = BuildEntry(pk, sav, collector, boxIndex, slotIndex, legality, collectionPlan, resources);
                    }
                    catch (Exception ex)
                    {
                        result.FailedCount++;
                        result.Failures.Add($"Species {(Species)pk.Species} (PID {pk.PID:X8}): {ex.Message}");
                    }
                    if (entry != null)
                    {
                        result.ProcessedCount++;
                        yield return entry;
                    }

                    index++;
                    if (progress != null && totalCount is > 0)
                    {
                        int percent = (int)Math.Min(79L, (long)index * 80 / totalCount.Value);
                        if (percent != lastProgress)
                        {
                            progress.Report(percent);
                            lastProgress = percent;
                        }
                    }
                }
                if (summary != null)
                    summary.OriginGameCounts = originCounts.ToDictionary(
                        pair => GameInfo.GetVersionName(pair.Key), pair => pair.Value);
            }

            // A Markdown-only report does not need to retain every fully collected entry.
            // Keep the normal materialized path for joint exports and other formats.
            if (_options.ExportMarkdown && !_options.ExportPDF && !_options.ExportDOCX &&
                !_options.ExportExcel && !_options.ExportPNG && !DisableStreamingMarkdownForBenchmark)
            {
                var mdPath = Path.Combine(_outputFolder, $"{reportStem}.md");
                GenerateStreamingMarkdown(CollectEntries(), mdPath, summary, () => progress?.Report(80), cancellationToken);
                markdownPublished = true;
                result.GeneratedFiles.Add(mdPath);
                progress?.Report(100);
                result.Warnings.AddRange(_warnings);
                return result;
            }

            // Standalone Excel resolves generation-specific columns from successfully collected entries.
            if (_options.ExportExcel && !_options.ExportMarkdown && !_options.ExportPDF &&
                !_options.ExportDOCX && !_options.ExportPNG &&
                !DisableStreamingExcelForBenchmark)
            {
                var xlsxPath = Path.Combine(_outputFolder, $"{reportStem}.xlsx");
                WriteReportFile(xlsxPath, tempPath =>
                    GenerateStreamingExcel(CollectEntries(), tempPath, summary, () => progress?.Report(80), cancellationToken),
                    cancellationToken);
                result.GeneratedFiles.Add(xlsxPath);
                progress?.Report(100);
                result.Warnings.AddRange(_warnings);
                return result;
            }

            if (_options.ExportDOCX && !_options.ExportMarkdown && !_options.ExportPDF &&
                !_options.ExportExcel && !_options.ExportPNG && !DisableStreamingDocxForBenchmark)
            {
                var docxPath = Path.Combine(_outputFolder, $"{reportStem}.docx");
                WriteReportFile(docxPath, tempPath =>
                    GenerateStreamingDocx(CollectEntries(), tempPath, summary, () => progress?.Report(80), cancellationToken),
                    cancellationToken);
                result.GeneratedFiles.Add(docxPath);
                progress?.Report(100);
                result.Warnings.AddRange(_warnings);
                return result;
            }

            // PDF volume rendering is opt-in and retains only a single batch.
            if (_options.ExportPDF && _options.PdfVolumeEntryLimit > 0 &&
                !_options.ExportMarkdown && !_options.ExportExcel && !_options.ExportDOCX && !_options.ExportPNG)
            {
                GenerateStreamingPdfVolumes(CollectEntries(), reportStem, summary,
                    () => progress?.Report(80), result.GeneratedFiles, cancellationToken);
                progress?.Report(100);
                result.Warnings.AddRange(_warnings);
                return result;
            }

            if (_options.ExportPNG && _options.StreamImagePages &&
                !_options.ExportMarkdown && !_options.ExportExcel && !_options.ExportDOCX && !_options.ExportPDF)
            {
                GenerateStreamingImagePages(CollectEntries(), reportStem, summary,
                    () => progress?.Report(80), result.GeneratedFiles, cancellationToken);
                progress?.Report(100);
                result.Warnings.AddRange(_warnings);
                return result;
            }

            int requestedFormats = (_options.ExportMarkdown ? 1 : 0) + (_options.ExportPNG ? 1 : 0) +
                (_options.ExportPDF ? 1 : 0) + (_options.ExportDOCX ? 1 : 0) + (_options.ExportExcel ? 1 : 0);
            bool useSpool = _options.StreamJointReports && requestedFormats > 1 &&
                (!_options.ExportPDF || _options.PdfVolumeEntryLimit > 0) &&
                (!_options.ExportPNG || _options.StreamImagePages);
            if (_options.StreamJointReports && requestedFormats > 1 && !useSpool)
                AddWarning("Joint streaming requires PDF volumes and streaming image pages for the selected formats; using materialized output.");

            using var spool = useSpool ? new ReportEntrySpool(UseLegacyJointSpoolForBenchmark, JointSpoolCompressionForBenchmark,
                UseDiskJointImagesForBenchmark ? _sharedReportImages : null) : null;
            var entries = useSpool ? null : new List<PokemonReportEntry>();
            foreach (var entry in CollectEntries())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (spool != null) spool.Append(entry);
                else entries!.Add(entry);
            }
            spool?.Seal();
            result.JointSpoolBytes = spool?.CompressedBytes;
            result.JointSpoolBitmapCount = spool?.BitmapCount;
            IEnumerable<PokemonReportEntry> ReadEntries() =>
                spool != null ? spool.Replay(cancellationToken) : entries!;
            progress?.Report(80);

            var formatCount = (_options.ExportMarkdown ? 1 : 0) + (_options.ExportPNG ? 1 : 0) +
                (_options.ExportPDF ? 1 : 0) + (_options.ExportDOCX ? 1 : 0) + (_options.ExportExcel ? 1 : 0);
            var completedFormats = 0;

            void ReportFormatProgress()
            {
                completedFormats++;
                progress?.Report(80 + completedFormats * 20 / Math.Max(1, formatCount));
            }

            // Generate output files based on options
            if (_options.ExportMarkdown)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var mdPath = Path.Combine(_outputFolder, $"{reportStem}.md");
                if (spool != null)
                    GenerateStreamingMarkdown(ReadEntries(), mdPath, summary, () => { }, cancellationToken);
                else
                    WriteReportFile(mdPath, tempPath => GenerateMarkdown(entries!, tempPath, reportStem, summary), cancellationToken);
                markdownPublished = true;
                result.GeneratedFiles.Add(mdPath);
                ReportFormatProgress();
            }

            if (_options.ExportPNG)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var imageExtension = _options.ImageFormat switch
                {
                    ImageReportFormat.Jpeg => "jpg",
                    ImageReportFormat.Bmp => "bmp",
                    ImageReportFormat.Gif => "gif",
                    _ => "png",
                };
                var imagePath = Path.Combine(_outputFolder, $"{reportStem}.{imageExtension}");
                if (_options.StreamImagePages)
                    GenerateStreamingImagePages(ReadEntries(), reportStem, summary, () => { }, result.GeneratedFiles, cancellationToken);
                else
                    GenerateImagePages(entries!, imagePath, summary, result.GeneratedFiles, cancellationToken);
                ReportFormatProgress();
            }

            if (_options.ExportPDF)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_options.PdfVolumeEntryLimit > 0)
                    GenerateStreamingPdfVolumes(ReadEntries(), reportStem, summary, () => { },
                        result.GeneratedFiles, cancellationToken);
                else
                {
                    var pdfPath = Path.Combine(_outputFolder, $"{reportStem}.pdf");
                    WriteReportFile(pdfPath, tempPath => GeneratePDF(entries!, tempPath, summary), cancellationToken);
                    result.GeneratedFiles.Add(pdfPath);
                }
                ReportFormatProgress();
            }

            if (_options.ExportDOCX)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var docxPath = Path.Combine(_outputFolder, $"{reportStem}.docx");
                WriteReportFile(docxPath, tempPath =>
                {
                    if (spool != null) GenerateStreamingDocx(ReadEntries(), tempPath, summary, () => { }, cancellationToken);
                    else GenerateDOCX(entries!, tempPath, summary);
                }, cancellationToken);
                result.GeneratedFiles.Add(docxPath);
                ReportFormatProgress();
            }

            if (_options.ExportExcel)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var xlsxPath = Path.Combine(_outputFolder, $"{reportStem}.xlsx");
                WriteReportFile(xlsxPath, tempPath =>
                {
                    if (spool != null) GenerateStreamingExcel(ReadEntries(), tempPath, summary, () => { }, cancellationToken);
                    else GenerateExcel(entries!, tempPath, summary);
                }, cancellationToken);
                result.GeneratedFiles.Add(xlsxPath);
                ReportFormatProgress();
            }

            progress?.Report(100);
            result.Warnings.AddRange(_warnings);
            result.SharedImageEncodingCount = _sharedReportImages?.EncodingCount;
            return result;
        }
        finally
        {
            _pdfTrainerSnapshot = null;
            _markdownAssets = null;
            try { _sharedReportImages?.Dispose(); }
            catch (IOException) { /* preserve original export result/error */ }
            catch (UnauthorizedAccessException) { }
            _sharedReportImages = null;
            var assets = _assetsFolder;
            _assetsFolder = null;
            if (!markdownPublished && assets != null)
            {
                // Never remove assets referenced by a successfully published report.
                // Cleanup must not mask the original cancellation or export exception.
                try { Directory.Delete(assets, recursive: true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    // Publish only complete files. Keep the temporary file on the same volume so
    // rename does not require a second full-file copy.
    internal static void WriteReportFile(string path, Action<string> write, CancellationToken cancellationToken = default)
    {
        var tempPath = Path.Combine(Path.GetDirectoryName(path) ?? string.Empty,
            $".{Path.GetFileNameWithoutExtension(path)}.{Guid.NewGuid():N}.tmp{Path.GetExtension(path)}");
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            write(tempPath);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(tempPath, path);
        }
        finally
        {
            try { File.Delete(tempPath); }
            catch (IOException) { /* preserve the original export error */ }
            catch (UnauthorizedAccessException) { /* preserve the original export error */ }
        }
    }

    private static string CreateReportStem()
    {
        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
        return $"report_{timestamp}_{Guid.NewGuid():N}";
    }

    private void AddWarning(string message) => _warnings.Add(message);

    /// <summary>
    /// Builds a report entry for a single Pokémon.
    /// 为单只宝可梦构建报告条目。
    /// </summary>
    private PokemonReportEntry BuildEntry(PKM pk, SaveFile sav, ReportDataCollector collector, int boxIndex, int slotIndex,
        ReportDataCollector.ReportLegalityResult? legality, ReportCollectionPlan collectionPlan, ReportResourceCache resources)
    {
        // Use collector for comprehensive data collection
        var entry = collector.CollectPokemonData(pk, sav, boxIndex, slotIndex, legality, collectionPlan);

        // Keep the sprite in memory for image-capable exporters such as PDF, PNG, and DOCX.
        if (collectionPlan.Sprite)
        {
            try
            {
                var sprite = resources.GetSprite(pk);
                if (sprite != null)
                {
                    entry.SpriteImage = sprite;

                    if (_markdownAssets != null)
                    {
                        var asset = _markdownAssets.GetOrWrite(sprite, MarkdownAssetKind.Sprite, 0, $"{pk.Species}_{pk.PID:X8}.png");
                        entry.SpritePath = asset.FullPath;
                        entry.SpriteRelativePath = asset.RelativePath;
                    }
                }
            }
            catch (Exception ex)
            {
                AddWarning($"Species {(Species)pk.Species} (PID {pk.PID:X8}) sprite export failed: {ex.Message}");
            }
        }

        // Handle markdown asset generation
        if (_markdownAssets != null)
        {
            // Save held item icon
            if (entry.HeldItemIcon != null && entry.HeldItemId > 0)
            {
                try
                {
                    entry.HeldItemIconPath = _markdownAssets.GetOrWrite(entry.HeldItemIcon, MarkdownAssetKind.Item,
                        entry.HeldItemId, $"item_{entry.HeldItemId}.png").RelativePath;
                }
                catch (Exception ex)
                {
                    AddWarning($"Held item {entry.HeldItemId} export failed: {ex.Message}");
                }
            }

            // Save ribbon icons
            if (entry.RibbonInfos != null && entry.RibbonInfos.Count > 0)
            {
                foreach (var ribbon in entry.RibbonInfos)
                {
                    if (ribbon.Icon != null)
                    {
                        try
                        {
                            ribbon.IconPath = _markdownAssets.GetOrWrite(ribbon.Icon, MarkdownAssetKind.Ribbon,
                                (int)ribbon.Index, $"ribbon_{ribbon.Index}.png").RelativePath;
                        }
                        catch (Exception ex)
                        {
                            AddWarning($"Ribbon {ribbon.Index} export failed: {ex.Message}");
                        }
                    }
                }
            }
        }

        // Set legacy fields for compatibility
        entry.LegalityReport = _options.VerboseLegalityReport ? entry.LegalityReportVerbose : entry.LegalityReportSimple;

        return entry;
    }

    /// <summary>
    /// Gets a move name by ID.
    /// 通过ID获取招式名称。
    /// </summary>
    private string GetMoveName(ushort moveId)
    {
        if (moveId == 0) return "-";
        return moveId < _strings.movelist.Length ? _strings.movelist[moveId] : $"Move {moveId}";
    }

    /// <summary>
    /// Gets the language code from language ID.
    /// 从语言ID获取语言代码。
    /// </summary>
    internal static string GetLanguageCode(int languageId)
    {
        return languageId switch
        {
            1 => "ja",
            2 => "en",
            3 => "fr",
            4 => "it",
            5 => "de",
            7 => "es",
            8 => "ko",
            9 => "zh-Hans",
            10 => "zh-Hant",
            11 => "es-419",
            _ => "en"
        };
    }

    /// <summary>
    /// Language IDs that have string resources in PKHeX and are exposed by the report dialog.
    /// PKHeX 游戏字符串资源支持的语言 ID；报告对话框只从这里选择语言。
    /// </summary>
    internal static IReadOnlyList<int> SupportedLanguageIds { get; } =
        [1, 2, 3, 4, 5, 7, 8, 9, 10, 11];

    /// <summary>
    /// Returns a safe report language for an option or save language value.
    /// 将选项或存档中的语言值规范化为报告支持的语言。
    /// </summary>
    internal static int NormalizeLanguageId(int languageId) =>
        SupportedLanguageIds.Contains(languageId) ? languageId : BoxReportOptions.DefaultLanguageId;

    /// <summary>
    /// Selects the report language from the save by default, falling back to Simplified Chinese
    /// when the save contains an undefined or reserved language ID.
    /// 默认跟随存档语言；存档语言未定义或为保留值时回退到简体中文。
    /// </summary>
    internal static int GetDefaultLanguageId(SaveFile sav) => NormalizeLanguageId(sav.Language);
}
