using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using PKHeX.Core;
using PKHeX.Drawing.PokeSprite;

namespace AutoModPlugins.GUI;

/// <summary>
/// Core logic for generating Pokémon box reports.
/// 宝可梦盒子报告生成器核心逻辑。
/// </summary>
public class BoxReportGenerator
{
    private readonly BoxReportOptions _options;
    private readonly string _outputFolder;
    private readonly GameStrings _strings;
    private string? _assetsFolder;

    /// <summary>
    /// Initializes a new instance of the <see cref="BoxReportGenerator"/> class.
    /// 初始化 <see cref="BoxReportGenerator"/> 类的新实例。
    /// </summary>
    public BoxReportGenerator(BoxReportOptions options, string outputFolder)
    {
        _options = options;
        _outputFolder = outputFolder;
        _strings = GameInfo.GetStrings(GetLanguageCode(options.LanguageId));
    }

    /// <summary>
    /// Generates reports for the given list of Pokémon.
    /// 为给定的宝可梦列表生成报告。
    /// </summary>
    /// <param name="pkList">List of Pokémon to include in the report.</param>
    /// <param name="sav">The save file context.</param>
    /// <returns>Result containing processed count and generated file paths.</returns>
    public BoxReportResult GenerateReport(List<PKM> pkList, SaveFile sav)
    {
        var result = new BoxReportResult();
        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");

        // Create assets folder for sprites if needed
        if (_options.IncludeSprite)
        {
            _assetsFolder = Path.Combine(_outputFolder, $"report_{timestamp}_assets");
            Directory.CreateDirectory(_assetsFolder);
        }

        // Initialize data collector
        var collector = new ReportDataCollector(_options.LanguageId);

        // Generate summary if enabled
        ReportSummary? summary = null;
        if (_options.IncludeSummary)
        {
            summary = collector.GenerateSummary(pkList, sav);
        }

        // Collect report entries with location info
        var entries = new List<PokemonReportEntry>();
        foreach (var pk in pkList)
        {
            var entry = BuildEntry(pk, sav, collector);
            entries.Add(entry);
        }

        result.ProcessedCount = entries.Count;

        // Generate output files based on options
        if (_options.ExportMarkdown)
        {
            var mdPath = Path.Combine(_outputFolder, $"report_{timestamp}.md");
            GenerateMarkdown(entries, mdPath, timestamp, summary);
            result.GeneratedFiles.Add(mdPath);
        }

        if (_options.ExportPNG)
        {
            var pngPath = Path.Combine(_outputFolder, $"report_{timestamp}.png");
            GeneratePNG(entries, pngPath, summary);
            result.GeneratedFiles.Add(pngPath);
        }

        if (_options.ExportPDF)
        {
            var pdfPath = Path.Combine(_outputFolder, $"report_{timestamp}.pdf");
            GeneratePDF(entries, pdfPath, summary);
            result.GeneratedFiles.Add(pdfPath);
        }

        if (_options.ExportDOCX)
        {
            var docxPath = Path.Combine(_outputFolder, $"report_{timestamp}.docx");
            GenerateDOCX(entries, docxPath, summary);
            result.GeneratedFiles.Add(docxPath);
        }

        return result;
    }

