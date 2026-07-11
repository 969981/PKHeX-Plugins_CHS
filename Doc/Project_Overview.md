# PKHeX-Plugins santacrab2 项目说明

## 1. 项目定位

本项目是 PKHeX 的插件集合，基于 `PKHeX.Core` 和 PKHeX 的插件接口，为存档编辑、宝可梦合法化、批量处理、实时通信和报告导出提供扩展能力。

项目的主要插件程序集为 `AutoModPlugins.dll`，目标运行环境为 Windows + .NET 10.0。项目同时包含不依赖 UI 的核心类库、增强类库、实时注入类库和 xUnit 测试项目。

## 2. 核心能力

### 2.1 自动合法化

- 将 Showdown Set 转换为符合 PKHeX 合法性校验的宝可梦。
- 根据存档版本、训练家信息、遭遇来源、形态、招式和道具选择合法来源。
- 支持自定义训练家、版本优先级、球种、对战状态和战斗构筑。
- 处理不同世代之间的转移、形态和来源限制。

### 2.2 活体图鉴与闪光图鉴

- 生成普通活体图鉴、全形态图鉴和闪光图鉴。
- 根据游戏内闪光锁、派送来源和遭遇类型判断是否可以生成闪光。
- 无法保持闪光时，按合法来源自动回退，避免把非法闪光写入存档。
- ZA 支持合法兼容转移来源和 Alpha 回退。
- 推荐战斗构筑会优先使用推荐的原始性格；若游戏来源固定性格，则回退到合法的薄荷修正或其他合法来源。

### 2.3 箱子批量工具

入口为 `工具 > 自动合法插件 > 梦想佳小工具`。

`箱子工具` 已按功能分组：

| 分类 | 功能 |
| --- | --- |
| 合法化与构建 | 批量合法化、添加合规缎带、设置重学技能、完美状态、智能努力值与性格 |
| 清理与修复 | OT 替换、训练家垃圾字节清除、最终结束符修复、相遇日期、追踪码清理 |
| 性别与蛋 | 批量转蛋、公母设置、随机性别、翻转性别 |

`导出箱子报告` 保留为梦想佳小工具下的独立入口。

### 2.4 盒子报告导出

盒子报告支持以下格式：

- Markdown：摘要、目录、可跳转条目、能力值、招式、来源和合法性报告。
- PDF：使用 QuestPDF 生成，支持图片、缎带和游戏特殊字段。
- DOCX：使用 Open XML 生成，包含摘要表格、精灵头部、分区布局和 A4 页面设置。
- 图片：支持 PNG、JPG、BMP、GIF；支持三列卡片和单列详情布局。
- Excel：支持冻结首行、自动筛选、状态着色、摘要页、精灵图片和完整扩展字段。

报告数据由 `ReportDataCollector` 统一采集，再由各格式导出器渲染，避免每种格式重复读取 PKM 数据。

## 3. 项目结构

```text
PKHeX-Plugins-santacrab2/
├── AutoLegalityMod/              # WinForms 插件主体和用户入口
│   ├── GUI/                       # 设置、导入、LiveHeX、报告对话框
│   │   └── BoxReport/             # Markdown/PDF/DOCX/图片/Excel 导出
│   ├── Plugins/                   # 插件功能入口
│   │   └── CustomTools/           # 箱子批量工具实现
│   └── Resources/text/            # 多语言菜单和界面文本
├── PKHeX.Core.AutoMod/            # 自动合法化、重生、活体图鉴核心
├── PKHeX.Core.Enhancements/       # Showdown、队伍和其他增强功能
├── PKHeX.Core.Injection/          # LiveHeX 和主机通信支持
├── PKHeX.Core.AutoMod.Worker/     # 后台生成和任务协议
├── AutoModTests/                  # xUnit 单元测试和集成测试
└── Doc/                           # 项目文档、修复记录和开发指南
```

## 4. 关键代码边界

### 4.1 插件 UI 层

位置：`AutoLegalityMod/`

负责菜单注册、WinForms 界面、用户输入、语言切换和导出任务启动。UI 层不应复制合法化规则；需要生成或判断宝可梦时，应调用核心类库。

### 4.2 自动合法化核心

位置：`PKHeX.Core.AutoMod/`

主要入口包括：

- `APILegality`：合法化 API、遭遇优先级和请求匹配策略。
- `Legalizer`：根据模板寻找并生成合法实体。
- `ShowdownEdits`：应用性格、能力、招式、努力值和其他模板字段。
- `ModLogic`：活体图鉴、闪光请求、兼容转移和构筑回退。

### 4.3 报告导出层

位置：`AutoLegalityMod/GUI/BoxReport/`

- `ReportDataCollector.cs`：从 PKM 和存档收集统一报告模型。
- `PokemonReportEntry.cs`：单只宝可梦报告数据。
- `BoxReportGenerator.cs`：收集范围、生成摘要和调度格式导出。
- `BoxReportGenerator.Markdown.cs`：Markdown 导出。
- `BoxReportGenerator.QuestPDF.cs`：QuestPDF 导出。
- `BoxReportGenerator.DOCX.cs`：DOCX Open XML 导出。
- `BoxReportGenerator.Image.cs`：PNG/JPG/BMP/GIF 图片导出。
- `BoxReportGenerator.Excel.cs`：Excel Open XML 导出。
- `BoxReportOptions.cs`：报告内容、格式、图片布局和图片格式配置。

### 4.4 测试层

位置：`AutoModTests/`

