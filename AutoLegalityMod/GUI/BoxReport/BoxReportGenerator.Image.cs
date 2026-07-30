using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Drawing.Text;

namespace AutoModPlugins.GUI;

public partial class BoxReportGenerator
{
    /// <summary>
    /// Generates an image report in the selected bitmap format.
    /// 按所选位图格式生成图片报告。
    /// </summary>
    private void GenerateImage(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
    {
        var text = ReportText;
        // Card dimensions - larger for more detailed info
        int cardWidth = _options.ImageLayout == ImageReportLayout.SingleColumn ? 900 : 450;
        int cardHeight = 300 + GetAdvancedImageHeight();
        const int spriteSize = 68;
        const int smallIconSize = 16;
        int columns = _options.ImageLayout == ImageReportLayout.SingleColumn ? 1 : 3;
        int rows = (entries.Count + columns - 1) / columns;

        const int margin = 18;
        const int gap = 12;
        int headerHeight = summary != null && _options.IncludeSummary ? 158 : 86;
        int totalWidth = margin * 2 + cardWidth * columns + gap * (columns - 1);
        int totalHeight = headerHeight + margin + cardHeight * rows + gap * (rows - 1) + margin;

        using var bitmap = new Bitmap(totalWidth, totalHeight);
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

        using (var headerBrush = new SolidBrush(Color.FromArgb(31, 78, 121)))
            g.FillRectangle(headerBrush, 0, 0, totalWidth, headerHeight);

        int yPos = 14;
        g.DrawString(text.Title, titleFont, Brushes.White, margin, yPos);
        yPos += 34;
        using var headerTextBrush = new SolidBrush(Color.FromArgb(210, 225, 238));
        DrawTextFit(g, $"{text.GeneratedAt}: {(summary?.GeneratedAt ?? DateTime.Now):yyyy-MM-dd HH:mm:ss}", smallFont, headerTextBrush, new RectangleF(margin, yPos, totalWidth - margin * 2, 18));
        yPos += 24;

        if (summary != null && _options.IncludeSummary)
        {
            DrawTextFit(g, $"{text.Trainer}: {summary.TrainerName} ({summary.TrainerGender}) | {text.GameVersion}: {summary.GameVersion} | {text.Language}: {summary.Language}", normalFont, Brushes.White, new RectangleF(margin, yPos, totalWidth - margin * 2, 18));
            yPos += 22;
            DrawTextFit(g, $"{text.TotalPokemon}: {summary.TotalCount} | {text.Shiny}: {summary.ShinyCount} | {text.Legal}: {summary.LegalCount} | {text.Illegal}: {summary.IllegalCount}", normalFont, Brushes.White, new RectangleF(margin, yPos, totalWidth - margin * 2, 18));
            yPos += 22;
            DrawTextFit(g, $"{text.Male}: {summary.MaleCount} | {text.Female}: {summary.FemaleCount} | {text.Genderless}: {summary.GenderlessCount}", smallFont, headerTextBrush, new RectangleF(margin, yPos, totalWidth - margin * 2, 18));
            yPos += 20;
            yPos += 10;
        }
        else
        {
            DrawTextFit(g, $"{text.TotalPokemon}: {entries.Count}", normalFont, Brushes.White, new RectangleF(margin, yPos, totalWidth - margin * 2, 18));
            yPos += 20;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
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
                using var cardBrush = new SolidBrush(Color.White);
                g.FillPath(cardBrush, cardPath);
            }

            // Card border - red for illegal
            using var borderPen = new Pen(entry.IsLegal ? Color.LightGray : Color.Red, entry.IsLegal ? 1 : 2);
            g.DrawPath(borderPen, cardPath);

            using var statusBrush = new SolidBrush(entry.IsLegal ? Color.FromArgb(31, 78, 121) : Color.FromArgb(170, 45, 45));
            g.FillRectangle(statusBrush, x + 1, y + 1, cardWidth - 2, 30);

            // Sprite area (left side)
            int spriteX = x + 8;
            int spriteY = y + 42;

            using (var spriteAreaBrush = new SolidBrush(Color.FromArgb(242, 246, 250)))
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
            DrawTextFit(g, $"#{entry.Species:D4} {entry.SpeciesName}{formPart}{shinyMark}{alphaMark}", nameFont, Brushes.White, new RectangleF(x + 14, y + 7, cardWidth - 28, 18));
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
                var natureStr = entry.HasMintNature ? $"{entry.Nature}→{entry.StatNature}" : entry.Nature;
                DrawTextFit(g, $"{text.Nature}: {natureStr} | {text.Ability}: {entry.Ability}", smallFont, Brushes.Black, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                textY += 14;

                // IVs
                DrawTextFit(g, $"IVs: {entry.IV_HP}/{entry.IV_ATK}/{entry.IV_DEF}/{entry.IV_SPA}/{entry.IV_SPD}/{entry.IV_SPE}", smallFont, Brushes.DarkBlue, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                textY += 14;

                // EVs
                DrawTextFit(g, $"EVs: {entry.EV_HP}/{entry.EV_ATK}/{entry.EV_DEF}/{entry.EV_SPA}/{entry.EV_SPD}/{entry.EV_SPE}", smallFont, Brushes.DarkGreen, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                textY += 14;

                // Held item
                if (!string.IsNullOrEmpty(entry.HeldItem))
                {
                    DrawTextFit(g, $"{text.HeldItem}: {entry.HeldItem}", smallFont, Brushes.DarkOrange, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 14;
                }

                // Ball
                DrawTextFit(g, $"{text.Ball}: {entry.Ball} | {text.Trainer}: {entry.OT} ({entry.OriginalTrainerGender})", tinyFont, Brushes.Gray, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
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
                if (entry.Scale > 0)
                {
                    DrawTextFit(g, $"{text.Scale}: {entry.Scale}", tinyFont, Brushes.DarkCyan, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 12;
                }
                else if (entry.HeightScalar > 0 || entry.WeightScalar > 0)
                {
                    DrawTextFit(g, $"{text.HeightWeight}: {entry.HeightScalar}/{entry.WeightScalar}", tinyFont, Brushes.DarkCyan, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 12;
                }

                if (!string.IsNullOrEmpty(entry.TeraTypeCurrentName))
                {
                    var teraStr = entry.HasTeraTypeOverride ? $"{text.TeraType}: {entry.TeraTypeOriginalName}→{entry.TeraTypeCurrentName}" : $"{text.TeraType}: {entry.TeraTypeCurrentName}";
                    DrawTextFit(g, teraStr, tinyFont, Brushes.Purple, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 12;
                }
            }

            // Additional info
            if (_options.IncludeAdditionalInfo)
            {
                DrawTextFit(g, $"{text.OriginGame}: {entry.OriginGame} | {text.MetLevel}: Lv.{entry.MetLevel}", tinyFont, Brushes.Gray, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                textY += 12;
            }

            var includeDetailed = _options.VerboseLegalityReport || _options.Has(ReportAdvancedFields.DetailedLegality);
            if (_options.HasRenderableAdvanced(entry))
            {
                DrawTextFit(g, text.AdvancedInfo, tinyFont, Brushes.DarkBlue, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                textY += 13;

                if (_options.Has(ReportAdvancedFields.Identity))
                {
                    DrawTextFit(g, $"PID: {entry.PID:X8} | EC: {entry.EncryptionConstant:X8}", tinyFont, Brushes.DarkSlateBlue, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 12;
                    DrawTextFit(g, $"TID/SID/TSV: {entry.TID}/{entry.SID}/{entry.TSV}", tinyFont, Brushes.DarkSlateBlue, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 12;
                    if (entry.HomeTracker > 0)
                    {
                    DrawTextFit(g, $"{text.HomeTracker}: {entry.HomeTracker}", tinyFont, Brushes.Teal, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                        textY += 12;
                    }
                }

                if (_options.Has(ReportAdvancedFields.Rng) && !string.IsNullOrEmpty(entry.PIDIVMethod))
                {
                    DrawTextFit(g, $"RNG: {entry.PIDIVMethod}", tinyFont, Brushes.DarkSlateBlue, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 12;
                }

                if (_options.Has(ReportAdvancedFields.Encounter) && (!string.IsNullOrEmpty(entry.EncounterName) || !string.IsNullOrEmpty(entry.EncounterType)))
                {
                    DrawTextFit(g, $"{text.Encounter}: {entry.EncounterName} {entry.EncounterType}", tinyFont, Brushes.DarkSlateBlue, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
                    textY += 12;
                }

                if (includeDetailed && !string.IsNullOrEmpty(entry.LegalityReportVerbose))
                {
                    foreach (var line in entry.LegalityReportVerbose.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Take(3))
                    {
                        DrawTextFit(g, line.Trim(), tinyFont, Brushes.Gray, new RectangleF(textX, textY, cardWidth - (textX - x) - 14, 14));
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
        }

        SaveImage(bitmap, path, _options.ImageFormat);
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

    private static void DrawTextFit(Graphics g, string text, Font font, Brush brush, RectangleF bounds)
    {
        using var format = new StringFormat
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap,
        };
        g.DrawString(text, font, brush, bounds, format);
    }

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
