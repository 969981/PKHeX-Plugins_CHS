# 宝可梦盒子报告高级字段实现计划

## 目标

在不改变现有默认报告行为的前提下，将报告配置拆分为“基础信息 / 高级信息 / 导出格式”三个标签页，并让 PID、EC、RNG、遭遇来源和详细合法性诊断按需导出。

当前工作区已经存在未提交的图片报告布局改动，涉及 `ImageReportLayout`、PNG 卡片样式和图片选项控件。本计划不覆盖这些改动；实现时必须保留它们，并在 PNG 高级字段布局中兼容现有 Grid/SingleColumn 两种模式。

## 实施顺序

### 1. 扩展配置和报告条目模型

文件：

- `AutoLegalityMod/GUI/BoxReport/BoxReportOptions.cs`
- `AutoLegalityMod/GUI/BoxReport/PokemonReportEntry.cs`
- 新增 `AutoLegalityMod/GUI/BoxReport/ReportFieldVisibility.cs`

工作：

1. 新增 `[Flags] ReportAdvancedFields`：
   - `None`
   - `Identity`
   - `Rng`
   - `Encounter`
   - `DetailedLegality`
2. 在 `BoxReportOptions` 中新增 `AdvancedFields`，默认值为 `None`。
3. 保留所有现有内容布尔属性和 `VerboseLegalityReport`。
4. 为 `PokemonReportEntry` 增加高级诊断值：
   - PID/IV 方法文本
   - 遭遇名称
   - 遭遇类型
   - 高级诊断补充文本
5. 增加统一的位标记判断辅助方法，避免五个导出器分别实现不同判断逻辑。

验证：

- 默认构造的 `BoxReportOptions.AdvancedFields` 为 `None`。
- 旧调用方只设置原有属性时，行为不变。

### 2. 扩展数据采集和失败隔离

文件：

- `AutoLegalityMod/GUI/ReportDataCollector.cs`
- `AutoLegalityMod/GUI/BoxReport/BoxReportGenerator.cs`
- `AutoLegalityMod/GUI/BoxReport/BoxReportResult.cs`

工作：

1. 复用现有 PID、EC、TID、SID、TSV、HOME 追踪码字段。
2. 在采集阶段使用 `MethodFinder.Analyze(pk)` 获取 PID/IV 方法文本。
3. 使用 `LegalityAnalysis.EncounterOriginal` 获取遭遇名称和类型。
4. 保留现有简洁/详细合法性文本生成逻辑。
5. 将 RNG 和遭遇分析放在独立的安全边界内；分析失败时清空对应值，不影响基础字段。
6. 批量构建条目时隔离单只宝可梦异常：
   - 成功条目继续进入导出。
   - 失败条目增加失败计数和失败说明。
7. 扩展 `BoxReportResult`，返回成功数量、失败数量和可读失败信息。

验证：

- 空遭遇来源不会抛异常。
- 高级分析失败不会阻断其他宝可梦。
- 失败信息不会包含敏感内容或完整原始数据。

### 3. 重构报告配置界面

文件：

- `AutoLegalityMod/GUI/BoxReportDialog.Designer.cs`
- `AutoLegalityMod/GUI/BoxReportDialog.cs`

工作：

1. 将现有内容区域改为三个标签页：基础信息、高级信息、导出格式。
2. 基础页放置现有摘要、基础、位置、招式、图片、附加、游戏特殊、缎带和回忆招式选项。
3. 基础页保留简洁合法性开关。
4. 高级页新增四组复选框：标识、RNG/PID、遭遇来源、合法性诊断。
5. 高级复选框首次默认全部关闭。
6. 格式页保留 Markdown、PNG、PDF、DOCX、Excel 和图片/PDF 相关选项。
7. 保留当前工作区已有的 PNG Grid/SingleColumn 图片选项和启用状态逻辑。
8. `BuildReportOptions` 将复选框映射到 `AdvancedFields`。
9. 现有详细合法性单选逻辑改为：界面高级“详细合法性”控制显示，旧 `VerboseLegalityReport` 仍兼容。
10. 调整窗口尺寸和布局，确保 DPI 缩放下标签页、按钮和复选框不重叠。

验证：

- 默认打开对话框时高级字段全部关闭。
- 切换标签页不会丢失选项。
- PNG 未选中时图片布局选项仍禁用；选中后可用。
- 取消操作不生成文件。

### 4. 更新 Markdown 和图片报告

文件：

