using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;

namespace AutoModPlugins.GUI;

public partial class BoxReportGenerator
{
    /// <summary>
    /// Generates a PNG image report.
    /// 生成 PNG 图片报告。
    /// </summary>
    private void GeneratePNG(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
    {
        // Card dimensions - larger for more detailed info
        const int cardWidth = 450;
        const int cardHeight = 280;
        const int spriteSize = 68;
        const int iconSize = 24;
        const int smallIconSize = 16;
        const int columns = 3;
        int rows = (entries.Count + columns - 1) / columns;

        int headerHeight = summary != null && _options.IncludeSummary ? 150 : 60;
        int totalWidth = cardWidth * columns;
        int totalHeight = cardHeight * rows + headerHeight;

        using var bitmap = new Bitmap(totalWidth, totalHeight);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.White);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;

        // Fonts
        using var titleFont = new Font("Microsoft YaHei", 20, FontStyle.Bold);
        using var nameFont = new Font("Microsoft YaHei", 11, FontStyle.Bold);
        using var normalFont = new Font("Microsoft YaHei", 9);
        using var smallFont = new Font("Microsoft YaHei", 8);
        using var tinyFont = new Font("Microsoft YaHei", 7);

        int yPos = 10;
        g.DrawString("宝可梦盒子报告", titleFont, Brushes.Black, 10, yPos);
        yPos += 35;

        if (summary != null && _options.IncludeSummary)
        {
            g.DrawString($"训练家: {summary.TrainerName} ({summary.TrainerGender}) | 版本: {summary.GameVersion}", normalFont, Brushes.DarkBlue, 10, yPos);
            yPos += 22;
            g.DrawString($"总数: {summary.TotalCount} | 闪光: {summary.ShinyCount} | 合法: {summary.LegalCount} | 非法: {summary.IllegalCount}", normalFont, Brushes.Gray, 10, yPos);
            yPos += 22;
            g.DrawString($"♂: {summary.MaleCount} | ♀: {summary.FemaleCount} | 无性别: {summary.GenderlessCount}", smallFont, Brushes.Gray, 10, yPos);
            yPos += 20;
            g.DrawString($"生成时间: {summary.GeneratedAt:yyyy-MM-dd HH:mm:ss}", smallFont, Brushes.Gray, 10, yPos);
            yPos += 25;

            using var separatorPen = new Pen(Color.LightGray, 2);
            g.DrawLine(separatorPen, 10, yPos, totalWidth - 10, yPos);
            yPos += 10;
        }
        else
        {
            g.DrawString($"共 {entries.Count} 只宝可梦 - {DateTime.Now:yyyy-MM-dd HH:mm:ss}", normalFont, Brushes.Gray, 10, yPos);
            yPos += 25;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            int col = i % columns;
            int row = i / columns;
            int x = col * cardWidth;
            int y = headerHeight + row * cardHeight;

            // Card background
            if (entry.IsShiny)
            {
                using var shinyBrush = new System.Drawing.Drawing2D.LinearGradientBrush(
                    new Rectangle(x, y, cardWidth, cardHeight),
                    Color.FromArgb(255, 255, 235),
                    Color.FromArgb(255, 250, 200),
                    System.Drawing.Drawing2D.LinearGradientMode.Vertical);
                g.FillRectangle(shinyBrush, x + 1, y + 1, cardWidth - 2, cardHeight - 2);
            }

            // Card border - red for illegal
            using var borderPen = new Pen(entry.IsLegal ? Color.LightGray : Color.Red, entry.IsLegal ? 1 : 2);
            g.DrawRectangle(borderPen, x, y, cardWidth - 1, cardHeight - 1);

            // Sprite area (left side)
            int spriteX = x + 8;
            int spriteY = y + 8;

            if (_options.IncludeSprite && entry.SpriteImage != null)
            {
                try { g.DrawImage(entry.SpriteImage, spriteX, spriteY, spriteSize, spriteSize); } catch { }
            }

            // Ball and item icons below sprite
            int iconY = spriteY + spriteSize + 2;
            if (entry.BallIcon != null)
            {
                try { g.DrawImage(entry.BallIcon, spriteX, iconY, smallIconSize, smallIconSize); } catch { }
            }
            if (entry.HeldItemIcon != null)
            {
                try { g.DrawImage(entry.HeldItemIcon, spriteX + smallIconSize + 2, iconY, smallIconSize, smallIconSize); } catch { }
            }

            // Main info area (right of sprite)
            int textX = x + spriteSize + 18;
            int textY = y + 8;
            int textWidth = cardWidth - spriteSize - 28;

            // Name line with shiny/alpha marks
            var shinyMark = entry.IsShiny ? " ★" : "";
            var alphaMark = entry.IsAlpha ? " α" : "";
            var formPart = !string.IsNullOrEmpty(entry.FormName) ? $" ({entry.FormName})" : "";
            g.DrawString($"{entry.SpeciesName}{formPart}{shinyMark}{alphaMark}", nameFont, Brushes.Black, textX, textY);
            textY += 18;

            // Level, Gender, Type icons
            int lineX = textX;
            g.DrawString($"Lv.{entry.Level} {entry.Gender}", smallFont, Brushes.DarkGray, lineX, textY);
            lineX += 60;
            if (entry.Type1Icon != null)
            {
                try { g.DrawImage(entry.Type1Icon, lineX, textY, 32, 14); lineX += 34; } catch { }
            }
            if (entry.Type2Icon != null)
            {
                try { g.DrawImage(entry.Type2Icon, lineX, textY, 32, 14); } catch { }
            }
            textY += 16;

            // Nature and Ability
            if (_options.IncludeBasicInfo)
            {
                var natureStr = entry.HasMintNature ? $"{entry.Nature}→{entry.StatNature}" : entry.Nature;
                g.DrawString($"性格: {natureStr} | 特性: {entry.Ability}", smallFont, Brushes.Black, textX, textY);
                textY += 14;

                // IVs
                g.DrawString($"IVs: {entry.IV_HP}/{entry.IV_ATK}/{entry.IV_DEF}/{entry.IV_SPA}/{entry.IV_SPD}/{entry.IV_SPE}", smallFont, Brushes.DarkBlue, textX, textY);
                textY += 14;

                // EVs
                g.DrawString($"EVs: {entry.EV_HP}/{entry.EV_ATK}/{entry.EV_DEF}/{entry.EV_SPA}/{entry.EV_SPD}/{entry.EV_SPE}", smallFont, Brushes.DarkGreen, textX, textY);
                textY += 14;

                // Held item
                if (!string.IsNullOrEmpty(entry.HeldItem))
                {
                    g.DrawString($"持有: {entry.HeldItem}", smallFont, Brushes.DarkOrange, textX, textY);
                    textY += 14;
                }

                // Ball
                g.DrawString($"精灵球: {entry.Ball} | OT: {entry.OT} ({entry.OriginalTrainerGender})", tinyFont, Brushes.Gray, textX, textY);
                textY += 12;
            }

            // Moves with type icons
            if (_options.IncludeMoves && entry.Moves != null)
            {
                lineX = textX;
                g.DrawString("招式: ", tinyFont, Brushes.Black, lineX, textY);
                lineX += 32;
                foreach (var move in entry.Moves.Where(m => m.MoveId != 0).Take(4))
                {
                    if (move.TypeIcon != null)
                    {
                        try { g.DrawImage(move.TypeIcon, lineX, textY, 14, 10); lineX += 15; } catch { }
                    }
                    var moveName = move.Name.Length > 5 ? move.Name[..4] + ".." : move.Name;
                    g.DrawString(moveName, tinyFont, Brushes.Black, lineX, textY - 1);
                    lineX += 45;
                }
                textY += 14;
            }

            // Ribbons
            if (_options.IncludeRibbons && entry.RibbonInfos != null && entry.RibbonInfos.Count > 0)
            {
                lineX = textX;
                g.DrawString($"缎带({entry.RibbonCount}): ", tinyFont, Brushes.DarkOrange, lineX, textY);
                lineX += 50;
                int ribbonShown = 0;
                foreach (var ribbon in entry.RibbonInfos.Take(12))
                {
                    if (ribbon.Icon != null)
                    {
                        try { g.DrawImage(ribbon.Icon, lineX, textY - 2, smallIconSize, smallIconSize); lineX += smallIconSize + 1; ribbonShown++; } catch { }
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
                    g.DrawString($"体型: {entry.Scale}", tinyFont, Brushes.DarkCyan, textX, textY);
                    textY += 12;
                }
                else if (entry.HeightScalar > 0 || entry.WeightScalar > 0)
                {
                    g.DrawString($"身高/体重: {entry.HeightScalar}/{entry.WeightScalar}", tinyFont, Brushes.DarkCyan, textX, textY);
                    textY += 12;
                }

                if (!string.IsNullOrEmpty(entry.TeraTypeCurrentName))
                {
                    var teraStr = entry.HasTeraTypeOverride ? $"太晶: {entry.TeraTypeOriginalName}→{entry.TeraTypeCurrentName}" : $"太晶: {entry.TeraTypeCurrentName}";
                    g.DrawString(teraStr, tinyFont, Brushes.Purple, textX, textY);
                    textY += 12;
                }
            }

            // Additional info
            if (_options.IncludeAdditionalInfo)
            {
                g.DrawString($"来源: {entry.OriginGame} | 相遇Lv.{entry.MetLevel}", tinyFont, Brushes.Gray, textX, textY);
                textY += 12;
            }

            // Legality
            if (_options.IncludeLegalityReport)
            {
                var legalBrush = entry.IsLegal ? Brushes.Green : Brushes.Red;
                var legalText = entry.IsLegal ? "✓ 合法" : "✗ 非法";
                g.DrawString(legalText, smallFont, legalBrush, textX, textY);
            }
        }

        bitmap.Save(path, ImageFormat.Png);
    }
}
