# BoxReportGenerator 重构指南

## 概述

`BoxReportGenerator` 类已被重构为部分类（Partial Classes）并移至 `AutoLegalityMod\GUI\BoxReport` 目录下。

## 文件结构

- **BoxReportGenerator.cs**
  - 包含核心逻辑、构造函数和 `GenerateReport` 方法。
  - 负责协调各种报告生成器。

- **BoxReportGenerator.Markdown.cs**
  - 包含生成 Markdown 格式报告的逻辑。
  - `GenerateMarkdown` 方法。

- **BoxReportGenerator.Image.cs**
  - 包含生成 PNG 图片报告的逻辑。
  - `GeneratePNG` 方法。

- **BoxReportGenerator.PDF.cs**
  - 包含生成 PDF 格式报告的逻辑。
  - 支持原生 PDF 生成（推荐）和旧版图片 PDF 生成。
  - `GeneratePDF`, `GenerateNativePDF`, `GenerateImagePDF` 方法。
  - 使用 `CjkFontResolver` 处理中日韩字体。

- **BoxReportGenerator.DOCX.cs**
  - 包含生成 Word (DOCX) 格式报告的逻辑。
  - 使用 Open XML 标准直接生成。
  - `GenerateDOCX` 方法。

- **PokemonReportEntry.cs**
  - 定义单个宝可梦报告条目的数据结构。
  - 包含所有需要显示在报告中的属性。

- **BoxReportOptions.cs**
  - 定义生成报告的配置选项。

- **BoxReportResult.cs**
  - 定义报告生成的结果。

- **CjkFontResolver.cs**
  - 辅助类，用于 PDF 生成时的字体解析，确保中文正常显示。

## 关键更改

1. **目录结构优化**: 所有相关文件都放在 `BoxReport` 子目录中，便于管理。
2. **职责分离**: 每种格式的生成逻辑独立，修改一种格式不会影响其他格式。
3. **数据类提取**: `PokemonReportEntry`, `BoxReportOptions`, `BoxReportResult` 被提取为独立文件。
4. **字体支持**: 增强了 PDF 的中文字体支持。
5. **Open XML**: DOCX 生成不再依赖第三方专用库，而是直接使用 XML 结构，减少了依赖。

## 使用示例

```csharp
var options = new BoxReportOptions
{
    ExportMarkdown = true,
    ExportPDF = true,
    NativePDF = true,
    IncludeSprite = true,
    LanguageId = 9 // 中文
};

var generator = new BoxReportGenerator(options, outputFolder);
var result = generator.GenerateReport(pkList, saveFile);
```
