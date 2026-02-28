# PDF 导出引擎指南 (PDF Export Engine Guide)

## 概述 / Overview

宝可梦盒子报告生成器支持两种 PDF 渲染引擎，用户可在导出 PDF 时自由选择：

| 引擎 | 版本 | 推荐程度 | 特点 |
|------|------|---------|------|
| **QuestPDF** | 2026.2.2 | ⭐ 默认推荐 | 现代流式 API，自动分页，原生表格，高质量排版 |
| **PdfSharpCore** | 1.3.67 | 兼容备选 | 传统绘制 API，支持图片模式和原生模式 |

---

## 快速开始 / Quick Start

### 1. 打开报告对话框

在 PKHeX 中，进入 **自定义工具 → 盒子报告** 打开报告生成器。

### 2. 选择导出范围

- **当前宝可梦**：仅导出当前编辑器中的宝可梦
- **当前队伍**：导出队伍中所有宝可梦
- **当前盒子**：导出当前盒子中所有宝可梦
- **全部盒子**：导出所有盒子中的宝可梦

### 3. 勾选 PDF 文档

在"导出格式"区域勾选 **PDF 文档**，引擎选择控件将启用。

### 4. 选择 PDF 引擎

- **QuestPDF**（默认）：推荐使用，生成效果最佳
- **PdfSharpCore**：选择后可进一步选择子模式
  - *图片转PDF*：先生成 PNG 图片再嵌入 PDF
  - *原生PDF*：使用 PdfSharpCore 原生文本渲染

### 5. 点击"开始导出"

选择输出目录后，报告将自动生成。

---

## 引擎对比 / Engine Comparison

### QuestPDF（推荐）

**优势：**
- ✅ 现代流式 API（Fluent API），代码可读性好
- ✅ 自动分页，无需手动管理页面溢出
- ✅ 原生表格支持，能力值展示更整齐
- ✅ 内置页码页脚（第 X / Y 页）
- ✅ 社区版免费（Community License）
- ✅ 更好的 CJK 字符渲染
- ✅ 内存占用较低

**示例效果：**
- 表格排版的能力值（种族值/个体值/努力值/实际值）
- 自动换页，页脚带页码
- 精灵图片、属性图标、缎带图标全部嵌入

### PdfSharpCore

**优势：**
- ✅ 传统 PDF 库，成熟稳定
- ✅ 支持两种子模式：图片模式和原生文本模式
- ✅ 图片模式保真度高（与 PNG 导出一致）

**劣势：**
- ⚠️ 原生模式需手动管理分页位置
- ⚠️ CJK 字体需额外配置 FontResolver
- ⚠️ 无原生表格支持，需手动计算坐标

---

## 配置选项 / Configuration

### BoxReportOptions 中的 PDF 相关属性

```csharp
public class BoxReportOptions
{
    /// <summary>导出为 PDF 文档</summary>
    public bool ExportPDF { get; set; }

    /// <summary>PDF 渲染引擎（默认 QuestPDF）</summary>
    public PdfEngine PdfEngine { get; set; } = PdfEngine.QuestPDF;

    /// <summary>PdfSharpCore 使用原生渲染（仅 PdfSharpCore 引擎生效）</summary>
    public bool NativePDF { get; set; }
}
```

### PdfEngine 枚举

```csharp
public enum PdfEngine
{
    QuestPDF,       // 默认 - 现代流式 API
    PdfSharpCore,   // 传统 PDF 引擎
}
```

---

## 内容选项 / Content Options

以下内容选项在两种引擎中都支持：

| 选项 | 说明 | 默认值 |
|------|------|--------|
| 存档摘要 | 训练家信息、宝可梦统计 | ✅ 启用 |
| 基础信息 | PID、性格、特性、能力值 | ✅ 启用 |
| 位置信息 | 盒子名称、槽位 | ✅ 启用 |
| 招式信息 | 四个招式及PP | ✅ 启用 |
| 精灵图片 | 宝可梦精灵图 | ✅ 启用 |
| 附加信息 | 相遇地点、日期 | ✅ 启用 |
| 游戏特殊 | 太晶属性、极巨化等 | ✅ 启用 |
| 缎带 | 缎带列表及图标 | ❌ 关闭 |
| 回忆技能 | 可回忆招式 | ❌ 关闭 |
| 合法性 | 合法性检查报告 | ✅ 启用 |

---

## 技术架构 / Architecture

```
BoxReportGenerator (partial class)
├── BoxReportGenerator.cs          # 核心入口、数据收集
├── BoxReportGenerator.PDF.cs      # PDF 路由 + PdfSharpCore 实现
├── BoxReportGenerator.QuestPDF.cs # QuestPDF 实现
├── BoxReportGenerator.Image.cs    # PNG 图片生成
├── BoxReportGenerator.Markdown.cs # Markdown 生成
└── BoxReportGenerator.DOCX.cs     # DOCX 生成
```

**设计原则：**
- **高内聚**：每个 PDF 引擎的实现独立在各自的 partial class 文件中
- **低耦合**：引擎之间没有交叉引用，通过 `PdfEngine` 枚举路由
- **开闭原则**：添加新引擎只需新增 partial class 文件和枚举值

### 路由逻辑

```csharp
private void GeneratePDF(...)
{
    if (_options.PdfEngine == PdfEngine.QuestPDF)
        GenerateQuestPDF(entries, path, summary);   // → QuestPDF.cs
    else
        GeneratePdfSharpCore(entries, path, summary); // → PDF.cs
}
```

---

## 常见问题 / FAQ

### Q: 为什么默认使用 QuestPDF？
A: QuestPDF 的流式 API 更现代，自动分页更可靠，表格排版更整齐，且 CJK 字符支持更好。

### Q: QuestPDF 社区版有使用限制吗？
A: QuestPDF 社区版（Community License）对年收入低于 100 万美元的个人和组织免费使用。

### Q: PdfSharpCore 的"图片转PDF"和"原生PDF"有什么区别？
A: 
- **图片转PDF**：先生成一张完整的 PNG 图片，然后嵌入 PDF 页面。优点是排版完全一致，缺点是文件较大且文字不可选中。
- **原生PDF**：直接用 PdfSharpCore 绘制文字和图像。优点是文件小且文字可选中，缺点是 CJK 字体配置较复杂。

### Q: 中文字体显示不正常怎么办？
A: 确保系统安装了以下字体之一：SimHei（黑体）、Microsoft YaHei（微软雅黑）、SimSun（宋体）。Windows 系统通常已预装。

### Q: 如何切换回 PdfSharpCore？
A: 在导出对话框中，勾选 PDF 后选择"PdfSharpCore"单选按钮即可。

---

## 单元测试 / Unit Tests

PDF 引擎相关的单元测试位于 `AutoModTests/PdfEngineTests.cs`，覆盖以下场景：

| 测试类别 | 测试数量 | 说明 |
|---------|---------|------|
| PdfEngine 枚举 | 3 | 枚举值、数量、默认值 |
| BoxReportOptions | 5 | 默认值、引擎组合、独立性 |
| QuestPDF 可用性 | 1 | License 类型可访问 |
| 数据模型 | 3 | PokemonReportEntry、ReportSummary |
| PDF 生成集成测试 | 3 | 最小文档、表格、多页 |
| 引擎路由 | 5 | switch 覆盖、参数组合 |

运行测试：
```bash
dotnet test --filter "FullyQualifiedName~PdfEngineTests"
```
