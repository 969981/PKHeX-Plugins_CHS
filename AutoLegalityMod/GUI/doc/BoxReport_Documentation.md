# 梦想佳 (DreamHome) 宝可梦盒子报告工具

更新时间: 2026-06-26

## 概述

盒子报告工具用于把当前宝可梦、队伍或盒子中的数据导出为结构化报告。当前支持：

- Markdown
- PNG
- PDF
- DOCX
- Excel

其中 **PDF 现已统一使用 QuestPDF**。

## 主要功能

### 导出范围

- 当前宝可梦
- 当前队伍
- 当前盒子
- 全部盒子
- 全部宝可梦
- 盒子范围

### 导出内容

- 存档摘要
- 基础信息
  - 包含 `性格`、`个性 (Characteristic)` 与 `个性值/PID`
- 位置信息
- 招式信息
- 回忆技能
- 精灵图片
- 附加信息
- 缎带
- 游戏特殊属性
- 合法性报告

### 图标支持

- 属性图标
- 精灵球图标
- 道具图标
- 招式属性图标
- 缎带图标

## 当前默认选项

当前导出对话框默认行为为：

- `缎带` 默认勾选
- `PDF` 默认勾选
- `Markdown` 默认不勾选

这样更符合当前 `QuestPDF` 作为主 PDF 路径的使用方式。

## 导出格式说明

| 格式 | 说明 |
|------|------|
| Markdown (.md) | 图文混排文本报告，适合网页或笔记 |
| PNG (.png) | 长图卡片式报告 |
| PDF (.pdf) | 使用 QuestPDF 生成的分页文档 |
| DOCX (.docx) | Word 文档，支持嵌入图片 |
| Excel (.xlsx) | 电子表格，可选嵌入精灵图片 |

## PDF 当前行为

### PDF 导出

PDF 导出只使用 `QuestPDF`。

导出对话框中，勾选 `PDF 文档` 后只显示一行说明。

### 不可用时的表现

如果 `QuestPDF` 当前运行环境不可用：

- `PDF 文档` 选项会被禁用
- Tooltip 会显示不可用原因

## 关键依赖

- `PKHeX.Core`
- `PKHeX.Drawing`
- `PKHeX.Drawing.PokeSprite`
- `QuestPDF 2026.2.2`

## 主要类

| 类名 | 职责 |
|------|------|
| `BoxReportDialog` | 导出配置窗口 |
| `BoxReportGenerator` | 核心导出逻辑 |
| `ReportDataCollector` | 数据收集与摘要统计 |
| `BoxReportOptions` | 报告配置选项 |
| `BoxReportResult` | 导出结果 |
| `PokemonReportEntry` | 单只宝可梦报告数据 |
| `QuestPdfHelper` | QuestPDF 运行环境探测与诊断 |

## 文件结构

```text
AutoLegalityMod/
├── GUI/
│   ├── BoxReportDialog.cs
│   ├── BoxReportDialog.Designer.cs
│   ├── BoxReport/
│   │   ├── BoxReportGenerator.cs
│   │   ├── BoxReportGenerator.PDF.cs
│   │   ├── BoxReportGenerator.QuestPDF.cs
│   │   ├── BoxReportGenerator.Image.cs
│   │   ├── BoxReportGenerator.Markdown.cs
│   │   ├── BoxReportGenerator.DOCX.cs
│   │   ├── BoxReportGenerator.Excel.cs
│   │   ├── BoxReportOptions.cs
│   │   ├── BoxReportResult.cs
│   │   ├── PokemonReportEntry.cs
│   │   └── QuestPdfHelper.cs
│   └── doc/
│       └── BoxReport_Documentation.md
├── Doc/UserGuide/
│   ├── PDF/
│   │   ├── PDF导出引擎指南.md
│   │   ├── QuestPDF-Technical-Reference.md
│   │   ├── QuestPDF-TypeInitializationException修复.md
│   │   ├── QuestPDF单引擎化说明.md
│   │   └── QuestPDF缎带精灵图与多语言修复说明.md
│   └── BoxReport/
│       └── 盒子报告多语言性格修正与位置信息修复说明.md
└── AutoModTests/
    ├── BoxReportGeneratorTests.cs
    ├── PdfEngineTests.cs
    └── QuestPdfDiagnosticTests.cs
```

## 测试

常用测试：

- `BoxReportGeneratorTests`
- `PdfEngineTests`
- `QuestPdfDiagnosticTests`

运行示例：

```bash
dotnet test PKHeX-Plugins/PKHeX-Plugins-santacrab2/AutoModTests/AutoModTests.csproj --filter "FullyQualifiedName~BoxReportGeneratorTests"
```

## 故障排查

### QuestPDF 不可用

检查：

1. 插件目录下的 `QuestPdfHelper_diagnostic.log`
2. `QuestPDF.dll` 是否与插件同目录部署
3. `AutoModPlugins.deps.json` 是否存在
4. `runtimes/win-x64/native/` 是否完整

更详细的排查说明见：

- `QuestPDF-TypeInitializationException修复.md`
- `QuestPDF单引擎化说明.md`

### 图片不显示

检查：

1. `report_xxx_assets` 文件夹是否与报告同目录
2. 是否移动或重命名了 assets 文件夹
3. 分享时是否打包了整个导出目录
