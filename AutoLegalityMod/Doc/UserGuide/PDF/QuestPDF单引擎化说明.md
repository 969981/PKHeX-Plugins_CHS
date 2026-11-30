# QuestPDF 单引擎化说明

更新时间: 2026-11-30

## 目标

将盒子报告的 PDF 导出从“双引擎模式”收敛为“QuestPDF 单引擎模式”，降低依赖冲突、运行时回退复杂度和维护成本。

## 本次改动

### 1. 用户界面

文件：

- `GUI/BoxReportDialog.cs`
- `GUI/BoxReportDialog.Designer.cs`

调整：

- 删除 PDF 引擎选择 UI
- 删除 `PdfSharpCore` 相关单选项
- 删除 `图片转PDF / 原生PDF` 子模式 UI
- 勾选 PDF 时只显示一行说明：`PDF 使用 QuestPDF 引擎导出`

### 2. 导出逻辑

文件：

- `GUI/BoxReport/BoxReportGenerator.PDF.cs`

调整：

- `GeneratePDF(...)` 改为只调用 `GenerateQuestPDF(...)`
- `QuestPDF` 不可用时直接抛出用户可读异常
- `QuestPDF` 运行失败时保留原始异常为 `InnerException`
- 删除 `PdfSharpCore` 回退逻辑

### 3. 项目依赖

文件：

- `AutoModPlugins.csproj`

调整：

- 删除 `PdfSharpCore`
- 删除直接 `SixLabors.ImageSharp` 引用
- 保留 `QuestPDF`

### 4. 移除历史兼容选项（2026-11-30）

删除已经不影响导出行为的 `PdfEngine` 和 `NativePDF` 公共配置，并删除旧生成器备份及虚假双引擎测试。第三方调用方应移除对旧属性的赋值，使用 `ExportPDF` 控制导出。旧 JSON 中的未知属性按默认 System.Text.Json 行为忽略。

QuestPDF 升级至 2026.9.2，原生库名称为 `questpdf_skia.dll`、`questpdf_qpdf.dll`。新版原生加载、Office 文件结构及原子写入回归以本轮 CI 为准。

## 删除内容

文件：

- `GUI/BoxReport/CjkFontResolver.cs`

原因：

- 该文件只服务于 `PdfSharpCore` 原生文本模式
- 在 QuestPDF 单引擎化后不再需要

## 验证结果

执行通过：

```powershell
dotnet build AutoLegalityMod/AutoModPlugins.csproj -c Debug
dotnet test AutoModTests.csproj --filter "GenerateReport_PDF_CreatesFile|GenerateReport_AllFormats_CreatesAllFiles|FullyQualifiedName~PdfEngineTests"
dotnet test AutoModTests.csproj --filter "FullyQualifiedName~BoxReportGeneratorTests"
```

结果：

- Debug 构建成功
- PDF 相关测试通过
- BoxReportGeneratorTests 全量通过

## 取舍

### 优点

- 移除了最容易出兼容问题的 `PdfSharpCore`
- 消除了 `ImageSharp` 版本冲突链路
- 运行时行为更可预测
- 文档、UI、测试都更容易维护

### 代价

- 不再有第二套 PDF 引擎作为回退
- 若 `QuestPDF` 在某个环境不可用，PDF 功能会直接禁用，而不是退回旧引擎

## 结论

在当前项目里，`QuestPDF` 已经足以覆盖盒子报告的 PDF 输出需求。相比继续维护双引擎，单引擎方案更稳、更轻，也更符合插件环境的长期维护方向。
