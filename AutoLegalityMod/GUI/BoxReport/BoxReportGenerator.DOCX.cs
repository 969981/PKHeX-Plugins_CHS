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
                <w:docDefaults>
                    <w:rPrDefault><w:rPr>
                        <w:rFonts w:ascii="Aptos" w:hAnsi="Aptos" w:eastAsia="Microsoft YaHei"/>
                        <w:sz w:val="21"/>
                        <w:color w:val="243447"/>
                    </w:rPr></w:rPrDefault>
                    <w:pPrDefault><w:pPr>
                        <w:spacing w:after="80" w:line="276" w:lineRule="auto"/>
                    </w:pPr></w:pPrDefault>
                </w:docDefaults>
                <w:style w:type="paragraph" w:styleId="Normal" w:default="1">
                    <w:name w:val="Normal"/>
                    <w:rPr><w:rFonts w:ascii="Aptos" w:hAnsi="Aptos" w:eastAsia="Microsoft YaHei"/><w:sz w:val="21"/></w:rPr>
                </w:style>
                <w:style w:type="paragraph" w:styleId="Title">
                    <w:name w:val="Title"/>
                    <w:pPr><w:spacing w:after="140"/></w:pPr>
                    <w:rPr><w:b/><w:color w:val="17365D"/><w:sz w:val="44"/></w:rPr>
                </w:style>
                <w:style w:type="paragraph" w:styleId="Heading1">
                    <w:name w:val="Heading 1"/>
                    <w:pPr><w:keepNext/><w:spacing w:before="180" w:after="80"/></w:pPr>
                    <w:rPr><w:b/><w:color w:val="17365D"/><w:sz w:val="28"/></w:rPr>
                </w:style>
                <w:style w:type="paragraph" w:styleId="Heading2">
                    <w:name w:val="Heading 2"/>
                    <w:pPr><w:keepNext/><w:spacing w:before="120" w:after="50"/></w:pPr>
                    <w:rPr><w:b/><w:color w:val="1F4E78"/><w:sz w:val="24"/></w:rPr>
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
        sb.AppendLine(CreateDocxParagraph("宝可梦盒子报告 (Pokémon Box Report)", true, 44, "Title"));
        sb.AppendLine(CreateDocxParagraph($"生成时间: {summary?.GeneratedAt:yyyy-MM-dd HH:mm:ss}", false, 18));

        // Summary
        if (summary != null && _options.IncludeSummary)
        {
            sb.AppendLine(CreateDocxSectionHeading("存档摘要"));
            sb.AppendLine(CreateDocxSummaryTable(summary));
        }

        // Individual entries
        foreach (var entry in entries)
        {
            GenerateDocxEntry(sb, entry, imageIds);
        }

        sb.AppendLine("<w:sectPr><w:pgSz w:w=\"11906\" w:h=\"16838\"/><w:pgMar w:top=\"900\" w:right=\"900\" w:bottom=\"900\" w:left=\"900\" w:header=\"450\" w:footer=\"450\" w:gutter=\"0\"/><w:cols w:num=\"1\"/></w:sectPr>");
        sb.AppendLine("</w:body>");
        sb.AppendLine("</w:document>");
        return sb.ToString();
    }

    private void GenerateDocxEntry(StringBuilder sb, PokemonReportEntry entry, Dictionary<string, int> imageIds)
    {
        var shinyMark = entry.IsShiny ? " ★" : "";
        var alphaMark = entry.IsAlpha ? " α" : "";
        var formDisplay = !string.IsNullOrEmpty(entry.FormName) ? $" ({entry.FormName})" : "";

        sb.AppendLine(CreateDocxEntryHeader(entry, imageIds, shinyMark, alphaMark, formDisplay));

        if (_options.IncludeBasicInfo)
        {
            sb.AppendLine(CreateDocxSectionHeading("基础信息"));
            sb.AppendLine(CreateDocxParagraph($"性别: {entry.Gender}"));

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
        }

        AppendDocxAdvancedInfo(sb, entry);

        if (_options.IncludeMoves && entry.Moves != null)
        {
            sb.AppendLine(CreateDocxSectionHeading("招式"));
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
                sb.AppendLine(CreateDocxSectionHeading("回忆技能"));
                sb.AppendLine(CreateDocxParagraph(string.Join(", ", validRelearns)));
            }
        }

        if (_options.IncludeGameSpecific)
        {
            var hasGameSpecific = !string.IsNullOrEmpty(entry.TeraTypeCurrentName) || entry.DynamaxLevel > 0 || entry.IsAlpha || entry.Scale > 0 || entry.HeightScalar > 0 || entry.WeightScalar > 0;
            if (hasGameSpecific)
            {
                sb.AppendLine(CreateDocxSectionHeading("游戏特殊属性"));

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
            sb.AppendLine(CreateDocxSectionHeading("附加信息"));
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
            sb.AppendLine(CreateDocxSectionHeading($"缎带 ({entry.RibbonCount})"));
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
            sb.AppendLine(CreateDocxSectionHeading($"合法性: {legalText}"));
        }

        sb.AppendLine(CreateDocxParagraph("", false, 8));
    }

    private static string CreateDocxParagraph(string text, bool bold = false, int fontSize = 22, string? styleId = null)
    {
        var escapedText = System.Security.SecurityElement.Escape(text);
        var boldTag = bold ? "<w:b/>" : "";
        var styleTag = styleId is null ? "" : $"<w:pStyle w:val=\"{styleId}\"/>";
        return $"""
            <w:p>
                <w:pPr>{styleTag}<w:spacing w:after="70" w:line="276" w:lineRule="auto"/><w:rPr>{boldTag}<w:sz w:val="{fontSize}"/></w:rPr></w:pPr>
                <w:r><w:rPr><w:rFonts w:ascii="Aptos" w:hAnsi="Aptos" w:eastAsia="Microsoft YaHei"/>{boldTag}<w:sz w:val="{fontSize}"/></w:rPr><w:t xml:space="preserve">{escapedText}</w:t></w:r>
            </w:p>
            """;
    }

    private static string CreateDocxSectionHeading(string text)
    {
        var escaped = System.Security.SecurityElement.Escape(text);
        return $"""
            <w:p>
                <w:pPr><w:pStyle w:val="Heading2"/><w:keepNext/><w:spacing w:before="120" w:after="50"/><w:shd w:val="clear" w:fill="EAF2F8"/><w:ind w:left="80"/></w:pPr>
                <w:r><w:rPr><w:b/><w:color w:val="1F4E78"/><w:sz w:val="23"/></w:rPr><w:t>{escaped}</w:t></w:r>
            </w:p>
            """;
    }

    private static string CreateDocxSummaryTable(ReportSummary summary)
    {
        var rows = new List<(string Label, string Value)>
        {
            ("训练家", $"{summary.TrainerName} ({summary.TrainerGender})"),
            ("游戏版本", summary.GameVersion),
            ("语言", summary.Language),
            ("TID / SID", $"{summary.TID16} / {summary.SID16}"),
            ("宝可梦总数", summary.TotalCount.ToString()),
            ("性别分布", $"♂ {summary.MaleCount}　♀ {summary.FemaleCount}　无性别 {summary.GenderlessCount}"),
            ("闪光", summary.ShinyCount.ToString()),
            ("合法性", $"合法 {summary.LegalCount}　非法 {summary.IllegalCount}"),
        };
        if (summary.TrainerTID7 > 0)
            rows.Insert(4, ("完整 ID", $"{summary.TrainerTID7} / {summary.TrainerSID7}"));

        var sb = new StringBuilder();
        sb.AppendLine("<w:tbl><w:tblPr><w:tblW w:w=\"9360\" w:type=\"dxa\"/><w:tblLayout w:type=\"fixed\"/><w:tblBorders><w:top w:val=\"single\" w:sz=\"6\" w:color=\"B7C9D6\"/><w:left w:val=\"single\" w:sz=\"6\" w:color=\"B7C9D6\"/><w:bottom w:val=\"single\" w:sz=\"6\" w:color=\"B7C9D6\"/><w:right w:val=\"single\" w:sz=\"6\" w:color=\"B7C9D6\"/><w:insideH w:val=\"single\" w:sz=\"4\" w:color=\"D9E5EC\"/><w:insideV w:val=\"single\" w:sz=\"4\" w:color=\"D9E5EC\"/></w:tblBorders></w:tblPr><w:tblGrid><w:gridCol w:w=\"2200\"/><w:gridCol w:w=\"7160\"/></w:tblGrid>");
        foreach (var (label, value) in rows)
        {
            var fill = label is "闪光" or "合法性" ? "F2F8FC" : "FFFFFF";
            sb.Append($"<w:tr><w:tc><w:tcPr><w:shd w:val=\"clear\" w:fill=\"{fill}\"/></w:tcPr>{CreateDocxCellParagraph(label, true, "1F4E78")}</w:tc><w:tc>{CreateDocxCellParagraph(value, false, "243447")}</w:tc></w:tr>");
        }
        if (summary.OriginGameCounts.Count > 0)
        {
            var origins = string.Join("　", summary.OriginGameCounts.OrderByDescending(x => x.Value).Select(x => $"{x.Key}: {x.Value}"));
            sb.Append($"<w:tr><w:tc><w:tcPr><w:shd w:val=\"clear\" w:fill=\"F2F8FC\"/></w:tcPr>{CreateDocxCellParagraph("来源版本", true, "1F4E78")}</w:tc><w:tc>{CreateDocxCellParagraph(origins, false, "243447")}</w:tc></w:tr>");
        }
        sb.AppendLine("</w:tbl>");
        return sb.ToString();
    }

    private void AppendDocxAdvancedInfo(StringBuilder sb, PokemonReportEntry entry)
    {
        var includeDetailed = _options.VerboseLegalityReport || _options.Has(ReportAdvancedFields.DetailedLegality);
        if (!_options.HasRenderableAdvanced(entry))
            return;

        sb.AppendLine(CreateDocxSectionHeading("高级信息"));

        if (_options.Has(ReportAdvancedFields.Identity))
        {
            sb.AppendLine(CreateDocxParagraph($"PID: {entry.PID:X8} | EC: {entry.EncryptionConstant:X8}"));
            sb.AppendLine(CreateDocxParagraph($"TID: {entry.TID} | SID: {entry.SID} | TSV: {entry.TSV}"));
            if (entry.HomeTracker > 0)
                sb.AppendLine(CreateDocxParagraph($"HOME追踪码: {entry.HomeTracker}"));
        }

        if (_options.Has(ReportAdvancedFields.Rng) && !string.IsNullOrEmpty(entry.PIDIVMethod))
            sb.AppendLine(CreateDocxParagraph($"PID/IV 方法: {entry.PIDIVMethod}"));

        if (_options.Has(ReportAdvancedFields.Encounter) && (!string.IsNullOrEmpty(entry.EncounterName) || !string.IsNullOrEmpty(entry.EncounterType)))
        {
            sb.AppendLine(CreateDocxParagraph($"遭遇名称: {entry.EncounterName}"));
            if (!string.IsNullOrEmpty(entry.EncounterType))
                sb.AppendLine(CreateDocxParagraph($"遭遇类型: {entry.EncounterType}"));
        }

        if (includeDetailed && !string.IsNullOrEmpty(entry.LegalityReportVerbose))
        {
            sb.AppendLine(CreateDocxParagraph("详细合法性诊断", true));
            var lines = entry.LegalityReportVerbose.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in lines)
                sb.AppendLine(CreateDocxParagraph(line, false, 18));
        }
    }

    private static string CreateDocxEntryHeader(PokemonReportEntry entry, Dictionary<string, int> imageIds, string shinyMark, string alphaMark, string formDisplay)
    {
        var title = $"#{entry.Species:D4} {entry.SpeciesName}{formDisplay}{shinyMark}{alphaMark}　Lv.{entry.Level}";
        var subtitle = !string.IsNullOrEmpty(entry.Nickname) && entry.Nickname != entry.SpeciesName ? $"昵称: {entry.Nickname}" : "";
        if (entry.IsEgg)
            subtitle = string.IsNullOrEmpty(subtitle) ? "蛋" : $"{subtitle}　蛋";
        var location = entry.BoxIndex >= 0 ? $"{entry.BoxName} · 槽位 {entry.SlotIndex + 1}" : "未指定盒子位置";
        var types = string.Join(" / ", new[] { entry.Type1Name, entry.Type2Name }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var spriteKey = $"sprite_{entry.Species}_{entry.PID:X8}";
        var sprite = "";
        if (imageIds.TryGetValue(spriteKey, out var spriteRId))
        {
            var spriteW = 68;
            var spriteH = 56;
            if (entry.SpriteImage != null && entry.SpriteImage.Height > 0)
            {
                spriteH = Math.Min(72, entry.SpriteImage.Height);
                spriteW = Math.Max(40, entry.SpriteImage.Width * spriteH / entry.SpriteImage.Height);
            }
            sprite = CreateDocxImageParagraph(spriteRId, spriteW, spriteH);
        }
        else
        {
            sprite = CreateDocxCellParagraph("　", false, "FFFFFF");
        }

        var sb = new StringBuilder();
        sb.AppendLine("<w:tbl><w:tblPr><w:tblW w:w=\"9360\" w:type=\"dxa\"/><w:tblLayout w:type=\"fixed\"/><w:tblBorders><w:top w:val=\"single\" w:sz=\"8\" w:color=\"1F4E78\"/><w:left w:val=\"single\" w:sz=\"8\" w:color=\"1F4E78\"/><w:bottom w:val=\"single\" w:sz=\"8\" w:color=\"1F4E78\"/><w:right w:val=\"single\" w:sz=\"8\" w:color=\"1F4E78\"/><w:insideH w:val=\"single\" w:sz=\"4\" w:color=\"C7D9E4\"/><w:insideV w:val=\"single\" w:sz=\"4\" w:color=\"C7D9E4\"/></w:tblBorders></w:tblPr><w:tblGrid><w:gridCol w:w=\"2200\"/><w:gridCol w:w=\"7160\"/></w:tblGrid>");
        sb.Append($"<w:tr><w:tc><w:tcPr><w:gridSpan w:val=\"2\"/><w:shd w:val=\"clear\" w:fill=\"1F4E78\"/></w:tcPr>{CreateDocxCellParagraph(title, true, "FFFFFF", 27)}</w:tc></w:tr>");
        sb.Append($"<w:tr><w:tc><w:tcPr><w:shd w:val=\"clear\" w:fill=\"F2F8FC\"/></w:tcPr>{sprite}</w:tc><w:tc>{CreateDocxCellParagraph(subtitle, false, "243447", 20)}{CreateDocxCellParagraph($"属性: {types}", false, "243447", 20)}{CreateDocxCellParagraph($"位置: {location}", false, "587080", 18)}</w:tc></w:tr>");
        sb.AppendLine("</w:tbl>");
        return sb.ToString();
    }

    private static string CreateDocxCellParagraph(string text, bool bold, string color, int fontSize = 20)
    {
        var escaped = System.Security.SecurityElement.Escape(text);
        var boldTag = bold ? "<w:b/>" : "";
        return $"<w:p><w:pPr><w:spacing w:after=\"40\"/><w:jc w:val=\"left\"/></w:pPr><w:r><w:rPr><w:rFonts w:ascii=\"Aptos\" w:hAnsi=\"Aptos\" w:eastAsia=\"Microsoft YaHei\"/>{boldTag}<w:color w:val=\"{color}\"/><w:sz w:val=\"{fontSize}\"/></w:rPr><w:t xml:space=\"preserve\">{escaped}</w:t></w:r></w:p>";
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
