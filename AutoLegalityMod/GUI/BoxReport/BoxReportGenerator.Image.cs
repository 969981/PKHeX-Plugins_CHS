using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.IO;
using System.Threading;
using System.Drawing.Text;

namespace AutoModPlugins.GUI;

public partial class BoxReportGenerator
{
    /// <summary>
    /// Generates an image report in the selected bitmap format.
    /// 按所选位图格式生成图片报告。
    /// </summary>
    internal const int ImageMaxDimension = 8192;
    internal const long ImageMaxBitmapBytes = 48L * 1024 * 1024;
    private const int ImageMargin = 18;
    private const int ImageGap = 12;

    // Optional benchmark observer; no timing or callback work for ordinary exports.
    internal Action<TimeSpan, TimeSpan>? ImagePageMeasured { get; set; }

    // Null selects the production default; benchmarks may explicitly compare either format.
    // Preserve the existing conservative 32-bit pagination budget for every format.
    internal bool? UseRgb24PngForBenchmark { get; set; }
    internal int StreamingImagePageEntryLimit { get; set; } = int.MaxValue;

    private (int CardWidth, int CardHeight, int Columns, int HeaderHeight, int Width) GetImageGeometry(bool hasSummary, int generationHeight)
    {
        int columns = _options.ImageLayout == ImageReportLayout.SingleColumn ? 1 : 3;
        int cardWidth = columns == 1 ? 900 : 450;
        int cardHeight = checked(300 + GetAdvancedImageHeight() + generationHeight);
        int headerHeight = hasSummary && _options.IncludeSummary ? 158 : 86;
        int width = ImageMargin * 2 + cardWidth * columns + ImageGap * (columns - 1);
        return (cardWidth, cardHeight, columns, headerHeight, width);
    }

    internal int GetGenerationImageHeight(IReadOnlyList<PokemonReportEntry> entries)
    {
        if (!_options.IncludeGameSpecific)
            return 0;
        int maxLines = 0;
        foreach (var entry in entries)
            if (entry.GenerationStats is { } stats)
                maxLines = Math.Max(maxLines, stats.DisplayLineCount);
        return maxLines == 0 ? 0 : checked(maxLines * 28 + 12);
    }

    internal int GetImagePageCapacity(bool hasSummary, int generationHeight = 0)
    {
        var geometry = GetImageGeometry(hasSummary, generationHeight);
        long maxHeight = Math.Min(ImageMaxDimension, ImageMaxBitmapBytes / (geometry.Width * 4L));
        long rows = (maxHeight - geometry.HeaderHeight - 2 * ImageMargin + ImageGap) /
            (geometry.CardHeight + ImageGap);
        if (rows < 1 || geometry.Width > ImageMaxDimension)
            throw new InvalidOperationException("Image card exceeds page bitmap limits.");
        return checked((int)rows * geometry.Columns);
    }

    private void GenerateImagePages(List<PokemonReportEntry> entries, string path, ReportSummary? summary,
        List<string> publishedFiles, CancellationToken cancellationToken)
    {
        int generationHeight = GetGenerationImageHeight(entries);
        int capacity = GetImagePageCapacity(summary != null, generationHeight);
        int pageCount = Math.Max(1, (int)((entries.Count + (long)capacity - 1) / capacity));
        for (int page = 0; page < pageCount; page++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int start = page * capacity;
            int count = Math.Min(capacity, entries.Count - start);
            var pagePath = pageCount == 1 ? path : Path.Combine(Path.GetDirectoryName(path) ?? "",
                $"{Path.GetFileNameWithoutExtension(path)}_part{page + 1:D3}{Path.GetExtension(path)}");
            WriteReportFile(pagePath, temp => GenerateImage(entries, temp, summary, start, count, pageCount > 1, generationHeight, cancellationToken), cancellationToken);
            publishedFiles.Add(pagePath);
        }
    }

    private void GenerateImage(List<PokemonReportEntry> entries, string path, ReportSummary? summary,
        int start, int count, bool split, int generationHeight, CancellationToken cancellationToken) =>
        GenerateImageCore(entries, path, summary, start, count, split, generationHeight, cancellationToken);

