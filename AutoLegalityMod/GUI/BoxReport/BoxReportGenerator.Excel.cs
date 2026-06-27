using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace AutoModPlugins.GUI;

public partial class BoxReportGenerator
{
    /// <summary>
    /// Generates an Excel (.xlsx) spreadsheet report using Open XML format.
    /// 使用 Open XML 格式生成 Excel (.xlsx) 电子表格报告。
    /// </summary>
    private void GenerateExcel(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
    {
        var includeImages = _options.ExcelIncludeImages && _options.IncludeSprite;
        var images = new Dictionary<int, byte[]>(); // row index (0-based from data) -> png bytes

        if (includeImages)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e.SpriteImage != null)
                {
                    try
                    {
                        using var imgMs = new MemoryStream();
                        e.SpriteImage.Save(imgMs, ImageFormat.Png);
                        images[i] = imgMs.ToArray();
                    }
                    catch { }
                }
            }
        }

        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            // [Content_Types].xml
            WriteEntry(archive, "[Content_Types].xml", GetExcelContentTypes(summary != null, images.Count > 0));

            // _rels/.rels
            WriteEntry(archive, "_rels/.rels", GetExcelRootRels());

            // xl/_rels/workbook.xml.rels
            WriteEntry(archive, "xl/_rels/workbook.xml.rels", GetExcelWorkbookRels(summary != null));

            // xl/styles.xml
            WriteEntry(archive, "xl/styles.xml", GetExcelStyles());

            // xl/sharedStrings.xml + xl/worksheets/sheet1.xml (data sheet)
            var sharedStrings = new SharedStringTable();
            var dataSheet = GenerateExcelDataSheet(entries, sharedStrings);
            WriteEntry(archive, "xl/worksheets/sheet1.xml", dataSheet);

            // Images: drawing + media + rels
            if (images.Count > 0)
            {
                int imgIdx = 1;
                foreach (var kvp in images)
                {
                    var imgEntry = archive.CreateEntry($"xl/media/image{imgIdx}.png");
                    using var imgStream = imgEntry.Open();
                    imgStream.Write(kvp.Value, 0, kvp.Value.Length);
                    imgIdx++;
                }

                WriteEntry(archive, "xl/drawings/drawing1.xml", GenerateExcelDrawing(images));
                WriteEntry(archive, "xl/drawings/_rels/drawing1.xml.rels", GenerateExcelDrawingRels(images));

                // sheet1 rels for drawing
                WriteEntry(archive, "xl/worksheets/_rels/sheet1.xml.rels", GetExcelSheet1Rels());
            }

            // Summary sheet
            if (summary != null)
            {
                var summarySheet = GenerateExcelSummarySheet(summary, sharedStrings);
                WriteEntry(archive, "xl/worksheets/sheet2.xml", summarySheet);
            }

            WriteEntry(archive, "xl/sharedStrings.xml", sharedStrings.ToXml());

            // xl/workbook.xml
            WriteEntry(archive, "xl/workbook.xml", GetExcelWorkbook(summary != null));
        }

        ms.Seek(0, SeekOrigin.Begin);
        File.WriteAllBytes(path, ms.ToArray());
    }

    private static void WriteEntry(ZipArchive archive, string entryName, string content)
    {
        var entry = archive.CreateEntry(entryName);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }

    private string GenerateExcelDataSheet(List<PokemonReportEntry> entries, SharedStringTable sst)
    {
        var sb = new StringBuilder();
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">""");

        var includeImages = _options.ExcelIncludeImages && _options.IncludeSprite;

        // Column widths — prepend image column if needed, then 序号 + data columns
        sb.AppendLine("<cols>");
        int colIdx = 1;
        if (includeImages)
        {
            sb.AppendLine($"""<col min="{colIdx}" max="{colIdx}" width="10" customWidth="1"/>""");
            colIdx++;
        }
        int[] dataWidths = [5, 6, 12, 8, 6, 6, 8, 10, 12, 12, 10, 20, 20, 20, 10, 12, 20, 20, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 15, 8, 8, 15, 15, 8, 15, 12, 10, 10, 20];
        for (int i = 0; i < dataWidths.Length; i++)
        {
            sb.AppendLine($"""<col min="{colIdx}" max="{colIdx}" width="{dataWidths[i]}" customWidth="1"/>""");
            colIdx++;
        }
        sb.AppendLine("</cols>");

        sb.AppendLine("<sheetData>");

        // Build header list
        var headerList = new List<string>();
        if (includeImages)
            headerList.Add("图片");
        headerList.AddRange([
            "序号", "编号", "种类", "形态", "等级", "性别", "闪光",
            "性格", "个性", "性格修正", "能力性格", "特性", "携带物", "精灵球",
            "属性1", "属性2",
            "个体值", "努力值", "HP", "攻击", "防御", "特攻", "特防", "速度",
            "HP", "攻击", "防御", "特攻", "特防", "速度",
            "招式",
            "TID", "SID", "训练家", "训练家语言", "TSV",
            "来源版本", "合法性",
            "盒子", "槽位", "昵称"
        ]);
        var headers = headerList.ToArray();

        // Header row (row 1, style 2 = bold)
        sb.Append("<row r=\"1\">");
        for (int c = 0; c < headers.Length; c++)
        {
            var col = GetColRef(c);
            sb.Append($"""<c r="{col}1" t="s" s="2"><v>{sst.GetIndex(headers[c])}</v></c>""");
        }
        sb.AppendLine("</row>");

        // Data rows
        int row = 2;
        int seq = 1;
        foreach (var e in entries)
        {
            sb.Append($"<row r=\"{row}\">");
            int c = 0;

            // Image column (empty cell — image placed via drawing)
            if (includeImages)
            {
                AppendStrCell(sb, row, ref c, sst, "");
            }
            // Sequence number
            AppendNumCell(sb, row, ref c, seq);
            // Species number
            AppendNumCell(sb, row, ref c, e.Species);
            // Species name
            AppendStrCell(sb, row, ref c, sst, e.SpeciesName);
            // Form
            AppendStrCell(sb, row, ref c, sst, e.FormName);
            // Level
            AppendNumCell(sb, row, ref c, e.Level);
            // Gender
            AppendStrCell(sb, row, ref c, sst, e.Gender);
            // Shiny
            AppendStrCell(sb, row, ref c, sst, e.IsShiny ? "★" : "");
            // Nature
            AppendStrCell(sb, row, ref c, sst, e.Nature);
            // Characteristic
            AppendStrCell(sb, row, ref c, sst, e.Characteristic);
            // Nature stat modifier
            AppendStrCell(sb, row, ref c, sst, e.NatureStatModifier);
            // Stat Nature
            AppendStrCell(sb, row, ref c, sst, e.HasMintNature ? e.StatNature : "");
            // Ability
            AppendStrCell(sb, row, ref c, sst, e.Ability);
            // Held Item
            AppendStrCell(sb, row, ref c, sst, e.HeldItem);
            // Ball
            AppendStrCell(sb, row, ref c, sst, e.Ball);
            // Types
            AppendStrCell(sb, row, ref c, sst, e.Type1Name);
            AppendStrCell(sb, row, ref c, sst, e.Type2Name);
            // IVs string
            AppendStrCell(sb, row, ref c, sst, e.IVs);
            // EVs string
            AppendStrCell(sb, row, ref c, sst, e.EVs);
            // IV individual
            AppendNumCell(sb, row, ref c, e.IV_HP);
            AppendNumCell(sb, row, ref c, e.IV_ATK);
            AppendNumCell(sb, row, ref c, e.IV_DEF);
            AppendNumCell(sb, row, ref c, e.IV_SPA);
            AppendNumCell(sb, row, ref c, e.IV_SPD);
            AppendNumCell(sb, row, ref c, e.IV_SPE);
            // EV individual
            AppendNumCell(sb, row, ref c, e.EV_HP);
            AppendNumCell(sb, row, ref c, e.EV_ATK);
            AppendNumCell(sb, row, ref c, e.EV_DEF);
            AppendNumCell(sb, row, ref c, e.EV_SPA);
            AppendNumCell(sb, row, ref c, e.EV_SPD);
            AppendNumCell(sb, row, ref c, e.EV_SPE);
            // Moves
            var movesText = e.Moves != null
                ? string.Join(" / ", e.Moves.Where(m => m.MoveId != 0).Select(m => m.Name))
                : "";
            AppendStrCell(sb, row, ref c, sst, movesText);
            // Trainer info
            AppendNumCell(sb, row, ref c, e.TID);
            AppendNumCell(sb, row, ref c, e.SID);
            AppendStrCell(sb, row, ref c, sst, e.OT);
            AppendStrCell(sb, row, ref c, sst, e.TrainerLanguageName);
            AppendNumCell(sb, row, ref c, (int)e.TSV);
            // Origin
            AppendStrCell(sb, row, ref c, sst, e.OriginGame);
            // Legality
            AppendStrCell(sb, row, ref c, sst, e.IsLegal ? "✅ 合法" : "❌ 非法");
            // Location
            AppendStrCell(sb, row, ref c, sst, e.BoxName);
            AppendNumCell(sb, row, ref c, e.SlotIndex >= 0 ? e.SlotIndex + 1 : 0);
            // Nickname
            var nick = (!string.IsNullOrEmpty(e.Nickname) && e.Nickname != e.SpeciesName) ? e.Nickname : "";
            AppendStrCell(sb, row, ref c, sst, nick);

            sb.AppendLine("</row>");
            row++;
            seq++;
        }

        sb.AppendLine("</sheetData>");
        // Auto filter on the header row
        sb.AppendLine($"""<autoFilter ref="A1:{GetColRef(headers.Length - 1)}{row - 1}"/>""");
        // Drawing reference (images) — must appear after sheetData and autoFilter
        if (includeImages)
            sb.AppendLine("""<drawing r:id="rId1"/>""");
        sb.AppendLine("</worksheet>");
        return sb.ToString();
    }

    private static string GenerateExcelSummarySheet(ReportSummary summary, SharedStringTable sst)
    {
        var sb = new StringBuilder();
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        sb.AppendLine("<cols>");
        sb.AppendLine("""<col min="1" max="1" width="20" customWidth="1"/>""");
        sb.AppendLine("""<col min="2" max="2" width="30" customWidth="1"/>""");
        sb.AppendLine("</cols>");
        sb.AppendLine("<sheetData>");

        int row = 1;
        void AddRow(string label, string value, bool bold = false)
        {
            var s = bold ? "2" : "0";
            sb.AppendLine($"""<row r="{row}"><c r="A{row}" t="s" s="{s}"><v>{sst.GetIndex(label)}</v></c><c r="B{row}" t="s" s="0"><v>{sst.GetIndex(value)}</v></c></row>""");
            row++;
        }

        AddRow("存档摘要", "", true);
        AddRow("训练家", $"{summary.TrainerName} ({summary.TrainerGender})");
        AddRow("TID / SID", $"{summary.TID16} / {summary.SID16}");
        if (summary.TrainerTID7 > 0)
            AddRow("完整ID", $"{summary.TrainerTID7} / {summary.TrainerSID7}");
        AddRow("游戏版本", summary.GameVersion);
        AddRow("语言", summary.Language);
        AddRow("生成时间", summary.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss"));
        row++;
        AddRow("统计", "", true);
        AddRow("宝可梦总数", summary.TotalCount.ToString());
        AddRow("♂ / ♀ / 无性别", $"{summary.MaleCount} / {summary.FemaleCount} / {summary.GenderlessCount}");
        AddRow("闪光", summary.ShinyCount.ToString());
        AddRow("合法 / 非法", $"{summary.LegalCount} / {summary.IllegalCount}");

        if (summary.OriginGameCounts.Count > 0)
        {
            row++;
            AddRow("来源版本分布", "", true);
            foreach (var kvp in summary.OriginGameCounts.OrderByDescending(x => x.Value))
                AddRow(kvp.Key, kvp.Value.ToString());
        }

        sb.AppendLine("</sheetData>");
        sb.AppendLine("</worksheet>");
        return sb.ToString();
    }

    #region Excel XML Helpers

    private static void AppendNumCell(StringBuilder sb, int row, ref int col, int value)
    {
        sb.Append($"""<c r="{GetColRef(col)}{row}"><v>{value}</v></c>""");
        col++;
    }

    private static void AppendStrCell(StringBuilder sb, int row, ref int col, SharedStringTable sst, string value)
    {
        sb.Append($"""<c r="{GetColRef(col)}{row}" t="s"><v>{sst.GetIndex(value)}</v></c>""");
        col++;
    }

    private static string GetColRef(int index)
    {
        // A..Z, AA..AZ, etc.
        if (index < 26)
            return ((char)('A' + index)).ToString();
        return ((char)('A' + index / 26 - 1)).ToString() + ((char)('A' + index % 26));
    }

    private static string GetExcelContentTypes(bool hasSummary, bool hasImages)
    {
        var sb = new StringBuilder();
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""");
        sb.AppendLine("""  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        sb.AppendLine("""  <Default Extension="xml" ContentType="application/xml"/>""");
        if (hasImages)
            sb.AppendLine("""  <Default Extension="png" ContentType="image/png"/>""");
        sb.AppendLine("""  <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>""");
        sb.AppendLine("""  <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
        if (hasSummary)
            sb.AppendLine("""  <Override PartName="/xl/worksheets/sheet2.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
        sb.AppendLine("""  <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>""");
        sb.AppendLine("""  <Override PartName="/xl/sharedStrings.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml"/>""");
        if (hasImages)
            sb.AppendLine("""  <Override PartName="/xl/drawings/drawing1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawing+xml"/>""");
        sb.AppendLine("""</Types>""");
        return sb.ToString();
    }

    private static string GetExcelRootRels()
    {
        return """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
            </Relationships>
            """;
    }

    private static string GetExcelWorkbookRels(bool hasSummary)
    {
        var sb = new StringBuilder();
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine("""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
        sb.AppendLine("""  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>""");
        if (hasSummary)
            sb.AppendLine("""  <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet2.xml"/>""");
        sb.AppendLine("""  <Relationship Id="rId10" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>""");
        sb.AppendLine("""  <Relationship Id="rId11" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/sharedStrings" Target="sharedStrings.xml"/>""");
        sb.AppendLine("""</Relationships>""");
        return sb.ToString();
    }

    private static string GetExcelWorkbook(bool hasSummary)
    {
        var sb = new StringBuilder();
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine("""<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">""");
        sb.AppendLine("""  <sheets>""");
        sb.AppendLine("""    <sheet name="宝可梦数据" sheetId="1" r:id="rId1"/>""");
        if (hasSummary)
            sb.AppendLine("""    <sheet name="存档摘要" sheetId="2" r:id="rId2"/>""");
        sb.AppendLine("""  </sheets>""");
        sb.AppendLine("""</workbook>""");
        return sb.ToString();
    }

    private static string GetExcelStyles()
    {
        return """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
              <fonts count="2">
                <font><sz val="11"/><name val="Calibri"/></font>
                <font><b/><sz val="11"/><name val="Calibri"/></font>
              </fonts>
              <fills count="2">
                <fill><patternFill patternType="none"/></fill>
                <fill><patternFill patternType="gray125"/></fill>
              </fills>
              <borders count="1">
                <border><left/><right/><top/><bottom/><diagonal/></border>
              </borders>
              <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
              <cellXfs count="3">
                <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
                <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
                <xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/>
              </cellXfs>
            </styleSheet>
            """;
    }

    private static string GetExcelSheet1Rels()
    {
        return """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/drawing" Target="../drawings/drawing1.xml"/>
            </Relationships>
            """;
    }

    private static string GenerateExcelDrawingRels(Dictionary<int, byte[]> images)
    {
        var sb = new StringBuilder();
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine("""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
        int idx = 1;
        foreach (var _ in images)
        {
            sb.AppendLine($"""  <Relationship Id="rId{idx}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image" Target="../media/image{idx}.png"/>""");
            idx++;
        }
        sb.AppendLine("""</Relationships>""");
        return sb.ToString();
    }

    /// <summary>
    /// Generates an Excel drawing XML that places sprite images in the dedicated image column (col 0) of each data row.
    /// 生成 Excel 绘图 XML，将精灵图片放置在每行数据的专用图片列。
    /// </summary>
    private static string GenerateExcelDrawing(Dictionary<int, byte[]> images)
    {
        var sb = new StringBuilder();
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine("""<xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">""");

        int imgIdx = 1;
        foreach (var kvp in images)
        {
            int dataRow = kvp.Key; // 0-based index in entries
            int excelRow = dataRow + 1; // +1 for header row (0-based in twoCellAnchor)
            // Place image in column 0 (A), spanning 1 column and 1 row
            // EMUs: sprite ≈ 68x56 pixels, 1 px = 9525 EMU
            long cx = 68 * 9525;
            long cy = 56 * 9525;
            sb.AppendLine($"""
  <xdr:twoCellAnchor editAs="oneCell">
    <xdr:from><xdr:col>0</xdr:col><xdr:colOff>19050</xdr:colOff><xdr:row>{excelRow}</xdr:row><xdr:rowOff>19050</xdr:rowOff></xdr:from>
    <xdr:to><xdr:col>0</xdr:col><xdr:colOff>{19050 + cx}</xdr:colOff><xdr:row>{excelRow}</xdr:row><xdr:rowOff>{19050 + cy}</xdr:rowOff></xdr:to>
    <xdr:pic>
      <xdr:nvPicPr>
        <xdr:cNvPr id="{imgIdx + 1}" name="sprite_{imgIdx}"/>
        <xdr:cNvPicPr><a:picLocks noChangeAspect="1"/></xdr:cNvPicPr>
      </xdr:nvPicPr>
      <xdr:blipFill>
        <a:blip xmlns:r1="http://schemas.openxmlformats.org/officeDocument/2006/relationships" r:embed="rId{imgIdx}"/>
        <a:stretch><a:fillRect/></a:stretch>
      </xdr:blipFill>
      <xdr:spPr>
        <a:xfrm><a:off x="0" y="0"/><a:ext cx="{cx}" cy="{cy}"/></a:xfrm>
        <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
      </xdr:spPr>
    </xdr:pic>
    <xdr:clientData/>
  </xdr:twoCellAnchor>
""");
            imgIdx++;
        }

        sb.AppendLine("</xdr:wsDr>");
        return sb.ToString();
    }

    #endregion
}

/// <summary>
/// Shared string table for Excel Open XML format.
/// Excel Open XML 格式的共享字符串表。
/// </summary>
internal class SharedStringTable
{
    private readonly Dictionary<string, int> _map = [];
    private readonly List<string> _list = [];

    public int GetIndex(string value)
    {
        if (_map.TryGetValue(value, out var idx))
            return idx;
        idx = _list.Count;
        _map[value] = idx;
        _list.Add(value);
        return idx;
    }

    public string ToXml()
    {
        var sb = new StringBuilder();
        sb.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.AppendLine($"""<sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" count="{_list.Count}" uniqueCount="{_list.Count}">""");
        foreach (var s in _list)
        {
            var escaped = System.Security.SecurityElement.Escape(s);
            sb.AppendLine($"""  <si><t>{escaped}</t></si>""");
        }
        sb.AppendLine("</sst>");
        return sb.ToString();
    }
}
