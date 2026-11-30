using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace AutoModPlugins.GUI;

public partial class BoxReportGenerator
{
    /// <summary>
    /// Generates a DOCX document report using Open XML format.
    /// 使用 Open XML 格式生成 DOCX 文档报告。
    /// </summary>
    private void GenerateDOCX(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
    {
        var text = ReportText;
        // Collect only images actually referenced by document.xml.
        var images = new Dictionary<DocxPlacementKey, DocxImagePlacement>();
        using var imageCache = new ReportImageCache(_sharedReportImages, ReportImagePayloadBudget);

        int nextDrawingId = 11;
        for (var entryIndex = 0; entryIndex < entries.Count; entryIndex++)
            CollectDocxImages(entries[entryIndex], entryIndex, images, imageCache, ref nextDrawingId, text);

        // Generate DOCX using Open XML structure
        // DOCX is a ZIP file containing XML files
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using (var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create))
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
                WriteDocxDocumentRels(writer, images);
            }

            // Add images to word/media/
            for (var i = 0; i < imageCache.Media.Count; i++)
            {
                var imgEntry = archive.CreateEntry($"word/media/image{i + 1}.png", System.IO.Compression.CompressionLevel.NoCompression);
                using var imgStream = imgEntry.Open();
                imageCache.CopyMediaTo(i, imgStream);
            }

            // word/document.xml - Main content
            var documentEntry = archive.CreateEntry("word/document.xml");
            using (var writer = new StreamWriter(documentEntry.Open(), Encoding.UTF8))
            {
                WriteDocxContent(writer, entries, summary, images);
            }

