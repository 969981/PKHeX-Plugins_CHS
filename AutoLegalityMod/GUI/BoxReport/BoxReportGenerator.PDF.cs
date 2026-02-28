using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;
using System.Text;

namespace AutoModPlugins.GUI;

public partial class BoxReportGenerator
{
    /// <summary>
    /// Generates a PDF report using the configured engine.
    /// Falls back to PdfSharpCore if QuestPDF is unavailable.
    /// 使用配置的引擎生成 PDF 报告。QuestPDF 不可用时自动回退到 PdfSharpCore。
    /// </summary>
    private void GeneratePDF(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
    {
        if (_options.PdfEngine == PdfEngine.QuestPDF)
        {
            if (!QuestPdfHelper.IsAvailable)
            {
                // QuestPDF is unavailable — fall back to PdfSharpCore native mode
                System.Diagnostics.Debug.WriteLine(
                    $"[BoxReport] QuestPDF unavailable, falling back to PdfSharpCore. Reason: {QuestPdfHelper.UnavailableReason}");
                GeneratePdfSharpCore(entries, path, summary);
                return;
            }

            try
            {
                GenerateQuestPDF(entries, path, summary);
            }
            catch (Exception ex)
            {
                // Unexpected runtime failure — fall back
                System.Diagnostics.Debug.WriteLine(
                    $"[BoxReport] QuestPDF generation failed, falling back to PdfSharpCore: {ex.Message}");
                GeneratePdfSharpCore(entries, path, summary);
            }
        }
        else
        {
            GeneratePdfSharpCore(entries, path, summary);
        }
    }

    /// <summary>
    /// Generates a PDF using PdfSharpCore engine.
    /// 使用 PdfSharpCore 引擎生成 PDF。
    /// </summary>
    private void GeneratePdfSharpCore(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
    {
        if (_options.NativePDF)
        {
            GenerateNativePDF(entries, path, summary);
        }
        else
        {
            GenerateImagePDF(entries, path, summary);
        }
    }

    /// <summary>
    /// Gets a font name that supports CJK characters.
    /// 获取支持中日韩字符的字体名称。
    /// </summary>
    private static string GetCjkFontName()
    {
        // Try to find a suitable CJK font - prefer SimHei as it's a TTF file
        var fontsPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

        // Check for TTF fonts first (they work better with PdfSharpCore)
        string[] preferredTtfFonts = ["simhei.ttf", "msyh.ttf", "simsun.ttf", "simkai.ttf"];
        foreach (var font in preferredTtfFonts)
        {
            if (File.Exists(Path.Combine(fontsPath, font)))
            {
                return font switch
                {
                    "simhei.ttf" => "SimHei",
                    "msyh.ttf" => "Microsoft YaHei",
                    "simsun.ttf" => "SimSun",
                    "simkai.ttf" => "KaiTi",
                    _ => "SimHei"
                };
            }
        }

        // Fallback to checking installed font families
        var installedFonts = System.Drawing.FontFamily.Families.Select(f => f.Name).ToHashSet();
        string[] fallbackFonts = ["SimHei", "Microsoft YaHei", "SimSun", "Arial Unicode MS", "Arial"];

        foreach (var font in fallbackFonts)
        {
            if (installedFonts.Contains(font))
                return font;
        }

        return "SimHei"; // Default
    }

    /// <summary>
    /// Generates a native text-based PDF using PdfSharpCore.
    /// 使用 PdfSharpCore 生成原生文本 PDF。
    /// </summary>
    private void GenerateNativePDF(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
    {
        // Configure font resolver for CJK support
        if (PdfSharpCore.Fonts.GlobalFontSettings.FontResolver == null)
        {
            PdfSharpCore.Fonts.GlobalFontSettings.FontResolver = new CjkFontResolver();
        }

        var document = new PdfDocument();
        document.Info.Title = "宝可梦盒子报告 (Pokémon Box Report)";
        document.Info.Author = "PKHeX DreamHome Plugin";

        var page = document.AddPage();
        page.Size = PdfSharpCore.PageSize.A4;
        var gfx = XGraphics.FromPdfPage(page);

        // Use a font that's known to work well with CJK characters
        var fontName = GetCjkFontName();
        var fontOptions = new XPdfFontOptions(PdfSharpCore.Pdf.PdfFontEncoding.Unicode);
        var titleFont = new XFont(fontName, 18, XFontStyle.Bold, fontOptions);
        var headingFont = new XFont(fontName, 12, XFontStyle.Bold, fontOptions);
        var normalFont = new XFont(fontName, 10, XFontStyle.Regular, fontOptions);
        var smallFont = new XFont(fontName, 8, XFontStyle.Regular, fontOptions);

        double yPos = 40;
        double leftMargin = 40;
        double pageWidth = page.Width - 80;
        double lineHeight = 14;
        double pageHeight = page.Height - 60;

        // Title
        gfx.DrawString("宝可梦盒子报告 (Pokémon Box Report)", titleFont, XBrushes.Black, new XPoint(leftMargin, yPos));
        yPos += 30;

        // Summary
        if (summary != null && _options.IncludeSummary)
        {
            gfx.DrawString("存档摘要", headingFont, XBrushes.DarkBlue, new XPoint(leftMargin, yPos));
            yPos += 18;
            gfx.DrawString($"训练家: {summary.TrainerName} ({summary.TrainerGender}) | TID/SID: {summary.TID16}/{summary.SID16}", normalFont, XBrushes.Black, new XPoint(leftMargin, yPos));
            yPos += lineHeight;
            if (summary.TrainerTID7 > 0)
            {
                gfx.DrawString($"完整ID: {summary.TrainerTID7} / {summary.TrainerSID7}", normalFont, XBrushes.Black, new XPoint(leftMargin, yPos));
                yPos += lineHeight;
            }
            gfx.DrawString($"游戏版本: {summary.GameVersion} | 语言: {summary.Language}", normalFont, XBrushes.Black, new XPoint(leftMargin, yPos));
            yPos += lineHeight;
            gfx.DrawString($"总数: {summary.TotalCount} | ♂: {summary.MaleCount} | ♀: {summary.FemaleCount} | 无性别: {summary.GenderlessCount}", normalFont, XBrushes.Black, new XPoint(leftMargin, yPos));
            yPos += lineHeight;
            gfx.DrawString($"闪光: {summary.ShinyCount} | 合法: {summary.LegalCount} | 非法: {summary.IllegalCount}", normalFont, XBrushes.Black, new XPoint(leftMargin, yPos));
            yPos += lineHeight;
            gfx.DrawString($"生成时间: {summary.GeneratedAt:yyyy-MM-dd HH:mm:ss}", smallFont, XBrushes.Gray, new XPoint(leftMargin, yPos));
            yPos += 20;

            // Origin games
            if (summary.OriginGameCounts.Count > 0)
            {
                gfx.DrawString("来源版本分布:", normalFont, XBrushes.Black, new XPoint(leftMargin, yPos));
                yPos += lineHeight;
                foreach (var kvp in summary.OriginGameCounts.OrderByDescending(x => x.Value).Take(5))
                {
                    gfx.DrawString($"  {kvp.Key}: {kvp.Value}", smallFont, XBrushes.Gray, new XPoint(leftMargin, yPos));
                    yPos += 12;
                }
            }
            yPos += 10;
            gfx.DrawLine(XPens.LightGray, leftMargin, yPos, leftMargin + pageWidth, yPos);
            yPos += 15;
        }

        // Entries
        foreach (var entry in entries)
        {
            // Check if we need a new page
            if (yPos > pageHeight - 150)
            {
                page = document.AddPage();
                page.Size = PdfSharpCore.PageSize.A4;
                gfx = XGraphics.FromPdfPage(page);
                yPos = 40;
            }

            yPos = DrawPdfEntry(gfx, entry, leftMargin, yPos, pageWidth, normalFont, smallFont, headingFont);
            yPos += 10;
            gfx.DrawLine(XPens.LightGray, leftMargin, yPos, leftMargin + pageWidth, yPos);
            yPos += 15;
        }

        document.Save(path);
    }

    private double DrawPdfEntry(XGraphics gfx, PokemonReportEntry entry, double x, double y, double width, XFont normalFont, XFont smallFont, XFont headingFont)
    {
        var shinyMark = entry.IsShiny ? " ★" : "";
        var alphaMark = entry.IsAlpha ? " α" : "";
        var formDisplay = !string.IsNullOrEmpty(entry.FormName) ? $" ({entry.FormName})" : "";

        // Draw sprite if available
        double textStartX = x;
        if (_options.IncludeSprite && entry.SpriteImage != null)
        {
            try
            {
                using var ms = new MemoryStream();
                entry.SpriteImage.Save(ms, ImageFormat.Png);
                ms.Seek(0, SeekOrigin.Begin);
                var xImage = XImage.FromStream(() => ms);
                gfx.DrawImage(xImage, x, y - 10, 50, 50);
                textStartX = x + 60;
            }
            catch { }
        }

        // Name and level
        gfx.DrawString($"#{entry.Species:D4} {entry.SpeciesName}{formDisplay}{shinyMark}{alphaMark} (Lv.{entry.Level})", headingFont, XBrushes.Black, new XPoint(textStartX, y));
        y += 16;

        // Nickname
        if (!string.IsNullOrEmpty(entry.Nickname) && entry.Nickname != entry.SpeciesName)
        {
            gfx.DrawString($"昵称: {entry.Nickname}", smallFont, XBrushes.Gray, new XPoint(textStartX, y));
            y += 12;
        }

        // Location
        if (_options.IncludeLocationInfo && entry.BoxIndex >= 0)
        {
            gfx.DrawString($"位置: {entry.BoxName} - 槽位 {entry.SlotIndex + 1}", smallFont, XBrushes.Gray, new XPoint(textStartX, y));
            y += 12;
        }

        // Type with icons
        double typeX = textStartX;
        gfx.DrawString("属性: ", smallFont, XBrushes.Black, new XPoint(typeX, y));
        typeX += gfx.MeasureString("属性: ", smallFont).Width;
        if (entry.Type1Icon != null)
        {
            try
            {
                using var ms = new MemoryStream();
                entry.Type1Icon.Save(ms, ImageFormat.Png);
                ms.Seek(0, SeekOrigin.Begin);
                var typeImg = XImage.FromStream(() => ms);
                gfx.DrawImage(typeImg, typeX, y - 8, 28, 12);
                typeX += 30;
            }
            catch { }
        }
        gfx.DrawString(entry.Type1Name, smallFont, XBrushes.Black, new XPoint(typeX, y));
        typeX += gfx.MeasureString(entry.Type1Name + " ", smallFont).Width;
        if (!string.IsNullOrEmpty(entry.Type2Name))
        {
            gfx.DrawString(" / ", smallFont, XBrushes.Black, new XPoint(typeX, y));
            typeX += gfx.MeasureString(" / ", smallFont).Width;
            if (entry.Type2Icon != null)
            {
                try
                {
                    using var ms = new MemoryStream();
                    entry.Type2Icon.Save(ms, ImageFormat.Png);
                    ms.Seek(0, SeekOrigin.Begin);
                    var typeImg = XImage.FromStream(() => ms);
                    gfx.DrawImage(typeImg, typeX, y - 8, 28, 12);
                    typeX += 30;
                }
                catch { }
            }
            gfx.DrawString(entry.Type2Name, smallFont, XBrushes.Black, new XPoint(typeX, y));
        }
        y += 14;

        if (_options.IncludeBasicInfo)
        {
            // PID and EC
            gfx.DrawString($"PID: {entry.PID:X8} | EC: {entry.EncryptionConstant:X8} | 性别: {entry.Gender}", smallFont, XBrushes.Black, new XPoint(x, y));
            y += 12;

            // Nature
            var natureText = entry.HasMintNature
                ? $"性格: {entry.Nature} → {entry.StatNature} ({entry.NatureStatModifier})"
                : $"性格: {entry.Nature} ({entry.NatureStatModifier})";
            gfx.DrawString($"{natureText} | 特性: {entry.Ability}", smallFont, XBrushes.Black, new XPoint(x, y));
            y += 12;

            // Items with ball icon
            double itemX = x;
            if (!string.IsNullOrEmpty(entry.HeldItem))
            {
                gfx.DrawString("携带物: ", smallFont, XBrushes.Black, new XPoint(itemX, y));
                itemX += gfx.MeasureString("携带物: ", smallFont).Width;
                if (entry.HeldItemIcon != null)
                {
                    try
                    {
                        using var ms = new MemoryStream();
                        entry.HeldItemIcon.Save(ms, ImageFormat.Png);
                        ms.Seek(0, SeekOrigin.Begin);
                        var itemImg = XImage.FromStream(() => ms);
                        gfx.DrawImage(itemImg, itemX, y - 8, 16, 16);
                        itemX += 18;
                    }
                    catch { }
                }
                gfx.DrawString($"{entry.HeldItem} | ", smallFont, XBrushes.Black, new XPoint(itemX, y));
                itemX += gfx.MeasureString($"{entry.HeldItem} | ", smallFont).Width;
            }
            gfx.DrawString("精灵球: ", smallFont, XBrushes.Black, new XPoint(itemX, y));
            itemX += gfx.MeasureString("精灵球: ", smallFont).Width;
            if (entry.BallIcon != null)
            {
                try
                {
                    using var ms = new MemoryStream();
                    entry.BallIcon.Save(ms, ImageFormat.Png);
                    ms.Seek(0, SeekOrigin.Begin);
                    var ballImg = XImage.FromStream(() => ms);
                    gfx.DrawImage(ballImg, itemX, y - 8, 16, 16);
                    itemX += 18;
                }
                catch { }
            }
            gfx.DrawString(entry.Ball, smallFont, XBrushes.Black, new XPoint(itemX, y));
            y += 14;

            // Stats header
            if (entry.BaseStats != null && entry.ActualStats != null)
            {
                gfx.DrawString("        HP    攻击   防御   特攻   特防   速度", smallFont, XBrushes.Gray, new XPoint(x, y));
                y += 12;
                gfx.DrawString($"种族值: {entry.BaseStats.HP,3}   {entry.BaseStats.ATK,3}   {entry.BaseStats.DEF,3}   {entry.BaseStats.SPA,3}   {entry.BaseStats.SPD,3}   {entry.BaseStats.SPE,3}", smallFont, XBrushes.Black, new XPoint(x, y));
                y += 12;
                gfx.DrawString($"个体值: {entry.IV_HP,3}   {entry.IV_ATK,3}   {entry.IV_DEF,3}   {entry.IV_SPA,3}   {entry.IV_SPD,3}   {entry.IV_SPE,3}", smallFont, XBrushes.Black, new XPoint(x, y));
                y += 12;
                gfx.DrawString($"努力值: {entry.EV_HP,3}   {entry.EV_ATK,3}   {entry.EV_DEF,3}   {entry.EV_SPA,3}   {entry.EV_SPD,3}   {entry.EV_SPE,3}", smallFont, XBrushes.Black, new XPoint(x, y));
                y += 12;
                gfx.DrawString($"实际值: {entry.ActualStats.HP,3}   {entry.ActualStats.ATK,3}   {entry.ActualStats.DEF,3}   {entry.ActualStats.SPA,3}   {entry.ActualStats.SPD,3}   {entry.ActualStats.SPE,3}", smallFont, XBrushes.Black, new XPoint(x, y));
                y += 14;
            }

            gfx.DrawString($"训练家: {entry.OT} ({entry.OriginalTrainerGender}) | 语言: {entry.TrainerLanguageName}", smallFont, XBrushes.Black, new XPoint(x, y));
            y += 12;
            gfx.DrawString($"TID: {entry.TID} | SID: {entry.SID} | TSV: {entry.TSV}", smallFont, XBrushes.Black, new XPoint(x, y));
            y += 12;
            if (entry.HomeTracker > 0)
                gfx.DrawString($"HOME追踪码: {entry.HomeTracker}", smallFont, XBrushes.DarkCyan, new XPoint(x, y));
            y += 14;
        }

        // Moves with type icons
        if (_options.IncludeMoves && entry.Moves != null)
        {
            gfx.DrawString("招式: ", smallFont, XBrushes.Black, new XPoint(x, y));
            double moveX = x + gfx.MeasureString("招式: ", smallFont).Width;
            foreach (var move in entry.Moves.Where(m => m.MoveId != 0))
            {
                // Draw move type icon
                if (move.TypeIcon != null)
                {
                    try
                    {
                        using var ms = new MemoryStream();
                        move.TypeIcon.Save(ms, ImageFormat.Png);
                        ms.Seek(0, SeekOrigin.Begin);
                        var moveTypeImg = XImage.FromStream(() => ms);
                        gfx.DrawImage(moveTypeImg, moveX, y - 6, 14, 10);
                        moveX += 16;
                    }
                    catch { }
                }
                var pp = move.PPUps > 0 ? $"{move.CurrentPP}/{move.MaxPP}(+{move.PPUps})" : $"{move.CurrentPP}/{move.MaxPP}";
                var moveText = $"{move.Name} PP:{pp} | ";
                gfx.DrawString(moveText, smallFont, XBrushes.Black, new XPoint(moveX, y));
                moveX += gfx.MeasureString(moveText, smallFont).Width;
            }
            y += 14;
        }

        // Relearn moves
        if (_options.IncludeRelearnMoves && entry.RelearnMoves != null)
        {
            var validRelearns = entry.RelearnMoves.Where(m => m != "-" && !string.IsNullOrEmpty(m)).ToList();
            if (validRelearns.Count > 0)
            {
                gfx.DrawString($"回忆: {string.Join(", ", validRelearns)}", smallFont, XBrushes.DarkCyan, new XPoint(x, y));
                y += 12;
            }
        }

        // Game-specific
        if (_options.IncludeGameSpecific)
        {
            var parts = new List<string>();
            // Size/Scale info
            if (entry.Scale > 0)
                parts.Add($"体型: {entry.Scale}");
            else if (entry.HeightScalar > 0 || entry.WeightScalar > 0)
                parts.Add($"身高/体重: {entry.HeightScalar}/{entry.WeightScalar}");

            if (parts.Count > 0)
            {
                gfx.DrawString(string.Join(" | ", parts), smallFont, XBrushes.Purple, new XPoint(x, y));
                y += 12;
            }

            // Tera type with icons (SV)
            if (!string.IsNullOrEmpty(entry.TeraTypeCurrentName))
            {
                double teraX = x;
                gfx.DrawString("太晶: ", smallFont, XBrushes.Purple, new XPoint(teraX, y));
                teraX += gfx.MeasureString("太晶: ", smallFont).Width;

                if (entry.HasTeraTypeOverride && entry.TeraTypeOriginalIcon != null)
                {
                    try
                    {
                        using var ms = new MemoryStream();
                        entry.TeraTypeOriginalIcon.Save(ms, ImageFormat.Png);
                        ms.Seek(0, SeekOrigin.Begin);
                        var teraOrigImg = XImage.FromStream(() => ms);
                        gfx.DrawImage(teraOrigImg, teraX, y - 6, 24, 12);
                        teraX += 26;
                    }
                    catch { }
                    gfx.DrawString($"{entry.TeraTypeOriginalName} → ", smallFont, XBrushes.Purple, new XPoint(teraX, y));
                    teraX += gfx.MeasureString($"{entry.TeraTypeOriginalName} → ", smallFont).Width;
                }

                if (entry.TeraTypeCurrentIcon != null)
                {
                    try
                    {
                        using var ms = new MemoryStream();
                        entry.TeraTypeCurrentIcon.Save(ms, ImageFormat.Png);
                        ms.Seek(0, SeekOrigin.Begin);
                        var teraCurrImg = XImage.FromStream(() => ms);
                        gfx.DrawImage(teraCurrImg, teraX, y - 6, 24, 12);
                        teraX += 26;
                    }
                    catch { }
                }
                gfx.DrawString(entry.TeraTypeCurrentName, smallFont, XBrushes.Purple, new XPoint(teraX, y));
                y += 12;
            }

            // Other game-specific
            var otherParts = new List<string>();
            if (entry.DynamaxLevel > 0)
            {
                otherParts.Add($"极巨Lv.{entry.DynamaxLevel}");
                if (entry.CanGigantamax) otherParts.Add("超极巨");
            }
            if (entry.IsAlpha) otherParts.Add("头目(Alpha)");
            if (otherParts.Count > 0)
            {
                gfx.DrawString(string.Join(" | ", otherParts), smallFont, XBrushes.Purple, new XPoint(x, y));
                y += 12;
            }
        }

        // Additional info
        if (_options.IncludeAdditionalInfo)
        {
            gfx.DrawString($"来源: {entry.OriginGame} | 相遇: {entry.MetLocation} Lv.{entry.MetLevel}", smallFont, XBrushes.Gray, new XPoint(x, y));
            y += 12;
            var dateStr = entry.MetDate.HasValue ? entry.MetDate.Value.ToString("yyyy/MM/dd") : "-";
            var fateful = entry.FatefulEncounter ? " | 命中注定" : "";
            gfx.DrawString($"日期: {dateStr} | 亲密度: {entry.Friendship}{fateful}", smallFont, XBrushes.Gray, new XPoint(x, y));
            y += 12;
        }

        // Ribbons with icons
        if (_options.IncludeRibbons && entry.RibbonInfos != null && entry.RibbonInfos.Count > 0)
        {
            var ribbonLabel = $"缎带({entry.RibbonCount}): ";
            gfx.DrawString(ribbonLabel, smallFont, XBrushes.DarkOrange, new XPoint(x, y));
            var labelWidth = gfx.MeasureString(ribbonLabel, smallFont).Width;
            double ribbonX = x + labelWidth;
            double ribbonLineY = y;
            var maxX = x + width;
            foreach (var ribbon in entry.RibbonInfos)
            {
                if (ribbon.Icon != null)
                {
                    try
                    {
                        if (ribbonX + 16 > maxX)
                        {
                            ribbonLineY += 16;
                            ribbonX = x;
                        }
                        using var ms = new MemoryStream();
                        ribbon.Icon.Save(ms, ImageFormat.Png);
                        ms.Seek(0, SeekOrigin.Begin);
                        var ribbonImg = XImage.FromStream(() => ms);
                        gfx.DrawImage(ribbonImg, ribbonX, ribbonLineY - 8, 16, 16);
                        ribbonX += 18;
                    }
                    catch { }
                }
            }
            y = ribbonLineY + 14;
            // Also list ribbon names with wrapping
            var ribbonText = string.Join(", ", entry.Ribbons!);
            y = DrawWrappedText(gfx, ribbonText, smallFont, XBrushes.Gray, x + 20, y, width - 20, 12);
        }

        // Legality
        if (_options.IncludeLegalityReport)
        {
            var legalBrush = entry.IsLegal ? XBrushes.Green : XBrushes.Red;
            var legalText = entry.IsLegal ? "✓ 合法" : "✗ 非法";
            gfx.DrawString($"合法性: {legalText}", smallFont, legalBrush, new XPoint(x, y));
            y += 12;

            // Show full legality report like DOCX does
            if ((_options.VerboseLegalityReport || !entry.IsLegal) && !string.IsNullOrEmpty(entry.LegalityReportVerbose))
            {
                var lines = entry.LegalityReportVerbose.Split('\n');
                foreach (var line in lines)
                {
                    var trimmed = line.Trim();
                    if (!string.IsNullOrWhiteSpace(trimmed))
                    {
                        y = DrawWrappedText(gfx, trimmed, smallFont, XBrushes.Gray, x + 20, y, width - 20, 10);
                    }
                }
            }
        }

        return y;
    }

    private static double DrawWrappedText(XGraphics gfx, string text, XFont font, XBrush brush, double x, double y, double maxWidth, double lineHeight)
    {
        if (string.IsNullOrEmpty(text))
            return y;

        var lineBuilder = new StringBuilder();
        foreach (var ch in text)
        {
            var nextLine = lineBuilder.ToString() + ch;
            if (gfx.MeasureString(nextLine, font).Width > maxWidth && lineBuilder.Length > 0)
            {
                gfx.DrawString(lineBuilder.ToString(), font, brush, new XPoint(x, y));
                y += lineHeight;
                lineBuilder.Clear();
                if (!char.IsWhiteSpace(ch))
                    lineBuilder.Append(ch);
            }
            else
            {
                lineBuilder.Append(ch);
            }
        }

        if (lineBuilder.Length > 0)
        {
            gfx.DrawString(lineBuilder.ToString(), font, brush, new XPoint(x, y));
            y += lineHeight;
        }

        return y;
    }

    /// <summary>
    /// Generates an image-based PDF (legacy method).
    /// 生成基于图片的 PDF（传统方法）。
    /// </summary>
    private void GenerateImagePDF(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
    {
        // First generate a PNG image
        var tempPngPath = Path.Combine(Path.GetDirectoryName(path)!, "_temp_report.png");
        GeneratePNG(entries, tempPngPath, summary);

        try
        {
            var document = new PdfDocument();
            var page = document.AddPage();

            using var img = XImage.FromFile(tempPngPath);
            page.Width = img.PixelWidth;
            page.Height = img.PixelHeight;

            var gfx = XGraphics.FromPdfPage(page);
            gfx.DrawImage(img, 0, 0, page.Width, page.Height);

            document.Save(path);
        }
        finally
        {
            if (File.Exists(tempPngPath))
                File.Delete(tempPngPath);
        }
    }
}
