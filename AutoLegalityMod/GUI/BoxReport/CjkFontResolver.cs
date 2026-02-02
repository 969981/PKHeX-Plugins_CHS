using System;
using System.Collections.Generic;
using System.IO;

namespace AutoModPlugins.GUI;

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
