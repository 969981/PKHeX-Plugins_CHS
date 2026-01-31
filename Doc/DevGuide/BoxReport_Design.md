# 梦想佳 (DreamHome) 宝可梦盒子报告工具 - 设计文档

## 1. 概述 (Overview)
本功能旨在为“梦想佳 (DreamHome)”插件集增加一项新功能：**宝可梦盒子报告导出**。该功能允许用户导出选中范围内的宝可梦详细信息，包括基础数据、合法性检测报告以及精灵图片。

## 2. 功能需求 (Requirements)

### 2.1 交互入口 (Entry Point)
-   **位置**: 在“梦想佳小工具” (DreamHome / Custom Tools) 菜单下新增 “导出宝可梦报告 (Export Box Report)” 选项。
-   **交互**: 点击该选项后，弹出一个配置窗口 (Form)，即“报告生成器”。

### 2.2 配置选项 (Configuration Options)
在报告生成器窗口中，用户可以配置以下参数：

#### A. 导出范围 (Scope)
-   [ ] **当前宝可梦 (Current Pokémon)**: 仅导出主界面当前查看的宝可梦。
-   [ ] **当前队伍 (Party)**: 导出队伍中的 6 只宝可梦。
-   [ ] **当前盒子 (Current Box)**: 导出当前选中盒子内的所有宝可梦。
-   [ ] **全部盒子 (All Boxes)**: 导出存档内所有盒子中的宝可梦 (耗时较长)。
-   [ ] **指定盒子 (Selected Boxes)**: (可选高级功能) 允许勾选特定盒子。

#### B. 导出内容 (Content)
-   [ ] **基础信息**: PID, 种类, 性格, 特性, 等级, 个体值 (IVs), 努力值 (EVs)。
-   [ ] **位置信息**: 盒子名称, 槽位。
-   [ ] **配招**: 四个招式及 PP。
-   [ ] **图片**: 宝可梦的盒子图标/立绘 (Box Sprite)。
-   [ ] **合法性报告 (Legality Report)**: 详细的合法性检测结果 (如 "合法", "非法: 招式不匹配" 等)。

#### C. 导出格式 (Format)
-   [ ] **Markdown (.md)**: 图文混排的文本报告，适合网页展示或笔记。
    -   格式示例: `![Sprite](img.png) **Pikachu** - Valid`
-   [ ] **图片 (.png)**:
    -   **卡片模式**: 每只宝可梦生成一张信息卡片。
    -   **汇总模式**: (仅针对盒子/队伍) 生成一张包含多只宝可梦的汇总长图。
-   [ ] **PDF (.pdf)**: 生成便携式文档格式，包含排版好的图文信息。

#### D. 语言 (Language)
-   提供下拉菜单选择导出报告的语言 (支持 PKHeX 所有内置语言，如 简体中文, English, 日本語 等)。
-   默认为当前 PKHeX 界面语言。

## 3. 技术实现方案 (Technical Design)

### 3.1 核心类结构 (Class Structure)

-   **`BoxReportPlugin`**: 插件入口，负责注册菜单。
-   **`BoxReportDialog` (GUI)**: WinForms 窗口，包含上述 CheckBox, RadioButton, ComboBox 控件。
-   **`ReportGenerator` (Logic)**: 核心逻辑类。
    -   `GenerateReport(List<PKM> data, ReportOptions options)`

### 3.2 数据获取 (Data Retrieval)
-   利用 `ISaveFileProvider` 获取 `SaveFile` 对象。
-   根据 Scope 提取 `PKM` 列表。
-   **合法性检测**: 对列表中的每个 `PKM` 实例化 `LegalityAnalysis` 对象，获取 `Report(bool verbose)` 字符串。
-   **多语言支持**: 使用 `PKHeX.Core.GameInfo` 和 `PKHeX.Core.StringUtil` 获取对应语言的文本 (如招式名、特性名)。

### 3.3 导出实现细节 (Export Details)
-   **Image Source**: 使用 `PKHeX.Drawing.SpriteUtil` 获取宝可梦 Sprite (`GetSprite`)。
-   **PDF Generation**:
    -   鉴于不引入大型第三方库 (如 iTextSharp) 的原则，建议采用 **"绘制图片 -> 嵌入 PDF"** 的轻量级方案，或者生成 **HTML** 后调用系统打印 (如果不强制纯 PDF)。
    -   *首选方案*: 生成排版好的图片 (Bitmap)，然后将其保存为 PDF 页面 (使用简单的 PDF 封装逻辑或系统自带功能)。
-   **Markdown**: 直接进行字符串拼接，图片保存到同级 `assets` 文件夹并引用相对路径。

### 3.4 界面原型 (UI Mockup)
```
+-------------------------------------------------------+
|  宝可梦报告生成器 (Box Report Generator)              |
+-------------------------------------------------------+
|  [范围选择]                                           |
|  (o) 当前宝可梦   ( ) 当前队伍                        |
|  ( ) 当前盒子     ( ) 全部盒子                        |
|                                                       |
|  [导出内容]                                           |
|  [x] 基础信息     [x] 招式 & 数据                     |
|  [x] 图片         [x] 合法性报告                      |
|                                                       |
|  [导出格式]                                           |
|  [x] Markdown     [x] PNG 图片     [x] PDF 文档       |
|                                                       |
|  [语言选择] [ 简体中文 (CHS) v ]                      |
|                                                       |
|                   [ 开始导出 ]                        |
+-------------------------------------------------------+
```

## 4. 后续计划 (Next Steps)
1.  确认 "DreamHome" 菜单的挂载点。
2.  开发 `BoxReportDialog` 界面。
3.  实现 `ReportGenerator` 的基础文本和图片导出功能。
4.  完善 PDF 封装逻辑。
