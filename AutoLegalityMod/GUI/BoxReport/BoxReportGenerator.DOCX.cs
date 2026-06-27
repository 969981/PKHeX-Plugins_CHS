using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;

namespace AutoModPlugins.GUI;

public partial class BoxReportGenerator
{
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
        // Use same insertion order as GenerateDocxContent and image file writing
        foreach (var kvp in images)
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
            sb.AppendLine(CreateDocxParagraph($"训练家: {summary.TrainerName} ({summary.TrainerGender}) | 语言: {summary.Language}"));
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

        // Add sprite image if available (scale to fit while preserving aspect ratio)
        var spriteKey = $"sprite_{entry.Species}_{entry.PID:X8}";
        if (_options.IncludeSprite && imageIds.TryGetValue(spriteKey, out var spriteRId))
        {
            int spriteW = 68, spriteH = 56;
            if (entry.SpriteImage != null)
            {
                spriteW = entry.SpriteImage.Width;
                spriteH = entry.SpriteImage.Height;
            }
            // Scale to max height 56px, preserving aspect ratio
            const int maxH = 56;
            if (spriteH > maxH)
            {
                spriteW = spriteW * maxH / spriteH;
                spriteH = maxH;
            }
            sb.AppendLine(CreateDocxImageParagraph(spriteRId, spriteW, spriteH));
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
                sb.AppendLine(CreateDocxParagraph($"性格: {entry.Nature} → {entry.StatNature} ({entry.NatureStatModifier}) (薄荷修正)"));
            else
                sb.AppendLine(CreateDocxParagraph($"性格: {entry.Nature} ({entry.NatureStatModifier})"));

            if (!string.IsNullOrEmpty(entry.Characteristic))
                sb.AppendLine(CreateDocxParagraph($"个性: {entry.Characteristic}"));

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

            sb.AppendLine(CreateDocxParagraph($"训练家: {entry.OT} ({entry.OriginalTrainerGender}) | 语言: {entry.TrainerLanguageName}"));
            sb.AppendLine(CreateDocxParagraph($"TID: {entry.TID} | SID: {entry.SID} | TSV: {entry.TSV}"));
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
                {
                    // Split verbose report into individual lines to avoid layout overflow
                    var lines = entry.LegalityReportVerbose.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
                    foreach (var line in lines)
                        sb.AppendLine(CreateDocxParagraph(line, false, 18));
                }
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
}
