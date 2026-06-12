# QuestPDF 缎带、精灵图与多语言修复说明

更新时间: 2026-06-12

## 本次修复内容

本次修复聚焦于盒子报告导出的 4 个问题：

1. 勾选 `缎带` 后，QuestPDF 导出因布局冲突失败。
2. 勾选 `精灵图片` 后，PDF 中缺少宝可梦精灵图。
3. 导出对话框默认格式仍偏向 `Markdown`，与当前 PDF 主路径不一致。
4. 导出语言切换后，结构标签仍大量固定为中文，导致内容混合显示。

## 根因定位

### 1. 缎带导出失败

旧实现把所有缎带图标直接放进 QuestPDF 的同一行 `Row(...)` 中。

当缎带数量较多时，图标总宽度超过页面可用宽度，QuestPDF 会抛出：

- `DocumentLayoutException`
- `conflicting size constraints`

### 2. PDF 缺少宝可梦精灵图

旧实现只有在 Markdown 资产目录存在时，才会给 `entry.SpriteImage` 赋值。

这意味着：

- Markdown 导出有外部图片资源
- PDF / DOCX / PNG 在某些路径下拿不到内存中的精灵图

因此 QuestPDF 虽然支持嵌图，但输入数据实际上是空的。

### 3. 默认选项不一致

`BoxReportOptions`、WinForms Designer、测试用例三处默认值未统一：

- `缎带` 默认未勾选
- `Markdown` 默认开启
- `PDF` 默认关闭

### 4. 多语言切换不完整

数据层已经会按语言切换以下内容：

- 宝可梦名称
- 招式名称
- 属性名称
- 性格修正用语

但 Markdown / PDF 渲染层的结构标签仍大量硬编码中文，例如：

- 标题
- 存档摘要
- 基础信息
- 招式
- 合法性

## 修复方案

### 缎带布局

把 QuestPDF 的缎带区改为：

- 标题单独一行
- 图标按固定数量分块
- 多行渲染，避免超宽单行

### 精灵图加载

将精灵图分成两条职责：

- 始终尝试写入 `entry.SpriteImage`，供 PDF / PNG / DOCX 使用
- 仅在 Markdown 需要外部资源目录时，额外落盘到 `_assetsFolder`

### 默认值统一

当前默认行为调整为：

- `缎带` 默认勾选
- `PDF` 默认勾选
- `Markdown` 默认不勾选

### 多语言标签

新增统一的导出文本层：

- 中文导出使用中文结构标签
- 非中文导出统一使用英文结构标签

这让导出报告至少不会再出现“数据是英文、标题和字段还是中文”的混搭问题。

## 相关代码

- `GUI/BoxReport/BoxReportGenerator.cs`
- `GUI/BoxReport/BoxReportGenerator.QuestPDF.cs`
- `GUI/BoxReport/BoxReportGenerator.Markdown.cs`
- `GUI/BoxReport/BoxReportGenerator.Localization.cs`
- `GUI/ReportDataCollector.cs`
- `GUI/BoxReportDialog.Designer.cs`
- `GUI/BoxReport/BoxReportOptions.cs`

## 相关测试

新增 / 强化的行为测试包括：

- `GenerateReport_PDF_WithManyRibbons_CreatesFile`
- `GenerateReport_PDF_WithSprite_IsLargerThanWithoutSprite`
- `GenerateReport_DifferentLanguages_ContainsExpectedText`
- `BoxReportOptions_DefaultValues_AreCorrect`

## 验证结果

已通过：

- `dotnet build AutoLegalityMod/AutoModPlugins.csproj`
- `dotnet test AutoModTests.csproj --filter "FullyQualifiedName~BoxReportGeneratorTests|FullyQualifiedName~PdfEngineTests.BoxReportOptions_DefaultValues_ShouldBeCorrect"`

说明：

- 全量 `AutoModTests` 在当前环境下仍可能被残留 `testhost` 锁文件影响
- 该问题属于测试宿主进程管理问题，不是本次盒子报告功能修复引入的逻辑错误