- `AutoLegalityMod/GUI/BoxReport/BoxReportGenerator.Markdown.cs`
- `AutoLegalityMod/GUI/BoxReport/BoxReportGenerator.Image.cs`

工作：

1. 从 Markdown 的基础信息区移出 PID/EC、TID/SID/TSV 和 HOME 追踪码。
2. 新增按 `AdvancedFields` 输出的“高级信息”小节。
3. 将 PID/EC、身份、RNG、遭遇和详细合法性分别按标记输出。
4. 为高级字段补充 Markdown 转义和空值处理。
5. PNG 卡片按选中的高级字段动态增加高度，避免固定高度裁切文本。
6. Grid 模式使用统一卡片高度，按当前报告中最大内容需求计算。
7. SingleColumn 模式保留宽卡片，并允许更多高级诊断文本换行或截断。
8. 保留现有 PNG 圆角、状态色、图片布局和图片加载容错改动。

验证：

- 默认 Markdown/PNG 不出现 PID、EC 和 RNG 字样。
- 只打开 Identity 时不出现 RNG、遭遇和详细合法性区块。
- 高级字段较多时 PNG 内容不超出卡片边界。

### 5. 更新 PDF、DOCX 和 Excel 报告

文件：

- `AutoLegalityMod/GUI/BoxReport/BoxReportGenerator.QuestPDF.cs`
- `AutoLegalityMod/GUI/BoxReport/BoxReportGenerator.DOCX.cs`
- `AutoLegalityMod/GUI/BoxReport/BoxReportGenerator.Excel.cs`

工作：

1. PDF 在基础区块之后增加可选高级信息行或表格。
2. DOCX 增加与 PDF/Markdown 一致的高级信息段落。
3. Excel 根据 `AdvancedFields` 动态追加高级列，并确保表头、数据列和列宽数量一致。
4. 详细合法性报告在 Excel 中使用可读的折叠式文本或诊断摘要，不将超长报告写入图片列。
5. 所有格式只显示适用字段，空值不生成多余行或列。

验证：

- 五种格式对同一选项集合显示相同的高级字段集合。
- Excel 未选高级字段时没有高级列。
- PDF/DOCX 在中文和英文语言下不出现乱码。

### 6. 补充本地化文本

文件：

- `AutoLegalityMod/GUI/BoxReport/BoxReportGenerator.Localization.cs`

工作：

1. 增加基础/高级/标识/RNG/遭遇/诊断等标签。
2. 为现有报告支持的语言补齐标签文本。
3. 高级字段值沿用 PKHeX 当前语言字符串；无法本地化的 PID/IV 方法类型保留稳定英文/枚举名，并使用本地化标签包裹。

验证：

- 简体中文、繁体中文、英文至少覆盖新增标签。
- 其他已支持语言回退到英文时不抛异常。

### 7. 增加测试

文件：

- `AutoModTests/BoxReportGeneratorTests.cs`
- `pkNX.Tests/BoxReportGeneratorTests.cs`

测试分组：

1. 配置：默认高级字段关闭，复选框标记映射正确，旧详细合法性配置兼容。
2. 采集：PID/EC 八位十六进制、身份字段、RNG 方法、遭遇为空和分析失败场景。
3. Markdown：高级字段按组出现/隐藏，默认报告不包含高级字段。
4. Excel：高级列按标记创建，表头和数据列保持对齐。
5. PNG：Grid 和 SingleColumn 布局在高级字段增加后仍完整输出。
6. 批量异常：单只宝可梦高级分析失败时，其余条目仍成功导出，并返回失败统计。
7. 回归：现有 PDF、DOCX、Markdown、Excel、多语言、蛋、旧世代和跨版本测试。

### 8. 验证与交付

建议执行：

```powershell
dotnet test AutoModTests\AutoModTests.csproj --filter "FullyQualifiedName~BoxReportGeneratorTests" --no-restore
dotnet test pkNX.Tests\pkNX.Tests.csproj --filter "FullyQualifiedName~BoxReportGeneratorTests" --no-restore
```

随后进行一次手动验收：

- 默认配置导出一只宝可梦。
- 仅勾选 PID/EC。
- 勾选完整高级字段并分别导出 Markdown、PNG、PDF、DOCX、Excel。
- 使用旧世代宝可梦、蛋、HOME 追踪码为空和非法样本验证隐藏/失败行为。
- 检查现有 PNG Grid/SingleColumn 两种布局未回归。

完成后再决定是否需要提交功能代码；本计划阶段不覆盖当前工作区已有的未提交图片布局改动。
