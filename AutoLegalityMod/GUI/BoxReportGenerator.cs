using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;
using PKHeX.Core;
using PKHeX.Drawing.Misc;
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

            // Save held item icon
            if (entry.HeldItemIcon != null && entry.HeldItemId > 0)
            {
                try
                {
                    var itemPath = Path.Combine(_assetsFolder, $"item_{entry.HeldItemId}.png");
                    if (!File.Exists(itemPath))
                        entry.HeldItemIcon.Save(itemPath, ImageFormat.Png);
                    entry.HeldItemIconPath = Path.Combine(Path.GetFileName(_assetsFolder), $"item_{entry.HeldItemId}.png");
                }
                catch { }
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
                            var ribbonPath = Path.Combine(_assetsFolder, $"ribbon_{ribbon.Index}.png");
                            if (!File.Exists(ribbonPath))
                                ribbon.Icon.Save(ribbonPath, ImageFormat.Png);
                            ribbon.IconPath = Path.Combine(Path.GetFileName(_assetsFolder), $"ribbon_{ribbon.Index}.png");
                        }
                        catch { }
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
            sb.AppendLine($"| **训练家** | {summary.TrainerName} ({summary.TrainerGender}) |");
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
            sb.AppendLine($"- **PID**: `{entry.PID:X8}` | **EC**: `{entry.EncryptionConstant:X8}`");
            sb.AppendLine($"- **性别**: {entry.Gender}");

            // Nature with mint
            if (entry.HasMintNature)
                sb.AppendLine($"- **性格**: {entry.Nature} → {entry.StatNature} (薄荷修正)");
            else
                sb.AppendLine($"- **性格**: {entry.Nature}");

            sb.AppendLine($"- **特性**: {entry.Ability}");
            if (!string.IsNullOrEmpty(entry.HeldItem))
            {
                if (!string.IsNullOrEmpty(entry.HeldItemIconPath))
                    sb.AppendLine($"- **携带物**: ![item]({entry.HeldItemIconPath.Replace('\\', '/')}) {entry.HeldItem}");
                else
                    sb.AppendLine($"- **携带物**: {entry.HeldItem}");
            }
            sb.AppendLine($"- **精灵球**: {entry.Ball}");

            // Stats - separate lines format
            sb.AppendLine();
            sb.AppendLine("**能力值** (HP/攻击/防御/特攻/特防/速度):");
            if (entry.BaseStats != null && entry.ActualStats != null)
            {
                sb.AppendLine($"- **种族值**: {entry.BaseStats.HP} / {entry.BaseStats.ATK} / {entry.BaseStats.DEF} / {entry.BaseStats.SPA} / {entry.BaseStats.SPD} / {entry.BaseStats.SPE} (总计: {entry.BST})");
                sb.AppendLine($"- **个体值**: {entry.IV_HP} / {entry.IV_ATK} / {entry.IV_DEF} / {entry.IV_SPA} / {entry.IV_SPD} / {entry.IV_SPE}");
                sb.AppendLine($"- **努力值**: {entry.EV_HP} / {entry.EV_ATK} / {entry.EV_DEF} / {entry.EV_SPA} / {entry.EV_SPD} / {entry.EV_SPE}");
                sb.AppendLine($"- **实际值**: {entry.ActualStats.HP} / {entry.ActualStats.ATK} / {entry.ActualStats.DEF} / {entry.ActualStats.SPA} / {entry.ActualStats.SPD} / {entry.ActualStats.SPE}");
            }
            else
            {
                sb.AppendLine($"- **个体值**: {entry.IVs}");
                sb.AppendLine($"- **努力值**: {entry.EVs}");
            }

            sb.AppendLine();
            sb.AppendLine($"- **训练家**: {entry.OT} ({entry.OriginalTrainerGender}) (TID: {entry.TID}, SID: {entry.SID})");
            if (entry.HomeTracker > 0)
                sb.AppendLine($"- **HOME追踪码**: {entry.HomeTracker}");
        }

        if (_options.IncludeMoves && entry.Moves != null)
        {
            sb.AppendLine();
            sb.AppendLine("### 招式");
            sb.AppendLine("| # | 招式 | 属性 | PP |");
            sb.AppendLine("|---|------|------|-----|");
            for (int i = 0; i < entry.Moves.Length; i++)
            {
                var move = entry.Moves[i];
                if (move.MoveId != 0)
                {
                    var ppUpMark = move.PPUps > 0 ? $" (+{move.PPUps})" : "";
                    var typeName = !string.IsNullOrEmpty(move.TypeName) ? move.TypeName : "-";
                    sb.AppendLine($"| {i + 1} | {move.Name} | {typeName} | {move.CurrentPP}/{move.MaxPP}{ppUpMark} |");
                }
            }
        }

        // Relearn moves
        if (_options.IncludeRelearnMoves && entry.RelearnMoves != null)
        {
            var validRelearns = entry.RelearnMoves.Where(m => m != "-" && !string.IsNullOrEmpty(m)).ToList();
            if (validRelearns.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("### 回忆技能");
                sb.AppendLine(string.Join(", ", validRelearns));
            }
        }

        // Game-specific info
        if (_options.IncludeGameSpecific)
        {
            var hasGameSpecific = entry.TeraTypeCurrent > 0 || entry.DynamaxLevel > 0 || entry.IsAlpha || entry.Scale > 0 || entry.HeightScalar > 0 || entry.WeightScalar > 0;
            if (hasGameSpecific)
            {
                sb.AppendLine();
                sb.AppendLine("### 游戏特殊属性");

                // Size/Scale info
                if (entry.Scale > 0)
                    sb.AppendLine($"- **体型 (Scale)**: {entry.Scale}");
                else if (entry.HeightScalar > 0 || entry.WeightScalar > 0)
                    sb.AppendLine($"- **身高/体重标量**: {entry.HeightScalar} / {entry.WeightScalar}");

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
        if (_options.IncludeRibbons && entry.RibbonInfos != null && entry.RibbonInfos.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"### 缎带 ({entry.RibbonCount})");
            // Display ribbon icons if paths available
            var ribbonIcons = entry.RibbonInfos
                .Where(r => !string.IsNullOrEmpty(r.IconPath))
                .Select(r => $"![{r.Name}]({r.IconPath!.Replace('\\', '/')})");
            if (ribbonIcons.Any())
                sb.AppendLine(string.Join(" ", ribbonIcons));
            // Also list names
            sb.AppendLine(string.Join(", ", entry.Ribbons!));
        }


        // Legality
        if (_options.IncludeLegalityReport)
        {
            sb.AppendLine();
            var legalText = entry.IsLegal ? "✓ 合法 (Legal)" : "✗ 非法 (Illegal)";
            sb.AppendLine($"### 合法性: {legalText}");
            if (_options.VerboseLegalityReport || !entry.IsLegal)
            {
                // Show detailed legality report
                if (!string.IsNullOrEmpty(entry.LegalityReportVerbose))
                {
                    sb.AppendLine();
                    sb.AppendLine("<details>");
                    sb.AppendLine("<summary>点击展开详细报告 / Click to expand details</summary>");
                    sb.AppendLine();
                    sb.AppendLine("```");
                    // Format the legality report for better readability
                    var lines = entry.LegalityReportVerbose.Split('\n');
                    foreach (var line in lines)
                    {
                        var trimmed = line.Trim();
                        if (!string.IsNullOrEmpty(trimmed))
                        {
                            sb.AppendLine(trimmed);
                        }
                    }
                    sb.AppendLine("```");
                    sb.AppendLine();
                    sb.AppendLine("</details>");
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

    /// <summary>
    /// Generates a PDF report.
    /// 生成 PDF 报告。
    /// </summary>
    private void GeneratePDF(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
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
            var natureText = entry.HasMintNature ? $"性格: {entry.Nature} → {entry.StatNature} (薄荷)" : $"性格: {entry.Nature}";
            gfx.DrawString($"{natureText} | 特性: {entry.Ability}", smallFont, XBrushes.Black, new XPoint(x, y));
            y += 12;

            // Items with ball icon
            double itemX = x;
            if (!string.IsNullOrEmpty(entry.HeldItem))
            {
                gfx.DrawString("携带: ", smallFont, XBrushes.Black, new XPoint(itemX, y));
                itemX += gfx.MeasureString("携带: ", smallFont).Width;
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

            gfx.DrawString($"训练家: {entry.OT} ({entry.OriginalTrainerGender}) (TID: {entry.TID}, SID: {entry.SID})", smallFont, XBrushes.Black, new XPoint(x, y));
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

    /// <summary>
    /// Generates a DOCX document report using Open XML format.
    /// 使用 Open XML 格式生成 DOCX 文档报告。
    /// </summary>
    private void GenerateDOCX(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
    {
        // Collect images for embedding - sprites, type icons, ball icons, item icons, ribbon icons, move type icons
        var images = new Dictionary<string, byte[]>();

        foreach (var entry in entries)
        {
            // Sprite
            if (_options.IncludeSprite && entry.SpriteImage != null)
            {
                try
                {
                    using var ms = new MemoryStream();
                    entry.SpriteImage.Save(ms, ImageFormat.Png);
                    images[$"sprite_{entry.Species}_{entry.PID:X8}"] = ms.ToArray();
                }
                catch { }
            }

            // Type icons
            if (entry.Type1Icon != null)
            {
                try
                {
                    using var ms = new MemoryStream();
                    entry.Type1Icon.Save(ms, ImageFormat.Png);
                    images[$"type1_{entry.Species}_{entry.PID:X8}"] = ms.ToArray();
                }
                catch { }
            }
            if (entry.Type2Icon != null)
            {
                try
                {
                    using var ms = new MemoryStream();
                    entry.Type2Icon.Save(ms, ImageFormat.Png);
                    images[$"type2_{entry.Species}_{entry.PID:X8}"] = ms.ToArray();
                }
                catch { }
            }

            // Ball icon
            if (entry.BallIcon != null)
            {
                try
                {
                    using var ms = new MemoryStream();
                    entry.BallIcon.Save(ms, ImageFormat.Png);
                    images[$"ball_{entry.Species}_{entry.PID:X8}"] = ms.ToArray();
                }
                catch { }
            }

            // Held item icon
            if (entry.HeldItemIcon != null)
            {
                try
                {
                    using var ms = new MemoryStream();
                    entry.HeldItemIcon.Save(ms, ImageFormat.Png);
                    images[$"item_{entry.Species}_{entry.PID:X8}"] = ms.ToArray();
                }
                catch { }
            }

            // Move type icons
            if (_options.IncludeMoves && entry.Moves != null)
            {
                for (int i = 0; i < entry.Moves.Length; i++)
                {
                    var move = entry.Moves[i];
                    if (move.MoveId != 0 && move.TypeIcon != null)
                    {
                        try
                        {
                            using var ms = new MemoryStream();
                            move.TypeIcon.Save(ms, ImageFormat.Png);
                            images[$"movetype_{entry.Species}_{entry.PID:X8}_{i}"] = ms.ToArray();
                        }
                        catch { }
                    }
                }
            }

            // Ribbon icons
            if (_options.IncludeRibbons && entry.RibbonInfos != null)
            {
                int ribbonIdx = 0;
                foreach (var ribbon in entry.RibbonInfos)
                {
                    if (ribbon.Icon != null)
                    {
                        try
                        {
                            using var ms = new MemoryStream();
                            ribbon.Icon.Save(ms, ImageFormat.Png);
                            images[$"ribbon_{entry.Species}_{entry.PID:X8}_{ribbonIdx}"] = ms.ToArray();
                            ribbonIdx++;
                        }
                        catch { }
                    }
                }
            }

            // Tera type icons (SV)
            if (_options.IncludeGameSpecific)
            {
                if (entry.TeraTypeOriginalIcon != null)
                {
                    try
                    {
                        using var ms = new MemoryStream();
                        entry.TeraTypeOriginalIcon.Save(ms, ImageFormat.Png);
                        images[$"tera_orig_{entry.Species}_{entry.PID:X8}"] = ms.ToArray();
                    }
                    catch { }
                }
                if (entry.TeraTypeCurrentIcon != null)
                {
                    try
                    {
                        using var ms = new MemoryStream();
                        entry.TeraTypeCurrentIcon.Save(ms, ImageFormat.Png);
                        images[$"tera_curr_{entry.Species}_{entry.PID:X8}"] = ms.ToArray();
                    }
                    catch { }
                }
            }
        }

        // Generate DOCX using Open XML structure
        // DOCX is a ZIP file containing XML files
        using var ms2 = new MemoryStream();
        using (var archive = new System.IO.Compression.ZipArchive(ms2, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            // [Content_Types].xml
            var contentTypesEntry = archive.CreateEntry("[Content_Types].xml");
            using (var writer = new StreamWriter(contentTypesEntry.Open()))
            {
                writer.Write(GetDocxContentTypes(images.Count > 0));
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
                writer.Write(GetDocxDocumentRels(images));
            }

            // Add images to word/media/
            int imgIndex = 1;
            foreach (var kvp in images)
            {
                var imgEntry = archive.CreateEntry($"word/media/image{imgIndex}.png");
                using var imgStream = imgEntry.Open();
                imgStream.Write(kvp.Value, 0, kvp.Value.Length);
                imgIndex++;
            }

            // word/document.xml - Main content
            var documentEntry = archive.CreateEntry("word/document.xml");
            using (var writer = new StreamWriter(documentEntry.Open(), Encoding.UTF8))
            {
                writer.Write(GenerateDocxContent(entries, summary, images));
            }

            // word/styles.xml
            var stylesEntry = archive.CreateEntry("word/styles.xml");
            using (var writer = new StreamWriter(stylesEntry.Open()))
            {
                writer.Write(GetDocxStyles());
            }
        }

        ms2.Seek(0, SeekOrigin.Begin);
        File.WriteAllBytes(path, ms2.ToArray());
    }

    private static string GetDocxContentTypes(bool hasImages)
    {
        var sb = new StringBuilder();
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""");
        sb.AppendLine("""    <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        sb.AppendLine("""    <Default Extension="xml" ContentType="application/xml"/>""");
        if (hasImages)
            sb.AppendLine("""    <Default Extension="png" ContentType="image/png"/>""");
        sb.AppendLine("""    <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>""");
        sb.AppendLine("""    <Override PartName="/word/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"/>""");
        sb.AppendLine("""</Types>""");
        return sb.ToString();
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

    private static string GetDocxDocumentRels(Dictionary<string, byte[]> images)
    {
        var sb = new StringBuilder();
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine("""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
        sb.AppendLine("""    <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>""");

        int imgIndex = 1;
        // Use OrderBy to match the order in GenerateDocxContent
        foreach (var kvp in images.OrderBy(x => x.Key))
        {
            sb.AppendLine($"""    <Relationship Id="rId{imgIndex + 10}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image" Target="media/image{imgIndex}.png"/>""");
            imgIndex++;
        }

        sb.AppendLine("""</Relationships>""");
        return sb.ToString();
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

    private string GenerateDocxContent(List<PokemonReportEntry> entries, ReportSummary? summary, Dictionary<string, byte[]> images)
    {
        // Build image ID mapping
        var imageIds = new Dictionary<string, int>();
        int imgIndex = 1;
        foreach (var kvp in images)
        {
            imageIds[kvp.Key] = imgIndex + 10; // rId11, rId12, etc.
            imgIndex++;
        }

        var sb = new StringBuilder();
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine("""<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" xmlns:wp="http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:pic="http://schemas.openxmlformats.org/drawingml/2006/picture">""");
        sb.AppendLine("<w:body>");

        // Title
        sb.AppendLine(CreateDocxParagraph("宝可梦盒子报告 (Pokémon Box Report)", true, 48));

        // Summary
        if (summary != null && _options.IncludeSummary)
        {
            sb.AppendLine(CreateDocxParagraph("存档摘要", true, 32));
            sb.AppendLine(CreateDocxParagraph($"训练家: {summary.TrainerName} ({summary.TrainerGender})"));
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
            GenerateDocxEntry(sb, entry, imageIds);
        }

        sb.AppendLine("</w:body>");
        sb.AppendLine("</w:document>");
        return sb.ToString();
    }

    private void GenerateDocxEntry(StringBuilder sb, PokemonReportEntry entry, Dictionary<string, int> imageIds)
    {
        var shinyMark = entry.IsShiny ? " ★" : "";
        var alphaMark = entry.IsAlpha ? " α" : "";
        var formDisplay = !string.IsNullOrEmpty(entry.FormName) ? $" ({entry.FormName})" : "";

        // Add sprite image if available (56x56 is a good size for DOCX)
        var spriteKey = $"sprite_{entry.Species}_{entry.PID:X8}";
        if (_options.IncludeSprite && imageIds.TryGetValue(spriteKey, out var spriteRId))
        {
            sb.AppendLine(CreateDocxImageParagraph(spriteRId, 56, 56));
        }

        sb.AppendLine(CreateDocxParagraph($"#{entry.Species:D4} {entry.SpeciesName}{formDisplay}{shinyMark}{alphaMark} (Lv.{entry.Level})", true, 28));

        if (!string.IsNullOrEmpty(entry.Nickname) && entry.Nickname != entry.SpeciesName)
            sb.AppendLine(CreateDocxParagraph($"昵称: {entry.Nickname}"));

        if (_options.IncludeLocationInfo && entry.BoxIndex >= 0)
            sb.AppendLine(CreateDocxParagraph($"位置: {entry.BoxName} - 槽位 {entry.SlotIndex + 1}"));

        // Type with icons (type icons are typically 32x16 aspect ratio)
        sb.Append("<w:p><w:r><w:t xml:space=\"preserve\">属性: </w:t></w:r>");
        var type1Key = $"type1_{entry.Species}_{entry.PID:X8}";
        if (imageIds.TryGetValue(type1Key, out var type1RId))
        {
            sb.Append(CreateDocxInlineImage(type1RId, 36, 16));
        }
        sb.Append($"<w:r><w:t xml:space=\"preserve\"> {entry.Type1Name}</w:t></w:r>");
        if (!string.IsNullOrEmpty(entry.Type2Name))
        {
            var type2Key = $"type2_{entry.Species}_{entry.PID:X8}";
            if (imageIds.TryGetValue(type2Key, out var type2RId))
            {
                sb.Append($"<w:r><w:t xml:space=\"preserve\"> / </w:t></w:r>");
                sb.Append(CreateDocxInlineImage(type2RId, 36, 16));
            }
            sb.Append($"<w:r><w:t xml:space=\"preserve\"> {entry.Type2Name}</w:t></w:r>");
        }
        sb.AppendLine("</w:p>");

        if (_options.IncludeBasicInfo)
        {
            sb.AppendLine(CreateDocxParagraph("基础信息", true, 24));
            sb.AppendLine(CreateDocxParagraph($"PID: {entry.PID:X8} | EC: {entry.EncryptionConstant:X8} | 性别: {entry.Gender}"));

            if (entry.HasMintNature)
                sb.AppendLine(CreateDocxParagraph($"性格: {entry.Nature} → {entry.StatNature} (薄荷修正)"));
            else
                sb.AppendLine(CreateDocxParagraph($"性格: {entry.Nature}"));

            sb.AppendLine(CreateDocxParagraph($"特性: {entry.Ability}"));

            // Held item with icon (20x20 for cleaner inline display)
            if (!string.IsNullOrEmpty(entry.HeldItem))
            {
                sb.Append("<w:p><w:r><w:t xml:space=\"preserve\">携带物: </w:t></w:r>");
                var itemKey = $"item_{entry.Species}_{entry.PID:X8}";
                if (imageIds.TryGetValue(itemKey, out var itemRId))
                {
                    sb.Append(CreateDocxInlineImage(itemRId, 20, 20));
                }
                sb.Append($"<w:r><w:t xml:space=\"preserve\"> {entry.HeldItem}</w:t></w:r></w:p>");
            }

            // Ball with icon (20x20 for cleaner inline display)
            sb.Append("<w:p><w:r><w:t xml:space=\"preserve\">精灵球: </w:t></w:r>");
            var ballKey = $"ball_{entry.Species}_{entry.PID:X8}";
            if (imageIds.TryGetValue(ballKey, out var ballRId))
            {
                sb.Append(CreateDocxInlineImage(ballRId, 20, 20));
            }
            sb.Append($"<w:r><w:t xml:space=\"preserve\"> {entry.Ball}</w:t></w:r></w:p>");

            // Stats - separate lines format
            if (entry.BaseStats != null && entry.ActualStats != null)
            {
                sb.AppendLine(CreateDocxParagraph("能力值 (HP/攻击/防御/特攻/特防/速度):"));
                sb.AppendLine(CreateDocxParagraph($"  种族值: {entry.BaseStats.HP}/{entry.BaseStats.ATK}/{entry.BaseStats.DEF}/{entry.BaseStats.SPA}/{entry.BaseStats.SPD}/{entry.BaseStats.SPE} (总计:{entry.BST})"));
                sb.AppendLine(CreateDocxParagraph($"  个体值: {entry.IV_HP}/{entry.IV_ATK}/{entry.IV_DEF}/{entry.IV_SPA}/{entry.IV_SPD}/{entry.IV_SPE}"));
                sb.AppendLine(CreateDocxParagraph($"  努力值: {entry.EV_HP}/{entry.EV_ATK}/{entry.EV_DEF}/{entry.EV_SPA}/{entry.EV_SPD}/{entry.EV_SPE}"));
                sb.AppendLine(CreateDocxParagraph($"  实际值: {entry.ActualStats.HP}/{entry.ActualStats.ATK}/{entry.ActualStats.DEF}/{entry.ActualStats.SPA}/{entry.ActualStats.SPD}/{entry.ActualStats.SPE}"));
            }

            sb.AppendLine(CreateDocxParagraph($"训练家: {entry.OT} ({entry.OriginalTrainerGender}) (TID: {entry.TID}, SID: {entry.SID})"));
            if (entry.HomeTracker > 0)
                sb.AppendLine(CreateDocxParagraph($"HOME追踪码: {entry.HomeTracker}"));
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
                    // Build move line with type icon
                    sb.Append($"<w:p><w:r><w:t xml:space=\"preserve\">  {i + 1}. </w:t></w:r>");
                    // Add move type icon if available
                    var moveTypeKey = $"movetype_{entry.Species}_{entry.PID:X8}_{i}";
                    if (imageIds.TryGetValue(moveTypeKey, out var moveTypeRId))
                    {
                        sb.Append(CreateDocxInlineImage(moveTypeRId, 18, 12));
                    }
                    sb.Append($"<w:r><w:t xml:space=\"preserve\"> {move.Name} [{move.TypeName}] - PP: {move.CurrentPP}/{move.MaxPP}{ppUpMark}</w:t></w:r></w:p>");
                }
            }
        }

        // Relearn moves
        if (_options.IncludeRelearnMoves && entry.RelearnMoves != null)
        {
            var validRelearns = entry.RelearnMoves.Where(m => m != "-" && !string.IsNullOrEmpty(m)).ToList();
            if (validRelearns.Count > 0)
            {
                sb.AppendLine(CreateDocxParagraph("回忆技能", true, 24));
                sb.AppendLine(CreateDocxParagraph(string.Join(", ", validRelearns)));
            }
        }

        if (_options.IncludeGameSpecific)
        {
            var hasGameSpecific = !string.IsNullOrEmpty(entry.TeraTypeCurrentName) || entry.DynamaxLevel > 0 || entry.IsAlpha || entry.Scale > 0 || entry.HeightScalar > 0 || entry.WeightScalar > 0;
            if (hasGameSpecific)
            {
                sb.AppendLine(CreateDocxParagraph("游戏特殊属性", true, 24));

                // Size/Scale info
                if (entry.Scale > 0)
                    sb.AppendLine(CreateDocxParagraph($"体型 (Scale): {entry.Scale}"));
                else if (entry.HeightScalar > 0 || entry.WeightScalar > 0)
                    sb.AppendLine(CreateDocxParagraph($"身高/体重: {entry.HeightScalar} / {entry.WeightScalar}"));

                // Tera type with icons (SV)
                if (!string.IsNullOrEmpty(entry.TeraTypeCurrentName))
                {
                    sb.Append("<w:p><w:r><w:t xml:space=\"preserve\">太晶属性: </w:t></w:r>");
                    var teraOrigKey = $"tera_orig_{entry.Species}_{entry.PID:X8}";
                    var teraCurrKey = $"tera_curr_{entry.Species}_{entry.PID:X8}";
                    if (entry.HasTeraTypeOverride)
                    {
                        if (imageIds.TryGetValue(teraOrigKey, out var teraOrigId))
                            sb.Append(CreateDocxInlineImage(teraOrigId, 32, 14));
                        sb.Append($"<w:r><w:t xml:space=\"preserve\"> {entry.TeraTypeOriginalName} → </w:t></w:r>");
                    }
                    if (imageIds.TryGetValue(teraCurrKey, out var teraCurrId))
                        sb.Append(CreateDocxInlineImage(teraCurrId, 32, 14));
                    sb.Append($"<w:r><w:t xml:space=\"preserve\"> {entry.TeraTypeCurrentName}</w:t></w:r></w:p>");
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

        if (_options.IncludeRibbons && entry.RibbonInfos != null && entry.RibbonInfos.Count > 0)
        {
            sb.AppendLine(CreateDocxParagraph($"缎带 ({entry.RibbonCount})", true, 24));
            // Add ribbon icons in a row (18x18 for inline display)
            sb.Append("<w:p>");
            int ribbonIdx = 0;
            foreach (var ribbon in entry.RibbonInfos)
            {
                var ribbonKey = $"ribbon_{entry.Species}_{entry.PID:X8}_{ribbonIdx}";
                if (imageIds.TryGetValue(ribbonKey, out var ribbonRId))
                {
                    sb.Append(CreateDocxInlineImage(ribbonRId, 18, 18));
                }
                ribbonIdx++;
            }
            sb.AppendLine("</w:p>");
            // List ribbon names
            sb.AppendLine(CreateDocxParagraph(string.Join(", ", entry.Ribbons!)));
        }

        if (_options.IncludeLegalityReport)
        {
            var legalText = entry.IsLegal ? "✓ 合法 (Legal)" : "✗ 非法 (Illegal)";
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

    private static string CreateDocxImageParagraph(int rId, int widthPx, int heightPx)
    {
        // EMUs: 1 inch = 914400 EMUs, 1 pixel ≈ 9525 EMUs at 96 DPI
        long widthEmu = widthPx * 9525;
        long heightEmu = heightPx * 9525;

        return $"""
            <w:p>
                <w:r>
                    <w:drawing>
                        <wp:inline distT="0" distB="0" distL="0" distR="0">
                            <wp:extent cx="{widthEmu}" cy="{heightEmu}"/>
                            <wp:docPr id="{rId}" name="Picture {rId}"/>
                            <a:graphic xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
                                <a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/picture">
                                    <pic:pic xmlns:pic="http://schemas.openxmlformats.org/drawingml/2006/picture">
                                        <pic:nvPicPr>
                                            <pic:cNvPr id="{rId}" name="sprite.png"/>
                                            <pic:cNvPicPr/>
                                        </pic:nvPicPr>
                                        <pic:blipFill>
                                            <a:blip r:embed="rId{rId}"/>
                                            <a:stretch><a:fillRect/></a:stretch>
                                        </pic:blipFill>
                                        <pic:spPr>
                                            <a:xfrm>
                                                <a:off x="0" y="0"/>
                                                <a:ext cx="{widthEmu}" cy="{heightEmu}"/>
                                            </a:xfrm>
                                            <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                                        </pic:spPr>
                                    </pic:pic>
                                </a:graphicData>
                            </a:graphic>
                        </wp:inline>
                    </w:drawing>
                </w:r>
            </w:p>
            """;
    }

    /// <summary>
    /// Creates an inline image element for embedding within a paragraph.
    /// 创建内联图片元素用于嵌入段落中。
    /// </summary>
    private static string CreateDocxInlineImage(int rId, int widthPx, int heightPx)
    {
        long widthEmu = widthPx * 9525;
        long heightEmu = heightPx * 9525;

        return $"""
            <w:r>
                <w:drawing>
                    <wp:inline distT="0" distB="0" distL="0" distR="0">
                        <wp:extent cx="{widthEmu}" cy="{heightEmu}"/>
                        <wp:docPr id="{rId}" name="Icon {rId}"/>
                        <a:graphic xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
                            <a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/picture">
                                <pic:pic xmlns:pic="http://schemas.openxmlformats.org/drawingml/2006/picture">
                                    <pic:nvPicPr>
                                        <pic:cNvPr id="{rId}" name="icon.png"/>
                                        <pic:cNvPicPr/>
                                    </pic:nvPicPr>
                                    <pic:blipFill>
                                        <a:blip r:embed="rId{rId}"/>
                                        <a:stretch><a:fillRect/></a:stretch>
                                    </pic:blipFill>
                                    <pic:spPr>
                                        <a:xfrm>
                                            <a:off x="0" y="0"/>
                                            <a:ext cx="{widthEmu}" cy="{heightEmu}"/>
                                        </a:xfrm>
                                        <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                                    </pic:spPr>
                                </pic:pic>
                            </a:graphicData>
                        </a:graphic>
                    </wp:inline>
                </w:drawing>
            </w:r>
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
/// Font resolver for CJK (Chinese/Japanese/Korean) character support in PDF.
/// PDF 中日韩字符支持的字体解析器。
/// </summary>
internal class CjkFontResolver : PdfSharpCore.Fonts.IFontResolver
{
    private static readonly Dictionary<string, byte[]?> _fontCache = [];
    private static readonly object _cacheLock = new();
    private static string? _defaultFontPath;

    public string DefaultFontName => "SimHei";

    public byte[]? GetFont(string faceName)
    {
        var normalizedName = faceName.ToLowerInvariant().Trim();

        lock (_cacheLock)
        {
            if (_fontCache.TryGetValue(normalizedName, out var cachedFont))
                return cachedFont;
        }

        var fontData = LoadFontData(normalizedName);

        lock (_cacheLock)
        {
            _fontCache[normalizedName] = fontData;
        }

        return fontData;
    }

    private static byte[]? LoadFontData(string faceName)
    {
        var fontsPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

        // Try to find the default font first (a TTF file that works reliably)
        if (_defaultFontPath == null)
        {
            // Find a suitable TTF font (not TTC) for CJK support
            string[] ttfFonts = ["simhei.ttf", "msyh.ttf", "simsun.ttf", "simkai.ttf", "arial.ttf"];
            foreach (var font in ttfFonts)
            {
                var path = Path.Combine(fontsPath, font);
                if (File.Exists(path))
                {
                    _defaultFontPath = path;
                    break;
                }
            }
            // If no TTF found, try TTC with extraction
            if (_defaultFontPath == null)
            {
                var msyhPath = Path.Combine(fontsPath, "msyh.ttc");
                if (File.Exists(msyhPath))
                    _defaultFontPath = msyhPath;
            }
        }

        // Direct font file mapping - prefer TTF files
        var fontFile = faceName switch
        {
            var n when n.Contains("simhei") || n.Contains("黑体") => "simhei.ttf",
            var n when n.Contains("simsun") || n.Contains("宋体") => "simsun.ttf",
            var n when n.Contains("simkai") || n.Contains("楷体") => "simkai.ttf",
            var n when n.Contains("simfang") || n.Contains("仿宋") => "simfang.ttf",
            var n when n.Contains("microsoft yahei") || n.Contains("微软雅黑") => "msyh.ttf",
            var n when n.Contains("arial") => "arial.ttf",
            _ => null
        };

        if (fontFile != null)
        {
            var fullPath = Path.Combine(fontsPath, fontFile);
            if (File.Exists(fullPath))
            {
                try
                {
                    var data = File.ReadAllBytes(fullPath);
                    // If it's a TTC file, try to extract
                    if (fullPath.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase))
                    {
                        var extracted = ExtractFontFromTtc(data, 0);
                        if (extracted != null && extracted.Length > 0)
                            return extracted;
                    }
                    return data;
                }
                catch { }
            }
        }

        // Try TTC version if TTF not found
        var ttcFile = fontFile?.Replace(".ttf", ".ttc");
        if (ttcFile != null)
        {
            var ttcPath = Path.Combine(fontsPath, ttcFile);
            if (File.Exists(ttcPath))
            {
                try
                {
                    var ttcData = File.ReadAllBytes(ttcPath);
                    var extracted = ExtractFontFromTtc(ttcData, 0);
                    if (extracted != null)
                        return extracted;
                }
                catch { }
            }
        }

        // Use default font as fallback
        if (_defaultFontPath != null && File.Exists(_defaultFontPath))
        {
            try
            {
                var data = File.ReadAllBytes(_defaultFontPath);
                if (_defaultFontPath.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase))
                    return ExtractFontFromTtc(data, 0) ?? data;
                return data;
            }
            catch { }
        }

        return null;
    }

    /// <summary>
    /// Extracts a font from a TTC file by index.
    /// 从 TTC 文件中按索引提取字体。
    /// </summary>
    private static byte[]? ExtractFontFromTtc(byte[] ttcData, int fontIndex)
    {
        try
        {
            if (ttcData.Length < 16)
                return null;

            // Verify TTC header
            if (ttcData[0] != 't' || ttcData[1] != 't' || ttcData[2] != 'c' || ttcData[3] != 'f')
                return ttcData; // Not a TTC file

            // Read number of fonts
            int numFonts = (ttcData[8] << 24) | (ttcData[9] << 16) | (ttcData[10] << 8) | ttcData[11];
            if (fontIndex >= numFonts || fontIndex < 0)
                return null;

            // Read font offset
            int offsetPos = 12 + fontIndex * 4;
            if (offsetPos + 4 > ttcData.Length)
                return null;

            int fontOffset = (ttcData[offsetPos] << 24) | (ttcData[offsetPos + 1] << 16) |
                             (ttcData[offsetPos + 2] << 8) | ttcData[offsetPos + 3];

            if (fontOffset >= ttcData.Length)
                return null;

            // Read number of tables
            if (fontOffset + 6 > ttcData.Length)
                return null;

            int numTables = (ttcData[fontOffset + 4] << 8) | ttcData[fontOffset + 5];
            if (numTables <= 0 || numTables > 100)
                return null;

            // Find the end of all table data
            int headerLen = 12 + numTables * 16;
            int maxEnd = 0;

            for (int i = 0; i < numTables; i++)
            {
                int recordOffset = fontOffset + 12 + i * 16;
                if (recordOffset + 16 > ttcData.Length)
                    return null;

                int tableOffset = (ttcData[recordOffset + 8] << 24) | (ttcData[recordOffset + 9] << 16) |
                                  (ttcData[recordOffset + 10] << 8) | ttcData[recordOffset + 11];
                int tableLen = (ttcData[recordOffset + 12] << 24) | (ttcData[recordOffset + 13] << 16) |
                               (ttcData[recordOffset + 14] << 8) | ttcData[recordOffset + 15];

                // Align to 4-byte boundary
                int alignedLen = (tableLen + 3) & ~3;
                int tableEnd = tableOffset + alignedLen;
                if (tableEnd > maxEnd)
                    maxEnd = tableEnd;
            }

            // Create standalone TTF
            int dataSize = maxEnd;
            var result = new byte[dataSize];

            // Copy header
            Array.Copy(ttcData, fontOffset, result, 0, headerLen);

            // Copy all tables and adjust offsets
            for (int i = 0; i < numTables; i++)
            {
                int recordOffset = 12 + i * 16;
                int origRecordOffset = fontOffset + 12 + i * 16;

                int tableOffset = (ttcData[origRecordOffset + 8] << 24) | (ttcData[origRecordOffset + 9] << 16) |
                                  (ttcData[origRecordOffset + 10] << 8) | ttcData[origRecordOffset + 11];
                int tableLen = (ttcData[origRecordOffset + 12] << 24) | (ttcData[origRecordOffset + 13] << 16) |
                               (ttcData[origRecordOffset + 14] << 8) | ttcData[origRecordOffset + 15];

                // Copy table data
                if (tableOffset + tableLen <= ttcData.Length && tableOffset < result.Length)
                {
                    int copyLen = Math.Min(tableLen, result.Length - tableOffset);
                    if (copyLen > 0)
                        Array.Copy(ttcData, tableOffset, result, tableOffset, copyLen);
                }
            }

            return result;
        }
        catch
        {
            return null;
        }
    }

    public PdfSharpCore.Fonts.FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic)
    {
        // Always return the default font for CJK text
        var faceName = familyName.Trim();
        if (isBold && !faceName.Contains("Bold", StringComparison.OrdinalIgnoreCase))
            faceName += " Bold";
        if (isItalic && !faceName.Contains("Italic", StringComparison.OrdinalIgnoreCase))
            faceName += " Italic";

        return new PdfSharpCore.Fonts.FontResolverInfo(faceName);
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

    /// <summary>Original Trainer Gender symbol / 初训家性别符号</summary>
    public string OriginalTrainerGender { get; set; } = "-";

    /// <summary>HOME Tracker ID / HOME追踪码</summary>
    public ulong HomeTracker { get; set; }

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

    /// <summary>Relative path to held item icon / 携带道具图标相对路径</summary>
    public string? HeldItemIconPath { get; set; }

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

    /// <summary>Original Tera type icon / 原始太晶属性图标</summary>
    public Bitmap? TeraTypeOriginalIcon { get; set; }

    /// <summary>Current Tera type icon / 当前太晶属性图标</summary>
    public Bitmap? TeraTypeCurrentIcon { get; set; }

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

    /// <summary>Ribbon detailed info list / 缎带详细信息列表</summary>
    public List<RibbonInfo>? RibbonInfos { get; set; }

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

    // Sprites and Icons
    /// <summary>Sprite file path / 精灵图片路径</summary>
    public string SpritePath { get; set; } = "";

    /// <summary>Sprite relative path for Markdown / Markdown用相对路径</summary>
    public string SpriteRelativePath { get; set; } = "";

    /// <summary>Sprite image in memory / 内存中的精灵图片</summary>
    public Bitmap? SpriteImage { get; set; }

    /// <summary>Type 1 icon image / 主属性图标</summary>
    public Bitmap? Type1Icon { get; set; }

    /// <summary>Type 2 icon image / 副属性图标</summary>
    public Bitmap? Type2Icon { get; set; }

    /// <summary>Ball icon image / 精灵球图标</summary>
    public Bitmap? BallIcon { get; set; }

    /// <summary>Held item icon image / 持有物图标</summary>
    public Bitmap? HeldItemIcon { get; set; }

    /// <summary>Alpha icon image / 头目图标</summary>
    public Bitmap? AlphaIcon { get; set; }
}