    private void GenerateStreamingImagePages(IEnumerable<PokemonReportEntry> entries, string stem,
        ReportSummary? summary, Action collectionCompleted, List<string> generatedFiles, CancellationToken cancellationToken)
    {
        if (StreamingImagePageEntryLimit < 1)
            throw new ArgumentOutOfRangeException(nameof(StreamingImagePageEntryLimit));
        string extension = _options.ImageFormat switch
        {
            ImageReportFormat.Jpeg => "jpg",
            ImageReportFormat.Bmp => "bmp",
            ImageReportFormat.Gif => "gif",
            _ => "png",
        };
        string destination = Path.Combine(_outputFolder, stem + "_images");
        string staging = Path.Combine(_outputFolder, $".{stem}.{Guid.NewGuid():N}.tmp");
        Directory.CreateDirectory(staging);
        var names = new List<string>();
        var batch = new List<PokemonReportEntry>();
        int first = 1, page = 0, generationHeight = 0;
        DateTime generatedAt = summary?.GeneratedAt ?? DateTime.Now;
        int Capacity(int height) => Math.Min(StreamingImagePageEntryLimit, GetImagePageCapacity(false, height));
        try
        {
            void Flush()
            {
                cancellationToken.ThrowIfCancellationRequested();
                int last = checked(first + batch.Count - 1);
                string name = $"part{++page:D3}.{extension}";
                string title = batch.Count == 0 ? ReportText.Title : $"{ReportText.Title} [{first}-{last}]";
                GenerateImageCore(batch, Path.Combine(staging, name), null, 0, batch.Count, false,
                    generationHeight, cancellationToken, title, generatedAt);
                cancellationToken.ThrowIfCancellationRequested();
                names.Add(name);
                first = checked(last + 1);
                batch.Clear();
                generationHeight = 0;
            }

            foreach (var entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int height = _options.IncludeGameSpecific && entry.GenerationStats is { } stats && stats.DisplayLineCount > 0
                    ? checked(stats.DisplayLineCount * 28 + 12) : 0;
                // A newly encountered tall card can reduce capacity. Finish the
                // previous page before admitting it rather than exceeding the bitmap budget.
                if (batch.Count > 0 && batch.Count + 1 > Capacity(Math.Max(height, generationHeight)))
                    Flush();
                generationHeight = Math.Max(generationHeight, height);
                batch.Add(entry);
                if (batch.Count == Capacity(generationHeight))
                    Flush();
            }
            if (batch.Count > 0 || page == 0) Flush();
            collectionCompleted();
            cancellationToken.ThrowIfCancellationRequested();
            if (summary != null && _options.IncludeSummary)
            {
                string name = $"summary.{extension}";
                GenerateImageCore([], Path.Combine(staging, name), summary, 0, 0, false, 0,
                    cancellationToken, ReportText.SaveSummary, generatedAt);
                names.Insert(0, name);
            }
            cancellationToken.ThrowIfCancellationRequested();
            Directory.Move(staging, destination);
            generatedFiles.AddRange(names.Select(name => Path.Combine(destination, name)));
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                try { Directory.Delete(staging, recursive: true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private void GenerateImageCore(List<PokemonReportEntry> entries, string path, ReportSummary? summary,
        int start, int count, bool split, int generationHeight, CancellationToken cancellationToken,
        string? titleOverride = null, DateTime? generatedAtOverride = null)
    {
        var text = ReportText;
        var (cardWidth, cardHeight, columns, headerHeight, totalWidth) = GetImageGeometry(summary != null, generationHeight);
        const int spriteSize = 68;
        const int smallIconSize = 16;
        const int margin = ImageMargin;
        const int gap = ImageGap;
        int rows = (count + columns - 1) / columns;
        int totalHeight = checked(headerHeight + 2 * margin + cardHeight * rows + gap * Math.Max(0, rows - 1));
        if (totalWidth > ImageMaxDimension || totalHeight > ImageMaxDimension ||
            (long)totalWidth * totalHeight * 4 > ImageMaxBitmapBytes)
            throw new InvalidOperationException("Image report page exceeds bitmap limits.");

        var observer = ImagePageMeasured;
        long drawStart = observer is null ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
        using var bitmap = new Bitmap(totalWidth, totalHeight,
            (UseRgb24PngForBenchmark ?? true) && _options.ImageFormat == ImageReportFormat.Png
                ? PixelFormat.Format24bppRgb : PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.FromArgb(245, 248, 252));
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;

        // Fonts
        using var titleFont = new Font("Microsoft YaHei", 20, FontStyle.Bold);
        using var nameFont = new Font("Microsoft YaHei", 11, FontStyle.Bold);
        using var normalFont = new Font("Microsoft YaHei", 9);
        using var smallFont = new Font("Microsoft YaHei", 8);
        using var tinyFont = new Font("Microsoft YaHei", 7);
        using var textFormat = new StringFormat
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap,
        };
        using var legalBorder = new Pen(Color.LightGray, 1);
        using var illegalBorder = new Pen(Color.Red, 2);
        using var legalStatus = new SolidBrush(Color.FromArgb(31, 78, 121));
        using var illegalStatus = new SolidBrush(Color.FromArgb(170, 45, 45));
        using var spriteAreaBrush = new SolidBrush(Color.FromArgb(242, 246, 250));

        using (var headerBrush = new SolidBrush(Color.FromArgb(31, 78, 121)))
            g.FillRectangle(headerBrush, 0, 0, totalWidth, headerHeight);

        int yPos = 14;
        var pageTitle = titleOverride ?? (split ? $"{text.Title} [{start + 1}-{start + count}/{entries.Count}]" : text.Title);
        g.DrawString(pageTitle, titleFont, Brushes.White, margin, yPos);
        yPos += 34;
        using var headerTextBrush = new SolidBrush(Color.FromArgb(210, 225, 238));
        DrawTextFit(g, textFormat, $"{text.GeneratedAt}: {(generatedAtOverride ?? summary?.GeneratedAt ?? DateTime.Now):yyyy-MM-dd HH:mm:ss}", smallFont, headerTextBrush, new RectangleF(margin, yPos, totalWidth - margin * 2, 18));
        yPos += 24;

        if (summary != null && _options.IncludeSummary)
        {
            DrawTextFit(g, textFormat, $"{text.Trainer}: {summary.TrainerName} ({summary.TrainerGender}) | {text.GameVersion}: {summary.GameVersion} | {text.Language}: {summary.Language}", normalFont, Brushes.White, new RectangleF(margin, yPos, totalWidth - margin * 2, 18));
            yPos += 22;
            DrawTextFit(g, textFormat, $"{text.TotalPokemon}: {summary.TotalCount} | {text.Shiny}: {summary.ShinyCount} | {text.Legal}: {summary.LegalCount} | {text.Illegal}: {summary.IllegalCount}", normalFont, Brushes.White, new RectangleF(margin, yPos, totalWidth - margin * 2, 18));
            yPos += 22;
            DrawTextFit(g, textFormat, $"{text.Male}: {summary.MaleCount} | {text.Female}: {summary.FemaleCount} | {text.Genderless}: {summary.GenderlessCount}", smallFont, headerTextBrush, new RectangleF(margin, yPos, totalWidth - margin * 2, 18));
            yPos += 20;
            yPos += 10;
        }
        else
        {
            DrawTextFit(g, textFormat, $"{text.TotalPokemon}: {entries.Count}", normalFont, Brushes.White, new RectangleF(margin, yPos, totalWidth - margin * 2, 18));
            yPos += 20;
        }

        for (int i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = entries[start + i];
            int col = i % columns;
            int row = i / columns;
            int x = margin + col * (cardWidth + gap);
            int y = headerHeight + margin + row * (cardHeight + gap);

            // Card background
            var cardRect = new Rectangle(x, y, cardWidth, cardHeight);
            using var cardPath = CreateRoundedRectangle(cardRect, 12);
            if (entry.IsShiny)
            {
                using var shinyBrush = new System.Drawing.Drawing2D.LinearGradientBrush(
                    cardRect,
                    Color.FromArgb(255, 255, 235),
                    Color.FromArgb(255, 250, 200),
                    System.Drawing.Drawing2D.LinearGradientMode.Vertical);
                g.FillPath(shinyBrush, cardPath);
            }
            else
            {
                g.FillPath(Brushes.White, cardPath);
            }

            // Card border - red for illegal
            g.DrawPath(entry.IsLegal ? legalBorder : illegalBorder, cardPath);
            g.FillRectangle(entry.IsLegal ? legalStatus : illegalStatus, x + 1, y + 1, cardWidth - 2, 30);

            // Sprite area (left side)
            int spriteX = x + 8;
            int spriteY = y + 42;

            g.FillRectangle(spriteAreaBrush, spriteX - 2, spriteY - 2, spriteSize + 4, spriteSize + 4);

            if (_options.IncludeSprite && entry.SpriteImage != null)
            {
                try { g.DrawImage(entry.SpriteImage, spriteX, spriteY, spriteSize, spriteSize); }
                catch (Exception ex) { AddWarning($"图片报告精灵绘制失败 ({entry.SpeciesName}): {ex.Message}"); }
            }

            // Ball and item icons below sprite
            int iconY = spriteY + spriteSize + 2;
            if (entry.BallIcon != null)
            {
                try { g.DrawImage(entry.BallIcon, spriteX, iconY, smallIconSize, smallIconSize); }
                catch (Exception ex) { AddWarning($"图片报告精灵球绘制失败 ({entry.SpeciesName}): {ex.Message}"); }
            }
            if (entry.HeldItemIcon != null)
            {
                try { g.DrawImage(entry.HeldItemIcon, spriteX + smallIconSize + 2, iconY, smallIconSize, smallIconSize); }
                catch (Exception ex) { AddWarning($"图片报告持有物绘制失败 ({entry.SpeciesName}): {ex.Message}"); }
            }

            // Main info area (right of sprite)
            int textX = x + spriteSize + 18;
            int textY = y + 8;

            // Name line with shiny/alpha marks
            var shinyMark = entry.IsShiny ? " ★" : "";
            var alphaMark = entry.IsAlpha ? " α" : "";
            var formPart = !string.IsNullOrEmpty(entry.FormName) ? $" ({entry.FormName})" : "";
            DrawTextFit(g, textFormat, $"#{entry.Species:D4} {entry.SpeciesName}{formPart}{shinyMark}{alphaMark}", nameFont, Brushes.White, new RectangleF(x + 14, y + 7, cardWidth - 28, 18));
            textY = y + 42;

            // Level, Gender, Type icons
            int lineX = textX;
            g.DrawString($"Lv.{entry.Level} {entry.Gender}", smallFont, Brushes.DarkGray, lineX, textY);
            lineX += 60;
            if (entry.Type1Icon != null)
            {
                try { g.DrawImage(entry.Type1Icon, lineX, textY, 32, 14); lineX += 34; }
                catch (Exception ex) { AddWarning($"图片报告主属性绘制失败 ({entry.SpeciesName}): {ex.Message}"); }
            }
            if (entry.Type2Icon != null)
            {
                try { g.DrawImage(entry.Type2Icon, lineX, textY, 32, 14); }
                catch (Exception ex) { AddWarning($"图片报告副属性绘制失败 ({entry.SpeciesName}): {ex.Message}"); }
            }
            textY += 16;

            // Nature and Ability
            if (_options.IncludeBasicInfo)
            {
                if (entry.FieldCapabilities.Nature || entry.FieldCapabilities.Ability)
                {
                    var natureStr = entry.HasMintNature ? $"{entry.Nature}→{entry.StatNature}" : entry.Nature;
                    var nature = entry.FieldCapabilities.Nature ? $"{text.Nature}: {natureStr}" : "";
                    var ability = entry.FieldCapabilities.Ability ? $"{text.Ability}: {entry.Ability}" : "";
                    var separator = nature.Length > 0 && ability.Length > 0 ? " | " : "";
                    DrawTextFit(g, textFormat, nature + separator + ability, smallFont, Brushes.Black, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 14;
                }

                if (entry.FieldCapabilities.ModernIV)
                {
                    // IVs
                    DrawTextFit(g, textFormat, $"IVs: {entry.IV_HP}/{entry.IV_ATK}/{entry.IV_DEF}/{entry.IV_SPA}/{entry.IV_SPD}/{entry.IV_SPE}", smallFont, Brushes.DarkBlue, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 14;
                }

                if (entry.FieldCapabilities.ModernEV)
                {
                    // EVs
                    DrawTextFit(g, textFormat, $"EVs: {entry.EV_HP}/{entry.EV_ATK}/{entry.EV_DEF}/{entry.EV_SPA}/{entry.EV_SPD}/{entry.EV_SPE}", smallFont, Brushes.DarkGreen, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 14;
                }

                // Held item
                if (!string.IsNullOrEmpty(entry.HeldItem))
                {
                    DrawTextFit(g, textFormat, $"{text.HeldItem}: {entry.HeldItem}", smallFont, Brushes.DarkOrange, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 14;
                }

                // Ball
                DrawTextFit(g, textFormat, $"{text.Ball}: {entry.Ball} | {text.Trainer}: {entry.OT} ({entry.OriginalTrainerGender})", tinyFont, Brushes.Gray, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                textY += 12;
            }

            // Moves with type icons
            if (_options.IncludeMoves && entry.Moves != null)
            {
                var clipState = g.Save();
                g.SetClip(new Rectangle(textX, textY, cardWidth - (textX - x) - 14, 16));
                lineX = textX;
                g.DrawString($"{text.Moves}: ", tinyFont, Brushes.Black, lineX, textY);
                lineX += 42;
                foreach (var move in entry.Moves.Where(m => m.MoveId != 0).Take(4))
                {
                    if (move.TypeIcon != null)
                    {
                        try { g.DrawImage(move.TypeIcon, lineX, textY, 14, 10); lineX += 15; }
                        catch (Exception ex) { AddWarning($"图片报告招式属性绘制失败 ({entry.SpeciesName}): {ex.Message}"); }
                    }
                    var moveName = move.Name.Length > 5 ? move.Name[..4] + ".." : move.Name;
                    g.DrawString(moveName, tinyFont, Brushes.Black, lineX, textY - 1);
                    lineX += 45;
                }
                g.Restore(clipState);
                textY += 14;
            }

            // Ribbons
            if (_options.IncludeRibbons && entry.RibbonInfos != null && entry.RibbonInfos.Count > 0)
            {
                lineX = textX;
                g.DrawString($"{text.Ribbons}({entry.RibbonCount}): ", tinyFont, Brushes.DarkOrange, lineX, textY);
                lineX += 50;
                int ribbonShown = 0;
                foreach (var ribbon in entry.RibbonInfos.Take(12))
                {
                    if (ribbon.Icon != null)
                    {
                        try { g.DrawImage(ribbon.Icon, lineX, textY - 2, smallIconSize, smallIconSize); lineX += smallIconSize + 1; ribbonShown++; }
                        catch (Exception ex) { AddWarning($"图片报告缎带绘制失败 ({entry.SpeciesName}): {ex.Message}"); }
                    }
                }
                if (entry.RibbonCount > ribbonShown)
                {
                    g.DrawString($"+{entry.RibbonCount - ribbonShown}", tinyFont, Brushes.DarkOrange, lineX, textY);
                }
                textY += 16;
            }

            // Game-specific info (Size/Scale)
            if (_options.IncludeGameSpecific)
            {
                var sizeText = new List<string>(2);
                if (entry.HasScale || entry.Scale > 0)
                    sizeText.Add($"{text.Scale}: {entry.Scale}");
                if (entry.HasHeightWeight || entry.HeightScalar > 0 || entry.WeightScalar > 0)
                    sizeText.Add($"{text.HeightWeight}: {entry.HeightScalar}/{entry.WeightScalar}");
                if (sizeText.Count != 0)
                {
                    DrawTextFit(g, textFormat, string.Join(" | ", sizeText), tinyFont, Brushes.DarkCyan, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 12;
                }

                if (!string.IsNullOrEmpty(entry.TeraTypeCurrentName))
                {
                    var teraStr = entry.HasTeraTypeOverride ? $"{text.TeraType}: {entry.TeraTypeOriginalName}→{entry.TeraTypeCurrentName}" : $"{text.TeraType}: {entry.TeraTypeCurrentName}";
                    DrawTextFit(g, textFormat, teraStr, tinyFont, Brushes.Purple, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 12;
                }
            }

            // Additional info
            if (_options.IncludeAdditionalInfo)
            {
                DrawTextFit(g, textFormat, $"{text.OriginGame}: {entry.OriginGame} | {text.MetLevel}: Lv.{entry.MetLevel}", tinyFont, Brushes.Gray, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                textY += 12;
            }

            var includeDetailed = _options.VerboseLegalityReport || _options.Has(ReportAdvancedFields.DetailedLegality);
            if (_options.HasRenderableAdvanced(entry))
            {
                DrawTextFit(g, textFormat, text.AdvancedInfo, tinyFont, Brushes.DarkBlue, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                textY += 13;

                if (_options.Has(ReportAdvancedFields.Identity))
                {
                    DrawTextFit(g, textFormat, $"PID: {entry.PID:X8} | EC: {entry.EncryptionConstant:X8}", tinyFont, Brushes.DarkSlateBlue, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 12;
                    DrawTextFit(g, textFormat, $"TID/SID/TSV: {entry.TID}/{entry.SID}/{entry.TSV}", tinyFont, Brushes.DarkSlateBlue, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 12;
                    if (entry.HomeTracker > 0)
                    {
                    DrawTextFit(g, textFormat, $"{text.HomeTracker}: {entry.HomeTracker}", tinyFont, Brushes.Teal, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                        textY += 12;
                    }
                }

                if (_options.Has(ReportAdvancedFields.Rng) && !string.IsNullOrEmpty(entry.PIDIVMethod))
                {
                    DrawTextFit(g, textFormat, $"RNG: {entry.PIDIVMethod}", tinyFont, Brushes.DarkSlateBlue, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 12;
                }

                if (_options.Has(ReportAdvancedFields.Encounter) && (!string.IsNullOrEmpty(entry.EncounterName) || !string.IsNullOrEmpty(entry.EncounterType)))
                {
                    DrawTextFit(g, textFormat, $"{text.Encounter}: {entry.EncounterName} {entry.EncounterType}", tinyFont, Brushes.DarkSlateBlue, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 12;
                }

                if (includeDetailed && !string.IsNullOrEmpty(entry.LegalityReportVerbose))
                {
                    foreach (var line in entry.LegalityReportVerbose.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Take(3))
                    {
                        DrawTextFit(g, textFormat, line.Trim(), tinyFont, Brushes.Gray, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                        textY += 12;
                    }
                }
            }

            // Legality
            if (_options.IncludeLegalityReport)
            {
                var legalBrush = entry.IsLegal ? Brushes.Green : Brushes.Red;
                var legalText = entry.IsLegal ? text.LegalStatus : text.IllegalStatus;
                g.DrawString(legalText, smallFont, legalBrush, textX, textY);
            }

            if (generationHeight > 0 && entry.GenerationStats is { } generationStats)
            {
                // Dedicated full-width area, below the normal and advanced card body.
                int statY = y + cardHeight - generationHeight + 5;
                foreach (var line in generationStats.GetDisplayLines(_languageId))
                {
                    int separator = line.IndexOf(": ", StringComparison.Ordinal);
                    var label = separator >= 0 ? line[..separator] : line;
                    var value = separator >= 0 ? line[(separator + 2)..] : "";
                    DrawTextFit(g, textFormat, label, tinyFont, Brushes.DarkCyan, new RectangleF(x + 12, statY, cardWidth - 24, 14));
                    DrawTextFit(g, textFormat, value, smallFont, Brushes.Black, new RectangleF(x + 12, statY + 13, cardWidth - 24, 15));
                    statY += 28;
                }
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (observer is null)
        {
            SaveImage(bitmap, path, _options.ImageFormat);
        }
        else
        {
            long encodeStart = System.Diagnostics.Stopwatch.GetTimestamp();
            SaveImage(bitmap, path, _options.ImageFormat);
            long end = System.Diagnostics.Stopwatch.GetTimestamp();
            observer(System.Diagnostics.Stopwatch.GetElapsedTime(drawStart, encodeStart),
                System.Diagnostics.Stopwatch.GetElapsedTime(encodeStart, end));
        }
    }

    private static void SaveImage(Bitmap bitmap, string path, ImageReportFormat format)
    {
        switch (format)
        {
            case ImageReportFormat.Jpeg:
                var jpegCodec = ImageCodecInfo.GetImageEncoders().First(codec => codec.FormatID == System.Drawing.Imaging.ImageFormat.Jpeg.Guid);
                using (var quality = new EncoderParameters(1))
                {
                    quality.Param[0] = new EncoderParameter(Encoder.Quality, 92L);
                    bitmap.Save(path, jpegCodec, quality);
                }
                break;
            case ImageReportFormat.Bmp:
                bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Bmp);
                break;
            case ImageReportFormat.Gif:
                bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Gif);
                break;
            default:
                bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                break;
        }
    }

    private int GetAdvancedImageHeight()
    {
        var includeDetailed = _options.VerboseLegalityReport || _options.Has(ReportAdvancedFields.DetailedLegality);
        if (!_options.HasAnyAdvanced() && !includeDetailed)
            return 0;

        var rows = 1;
        if (_options.Has(ReportAdvancedFields.Identity)) rows += 2;
        if (_options.Has(ReportAdvancedFields.Rng)) rows++;
        if (_options.Has(ReportAdvancedFields.Encounter)) rows++;
        if (includeDetailed) rows += 3;
        return rows * 12 + 8;
    }

    private static void DrawTextFit(Graphics g, StringFormat format, string text, Font font, Brush brush, RectangleF bounds)
        => g.DrawString(text, font, brush, bounds, format);

    private static GraphicsPath CreateRoundedRectangle(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        int diameter = radius * 2;
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}