    /// <summary>
    /// Builds a report entry for a single Pokémon.
    /// 为单只宝可梦构建报告条目。
    /// </summary>
    private PokemonReportEntry BuildEntry(PKM pk, SaveFile sav, ReportDataCollector collector)
    {
        // Use collector for comprehensive data collection
        var entry = collector.CollectPokemonData(pk, sav);

        // Handle sprite generation
        if (_options.IncludeSprite && _assetsFolder != null)
        {
            try
            {
                var sprite = GetPokemonSprite(pk);
                if (sprite != null)
                {
                    var spritePath = Path.Combine(_assetsFolder, $"{pk.Species}_{pk.PID:X8}.png");
                    sprite.Save(spritePath, ImageFormat.Png);
                    entry.SpritePath = spritePath;
                    entry.SpriteRelativePath = Path.Combine(Path.GetFileName(_assetsFolder), $"{pk.Species}_{pk.PID:X8}.png");
                    entry.SpriteImage = sprite;
                }
            }
            catch
            {
                // Ignore sprite errors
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
    /// Gets the sprite image for a Pokémon.
    /// 获取宝可梦的精灵图片。
    /// </summary>
    private static Bitmap? GetPokemonSprite(PKM pk)
    {
        try
        {
            var formarg = pk is IFormArgument f ? f.FormArgument : 0;
            var shiny = ShinyExtensions.GetType(pk);
            return SpriteUtil.GetSprite(pk.Species, pk.Form, pk.Gender, formarg, pk.SpriteItem, pk.IsEgg, shiny, pk.Context);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Generates a Markdown report.
    /// 生成 Markdown 报告。
    /// </summary>
    private void GenerateMarkdown(List<PokemonReportEntry> entries, string path, string timestamp, ReportSummary? summary)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# 宝可梦盒子报告 (Pokémon Box Report)");
        sb.AppendLine();

        // Summary section
        if (summary != null && _options.IncludeSummary)
        {
            sb.AppendLine("## 存档摘要 (Save Summary)");
            sb.AppendLine();
            sb.AppendLine($"| 项目 | 值 |");
            sb.AppendLine($"|------|-----|");
            sb.AppendLine($"| **训练家** | {summary.TrainerName} |");
            sb.AppendLine($"| **TID/SID** | {summary.TID16} / {summary.SID16} |");
            if (summary.TrainerTID7 > 0)
                sb.AppendLine($"| **完整ID** | {summary.TrainerTID7} / {summary.TrainerSID7} |");
            sb.AppendLine($"| **游戏版本** | {summary.GameVersion} |");
            sb.AppendLine($"| **语言** | {summary.Language} |");
            sb.AppendLine($"| **生成时间** | {summary.GeneratedAt:yyyy-MM-dd HH:mm:ss} |");
            sb.AppendLine();

            sb.AppendLine("### 统计 (Statistics)");
            sb.AppendLine();
            sb.AppendLine($"- **宝可梦总数**: {summary.TotalCount}");
            sb.AppendLine($"  - 公 (♂): {summary.MaleCount}");
            sb.AppendLine($"  - 母 (♀): {summary.FemaleCount}");
            sb.AppendLine($"  - 无性别: {summary.GenderlessCount}");
            sb.AppendLine($"- **闪光 (Shiny)**: {summary.ShinyCount}");
            sb.AppendLine($"- **合法 (Legal)**: {summary.LegalCount}");
            sb.AppendLine($"- **非法 (Illegal)**: {summary.IllegalCount}");
            sb.AppendLine();

            if (summary.OriginGameCounts.Count > 0)
            {
                sb.AppendLine("### 来源版本分布 (Origin Games)");
                sb.AppendLine();
                foreach (var kvp in summary.OriginGameCounts.OrderByDescending(x => x.Value))
                {
                    sb.AppendLine($"- {kvp.Key}: {kvp.Value}");
                }
                sb.AppendLine();
            }

            sb.AppendLine("---");
            sb.AppendLine();
        }
        else
        {
            sb.AppendLine($"生成时间: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"共 {entries.Count} 只宝可梦");
            sb.AppendLine();
            sb.AppendLine("---");
            sb.AppendLine();
        }

        // Individual entries
        foreach (var entry in entries)
        {
            GenerateMarkdownEntry(sb, entry);
        }

        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
    }

    /// <summary>
    /// Generates Markdown content for a single Pokémon entry.
    /// 为单只宝可梦生成 Markdown 内容。
    /// </summary>
    private void GenerateMarkdownEntry(StringBuilder sb, PokemonReportEntry entry)
    {
        // Header with sprite
        if (_options.IncludeSprite && !string.IsNullOrEmpty(entry.SpriteRelativePath))
        {
            sb.AppendLine($"![{entry.SpeciesName}]({entry.SpriteRelativePath.Replace('\\', '/')})");
            sb.AppendLine();
        }

        var shinyMark = entry.IsShiny ? " ★" : "";
        var alphaMark = entry.IsAlpha ? " α" : "";
        var formDisplay = !string.IsNullOrEmpty(entry.FormName) ? $" ({entry.FormName})" : "";
        sb.AppendLine($"## #{entry.Species:D4} {entry.SpeciesName}{formDisplay}{shinyMark}{alphaMark} (Lv.{entry.Level})");

        if (!string.IsNullOrEmpty(entry.Nickname) && entry.Nickname != entry.SpeciesName)
        {
            sb.AppendLine($"**昵称**: {entry.Nickname}");
        }

        // Location info
        if (_options.IncludeLocationInfo && entry.BoxIndex >= 0)
        {
            sb.AppendLine($"**位置**: {entry.BoxName} - 槽位 {entry.SlotIndex + 1}");
        }

        // Type info
        var typeDisplay = !string.IsNullOrEmpty(entry.Type2Name)
            ? $"{entry.Type1Name} / {entry.Type2Name}"
            : entry.Type1Name;
        sb.AppendLine($"**属性**: {typeDisplay}");

        if (_options.IncludeBasicInfo)
        {
            sb.AppendLine();
            sb.AppendLine("### 基础信息");
            sb.AppendLine($"- **PID**: `{entry.PID:X8}`");
            sb.AppendLine($"- **性别**: {entry.Gender}");

            // Nature with mint
            if (entry.HasMintNature)
                sb.AppendLine($"- **性格**: {entry.Nature} → {entry.StatNature} (薄荷修正)");
            else
                sb.AppendLine($"- **性格**: {entry.Nature}");

            sb.AppendLine($"- **特性**: {entry.Ability}");
            if (!string.IsNullOrEmpty(entry.HeldItem))
                sb.AppendLine($"- **携带物**: {entry.HeldItem}");
            sb.AppendLine($"- **精灵球**: {entry.Ball}");

            // Stats table
            sb.AppendLine();
            sb.AppendLine("| 能力 | 种族值 | 个体值 | 努力值 | 实际值 |");
            sb.AppendLine("|------|--------|--------|--------|--------|");
            if (entry.BaseStats != null && entry.ActualStats != null)
            {
                sb.AppendLine($"| HP | {entry.BaseStats.HP} | {entry.IV_HP} | {entry.EV_HP} | {entry.ActualStats.HP} |");
                sb.AppendLine($"| 攻击 | {entry.BaseStats.ATK} | {entry.IV_ATK} | {entry.EV_ATK} | {entry.ActualStats.ATK} |");
                sb.AppendLine($"| 防御 | {entry.BaseStats.DEF} | {entry.IV_DEF} | {entry.EV_DEF} | {entry.ActualStats.DEF} |");
                sb.AppendLine($"| 特攻 | {entry.BaseStats.SPA} | {entry.IV_SPA} | {entry.EV_SPA} | {entry.ActualStats.SPA} |");
                sb.AppendLine($"| 特防 | {entry.BaseStats.SPD} | {entry.IV_SPD} | {entry.EV_SPD} | {entry.ActualStats.SPD} |");
                sb.AppendLine($"| 速度 | {entry.BaseStats.SPE} | {entry.IV_SPE} | {entry.EV_SPE} | {entry.ActualStats.SPE} |");
            }
            else
            {
                sb.AppendLine($"| - | - | {entry.IVs} | {entry.EVs} | - |");
            }

            sb.AppendLine();
            sb.AppendLine($"- **训练家**: {entry.OT} (TID: {entry.TID}, SID: {entry.SID})");
        }

        if (_options.IncludeMoves && entry.Moves != null)
        {
            sb.AppendLine();
            sb.AppendLine("### 招式");
            sb.AppendLine("| # | 招式 | PP |");
            sb.AppendLine("|---|------|-----|");
            for (int i = 0; i < entry.Moves.Length; i++)
            {
                var move = entry.Moves[i];
                if (move.MoveId != 0)
                {
                    var ppUpMark = move.PPUps > 0 ? $" (+{move.PPUps})" : "";
                    sb.AppendLine($"| {i + 1} | {move.Name} | {move.CurrentPP}/{move.MaxPP}{ppUpMark} |");
                }
            }
        }

        // Game-specific info
        if (_options.IncludeGameSpecific)
        {
            var hasGameSpecific = entry.TeraTypeCurrent > 0 || entry.DynamaxLevel > 0 || entry.IsAlpha;
            if (hasGameSpecific)
            {
                sb.AppendLine();
                sb.AppendLine("### 游戏特殊属性");

                // Tera Type (SV)
                if (!string.IsNullOrEmpty(entry.TeraTypeCurrentName))
                {
                    if (entry.HasTeraTypeOverride)
                        sb.AppendLine($"- **太晶属性**: {entry.TeraTypeOriginalName} → {entry.TeraTypeCurrentName}");
                    else
                        sb.AppendLine($"- **太晶属性**: {entry.TeraTypeCurrentName}");
                }

                // Dynamax (SwSh)
                if (entry.DynamaxLevel > 0)
                {
                    sb.AppendLine($"- **极巨化等级**: {entry.DynamaxLevel}");
                    if (entry.CanGigantamax)
                        sb.AppendLine($"- **超极巨化**: 是");
                }

                // Alpha (PLA)
                if (entry.IsAlpha)
                    sb.AppendLine($"- **头目 (Alpha)**: 是");
            }
        }

        // Additional info
        if (_options.IncludeAdditionalInfo)
        {
            sb.AppendLine();
            sb.AppendLine("### 附加信息");
            sb.AppendLine($"- **来源版本**: {entry.OriginGame}");
            if (!string.IsNullOrEmpty(entry.MetLocation))
                sb.AppendLine($"- **相遇地点**: {entry.MetLocation}");
            sb.AppendLine($"- **相遇等级**: Lv.{entry.MetLevel}");
            if (entry.MetDate.HasValue)
                sb.AppendLine($"- **相遇日期**: {entry.MetDate.Value:yyyy/MM/dd}");
            sb.AppendLine($"- **亲密度**: {entry.Friendship}");
            if (entry.FatefulEncounter)
                sb.AppendLine($"- **命中注定**: 是");
        }

        // Ribbons
        if (_options.IncludeRibbons && entry.Ribbons != null && entry.Ribbons.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"### 缎带 ({entry.RibbonCount})");
            sb.AppendLine(string.Join(", ", entry.Ribbons.Take(20)));
            if (entry.Ribbons.Count > 20)
                sb.AppendLine($"... 还有 {entry.Ribbons.Count - 20} 个");
        }

        // Legality
        if (_options.IncludeLegalityReport)
        {
            sb.AppendLine();
            var legalText = entry.IsLegal ? "✅ 合法 (Legal)" : "❌ 非法 (Illegal)";
            sb.AppendLine($"### 合法性: {legalText}");
            if (_options.VerboseLegalityReport || !entry.IsLegal)
            {
                if (!string.IsNullOrEmpty(entry.LegalityReportVerbose))
                {
                    sb.AppendLine("```");
                    sb.AppendLine(entry.LegalityReportVerbose);
                    sb.AppendLine("```");
                }
            }
        }

        sb.AppendLine();
        sb.AppendLine("---");
        sb.AppendLine();
    }

    /// <summary>
    /// Generates a PNG image report.
    /// 生成 PNG 图片报告。
    /// </summary>
    private void GeneratePNG(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
    {
        // Card dimensions
        const int cardWidth = 400;
        const int cardHeight = 200;
        const int spriteSize = 68;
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

        // Title and summary
        using var titleFont = new Font("Microsoft YaHei", 20, FontStyle.Bold);
        using var normalFont = new Font("Microsoft YaHei", 10);
        using var smallFont = new Font("Microsoft YaHei", 8);

        int yPos = 10;
        g.DrawString("宝可梦盒子报告", titleFont, Brushes.Black, 10, yPos);
        yPos += 35;

        if (summary != null && _options.IncludeSummary)
        {
            g.DrawString($"训练家: {summary.TrainerName} | 版本: {summary.GameVersion}", normalFont, Brushes.DarkBlue, 10, yPos);
            yPos += 22;
            g.DrawString($"总数: {summary.TotalCount} | 闪光: {summary.ShinyCount} | 合法: {summary.LegalCount} | 非法: {summary.IllegalCount}", normalFont, Brushes.Gray, 10, yPos);
            yPos += 22;
            g.DrawString($"♂: {summary.MaleCount} | ♀: {summary.FemaleCount} | 无性别: {summary.GenderlessCount}", smallFont, Brushes.Gray, 10, yPos);
            yPos += 20;
            g.DrawString($"生成时间: {summary.GeneratedAt:yyyy-MM-dd HH:mm:ss}", smallFont, Brushes.Gray, 10, yPos);
            yPos += 25;

            // Draw separator line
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

            // Draw card background with slight gradient for shiny
            if (entry.IsShiny)
            {
                using var shinyBrush = new System.Drawing.Drawing2D.LinearGradientBrush(
                    new Rectangle(x, y, cardWidth, cardHeight),
                    Color.FromArgb(255, 255, 240),
                    Color.FromArgb(255, 255, 200),
                    System.Drawing.Drawing2D.LinearGradientMode.Vertical);
                g.FillRectangle(shinyBrush, x + 1, y + 1, cardWidth - 2, cardHeight - 2);
            }

            // Draw card border
            using var pen = new Pen(entry.IsLegal ? Color.LightGray : Color.LightCoral, 1);
            g.DrawRectangle(pen, x, y, cardWidth - 1, cardHeight - 1);

            // Draw sprite
            int spriteX = x + 10;
            int spriteY = y + 10;
            if (_options.IncludeSprite && entry.SpriteImage != null)
            {
                try
                {
                    g.DrawImage(entry.SpriteImage, spriteX, spriteY, spriteSize, spriteSize);
                }
                catch { }
            }

            // Draw info
            int textX = _options.IncludeSprite ? x + spriteSize + 20 : x + 10;
            int textY = y + 10;

            var shinyMark = entry.IsShiny ? " ★" : "";
            var alphaMark = entry.IsAlpha ? " α" : "";
            g.DrawString($"{entry.SpeciesName}{shinyMark}{alphaMark}", normalFont, Brushes.Black, textX, textY);
            textY += 20;
            g.DrawString($"Lv.{entry.Level} {entry.Gender} | {entry.Type1Name}", smallFont, Brushes.DarkGray, textX, textY);
            textY += 16;

            if (_options.IncludeBasicInfo)
            {
                var natureDisplay = entry.HasMintNature ? $"{entry.Nature}→{entry.StatNature}" : entry.Nature;
                g.DrawString($"性格: {natureDisplay}", smallFont, Brushes.Black, textX, textY);
                textY += 14;
                g.DrawString($"特性: {entry.Ability}", smallFont, Brushes.Black, textX, textY);
                textY += 14;
                g.DrawString($"IVs: {entry.IVs}", smallFont, Brushes.Black, textX, textY);
                textY += 14;
                if (!string.IsNullOrEmpty(entry.HeldItem))
                {
                    g.DrawString($"持有: {entry.HeldItem}", smallFont, Brushes.DarkOrange, textX, textY);
                    textY += 14;
                }
            }

            if (_options.IncludeMoves && entry.Moves != null)
            {
                var moveNames = entry.Moves.Where(m => m.MoveId != 0).Select(m => m.Name);
                var movesStr = string.Join(", ", moveNames);
                if (movesStr.Length > 35) movesStr = movesStr[..32] + "...";
                g.DrawString($"招式: {movesStr}", smallFont, Brushes.Black, textX, textY);
                textY += 14;
            }

            // Game-specific icons
            if (_options.IncludeGameSpecific && !string.IsNullOrEmpty(entry.TeraTypeCurrentName))
            {
                g.DrawString($"太晶: {entry.TeraTypeCurrentName}", smallFont, Brushes.Purple, textX, textY);
                textY += 14;
            }

            if (_options.IncludeLegalityReport)
            {
                var legalBrush = entry.IsLegal ? Brushes.Green : Brushes.Red;
                var legalText = entry.IsLegal ? "✓ 合法" : "✗ 非法";
                g.DrawString(legalText, smallFont, legalBrush, textX, textY);
            }
        }

        bitmap.Save(path, ImageFormat.Png);
    }

    /// <summary>
    /// Generates a PDF report.
    /// 生成 PDF 报告。
    /// </summary>
    /// <remarks>
    /// This implementation uses a simplified approach without external PDF libraries.
    /// It generates a PNG image and embeds it in a minimal PDF wrapper.
    /// For production use with complex layouts, consider using a library like iTextSharp or PdfSharp.
    /// </remarks>
    private void GeneratePDF(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
    {
        // First generate a PNG image
        var tempPngPath = Path.Combine(Path.GetDirectoryName(path)!, "_temp_report.png");
        GeneratePNG(entries, tempPngPath, summary);

        try
        {
            // Create a minimal PDF with the image
            using var img = Image.FromFile(tempPngPath);
            var pdf = CreateSimplePdfWithImage(img);
            File.WriteAllBytes(path, pdf);
        }
        finally
        {
            // Clean up temp file
            if (File.Exists(tempPngPath))
                File.Delete(tempPngPath);
        }
    }

    /// <summary>
    /// Creates a simple PDF containing an image.
    /// 创建一个包含图片的简单PDF。
    /// </summary>
    private static byte[] CreateSimplePdfWithImage(Image img)
    {
        using var ms = new MemoryStream();

        int width = img.Width;
        int height = img.Height;

        // Convert image to JPEG for PDF embedding
        using var jpegMs = new MemoryStream();
        img.Save(jpegMs, ImageFormat.Jpeg);
        var jpegData = jpegMs.ToArray();

        // Build PDF content
        var sb = new StringBuilder();
        sb.AppendLine("%PDF-1.4");

        // Catalog
        sb.AppendLine("1 0 obj");
        sb.AppendLine("<< /Type /Catalog /Pages 2 0 R >>");
        sb.AppendLine("endobj");

        // Pages
        sb.AppendLine("2 0 obj");
        sb.AppendLine("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        sb.AppendLine("endobj");

        // Page
        sb.AppendLine("3 0 obj");
        sb.AppendLine($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {width} {height}] /Resources << /XObject << /Im0 4 0 R >> >> /Contents 5 0 R >>");
        sb.AppendLine("endobj");

        // Content stream
        var contentStr = $"q {width} 0 0 {height} 0 0 cm /Im0 Do Q";
        sb.AppendLine("5 0 obj");
        sb.AppendLine($"<< /Length {contentStr.Length} >>");
        sb.AppendLine("stream");
        sb.AppendLine(contentStr);
        sb.AppendLine("endstream");
        sb.AppendLine("endobj");

        // Write header and objects
        var headerBytes = Encoding.ASCII.GetBytes(sb.ToString());
        ms.Write(headerBytes, 0, headerBytes.Length);

        // Image XObject (binary data)
        long obj4Start = ms.Position;
        var obj4Header = $"4 0 obj\n<< /Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {jpegData.Length} >>\nstream\n";
        var obj4HeaderBytes = Encoding.ASCII.GetBytes(obj4Header);
        ms.Write(obj4HeaderBytes, 0, obj4HeaderBytes.Length);
        ms.Write(jpegData, 0, jpegData.Length);
        var endStream = Encoding.ASCII.GetBytes("\nendstream\nendobj\n");
        ms.Write(endStream, 0, endStream.Length);

        // Trailer (simplified)
        long xrefStart = ms.Position;
        var trailer = $"xref\n0 6\ntrailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{xrefStart}\n%%EOF";
        var trailerBytes = Encoding.ASCII.GetBytes(trailer);
        ms.Write(trailerBytes, 0, trailerBytes.Length);

        return ms.ToArray();
    }

    /// <summary>
    /// Generates a DOCX document report using Open XML format.
    /// 使用 Open XML 格式生成 DOCX 文档报告。
    /// </summary>
    private void GenerateDOCX(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
    {
        // Generate DOCX using Open XML structure
        // DOCX is a ZIP file containing XML files
        using var ms = new MemoryStream();
        using (var archive = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            // [Content_Types].xml
            var contentTypesEntry = archive.CreateEntry("[Content_Types].xml");
            using (var writer = new StreamWriter(contentTypesEntry.Open()))
            {
                writer.Write(GetDocxContentTypes());
            }

            // _rels/.rels
            var relsEntry = archive.CreateEntry("_rels/.rels");
            using (var writer = new StreamWriter(relsEntry.Open()))
            {
                writer.Write(GetDocxRels());
            }

            // word/_rels/document.xml.rels
            var docRelsEntry = archive.CreateEntry("word/_rels/document.xml.rels");
            using (var writer = new StreamWriter(docRelsEntry.Open()))
            {
                writer.Write(GetDocxDocumentRels());
            }

            // word/document.xml - Main content
            var documentEntry = archive.CreateEntry("word/document.xml");
            using (var writer = new StreamWriter(documentEntry.Open(), Encoding.UTF8))
            {
                writer.Write(GenerateDocxContent(entries, summary));
            }

            // word/styles.xml
            var stylesEntry = archive.CreateEntry("word/styles.xml");
            using (var writer = new StreamWriter(stylesEntry.Open()))
            {
                writer.Write(GetDocxStyles());
            }
        }

        ms.Seek(0, SeekOrigin.Begin);
        File.WriteAllBytes(path, ms.ToArray());
    }

    private static string GetDocxContentTypes()
    {
        return """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                <Default Extension="xml" ContentType="application/xml"/>
                <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
                <Override PartName="/word/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"/>
            </Types>
            """;
    }

    private static string GetDocxRels()
    {
        return """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
            </Relationships>
            """;
    }

    private static string GetDocxDocumentRels()
    {
        return """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
            </Relationships>
            """;
    }

    private static string GetDocxStyles()
    {
        return """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                <w:style w:type="paragraph" w:styleId="Title">
                    <w:name w:val="Title"/>
                    <w:rPr><w:b/><w:sz w:val="48"/></w:rPr>
                </w:style>
                <w:style w:type="paragraph" w:styleId="Heading1">
                    <w:name w:val="Heading 1"/>
                    <w:rPr><w:b/><w:sz w:val="32"/></w:rPr>
                </w:style>
                <w:style w:type="paragraph" w:styleId="Heading2">
                    <w:name w:val="Heading 2"/>
                    <w:rPr><w:b/><w:sz w:val="28"/></w:rPr>
                </w:style>
            </w:styles>
            """;
    }

    private string GenerateDocxContent(List<PokemonReportEntry> entries, ReportSummary? summary)
    {
        var sb = new StringBuilder();
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine("""<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">""");
        sb.AppendLine("<w:body>");

        // Title
        sb.AppendLine(CreateDocxParagraph("宝可梦盒子报告 (Pokémon Box Report)", true, 48));

        // Summary
        if (summary != null && _options.IncludeSummary)
        {
            sb.AppendLine(CreateDocxParagraph("存档摘要", true, 32));
            sb.AppendLine(CreateDocxParagraph($"训练家: {summary.TrainerName}"));
            sb.AppendLine(CreateDocxParagraph($"TID/SID: {summary.TID16} / {summary.SID16}"));
            if (summary.TrainerTID7 > 0)
                sb.AppendLine(CreateDocxParagraph($"完整ID: {summary.TrainerTID7} / {summary.TrainerSID7}"));
            sb.AppendLine(CreateDocxParagraph($"游戏版本: {summary.GameVersion}"));
            sb.AppendLine(CreateDocxParagraph($"生成时间: {summary.GeneratedAt:yyyy-MM-dd HH:mm:ss}"));
            sb.AppendLine(CreateDocxParagraph(""));
            sb.AppendLine(CreateDocxParagraph($"宝可梦总数: {summary.TotalCount}"));
            sb.AppendLine(CreateDocxParagraph($"  ♂: {summary.MaleCount} | ♀: {summary.FemaleCount} | 无性别: {summary.GenderlessCount}"));
            sb.AppendLine(CreateDocxParagraph($"闪光: {summary.ShinyCount} | 合法: {summary.LegalCount} | 非法: {summary.IllegalCount}"));
            sb.AppendLine(CreateDocxParagraph(""));

            if (summary.OriginGameCounts.Count > 0)
            {
                sb.AppendLine(CreateDocxParagraph("来源版本分布:", true, 24));
                foreach (var kvp in summary.OriginGameCounts.OrderByDescending(x => x.Value))
                {
                    sb.AppendLine(CreateDocxParagraph($"  {kvp.Key}: {kvp.Value}"));
                }
            }
            sb.AppendLine(CreateDocxParagraph("─────────────────────────────────────"));
        }

        // Individual entries
        foreach (var entry in entries)
        {
            GenerateDocxEntry(sb, entry);
        }

        sb.AppendLine("</w:body>");
        sb.AppendLine("</w:document>");
        return sb.ToString();
    }

    private void GenerateDocxEntry(StringBuilder sb, PokemonReportEntry entry)
    {
        var shinyMark = entry.IsShiny ? " ★" : "";
        var alphaMark = entry.IsAlpha ? " α" : "";
        var formDisplay = !string.IsNullOrEmpty(entry.FormName) ? $" ({entry.FormName})" : "";

        sb.AppendLine(CreateDocxParagraph($"#{entry.Species:D4} {entry.SpeciesName}{formDisplay}{shinyMark}{alphaMark} (Lv.{entry.Level})", true, 28));

        if (!string.IsNullOrEmpty(entry.Nickname) && entry.Nickname != entry.SpeciesName)
            sb.AppendLine(CreateDocxParagraph($"昵称: {entry.Nickname}"));

        if (_options.IncludeLocationInfo && entry.BoxIndex >= 0)
            sb.AppendLine(CreateDocxParagraph($"位置: {entry.BoxName} - 槽位 {entry.SlotIndex + 1}"));

        var typeDisplay = !string.IsNullOrEmpty(entry.Type2Name)
            ? $"{entry.Type1Name} / {entry.Type2Name}"
            : entry.Type1Name;
        sb.AppendLine(CreateDocxParagraph($"属性: {typeDisplay}"));

        if (_options.IncludeBasicInfo)
        {
            sb.AppendLine(CreateDocxParagraph("基础信息", true, 24));
            sb.AppendLine(CreateDocxParagraph($"PID: {entry.PID:X8} | 性别: {entry.Gender}"));

            if (entry.HasMintNature)
                sb.AppendLine(CreateDocxParagraph($"性格: {entry.Nature} → {entry.StatNature} (薄荷修正)"));
            else
                sb.AppendLine(CreateDocxParagraph($"性格: {entry.Nature}"));

            sb.AppendLine(CreateDocxParagraph($"特性: {entry.Ability}"));
            if (!string.IsNullOrEmpty(entry.HeldItem))
                sb.AppendLine(CreateDocxParagraph($"携带物: {entry.HeldItem}"));
            sb.AppendLine(CreateDocxParagraph($"精灵球: {entry.Ball}"));

            if (entry.BaseStats != null && entry.ActualStats != null)
            {
                sb.AppendLine(CreateDocxParagraph("能力值 (种族/个体/努力/实际):"));
                sb.AppendLine(CreateDocxParagraph($"  HP: {entry.BaseStats.HP}/{entry.IV_HP}/{entry.EV_HP}/{entry.ActualStats.HP}"));
                sb.AppendLine(CreateDocxParagraph($"  攻击: {entry.BaseStats.ATK}/{entry.IV_ATK}/{entry.EV_ATK}/{entry.ActualStats.ATK}"));
                sb.AppendLine(CreateDocxParagraph($"  防御: {entry.BaseStats.DEF}/{entry.IV_DEF}/{entry.EV_DEF}/{entry.ActualStats.DEF}"));
                sb.AppendLine(CreateDocxParagraph($"  特攻: {entry.BaseStats.SPA}/{entry.IV_SPA}/{entry.EV_SPA}/{entry.ActualStats.SPA}"));
                sb.AppendLine(CreateDocxParagraph($"  特防: {entry.BaseStats.SPD}/{entry.IV_SPD}/{entry.EV_SPD}/{entry.ActualStats.SPD}"));
                sb.AppendLine(CreateDocxParagraph($"  速度: {entry.BaseStats.SPE}/{entry.IV_SPE}/{entry.EV_SPE}/{entry.ActualStats.SPE}"));
            }

            sb.AppendLine(CreateDocxParagraph($"训练家: {entry.OT} (TID: {entry.TID}, SID: {entry.SID})"));
        }

        if (_options.IncludeMoves && entry.Moves != null)
        {
            sb.AppendLine(CreateDocxParagraph("招式", true, 24));
            for (int i = 0; i < entry.Moves.Length; i++)
            {
                var move = entry.Moves[i];
                if (move.MoveId != 0)
                {
                    var ppUpMark = move.PPUps > 0 ? $" (+{move.PPUps})" : "";
                    sb.AppendLine(CreateDocxParagraph($"  {i + 1}. {move.Name} - PP: {move.CurrentPP}/{move.MaxPP}{ppUpMark}"));
                }
            }
        }

        if (_options.IncludeGameSpecific)
        {
            var hasGameSpecific = !string.IsNullOrEmpty(entry.TeraTypeCurrentName) || entry.DynamaxLevel > 0 || entry.IsAlpha;
            if (hasGameSpecific)
            {
                sb.AppendLine(CreateDocxParagraph("游戏特殊属性", true, 24));
                if (!string.IsNullOrEmpty(entry.TeraTypeCurrentName))
                {
                    if (entry.HasTeraTypeOverride)
                        sb.AppendLine(CreateDocxParagraph($"太晶属性: {entry.TeraTypeOriginalName} → {entry.TeraTypeCurrentName}"));
                    else
                        sb.AppendLine(CreateDocxParagraph($"太晶属性: {entry.TeraTypeCurrentName}"));
                }
                if (entry.DynamaxLevel > 0)
                {
                    sb.AppendLine(CreateDocxParagraph($"极巨化等级: {entry.DynamaxLevel}"));
                    if (entry.CanGigantamax)
                        sb.AppendLine(CreateDocxParagraph("超极巨化: 是"));
                }
                if (entry.IsAlpha)
                    sb.AppendLine(CreateDocxParagraph("头目 (Alpha): 是"));
            }
        }

        if (_options.IncludeAdditionalInfo)
        {
            sb.AppendLine(CreateDocxParagraph("附加信息", true, 24));
            sb.AppendLine(CreateDocxParagraph($"来源版本: {entry.OriginGame}"));
            if (!string.IsNullOrEmpty(entry.MetLocation))
                sb.AppendLine(CreateDocxParagraph($"相遇地点: {entry.MetLocation}"));
            sb.AppendLine(CreateDocxParagraph($"相遇等级: Lv.{entry.MetLevel}"));
            if (entry.MetDate.HasValue)
                sb.AppendLine(CreateDocxParagraph($"相遇日期: {entry.MetDate.Value:yyyy/MM/dd}"));
            sb.AppendLine(CreateDocxParagraph($"亲密度: {entry.Friendship}"));
            if (entry.FatefulEncounter)
                sb.AppendLine(CreateDocxParagraph("命中注定: 是"));
        }

        if (_options.IncludeRibbons && entry.Ribbons != null && entry.Ribbons.Count > 0)
        {
            sb.AppendLine(CreateDocxParagraph($"缎带 ({entry.RibbonCount})", true, 24));
            sb.AppendLine(CreateDocxParagraph(string.Join(", ", entry.Ribbons.Take(20))));
            if (entry.Ribbons.Count > 20)
                sb.AppendLine(CreateDocxParagraph($"... 还有 {entry.Ribbons.Count - 20} 个"));
        }

        if (_options.IncludeLegalityReport)
        {
            var legalText = entry.IsLegal ? "✅ 合法 (Legal)" : "❌ 非法 (Illegal)";
            sb.AppendLine(CreateDocxParagraph($"合法性: {legalText}", true, 24));
            if (_options.VerboseLegalityReport || !entry.IsLegal)
            {
                if (!string.IsNullOrEmpty(entry.LegalityReportVerbose))
                    sb.AppendLine(CreateDocxParagraph(entry.LegalityReportVerbose));
            }
        }

        sb.AppendLine(CreateDocxParagraph("─────────────────────────────────────"));
    }

    private static string CreateDocxParagraph(string text, bool bold = false, int fontSize = 22)
    {
        var escapedText = System.Security.SecurityElement.Escape(text);
        var boldTag = bold ? "<w:b/>" : "";
        return $"""
            <w:p>
                <w:pPr><w:rPr>{boldTag}<w:sz w:val="{fontSize}"/></w:rPr></w:pPr>
                <w:r><w:rPr>{boldTag}<w:sz w:val="{fontSize}"/></w:rPr><w:t xml:space="preserve">{escapedText}</w:t></w:r>
            </w:p>
            """;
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
            _ => "en"
        };
    }
}

/// <summary>
/// Report entry for a single Pokémon.
/// 单只宝可梦的报告条目。
/// </summary>
public class PokemonReportEntry
{
    // Basic identification
    /// <summary>Species ID / 种类ID</summary>
    public ushort Species { get; set; }

    /// <summary>Form ID / 形态ID</summary>
    public byte Form { get; set; }

    /// <summary>Species name / 种类名称</summary>
    public string SpeciesName { get; set; } = "";

    /// <summary>Form name / 形态名称</summary>
    public string FormName { get; set; } = "";

    /// <summary>Nickname / 昵称</summary>
    public string Nickname { get; set; } = "";

    /// <summary>Level / 等级</summary>
    public int Level { get; set; }

    /// <summary>Is shiny / 是否闪光</summary>
    public bool IsShiny { get; set; }

    /// <summary>Is egg / 是否是蛋</summary>
    public bool IsEgg { get; set; }

    /// <summary>Personality ID / 个性值</summary>
    public uint PID { get; set; }

    /// <summary>Encryption Constant / 加密常数</summary>
    public uint EncryptionConstant { get; set; }

    // Location info
    /// <summary>Box index (-1 if not in box) / 盒子索引</summary>
    public int BoxIndex { get; set; } = -1;

    /// <summary>Slot index (-1 if not in box) / 槽位索引</summary>
    public int SlotIndex { get; set; } = -1;

    /// <summary>Box name / 盒子名称</summary>
    public string BoxName { get; set; } = "";

    // Stats and nature
    /// <summary>Nature name / 性格名称</summary>
    public string Nature { get; set; } = "";

    /// <summary>Stat nature name (after mint) / 能力性格名称(薄荷后)</summary>
    public string StatNature { get; set; } = "";

    /// <summary>Has mint nature override / 是否有薄荷修正</summary>
    public bool HasMintNature { get; set; }

    /// <summary>Ability name / 特性名称</summary>
    public string Ability { get; set; } = "";

    /// <summary>Ability number (1, 2, or H) / 特性编号</summary>
    public int AbilityNumber { get; set; }

    /// <summary>Gender symbol / 性别符号</summary>
    public string Gender { get; set; } = "-";

    /// <summary>Gender value (0=M, 1=F, 2=Genderless) / 性别值</summary>
    public byte GenderValue { get; set; }

    // IVs
    public int IV_HP { get; set; }
    public int IV_ATK { get; set; }
    public int IV_DEF { get; set; }
    public int IV_SPA { get; set; }
    public int IV_SPD { get; set; }
    public int IV_SPE { get; set; }
    /// <summary>Individual Values string / 个体值字符串</summary>
    public string IVs { get; set; } = "";

    // EVs
    public int EV_HP { get; set; }
    public int EV_ATK { get; set; }
    public int EV_DEF { get; set; }
    public int EV_SPA { get; set; }
    public int EV_SPD { get; set; }
    public int EV_SPE { get; set; }
    /// <summary>Effort Values string / 努力值字符串</summary>
    public string EVs { get; set; } = "";

    // Base stats
    /// <summary>Base stat values / 种族值</summary>
    public StatSet? BaseStats { get; set; }

    /// <summary>Base stat total / 种族值总和</summary>
    public int BST { get; set; }

    // Actual stats
    /// <summary>Actual stat values / 能力值</summary>
    public StatSet? ActualStats { get; set; }

    // Types
    /// <summary>Primary type ID / 主属性ID</summary>
    public int Type1 { get; set; }

    /// <summary>Secondary type ID / 副属性ID</summary>
    public int Type2 { get; set; }

    /// <summary>Primary type name / 主属性名称</summary>
    public string Type1Name { get; set; } = "";

    /// <summary>Secondary type name / 副属性名称</summary>
    public string Type2Name { get; set; } = "";

    // OT Info
    /// <summary>Original Trainer name / 初训家名称</summary>
    public string OT { get; set; } = "";

    /// <summary>Trainer ID / 表ID</summary>
    public ushort TID { get; set; }

    /// <summary>Secret ID / 里ID</summary>
    public ushort SID { get; set; }

    // Met info
    /// <summary>Met level / 相遇等级</summary>
    public int MetLevel { get; set; }

    /// <summary>Met location name / 相遇地点</summary>
    public string MetLocation { get; set; } = "";

    /// <summary>Egg location name / 孵化地点</summary>
    public string EggLocation { get; set; } = "";

    /// <summary>Met date / 相遇日期</summary>
    public DateOnly? MetDate { get; set; }

    /// <summary>Origin game name / 来源版本名称</summary>
    public string OriginGame { get; set; } = "";

    /// <summary>Origin game version / 来源版本</summary>
    public GameVersion OriginGameEnum { get; set; }

    // Items
    /// <summary>Held item name / 携带道具名称</summary>
    public string HeldItem { get; set; } = "";

    /// <summary>Held item ID / 携带道具ID</summary>
    public int HeldItemId { get; set; }

    /// <summary>Ball name / 精灵球名称</summary>
    public string Ball { get; set; } = "";

    /// <summary>Ball ID / 精灵球ID</summary>
    public int BallId { get; set; }

    // Friendship
    /// <summary>Current friendship / 当前亲密度</summary>
    public int Friendship { get; set; }

    /// <summary>Original trainer friendship / 原训练家亲密度</summary>
    public int OriginalTrainerFriendship { get; set; }

    /// <summary>Fateful encounter / 命中注定</summary>
    public bool FatefulEncounter { get; set; }

    // Language
    /// <summary>Language ID / 语言ID</summary>
    public int LanguageId { get; set; }

    /// <summary>Language name / 语言名称</summary>
    public string LanguageName { get; set; } = "";

    // Moves
    /// <summary>Move info array / 招式信息数组</summary>
    public MoveInfo[]? Moves { get; set; }

    /// <summary>Relearn move names / 回忆招式名称</summary>
    public string[]? RelearnMoves { get; set; }

    // Game-specific
    /// <summary>Original Tera type (SV) / 原始太晶属性</summary>
    public byte TeraTypeOriginal { get; set; }

    /// <summary>Current Tera type (SV) / 当前太晶属性</summary>
    public byte TeraTypeCurrent { get; set; }

    /// <summary>Original Tera type name / 原始太晶属性名称</summary>
    public string TeraTypeOriginalName { get; set; } = "";

    /// <summary>Current Tera type name / 当前太晶属性名称</summary>
    public string TeraTypeCurrentName { get; set; } = "";

    /// <summary>Has Tera type override / 是否有太晶属性修正</summary>
    public bool HasTeraTypeOverride { get; set; }

    /// <summary>Dynamax level (SwSh) / 极巨化等级</summary>
    public byte DynamaxLevel { get; set; }

    /// <summary>Can Gigantamax (SwSh) / 是否能超极巨化</summary>
    public bool CanGigantamax { get; set; }

    /// <summary>Is Alpha (PLA) / 是否是头目</summary>
    public bool IsAlpha { get; set; }

    /// <summary>Scale value (SV) / 大小值</summary>
    public byte Scale { get; set; }

    /// <summary>Height scalar / 身高比例</summary>
    public byte HeightScalar { get; set; }

    /// <summary>Weight scalar / 体重比例</summary>
    public byte WeightScalar { get; set; }

    /// <summary>Affection (Gen 6-7) / 友好度</summary>
    public int Affection { get; set; }

    /// <summary>Contest stats / 华丽大赛属性</summary>
    public ContestStatSet? ContestStats { get; set; }

    /// <summary>Markings string / 标记字符串</summary>
    public string Markings { get; set; } = "";

    // Ribbons
    /// <summary>Ribbon names / 缎带名称列表</summary>
    public List<string>? Ribbons { get; set; }

    /// <summary>Ribbon count / 缎带数量</summary>
    public int RibbonCount { get; set; }

    // Legality
    /// <summary>Is legal / 是否合法</summary>
    public bool IsLegal { get; set; }

    /// <summary>Simple legality report / 简约合法性报告</summary>
    public string LegalityReportSimple { get; set; } = "";

    /// <summary>Verbose legality report / 详细合法性报告</summary>
    public string LegalityReportVerbose { get; set; } = "";

    /// <summary>Legality report text (legacy) / 合法性报告文本</summary>
    public string LegalityReport { get; set; } = "";

    // Sprites
    /// <summary>Sprite file path / 精灵图片路径</summary>
    public string SpritePath { get; set; } = "";

    /// <summary>Sprite relative path for Markdown / Markdown用相对路径</summary>
    public string SpriteRelativePath { get; set; } = "";

    /// <summary>Sprite image in memory / 内存中的精灵图片</summary>
    public Bitmap? SpriteImage { get; set; }
}