            // word/styles.xml
            var stylesEntry = archive.CreateEntry("word/styles.xml");
            using (var writer = new StreamWriter(stylesEntry.Open()))
            {
                writer.Write(GetDocxStyles());
            }
        }
    }

    private void CollectDocxImages(PokemonReportEntry entry, int entryIndex,
        Dictionary<DocxPlacementKey, DocxImagePlacement> images, ReportImageCache imageCache,
        ref int nextDrawingId, BoxReportText text)
    {
        // Sprite
        if (_options.IncludeSprite && entry.SpriteImage != null)
            AddDocxImage(images, imageCache, ref nextDrawingId, new DocxPlacementKey(entryIndex, DocxPlacementKind.Sprite), entry.SpriteImage, text.Title);

        // Ball icon
        if (_options.IncludeBasicInfo && entry.BallIcon != null)
            AddDocxImage(images, imageCache, ref nextDrawingId, new DocxPlacementKey(entryIndex, DocxPlacementKind.Ball), entry.BallIcon, text.Ball);

        // Held item icon
        if (_options.IncludeBasicInfo && !string.IsNullOrEmpty(entry.HeldItem) && entry.HeldItemIcon != null)
            AddDocxImage(images, imageCache, ref nextDrawingId, new DocxPlacementKey(entryIndex, DocxPlacementKind.Item), entry.HeldItemIcon, text.HeldItem);

        // Move type icons
        if (_options.IncludeMoves && entry.Moves != null)
        {
            for (int i = 0; i < entry.Moves.Length; i++)
            {
                var move = entry.Moves[i];
                if (move.MoveId != 0 && move.TypeIcon != null)
                    AddDocxImage(images, imageCache, ref nextDrawingId, new DocxPlacementKey(entryIndex, DocxPlacementKind.MoveType, i), move.TypeIcon, text.Moves);
            }
        }

        // Ribbon icons
        if (_options.IncludeRibbons && entry.RibbonInfos != null)
        {
            int ribbonIdx = 0;
            foreach (var ribbon in entry.RibbonInfos)
            {
                if (ribbon.Icon != null)
                    AddDocxImage(images, imageCache, ref nextDrawingId, new DocxPlacementKey(entryIndex, DocxPlacementKind.Ribbon, ribbonIdx), ribbon.Icon, text.Ribbons);
                ribbonIdx++;
            }
        }

        // Tera type icons (SV)
        if (_options.IncludeGameSpecific && !string.IsNullOrEmpty(entry.TeraTypeCurrentName))
        {
            if (entry.HasTeraTypeOverride && entry.TeraTypeOriginalIcon != null)
                AddDocxImage(images, imageCache, ref nextDrawingId, new DocxPlacementKey(entryIndex, DocxPlacementKind.TeraOriginal), entry.TeraTypeOriginalIcon, text.TeraType);
            if (entry.TeraTypeCurrentIcon != null)
                AddDocxImage(images, imageCache, ref nextDrawingId, new DocxPlacementKey(entryIndex, DocxPlacementKind.TeraCurrent), entry.TeraTypeCurrentIcon, text.TeraType);
        }
    }

    private void GenerateStreamingDocx(IEnumerable<PokemonReportEntry> entries, string path,
        ReportSummary? summary, Action collectionCompleted, CancellationToken cancellationToken)
    {
        // The same scratch helpers as Markdown: private, delete-on-close, bounded copy.
        using var body = OpenMarkdownScratch();
        using var imageCache = new ReportImageCache(_sharedReportImages, ReportImagePayloadBudget);
        var images = new Dictionary<DocxPlacementKey, DocxImagePlacement>();
        var text = ReportText;
        var sb = new StringBuilder();
        int entryIndex = 0, nextDrawingId = 11;
        using (var writer = new StreamWriter(body, new UTF8Encoding(false), 4096, leaveOpen: true))
        {
            foreach (var entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                CollectDocxImages(entry, entryIndex, images, imageCache, ref nextDrawingId, text);
                GenerateDocxEntry(sb, entry, entryIndex, images, text);
                writer.Write(sb);
                sb.Clear();
                images.Clear();
                entryIndex++;
            }
        }

        collectionCompleted();
        cancellationToken.ThrowIfCancellationRequested();
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create);
        void Part(string name, string content)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write(content);
        }
        Part("[Content_Types].xml", GetDocxContentTypes(imageCache.Media.Count > 0));
        Part("_rels/.rels", GetDocxRels());
        using (var writer = new StreamWriter(archive.CreateEntry("word/_rels/document.xml.rels").Open()))
            WriteDocxMediaRels(writer, Enumerable.Range(1, imageCache.Media.Count));

        for (int i = 0; i < imageCache.Media.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var destination = archive.CreateEntry($"word/media/image{i + 1}.png",
                System.IO.Compression.CompressionLevel.NoCompression).Open();
            imageCache.CopyMediaTo(i, destination);
        }
        using (var writer = new StreamWriter(archive.CreateEntry("word/document.xml").Open(), Encoding.UTF8))
        {
            WriteDocxHeader(writer, summary, text, sb);
            CopyMarkdownScratch(body, writer, cancellationToken);
            WriteDocxFooter(writer, sb);
        }
        Part("word/styles.xml", GetDocxStyles());
    }

    // Use a value key rather than constructing strings during both collection and rendering.
    private enum DocxPlacementKind { Sprite, Ball, Item, MoveType, Ribbon, TeraOriginal, TeraCurrent }
    private readonly record struct DocxPlacementKey(int EntryIndex, DocxPlacementKind Kind, int SubIndex = 0);

    private readonly record struct DocxImagePlacement(int MediaId, int DrawingId)
    {
        // Multiple drawings may share one image relationship, but drawing IDs must be unique.
        public int RelationshipId => checked(MediaId + 10);
    }

    private void AddDocxImage(
        Dictionary<DocxPlacementKey, DocxImagePlacement> images,
        ReportImageCache imageCache,
        ref int nextDrawingId,
        DocxPlacementKey key,
        Image image,
        string description)
    {
        try
        {
            int mediaId = imageCache.GetOrAdd(image);
            images.Add(key, new DocxImagePlacement(mediaId, nextDrawingId));
            nextDrawingId = checked(nextDrawingId + 1);
        }
        catch (Exception ex)
        {
            AddWarning($"DOCX {description}图片导出失败 ({key}): {ex.Message}");
        }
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

    private static void WriteDocxDocumentRels(TextWriter writer, Dictionary<DocxPlacementKey, DocxImagePlacement> images) =>
        WriteDocxMediaRels(writer, images.Values.Select(p => p.MediaId).Distinct());

    private static void WriteDocxMediaRels(TextWriter writer, IEnumerable<int> mediaIds)
    {
        writer.WriteLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        writer.WriteLine("""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
        writer.WriteLine("""    <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>""");

        foreach (var mediaId in mediaIds)
            writer.WriteLine($"""    <Relationship Id="rId{checked(mediaId + 10)}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image" Target="media/image{mediaId}.png"/>""");

        writer.WriteLine("""</Relationships>""");
    }

    private static string GetDocxStyles()
    {
        return """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                <w:docDefaults>
                    <w:rPrDefault><w:rPr>
                        <w:rFonts w:ascii="Aptos" w:hAnsi="Aptos" w:eastAsia="Microsoft YaHei"/>
                        <w:color w:val="243447"/>
                        <w:sz w:val="21"/>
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

    private void WriteDocxContent(TextWriter writer, List<PokemonReportEntry> entries, ReportSummary? summary, Dictionary<DocxPlacementKey, DocxImagePlacement> images)
    {
        var text = ReportText;
        var sb = new StringBuilder();
        WriteDocxHeader(writer, summary, text, sb);
        for (var entryIndex = 0; entryIndex < entries.Count; entryIndex++)
        {
            GenerateDocxEntry(sb, entries[entryIndex], entryIndex, images, text);
            writer.Write(sb);
            sb.Clear();
        }
        WriteDocxFooter(writer, sb);
    }

    private void WriteDocxHeader(TextWriter writer, ReportSummary? summary, BoxReportText text, StringBuilder sb)
    {
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine("""<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" xmlns:wp="http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:pic="http://schemas.openxmlformats.org/drawingml/2006/picture">""");
        sb.AppendLine("<w:body>");

        // Title
        sb.AppendLine(CreateDocxParagraph(text.Title, true, 44, "Title"));
        sb.AppendLine(CreateDocxParagraph($"{text.GeneratedAt}: {summary?.GeneratedAt:yyyy-MM-dd HH:mm:ss}", false, 18));

        // Summary
        if (summary != null && _options.IncludeSummary)
        {
            sb.AppendLine(CreateDocxSectionHeading(text.SaveSummary));
            sb.AppendLine(CreateDocxSummaryTable(summary, text));
        }

        writer.Write(sb);
        sb.Clear();

    }

    private static void WriteDocxFooter(TextWriter writer, StringBuilder sb)
    {
        sb.AppendLine("<w:sectPr><w:pgSz w:w=\"11906\" w:h=\"16838\"/><w:pgMar w:top=\"900\" w:right=\"900\" w:bottom=\"900\" w:left=\"900\" w:header=\"450\" w:footer=\"450\" w:gutter=\"0\"/><w:cols w:num=\"1\"/></w:sectPr>");
        sb.AppendLine("</w:body>");
        sb.AppendLine("</w:document>");
        writer.Write(sb);
    }

    private void GenerateDocxEntry(StringBuilder sb, PokemonReportEntry entry, int entryIndex, Dictionary<DocxPlacementKey, DocxImagePlacement> imageIds, BoxReportText text)
    {
        var shinyMark = entry.IsShiny ? " ★" : "";
        var alphaMark = entry.IsAlpha ? " α" : "";
        var formDisplay = !string.IsNullOrEmpty(entry.FormName) ? $" ({entry.FormName})" : "";

        sb.AppendLine(CreateDocxEntryHeader(entry, entryIndex, imageIds, shinyMark, alphaMark, formDisplay, text));

        if (_options.IncludeBasicInfo)
        {
            sb.AppendLine(CreateDocxSectionHeading(text.BasicInfo));
            sb.AppendLine(CreateDocxParagraph($"{text.Gender}: {entry.Gender}"));

            if (entry.FieldCapabilities.Nature)
            {
                if (entry.HasMintNature)
                    sb.AppendLine(CreateDocxParagraph($"{text.Nature}: {entry.Nature} → {entry.StatNature} ({entry.NatureStatModifier}) ({text.MintAdjusted})"));
                else
                    sb.AppendLine(CreateDocxParagraph($"{text.Nature}: {entry.Nature} ({entry.NatureStatModifier})"));
            }

            if (entry.FieldCapabilities.Characteristic && !string.IsNullOrEmpty(entry.Characteristic))
                sb.AppendLine(CreateDocxParagraph($"{text.Characteristic}: {entry.Characteristic}"));

            if (entry.FieldCapabilities.Ability)
                sb.AppendLine(CreateDocxParagraph($"{text.Ability}: {entry.Ability}"));

            // Held item with icon (20x20 for cleaner inline display)
            if (!string.IsNullOrEmpty(entry.HeldItem))
            {
                sb.Append($"<w:p><w:r><w:t xml:space=\"preserve\">{System.Security.SecurityElement.Escape(text.HeldItem)}: </w:t></w:r>");
                var itemKey = new DocxPlacementKey(entryIndex, DocxPlacementKind.Item);
                if (imageIds.TryGetValue(itemKey, out var itemRId))
                {
                    sb.Append(CreateDocxInlineImage(itemRId, 20, 20));
                }
                sb.Append($"<w:r><w:t xml:space=\"preserve\"> {entry.HeldItem}</w:t></w:r></w:p>");
            }

            // Ball with icon (20x20 for cleaner inline display)
            sb.Append($"<w:p><w:r><w:t xml:space=\"preserve\">{System.Security.SecurityElement.Escape(text.Ball)}: </w:t></w:r>");
            var ballKey = new DocxPlacementKey(entryIndex, DocxPlacementKind.Ball);
            if (imageIds.TryGetValue(ballKey, out var ballRId))
            {
                sb.Append(CreateDocxInlineImage(ballRId, 20, 20));
            }
            sb.Append($"<w:r><w:t xml:space=\"preserve\"> {entry.Ball}</w:t></w:r></w:p>");

            // Stats - separate lines format
            if (entry.BaseStats != null && entry.ActualStats != null)
            {
                var statLabels = GetReportStatLabels();
                sb.AppendLine(CreateDocxParagraph($"{text.Stats} ({string.Join("/", statLabels)}):"));
                sb.AppendLine(CreateDocxParagraph($"  {text.BaseStats}: {entry.BaseStats.HP}/{entry.BaseStats.ATK}/{entry.BaseStats.DEF}/{entry.BaseStats.SPA}/{entry.BaseStats.SPD}/{entry.BaseStats.SPE} ({text.Total}:{entry.BST})"));
                if (entry.FieldCapabilities.ModernIV)
                    sb.AppendLine(CreateDocxParagraph($"  {text.IVs}: {entry.IV_HP}/{entry.IV_ATK}/{entry.IV_DEF}/{entry.IV_SPA}/{entry.IV_SPD}/{entry.IV_SPE}"));
                if (entry.FieldCapabilities.ModernEV)
                    sb.AppendLine(CreateDocxParagraph($"  {text.EVs}: {entry.EV_HP}/{entry.EV_ATK}/{entry.EV_DEF}/{entry.EV_SPA}/{entry.EV_SPD}/{entry.EV_SPE}"));
                sb.AppendLine(CreateDocxParagraph($"  {text.ActualStats}: {entry.ActualStats.HP}/{entry.ActualStats.ATK}/{entry.ActualStats.DEF}/{entry.ActualStats.SPA}/{entry.ActualStats.SPD}/{entry.ActualStats.SPE}"));
            }

            sb.AppendLine(CreateDocxParagraph($"{text.Trainer}: {entry.OT} ({entry.OriginalTrainerGender}) | {text.Language}: {entry.TrainerLanguageName}"));
        }

        AppendDocxAdvancedInfo(sb, entry, text);

        if (_options.IncludeMoves && entry.Moves != null)
        {
            sb.AppendLine(CreateDocxSectionHeading(text.Moves));
            for (int i = 0; i < entry.Moves.Length; i++)
            {
                var move = entry.Moves[i];
                if (move.MoveId != 0)
                {
                    var ppUpMark = move.PPUps > 0 ? $" (+{move.PPUps})" : "";
                    // Build move line with type icon
                    sb.Append($"<w:p><w:r><w:t xml:space=\"preserve\">  {i + 1}. </w:t></w:r>");
                    // Add move type icon if available
                    var moveTypeKey = new DocxPlacementKey(entryIndex, DocxPlacementKind.MoveType, i);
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
                sb.AppendLine(CreateDocxSectionHeading(text.RelearnMoves));
                sb.AppendLine(CreateDocxParagraph(string.Join(", ", validRelearns)));
            }
        }

        if (_options.IncludeGameSpecific)
        {
            var hasGameSpecific = entry.GenerationStats != null || !string.IsNullOrEmpty(entry.TeraTypeCurrentName) || (entry.HasDynamaxLevel || entry.DynamaxLevel > 0 || entry.CanGigantamax) || entry.IsAlpha || (entry.HasScale || entry.Scale > 0) || entry.HasHeightWeight || entry.HeightScalar > 0 || entry.WeightScalar > 0;
            if (hasGameSpecific)
            {
                sb.AppendLine(CreateDocxSectionHeading(text.GameSpecific));
                if (entry.GenerationStats is { } generationStats)
                    foreach (var line in generationStats.GetDisplayLines(_languageId))
                        sb.AppendLine(CreateDocxParagraph(line));

                // Size/Scale info
                if ((entry.HasScale || entry.Scale > 0))
                    sb.AppendLine(CreateDocxParagraph($"{text.Scale}: {entry.Scale}"));
                if (entry.HasHeightWeight || entry.HeightScalar > 0 || entry.WeightScalar > 0)
                    sb.AppendLine(CreateDocxParagraph($"{text.HeightWeight}: {entry.HeightScalar} / {entry.WeightScalar}"));

                // Tera type with icons (SV)
                if (!string.IsNullOrEmpty(entry.TeraTypeCurrentName))
                {
                    sb.Append($"<w:p><w:r><w:t xml:space=\"preserve\">{System.Security.SecurityElement.Escape(text.TeraType)}: </w:t></w:r>");
                    var teraOrigKey = new DocxPlacementKey(entryIndex, DocxPlacementKind.TeraOriginal);
                    var teraCurrKey = new DocxPlacementKey(entryIndex, DocxPlacementKind.TeraCurrent);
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

                if ((entry.HasDynamaxLevel || entry.DynamaxLevel > 0 || entry.CanGigantamax))
                {
                    sb.AppendLine(CreateDocxParagraph($"{text.DynamaxLevel}: {entry.DynamaxLevel}"));
                    if (entry.CanGigantamax)
                        sb.AppendLine(CreateDocxParagraph($"{text.Gigantamax}: {text.Yes}"));
                }
                if (entry.IsAlpha)
                    sb.AppendLine(CreateDocxParagraph($"{text.Alpha}: {text.Yes}"));
            }
        }

        if (_options.IncludeAdditionalInfo)
        {
            sb.AppendLine(CreateDocxSectionHeading(text.AdditionalInfo));
            sb.AppendLine(CreateDocxParagraph($"{text.OriginGame}: {entry.OriginGame}"));
            if (!string.IsNullOrEmpty(entry.MetLocation))
                sb.AppendLine(CreateDocxParagraph($"{text.MetLocation}: {entry.MetLocation}"));
            sb.AppendLine(CreateDocxParagraph($"{text.MetLevel}: Lv.{entry.MetLevel}"));
            if (entry.MetDate.HasValue)
                sb.AppendLine(CreateDocxParagraph($"{text.MetDate}: {entry.MetDate.Value:yyyy/MM/dd}"));
            sb.AppendLine(CreateDocxParagraph($"{text.Friendship}: {entry.Friendship}"));
            if (entry.FatefulEncounter)
                sb.AppendLine(CreateDocxParagraph($"{text.FatefulEncounter}: {text.Yes}"));
        }

        if (_options.IncludeRibbons && entry.RibbonInfos != null && entry.RibbonInfos.Count > 0)
        {
            sb.AppendLine(CreateDocxSectionHeading($"{text.Ribbons} ({entry.RibbonCount})"));
            // Add ribbon icons in a row (18x18 for inline display)
            sb.Append("<w:p>");
            int ribbonIdx = 0;
            foreach (var ribbon in entry.RibbonInfos)
            {
                var ribbonKey = new DocxPlacementKey(entryIndex, DocxPlacementKind.Ribbon, ribbonIdx);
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
            var legalText = entry.IsLegal ? text.LegalStatus : text.IllegalStatus;
            sb.AppendLine(CreateDocxSectionHeading($"{text.Legality}: {legalText}"));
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
                <w:pPr><w:pStyle w:val="Heading2"/><w:keepNext/><w:shd w:val="clear" w:fill="EAF2F8"/><w:spacing w:before="120" w:after="50"/><w:ind w:left="80"/></w:pPr>
                <w:r><w:rPr><w:b/><w:color w:val="1F4E78"/><w:sz w:val="23"/></w:rPr><w:t>{escaped}</w:t></w:r>
            </w:p>
            """;
    }

    private static string CreateDocxSummaryTable(ReportSummary summary, BoxReportText text)
    {
        var rows = new List<(string Label, string Value)>
        {
            (text.Trainer, $"{summary.TrainerName} ({summary.TrainerGender})"),
            (text.GameVersion, summary.GameVersion),
            (text.Language, summary.Language),
            ("TID / SID", $"{summary.TID16} / {summary.SID16}"),
            (text.TotalPokemon, summary.TotalCount.ToString()),
            ($"{text.Male} / {text.Female} / {text.Genderless}", $"{summary.MaleCount} / {summary.FemaleCount} / {summary.GenderlessCount}"),
            (text.Shiny, summary.ShinyCount.ToString()),
            (text.Legality, $"{text.Legal} {summary.LegalCount}　{text.Illegal} {summary.IllegalCount}"),
        };
        if (summary.TrainerTID7 > 0)
            rows.Insert(4, (text.FullId, $"{summary.TrainerTID7} / {summary.TrainerSID7}"));

        var sb = new StringBuilder();
        sb.AppendLine("<w:tbl><w:tblPr><w:tblW w:w=\"9360\" w:type=\"dxa\"/><w:tblBorders><w:top w:val=\"single\" w:sz=\"6\" w:color=\"B7C9D6\"/><w:left w:val=\"single\" w:sz=\"6\" w:color=\"B7C9D6\"/><w:bottom w:val=\"single\" w:sz=\"6\" w:color=\"B7C9D6\"/><w:right w:val=\"single\" w:sz=\"6\" w:color=\"B7C9D6\"/><w:insideH w:val=\"single\" w:sz=\"4\" w:color=\"D9E5EC\"/><w:insideV w:val=\"single\" w:sz=\"4\" w:color=\"D9E5EC\"/></w:tblBorders><w:tblLayout w:type=\"fixed\"/></w:tblPr><w:tblGrid><w:gridCol w:w=\"2200\"/><w:gridCol w:w=\"7160\"/></w:tblGrid>");
        foreach (var (label, value) in rows)
        {
            var fill = label == text.Shiny || label == text.Legality ? "F2F8FC" : "FFFFFF";
            sb.Append($"<w:tr><w:tc><w:tcPr><w:tcW w:w=\"2200\" w:type=\"dxa\"/><w:shd w:val=\"clear\" w:fill=\"{fill}\"/></w:tcPr>{CreateDocxCellParagraph(label, true, "1F4E78")}</w:tc><w:tc><w:tcPr><w:tcW w:w=\"7160\" w:type=\"dxa\"/></w:tcPr>{CreateDocxCellParagraph(value, false, "243447")}</w:tc></w:tr>");
        }
        if (summary.OriginGameCounts.Count > 0)
        {
            var origins = string.Join("　", summary.OriginGameCounts.OrderByDescending(x => x.Value).Select(x => $"{x.Key}: {x.Value}"));
            sb.Append($"<w:tr><w:tc><w:tcPr><w:tcW w:w=\"2200\" w:type=\"dxa\"/><w:shd w:val=\"clear\" w:fill=\"F2F8FC\"/></w:tcPr>{CreateDocxCellParagraph(text.OriginGame, true, "1F4E78")}</w:tc><w:tc><w:tcPr><w:tcW w:w=\"7160\" w:type=\"dxa\"/></w:tcPr>{CreateDocxCellParagraph(origins, false, "243447")}</w:tc></w:tr>");
        }
        sb.AppendLine("</w:tbl>");
        return sb.ToString();
    }

    private void AppendDocxAdvancedInfo(StringBuilder sb, PokemonReportEntry entry, BoxReportText text)
    {
        var includeDetailed = _options.VerboseLegalityReport || _options.Has(ReportAdvancedFields.DetailedLegality);
        if (!_options.HasRenderableAdvanced(entry))
            return;

        sb.AppendLine(CreateDocxSectionHeading(text.AdvancedInfo));

        if (_options.Has(ReportAdvancedFields.Identity))
        {
            sb.AppendLine(CreateDocxParagraph($"PID: {entry.PID:X8} | EC: {entry.EncryptionConstant:X8}"));
            sb.AppendLine(CreateDocxParagraph($"TID: {entry.TID} | SID: {entry.SID} | TSV: {entry.TSV}"));
            if (entry.HomeTracker > 0)
                sb.AppendLine(CreateDocxParagraph($"{text.HomeTracker}: {entry.HomeTracker}"));
        }

        if (_options.Has(ReportAdvancedFields.Rng) && !string.IsNullOrEmpty(entry.PIDIVMethod))
            sb.AppendLine(CreateDocxParagraph($"{text.PIDIVMethod}: {entry.PIDIVMethod}"));

        if (_options.Has(ReportAdvancedFields.Encounter) && (!string.IsNullOrEmpty(entry.EncounterName) || !string.IsNullOrEmpty(entry.EncounterType)))
        {
            sb.AppendLine(CreateDocxParagraph($"{text.EncounterName}: {entry.EncounterName}"));
            if (!string.IsNullOrEmpty(entry.EncounterType))
                sb.AppendLine(CreateDocxParagraph($"{text.EncounterType}: {entry.EncounterType}"));
        }

        if (includeDetailed && !string.IsNullOrEmpty(entry.LegalityReportVerbose))
        {
            sb.AppendLine(CreateDocxParagraph(text.ExpandDetailedReport, true));
            var lines = entry.LegalityReportVerbose.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in lines)
                sb.AppendLine(CreateDocxParagraph(line, false, 18));
        }
    }

    private static string CreateDocxEntryHeader(PokemonReportEntry entry, int entryIndex, Dictionary<DocxPlacementKey, DocxImagePlacement> imageIds, string shinyMark, string alphaMark, string formDisplay, BoxReportText text)
    {
        var title = $"#{entry.Species:D4} {entry.SpeciesName}{formDisplay}{shinyMark}{alphaMark}　Lv.{entry.Level}";
        var subtitle = !string.IsNullOrEmpty(entry.Nickname) && entry.Nickname != entry.SpeciesName ? $"{text.Nickname}: {entry.Nickname}" : "";
        if (entry.IsEgg)
            subtitle = string.IsNullOrEmpty(subtitle) ? text.Egg : $"{subtitle}　{text.Egg}";
        var location = entry.BoxIndex >= 0 ? $"{text.Location}: {entry.BoxName} · {text.Slot} {entry.SlotIndex + 1}" : text.Location;
        var types = string.Join(" / ", new[] { entry.Type1Name, entry.Type2Name }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var spriteKey = new DocxPlacementKey(entryIndex, DocxPlacementKind.Sprite);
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
        sb.AppendLine("<w:tbl><w:tblPr><w:tblW w:w=\"9360\" w:type=\"dxa\"/><w:tblBorders><w:top w:val=\"single\" w:sz=\"8\" w:color=\"1F4E78\"/><w:left w:val=\"single\" w:sz=\"8\" w:color=\"1F4E78\"/><w:bottom w:val=\"single\" w:sz=\"8\" w:color=\"1F4E78\"/><w:right w:val=\"single\" w:sz=\"8\" w:color=\"1F4E78\"/><w:insideH w:val=\"single\" w:sz=\"4\" w:color=\"C7D9E4\"/><w:insideV w:val=\"single\" w:sz=\"4\" w:color=\"C7D9E4\"/></w:tblBorders><w:tblLayout w:type=\"fixed\"/></w:tblPr><w:tblGrid><w:gridCol w:w=\"2200\"/><w:gridCol w:w=\"7160\"/></w:tblGrid>");
        sb.Append($"<w:tr><w:tc><w:tcPr><w:tcW w:w=\"9360\" w:type=\"dxa\"/><w:gridSpan w:val=\"2\"/><w:shd w:val=\"clear\" w:fill=\"1F4E78\"/></w:tcPr>{CreateDocxCellParagraph(title, true, "FFFFFF", 27)}</w:tc></w:tr>");
        sb.Append($"<w:tr><w:tc><w:tcPr><w:tcW w:w=\"2200\" w:type=\"dxa\"/><w:shd w:val=\"clear\" w:fill=\"F2F8FC\"/></w:tcPr>{sprite}</w:tc><w:tc><w:tcPr><w:tcW w:w=\"7160\" w:type=\"dxa\"/></w:tcPr>{CreateDocxCellParagraph(subtitle, false, "243447", 20)}{CreateDocxCellParagraph($"{text.Type}: {types}", false, "243447", 20)}{CreateDocxCellParagraph(location, false, "587080", 18)}</w:tc></w:tr>");
        sb.AppendLine("</w:tbl>");
        return sb.ToString();
    }

    private static string CreateDocxCellParagraph(string text, bool bold, string color, int fontSize = 20)
    {
        var escaped = System.Security.SecurityElement.Escape(text);
        var boldTag = bold ? "<w:b/>" : "";
        return $"<w:p><w:pPr><w:spacing w:after=\"40\"/><w:jc w:val=\"left\"/></w:pPr><w:r><w:rPr><w:rFonts w:ascii=\"Aptos\" w:hAnsi=\"Aptos\" w:eastAsia=\"Microsoft YaHei\"/>{boldTag}<w:color w:val=\"{color}\"/><w:sz w:val=\"{fontSize}\"/></w:rPr><w:t xml:space=\"preserve\">{escaped}</w:t></w:r></w:p>";
    }

    private static string CreateDocxImageParagraph(DocxImagePlacement placement, int widthPx, int heightPx)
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
                            <wp:docPr id="{placement.DrawingId}" name="Picture {placement.DrawingId}"/>
                            <a:graphic xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
                                <a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/picture">
                                    <pic:pic xmlns:pic="http://schemas.openxmlformats.org/drawingml/2006/picture">
                                        <pic:nvPicPr>
                                            <pic:cNvPr id="{placement.DrawingId}" name="sprite.png"/>
                                            <pic:cNvPicPr/>
                                        </pic:nvPicPr>
                                        <pic:blipFill>
                                            <a:blip r:embed="rId{placement.RelationshipId}"/>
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
    private static string CreateDocxInlineImage(DocxImagePlacement placement, int widthPx, int heightPx)
    {
        long widthEmu = widthPx * 9525;
        long heightEmu = heightPx * 9525;

        return $"""
            <w:r>
                <w:drawing>
                    <wp:inline distT="0" distB="0" distL="0" distR="0">
                        <wp:extent cx="{widthEmu}" cy="{heightEmu}"/>
                        <wp:docPr id="{placement.DrawingId}" name="Icon {placement.DrawingId}"/>
                        <a:graphic xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
                            <a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/picture">
                                <pic:pic xmlns:pic="http://schemas.openxmlformats.org/drawingml/2006/picture">
                                    <pic:nvPicPr>
                                        <pic:cNvPr id="{placement.DrawingId}" name="icon.png"/>
                                        <pic:cNvPicPr/>
                                    </pic:nvPicPr>
                                    <pic:blipFill>
                                        <a:blip r:embed="rId{placement.RelationshipId}"/>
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
