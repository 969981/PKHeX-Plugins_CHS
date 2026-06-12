# PDF 导出指南

更新时间: 2026-06-12

## 当前实现

盒子报告的 PDF 导出当前统一使用 **QuestPDF**。

它负责：

- 页面布局
- 图片嵌入
- 表格渲染
- 自动分页
- CJK 文本输出

## 对话框行为

在导出对话框中：

- `缎带` 默认勾选
- `PDF 文档` 默认勾选
- `Markdown` 默认不勾选
- 勾选 `PDF 文档` 后，会显示 `PDF 使用 QuestPDF 引擎导出`
- 不需要额外选择 PDF 子模式

如果当前环境中 `QuestPDF` 不可用：

- `PDF 文档` 选项会被禁用
- Tooltip 会显示不可用原因

## 依赖要求

PDF 导出依赖以下文件正确部署到插件目录：

```text
plugins/santacrab2/
├── AutoModPlugins.dll
├── AutoModPlugins.deps.json
├── QuestPDF.dll
└── runtimes/win-x64/native/
    ├── QuestPdfSkia.dll
    ├── qpdf.dll
    ├── zlib1.dll
    ├── libgcc_s_seh-1.dll
    ├── libstdc++-6.dll
    └── libwinpthread-1.dll
```

## 代码入口

相关文件：

- `GUI/BoxReport/BoxReportGenerator.PDF.cs`
- `GUI/BoxReport/BoxReportGenerator.QuestPDF.cs`
- `GUI/BoxReport/QuestPdfHelper.cs`

行为：

1. `GeneratePDF(...)` 检查 `QuestPdfHelper.IsAvailable`
2. 可用时调用 `GenerateQuestPDF(...)`
3. 不可用时抛出明确异常

## 验证建议

推荐验证：

```powershell
dotnet test AutoModTests.csproj --filter "GenerateReport_PDF_CreatesFile|GenerateReport_PDF_WithManyRibbons_CreatesFile|GenerateReport_PDF_WithSprite_IsLargerThanWithoutSprite|FullyQualifiedName~PdfEngineTests"
```

如果需要做整组报告验证：

```powershell
dotnet test AutoModTests.csproj --filter "FullyQualifiedName~BoxReportGeneratorTests"
```

## 相关文档

- `QuestPDF-Technical-Reference.md`
- `QuestPDF-TypeInitializationException修复.md`
- `QuestPDF单引擎化说明.md`
- `QuestPDF缎带精灵图与多语言修复说明.md`
