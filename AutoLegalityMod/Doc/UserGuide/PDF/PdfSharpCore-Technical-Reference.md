# PdfSharpCore Engine Technical Reference

## Package Information

- **Package**: `PdfSharpCore` 1.3.67
- **License**: MIT
- **Target**: .NET 10
- **NuGet**: https://www.nuget.org/packages/PdfSharpCore

## Implementation File

`BoxReportGenerator.PDF.cs` — A partial class of `BoxReportGenerator`.

## Entry Point

```csharp
private void GeneratePdfSharpCore(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
```

Called when `BoxReportOptions.PdfEngine == PdfEngine.PdfSharpCore`.

## Sub-modes

PdfSharpCore supports two rendering modes controlled by `BoxReportOptions.NativePDF`:

### Image Mode (default, `NativePDF = false`)

```csharp
private void GenerateImagePDF(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
```

1. Generates a PNG image using `GeneratePNG()`
2. Creates a single-page PDF with the image embedded
3. Page dimensions match the image dimensions

**Pros**: Pixel-perfect output identical to PNG export  
**Cons**: Large file size, text not selectable/searchable

### Native Mode (`NativePDF = true`)

```csharp
private void GenerateNativePDF(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
```

Uses PdfSharpCore's `XGraphics` API to draw text and images directly onto PDF pages.

**Pros**: Small file size, selectable text  
**Cons**: Manual page break management, CJK font configuration required

## CJK Font Support

### CjkFontResolver

`CjkFontResolver.cs` implements `PdfSharpCore.Fonts.IFontResolver` for CJK character support:

```csharp
if (PdfSharpCore.Fonts.GlobalFontSettings.FontResolver == null)
{
    PdfSharpCore.Fonts.GlobalFontSettings.FontResolver = new CjkFontResolver();
}
```

**Font priority**: SimHei → Microsoft YaHei → SimSun → KaiTi → Arial

Supports both `.ttf` and `.ttc` font files with TTC extraction capability.

### GetCjkFontName

```csharp
private static string GetCjkFontName()
```

Returns the system font family name for use with `XFont` constructor.

## Native Mode Architecture

```
GenerateNativePDF()
├── Configure CjkFontResolver
├── Create XFont instances (title, heading, normal, small)
├── Draw summary section
├── For each entry:
│   ├── Check page overflow → add new page if needed
│   ├── DrawPdfEntry()
│   │   ├── Draw sprite image
│   │   ├── Draw species name + level
│   │   ├── Draw type icons + names
│   │   ├── Draw stats (aligned text columns)
│   │   ├── Draw moves with type icons
│   │   ├── Draw game-specific info
│   │   ├── Draw ribbon icons + names
│   │   └── Draw legality report
│   └── Draw separator line
└── document.Save(path)
```

## Manual Page Management

```csharp
if (yPos > pageHeight - 150)
{
    page = document.AddPage();
    page.Size = PdfSharpCore.PageSize.A4;
    gfx = XGraphics.FromPdfPage(page);
    yPos = 40;
}
```

Each entry checks if there's enough vertical space remaining. If not, a new page is created.

## Text Wrapping

```csharp
private static double DrawWrappedText(XGraphics gfx, string text, XFont font, 
    XBrush brush, double x, double y, double maxWidth, double lineHeight)
```

Character-by-character width measurement for CJK-safe text wrapping.

## Dependencies

- `PdfSharpCore` 1.3.67
- `System.Drawing.Common` (for `Image`, `Bitmap`, `ImageFormat`)
- `AutoModPlugins.GUI` models
