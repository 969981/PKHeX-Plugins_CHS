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

        // Collect report entries
        var entries = new List<PokemonReportEntry>();
        foreach (var pk in pkList)
        {
            var entry = BuildEntry(pk);
            entries.Add(entry);
        }

        result.ProcessedCount = entries.Count;

        // Generate output files based on options
        if (_options.ExportMarkdown)
        {
            var mdPath = Path.Combine(_outputFolder, $"report_{timestamp}.md");
            GenerateMarkdown(entries, mdPath, timestamp);
            result.GeneratedFiles.Add(mdPath);
        }

        if (_options.ExportPNG)
        {
            var pngPath = Path.Combine(_outputFolder, $"report_{timestamp}.png");
            GeneratePNG(entries, pngPath);
            result.GeneratedFiles.Add(pngPath);
        }

        if (_options.ExportPDF)
        {
            var pdfPath = Path.Combine(_outputFolder, $"report_{timestamp}.pdf");
            GeneratePDF(entries, pdfPath);
            result.GeneratedFiles.Add(pdfPath);
        }

        return result;
    }

    /// <summary>
    /// Builds a report entry for a single Pokémon.
    /// 为单只宝可梦构建报告条目。
    /// </summary>
    private PokemonReportEntry BuildEntry(PKM pk)
    {
        var entry = new PokemonReportEntry
        {
            Species = pk.Species,
            SpeciesName = SpeciesName.GetSpeciesName(pk.Species, _options.LanguageId),
            Nickname = pk.Nickname,
            Level = pk.CurrentLevel,
            IsShiny = pk.IsShiny
        };

        if (_options.IncludeBasicInfo)
        {
            entry.PID = pk.PID;
            entry.Nature = _strings.natures[(int)pk.Nature];
            entry.Ability = pk.Ability < _strings.abilitylist.Length ? _strings.abilitylist[pk.Ability] : $"Ability {pk.Ability}";
            entry.Gender = pk.Gender switch { 0 => "♂", 1 => "♀", _ => "-" };

            // IVs and EVs
            entry.IVs = $"{pk.IV_HP}/{pk.IV_ATK}/{pk.IV_DEF}/{pk.IV_SPA}/{pk.IV_SPD}/{pk.IV_SPE}";
            entry.EVs = $"{pk.EV_HP}/{pk.EV_ATK}/{pk.EV_DEF}/{pk.EV_SPA}/{pk.EV_SPD}/{pk.EV_SPE}";

            // OT Info
            entry.OT = pk.OriginalTrainerName;
            entry.TID = pk.TID16;
            entry.SID = pk.SID16;
        }

        if (_options.IncludeMoves)
        {
            entry.Moves =
            [
                GetMoveName(pk.Move1),
                GetMoveName(pk.Move2),
                GetMoveName(pk.Move3),
                GetMoveName(pk.Move4)
            ];
            entry.MovePP = [pk.Move1_PP, pk.Move2_PP, pk.Move3_PP, pk.Move4_PP];
        }

        if (_options.IncludeLegalityReport)
        {
            var la = new LegalityAnalysis(pk);
            entry.IsLegal = la.Valid;
            entry.LegalityReport = la.Report(GetLanguageCode(_options.LanguageId), verbose: true);
        }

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
    private void GenerateMarkdown(List<PokemonReportEntry> entries, string path, string timestamp)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# 宝可梦盒子报告 (Pokémon Box Report)");
        sb.AppendLine();
        sb.AppendLine($"生成时间: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"共 {entries.Count} 只宝可梦");
        sb.AppendLine();
        sb.AppendLine("---");
        sb.AppendLine();

        foreach (var entry in entries)
        {
            // Header with sprite
            if (_options.IncludeSprite && !string.IsNullOrEmpty(entry.SpriteRelativePath))
            {
                sb.AppendLine($"![{entry.SpeciesName}]({entry.SpriteRelativePath.Replace('\\', '/')})");
                sb.AppendLine();
            }

            var shinyMark = entry.IsShiny ? " ★" : "";
            sb.AppendLine($"## {entry.SpeciesName}{shinyMark} (Lv.{entry.Level})");

            if (!string.IsNullOrEmpty(entry.Nickname) && entry.Nickname != entry.SpeciesName)
            {
                sb.AppendLine($"**昵称**: {entry.Nickname}");
            }

            if (_options.IncludeBasicInfo)
            {
                sb.AppendLine();
                sb.AppendLine("### 基础信息");
                sb.AppendLine($"- **PID**: `{entry.PID:X8}`");
                sb.AppendLine($"- **性别**: {entry.Gender}");
                sb.AppendLine($"- **性格**: {entry.Nature}");
                sb.AppendLine($"- **特性**: {entry.Ability}");
                sb.AppendLine($"- **个体值 (IVs)**: {entry.IVs}");
                sb.AppendLine($"- **努力值 (EVs)**: {entry.EVs}");
                sb.AppendLine($"- **训练家**: {entry.OT} (TID: {entry.TID}, SID: {entry.SID})");
            }

            if (_options.IncludeMoves && entry.Moves != null)
            {
                sb.AppendLine();
                sb.AppendLine("### 招式");
                for (int i = 0; i < entry.Moves.Length; i++)
                {
                    if (entry.Moves[i] != "-")
                    {
                        sb.AppendLine($"- {entry.Moves[i]} (PP: {entry.MovePP?[i]})");
                    }
                }
            }

            if (_options.IncludeLegalityReport)
            {
                sb.AppendLine();
                var legalText = entry.IsLegal ? "✅ 合法 (Legal)" : "❌ 非法 (Illegal)";
                sb.AppendLine($"### 合法性: {legalText}");
                if (!entry.IsLegal && !string.IsNullOrEmpty(entry.LegalityReport))
                {
                    sb.AppendLine("```");
                    sb.AppendLine(entry.LegalityReport);
                    sb.AppendLine("```");
                }
            }

            sb.AppendLine();
            sb.AppendLine("---");
            sb.AppendLine();
        }

        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
    }

    /// <summary>
    /// Generates a PNG image report.
    /// 生成 PNG 图片报告。
    /// </summary>
    private void GeneratePNG(List<PokemonReportEntry> entries, string path)
    {
        // Card dimensions
        const int cardWidth = 400;
        const int cardHeight = 180;
        const int spriteSize = 68;
        const int columns = 3;
        int rows = (entries.Count + columns - 1) / columns;

        int totalWidth = cardWidth * columns;
        int totalHeight = cardHeight * rows + 60; // Extra space for header

        using var bitmap = new Bitmap(totalWidth, totalHeight);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.White);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        // Title
        using var titleFont = new Font("Microsoft YaHei", 20, FontStyle.Bold);
        using var normalFont = new Font("Microsoft YaHei", 10);
        using var smallFont = new Font("Microsoft YaHei", 8);
        g.DrawString("宝可梦盒子报告", titleFont, Brushes.Black, 10, 10);
        g.DrawString($"共 {entries.Count} 只宝可梦 - {DateTime.Now:yyyy-MM-dd HH:mm:ss}", normalFont, Brushes.Gray, 10, 40);

        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            int col = i % columns;
            int row = i / columns;
            int x = col * cardWidth;
            int y = 60 + row * cardHeight;

            // Draw card border
            using var pen = new Pen(Color.LightGray, 1);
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
            g.DrawString($"{entry.SpeciesName}{shinyMark}", normalFont, Brushes.Black, textX, textY);
            textY += 20;
            g.DrawString($"Lv.{entry.Level} {entry.Gender}", smallFont, Brushes.DarkGray, textX, textY);
            textY += 18;

            if (_options.IncludeBasicInfo)
            {
                g.DrawString($"性格: {entry.Nature}", smallFont, Brushes.Black, textX, textY);
                textY += 16;
                g.DrawString($"特性: {entry.Ability}", smallFont, Brushes.Black, textX, textY);
                textY += 16;
                g.DrawString($"IVs: {entry.IVs}", smallFont, Brushes.Black, textX, textY);
                textY += 16;
            }

            if (_options.IncludeMoves && entry.Moves != null)
            {
                var movesStr = string.Join(", ", entry.Moves.Where(m => m != "-"));
                if (movesStr.Length > 35) movesStr = movesStr[..32] + "...";
                g.DrawString($"招式: {movesStr}", smallFont, Brushes.Black, textX, textY);
                textY += 16;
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
    private void GeneratePDF(List<PokemonReportEntry> entries, string path)
    {
        // First generate a PNG image
        var tempPngPath = Path.Combine(Path.GetDirectoryName(path)!, "_temp_report.png");
        GeneratePNG(entries, tempPngPath);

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
    /// <summary>Species ID / 种类ID</summary>
    public ushort Species { get; set; }

    /// <summary>Species name / 种类名称</summary>
    public string SpeciesName { get; set; } = "";

    /// <summary>Nickname / 昵称</summary>
    public string Nickname { get; set; } = "";

    /// <summary>Level / 等级</summary>
    public int Level { get; set; }

    /// <summary>Is shiny / 是否闪光</summary>
    public bool IsShiny { get; set; }

    /// <summary>Personality ID / 个性值</summary>
    public uint PID { get; set; }

    /// <summary>Nature name / 性格名称</summary>
    public string Nature { get; set; } = "";

    /// <summary>Ability name / 特性名称</summary>
    public string Ability { get; set; } = "";

    /// <summary>Gender symbol / 性别符号</summary>
    public string Gender { get; set; } = "-";

    /// <summary>Individual Values string / 个体值字符串</summary>
    public string IVs { get; set; } = "";

    /// <summary>Effort Values string / 努力值字符串</summary>
    public string EVs { get; set; } = "";

    /// <summary>Original Trainer name / 初训家名称</summary>
    public string OT { get; set; } = "";

    /// <summary>Trainer ID / 表ID</summary>
    public ushort TID { get; set; }

    /// <summary>Secret ID / 里ID</summary>
    public ushort SID { get; set; }

    /// <summary>Move names / 招式名称</summary>
    public string[]? Moves { get; set; }

    /// <summary>Move PP values / 招式PP值</summary>
    public int[]? MovePP { get; set; }

    /// <summary>Is legal / 是否合法</summary>
    public bool IsLegal { get; set; }

    /// <summary>Legality report text / 合法性报告文本</summary>
    public string LegalityReport { get; set; } = "";

    /// <summary>Sprite file path / 精灵图片路径</summary>
    public string SpritePath { get; set; } = "";

    /// <summary>Sprite relative path for Markdown / Markdown用相对路径</summary>
    public string SpriteRelativePath { get; set; } = "";

    /// <summary>Sprite image in memory / 内存中的精灵图片</summary>
    public Bitmap? SpriteImage { get; set; }
}
