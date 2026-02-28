# QuestPDF Engine Technical Reference

## Package Information

- **Package**: `QuestPDF` 2026.2.2
- **License**: Community (free for individuals and organizations with annual revenue < $1M)
- **Target**: .NET 10
- **NuGet**: https://www.nuget.org/packages/QuestPDF

## Implementation File

`BoxReportGenerator.QuestPDF.cs` — A partial class of `BoxReportGenerator`.

## Entry Point

```csharp
private void GenerateQuestPDF(List<PokemonReportEntry> entries, string path, ReportSummary? summary)
```

Called when `BoxReportOptions.PdfEngine == PdfEngine.QuestPDF`.

## Architecture

The QuestPDF implementation uses a **compositional pattern** where each section of the report
is composed by a dedicated method:

```
GenerateQuestPDF()
├── ComposeQuestSummary()       — Summary header (trainer info, statistics)
├── ComposeQuestEntry()         — Per-Pokémon entry container
│   ├── ComposeQuestTypeRow()   — Type icons and names
│   ├── ComposeQuestBasicInfo() — PID, nature, stats table, OT info
│   ├── ComposeQuestMoves()     — Move list with PP
│   ├── ComposeQuestGameSpecific() — Tera type, Dynamax, Alpha
│   ├── ComposeQuestAdditionalInfo() — Origin, met location, date
│   ├── ComposeQuestRibbons()   — Ribbon icons and names
│   └── ComposeQuestLegality()  — Legal/illegal status + verbose report
```

## Key Design Decisions

### 1. License Configuration
```csharp
QuestPDF.Settings.License = LicenseType.Community;
```
Set at the beginning of each generation call to ensure correct license type.

### 2. Namespace Conflict Resolution
```csharp
using SysImageFormat = System.Drawing.Imaging.ImageFormat;
```
QuestPDF defines its own `ImageFormat` in `QuestPDF.Infrastructure`, which conflicts with
`System.Drawing.Imaging.ImageFormat`. Resolved via type alias.

### 3. Image Handling
Bitmap images are converted to byte arrays via `MemoryStream` before passing to QuestPDF:
```csharp
using var ms = new MemoryStream();
entry.SpriteImage.Save(ms, SysImageFormat.Png);
var bytes = ms.ToArray();
row.ConstantItem(55).AlignMiddle().Image(bytes).FitArea();
```

### 4. CJK Font Selection
```csharp
private static string GetQuestPdfFontFamily()
```
Checks for available system CJK fonts in order of preference:
SimHei → Microsoft YaHei → SimSun → KaiTi

### 5. Stats Table
Uses QuestPDF's native `Table` descriptor with 7 columns (label + 6 stats),
5 rows (header + base stats + IVs + EVs + actual stats).

### 6. Automatic Pagination
QuestPDF handles page breaks automatically. The footer includes page numbers:
```
第 1 / 3 页
```

## Dependencies

- `QuestPDF` 2026.2.2
- `System.Drawing.Common` (for Bitmap → byte[] conversion)
- `AutoModPlugins.GUI` models (`PokemonReportEntry`, `ReportSummary`, etc.)

## Testing

Integration tests in `AutoModTests/PdfEngineTests.cs`:
- `QuestPDF_GenerateMinimalPdf_ShouldCreateFile` — Verifies file creation
- `QuestPDF_GenerateDocumentWithTable_ShouldNotThrow` — Verifies table rendering
- `QuestPDF_GenerateMultiPageDocument_ShouldSucceed` — Verifies multi-page output