测试覆盖合法化、活体图鉴、闪光锁、推荐构筑、批量工具、报告导出、图片格式、Excel/DOCX XML 结构和 PDF 生成。

## 5. 构建环境

### 5.1 环境要求

- Windows
- .NET 10.0 SDK
- 可正常构建的 PKHeX 主仓库源码，或项目中可用的依赖 DLL
- Visual Studio 2026、JetBrains Rider 或其他支持 .NET 10.0 的 IDE

### 5.2 构建插件

在插件仓库目录执行：

```powershell
dotnet build AutoLegalityMod\AutoModPlugins.csproj -c Release --no-restore
```

输出插件通常位于：

```text
AutoLegalityMod\bin\Release\net10.0-windows\AutoModPlugins.dll
```

当检测到 PKHeX 主仓库项目引用时，构建脚本会将插件和相关依赖复制到 PKHeX 的插件输出目录。

### 5.3 运行测试

运行全部测试：

```powershell
dotnet test AutoModTests\AutoModTests.csproj -c Release --no-restore
```

只运行盒子报告测试：

```powershell
dotnet test AutoModTests\AutoModTests.csproj -c Release --no-restore --filter "FullyQualifiedName~BoxReportGeneratorTests"
```

只运行活体图鉴相关测试：

```powershell
dotnet test AutoModTests\AutoModTests.csproj -c Release --no-restore --filter "FullyQualifiedName~LivingDex"
```

## 6. 安装与使用

1. 构建 `AutoModPlugins.dll`。
2. 在 `PKHeX.exe` 所在目录创建 `plugins` 文件夹，或使用项目构建脚本生成的插件目录。
3. 将插件 DLL 和构建输出的依赖文件放入 `plugins` 目录。
4. 启动 PKHeX。
5. 在 `工具 > 自动合法插件` 菜单中使用对应功能。

从网络下载的 DLL 如果被 Windows 标记为来自其他计算机，需要先解除文件阻止，否则插件可能无法加载。

## 7. 开发约定

- 合法性判断优先使用 PKHeX.Core 的分析结果，不通过硬编码绕过校验。
- 生成逻辑应区分“用户明确请求”和“自动推荐配置”；明确请求优先级更高。
- 闪光请求必须同时考虑物种、形态、遭遇来源、版本和闪光锁。
- 导出格式共享 `PokemonReportEntry`，不要在单个渲染器中重新采集 PKM 字段。
- 新增用户可见菜单或界面控件时，同步补充英文、简体中文和繁体中文文本键。
- 批量操作需要保留原有的空槽跳过、取消和异常处理行为。
- 修改共享合法化逻辑后，应补充覆盖不同游戏版本和来源的测试。

## 8. 文档索引

- [ProjectStructure.md](ProjectStructure.md)：目录和模块索引。
- [DevGuide/](DevGuide/)：开发设计和技术说明。
- [Bug_fix/](Bug_fix/)：问题修复记录。
- [UserGuide/](UserGuide/)：用户操作指南。
- [ChangeLog/](ChangeLog/)：版本和功能变更记录。

## 9. 2026-07-11 优化记录

### 9.1 报告导出

- 报告生成支持 `CancellationToken` 和进度回调，WinForms 导出不再同步占用 UI 线程。
- 导出对话框增加后台执行、进度条、取消导出和窗口关闭保护。
- 报告文件名改为带毫秒和 GUID 的唯一 stem，连续导出不会覆盖旧文件。
- `BoxReportResult` 增加 `Warnings`，图片和条目处理异常会反馈给调用方。
- DOCX、Excel 图片编码增加 PNG 字节缓存，相同资源在一次导出中复用内存。
- GIF 选项改为“兼容格式”，当前输出是静态 GIF，不伪装成动图。
- DOCX、Excel 回归测试增加 ZIP/XML 核心部件检查。

### 9.2 合法化与全图鉴

- 新增 `APILegalitySettingsScope`，统一保存和恢复可变合法化配置，并串行化临时设置，避免并发生成时污染全局状态。
- 普通活图鉴、转移活图鉴和活蛋图鉴入口使用配置作用域。
- 增加 ZA、SWSH、BDSP、LGPE 的显式闪光请求测试，验证闪光状态和最终合法性。
- 保留全部主要游戏版本的活图鉴完整性测试，并增加配置作用域恢复测试。

### 9.3 构建与质量

- `PKHeX.Core.AutoMod` 默认不再在构建后覆盖 Git 跟踪的 `deps` DLL；需要刷新回退依赖时显式传入 `-p:SyncFallbackDependencies=true`。
- README 中的构建目标统一为 `net10.0` / `net10.0-windows`。
- 修复 PDF 测试中可空招式数组的编译警告。

### 9.4 验证命令

```powershell
dotnet test AutoModTests\AutoModTests.csproj -c Release --no-restore --filter "FullyQualifiedName~BoxReportGeneratorTests"
dotnet test AutoModTests\AutoModTests.csproj -c Release --no-restore --filter "FullyQualifiedName~LivingDexTests|FullyQualifiedName~SpecificGameTests"
```

本轮定向验证结果：报告、活图鉴和指定游戏矩阵共 `114/114` 通过，且编译警告已清零。全量 `dotnet test` 在 10 分钟上限内未完成，未产生失败汇总；测试列表显示完整闪光图鉴和性能模拟是主要耗时来源，因此后续应把长耗时测试拆分为独立 CI 阶段。

后续可继续补充 Office/LibreOffice 实际打开验证，以及把 `EncounterMovesetGenerator` 等其他全局可变状态纳入同一作用域。
