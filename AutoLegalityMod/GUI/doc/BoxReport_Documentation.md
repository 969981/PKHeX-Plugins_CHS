# 梦想佳 (DreamHome) 宝可梦盒子报告工具

## 概述 (Overview)

宝可梦盒子报告工具是 PKHeX 梦想佳 (DreamHome) 插件的一部分，提供将宝可梦盒子数据导出为多种格式报告的功能。

---

## 功能特性 (Features)

### 1. 导出范围选择 (Export Scope)
| 选项 | 说明 |
|------|------|
| **当前宝可梦** | 仅导出主界面当前查看的宝可梦 |
| **当前队伍** | 导出队伍中的 6 只宝可梦 |
| **当前盒子** | 导出当前选中盒子内的所有宝可梦 |
| **全部盒子** | 导出存档内所有盒子中的宝可梦 |

### 2. 导出内容选项 (Content Options)
| 选项 | 包含内容 |
|------|----------|
| **基础信息** | 种类、昵称、等级、性别、属性、PID、性格（含薄荷修正）、特性、种族值、个体值(IVs)、努力值(EVs)、实际能力值 |
| **位置信息** | 盒子名称、槽位 |
| **招式信息** | 四个招式名称、PP 增幅、当前 PP / 最大 PP |
| **精灵图片** | 宝可梦的盒子图标，包含闪光、头目等标记 |
| **附加信息** | 来源版本、相遇地点、相遇等级、相遇日期、亲密度、命中注定 |
| **缎带** | 宝可梦拥有的所有缎带列表 |
| **游戏特殊属性** | 太晶属性(SV)、极巨化等级(SwSh)、头目(PLA) |
| **合法性报告** | 简约模式或详细模式 |
| **摘要统计** | 训练家信息、宝可梦总数、性别分布、闪光数、合法性统计、来源版本分布 |

### 3. 导出格式 (Export Formats)
| 格式 | 说明 |
|------|------|
| **Markdown (.md)** | 图文混排的文本报告，适合网页展示或笔记 |
| **图片 (.png)** | 卡片式汇总长图，包含摘要和每只宝可梦的信息卡片 |
| **PDF (.pdf)** | 便携式文档格式，支持"图片转PDF"和"原生PDF"两种模式 |
| **DOCX (.docx)** | Word 文档格式，使用 Open XML 标准生成 |

### 4. 合法性报告模式 (Legality Report Mode)
| 模式 | 说明 |
|------|------|
| **简约模式** | 仅显示 "✅ 合法" 或 "❌ 不合法" 状态 |
| **详细模式** | 显示完整的合法性检测报告，包含所有检测项目 |

### 5. 多语言支持 (Language Support)
支持 9 种语言:
- 简体中文 (CHS)
- 繁體中文 (CHT)
- English
- 日本語
- 한국어
- Français
- Deutsch
- Español
- Italiano

---

## 使用方法 (Usage)

1. 在 PKHeX 主界面打开存档文件
2. 点击菜单栏 **Tools > Custom Tools > Export Box Report** (导出宝可梦报告)
3. 在弹出的对话框中:
   - 选择导出范围
   - 勾选需要包含的内容
   - 选择导出格式
   - 选择语言
4. 点击 **开始导出** 按钮
5. 选择保存目录
6. 等待导出完成

---

## 报告结构 (Report Structure)

### 存档摘要 (Summary Header)
报告开头包含存档摘要信息：

```
================== 存档摘要 ==================
训练家名称: [OT Name]
TID/SID: [TID16] / [SID16]
游戏版本: [Game Version]
语言: [Language]
--------------------------------------------------
宝可梦总数: [Total Count]
  ├─ 公 (♂): [Male Count]
  ├─ 母 (♀): [Female Count]
  └─ 无性别: [Genderless Count]
闪光 (Shiny): [Shiny Count]
合法 (Legal): [Legal Count]
不合法 (Illegal): [Illegal Count]
来源版本分布:
  ├─ Scarlet: X
  ├─ Legends Arceus: Y
  └─ ...
==============================================
```

### 单只宝可梦报告 (Per-Pokémon Entry)

#### Markdown 格式示例
```markdown
![Pikachu](report_assets/025_12345678.png)

## #0025 皮卡丘 ★ (Lv.50)
**位置**: Box 1 - 槽位 3
**属性**: Electric

### 基础信息
- **PID**: `12345678` | **EC**: `ABCD1234`
- **性别**: ♂
- **性格**: 固执 → 豪爽 (薄荷修正)
- **特性**: 静电
- **携带物**: 光之球
- **精灵球**: 精灵球

**能力值** (HP/攻击/防御/特攻/特防/速度):
- **种族值**: 35/55/40/50/50/90 (总计: 320)
- **个体值**: 31/31/31/31/31/31
- **努力值**: 0/252/0/0/4/252
- **实际值**: 110/157/80/90/92/178
| HP | 35 | 31 | 0 | 110 |
| 攻击 | 55 | 31 | 252 | 134 |
| 防御 | 40 | 31 | 0 | 80 |
| 特攻 | 50 | 31 | 0 | 100 |
| 特防 | 50 | 31 | 4 | 101 |
| 速度 | 90 | 31 | 252 | 178 |

- **训练家**: Ash (TID: 12345, SID: 54321)

### 招式
| # | 招式 | PP |
|---|------|-----|
| 1 | 十万伏特 | 15/15 |
| 2 | 电光一闪 | 30/30 |
| 3 | 铁尾 | 8/24 (+3) |
| 4 | 打雷 | 10/10 |

### 游戏特殊属性
- **太晶属性**: Electric

### 附加信息
- **来源版本**: Pokémon Scarlet
- **相遇地点**: 南第一区
- **相遇等级**: Lv.5
- **相遇日期**: 2024/01/15
- **亲密度**: 255

### 合法性: ✅ 合法 (Legal)
```

---

## 技术说明 (Technical Notes)

### 依赖项 (Dependencies)
- `PKHeX.Core`: 核心功能库
- `PKHeX.Drawing.PokeSprite`: 精灵图片渲染
- `PKHeX.Drawing`: 基础绘图功能

### 类结构 (Class Structure)
| 类名 | 职责 |
|------|------|
| `BoxReportDialog` | WinForms 配置窗口 |
| `BoxReportGenerator` | 核心报告生成逻辑 |
| `ReportDataCollector` | 数据收集和统计 |
| `BoxReportOptions` | 报告配置选项 |
| `BoxReportResult` | 报告生成结果 |
| `PokemonReportEntry` | 单只宝可梦的报告数据 |
| `ReportSummary` | 存档摘要统计数据 |
| `MoveInfo` | 招式详细信息 |
| `StatSet` | 能力值集合 |
| `ContestStatSet` | 华丽大赛属性集合 |

### 游戏特殊属性支持 (Game-Specific Properties)
| 游戏 | 特殊属性 |
|------|----------|
| **Scarlet/Violet (朱紫)** | 太晶属性（原始/修正） |
| **Sword/Shield (剑盾)** | 极巨化等级、超极巨化 |
| **Legends Arceus** | 头目 (Alpha) |

### PDF 生成说明
当前实现使用简化方式生成 PDF:
1. 首先生成 PNG 图片
2. 将图片转换为 JPEG
3. 嵌入到简单的 PDF 结构中

如需更复杂的 PDF 排版，建议使用专业 PDF 库如 iTextSharp 或 PdfSharp。

---

## 单元测试 (Unit Tests)

测试文件: `AutoModTests/BoxReportGeneratorTests.cs`

包含以下测试用例:
- `GetLanguageCode_ReturnsCorrectCode`: 测试语言代码转换
- `BoxReportOptions_DefaultValues_AreCorrect`: 测试选项默认值
- `PokemonReportEntry_DefaultValues_AreEmpty`: 测试条目默认值
- `BoxReportResult_DefaultValues_AreCorrect`: 测试结果默认值
- `GenerateReport_Markdown_CreatesFile`: 测试 Markdown 生成
- `GenerateReport_PNG_CreatesFile`: 测试 PNG 生成
- `GenerateReport_PDF_CreatesFile`: 测试 PDF 生成
- `GenerateReport_MultiplePokemon_CountsCorrectly`: 测试多宝可梦计数
- `GenerateReport_AllFormats_CreatesAllFiles`: 测试所有格式
- `GenerateReport_EmptyList_ReturnsZeroCount`: 测试空列表处理

运行测试:
```bash
dotnet test PKHeX-Plugins/PKHeX-Plugins-santacrab2/AutoModTests/AutoModTests.csproj --filter "FullyQualifiedName~BoxReportGeneratorTests"
```

---

## 文件结构 (File Structure)

```
AutoLegalityMod/
├── Plugins/
│   └── CustomTools/
│       └── CustomTools.BoxReport.cs    # 插件菜单入口
├── GUI/
│   ├── BoxReportDialog.cs              # 配置窗口
│   ├── BoxReportDialog.Designer.cs     # 窗口设计器
│   ├── BoxReportGenerator.cs           # 报告生成核心逻辑
│   ├── ReportDataCollector.cs          # 数据收集器
│   └── doc/
│       └── BoxReport_Documentation.md  # 本文档
└── AutoModTests/
    └── BoxReportGeneratorTests.cs      # 单元测试
```

---

## 更新日志 (Changelog)

### v2.0.0 (2025-01-31)
- 新增存档摘要统计功能
- 新增位置信息（盒子名称、槽位）
- 新增游戏特殊属性支持（太晶属性、极巨化、头目）
- 新增缎带导出功能
- 新增薄荷性格修正显示
- 新增种族值和实际能力值表格
- 优化 PNG 报告布局，添加摘要头部
- 重构代码，分离数据收集逻辑

### v1.0.0 (2025-01-15)
- 初始版本
- 支持 Markdown, PNG, PDF 导出
- 支持 9 种语言
- 支持精灵图片导出
- 添加合法性报告功能

---

## 开发者信息 (Developer Info)

### 扩展开发
如需添加新的导出格式:
1. 在 `BoxReportOptions` 中添加新的布尔属性
2. 在 `BoxReportDialog.Designer.cs` 中添加对应的复选框
3. 在 `BoxReportGenerator.GenerateReport` 中添加格式处理逻辑
4. 添加对应的单元测试

### 添加新的数据字段
1. 在 `PokemonReportEntry` 中添加新属性
2. 在 `ReportDataCollector.CollectPokemonData` 中收集数据
3. 在 `BoxReportGenerator.GenerateMarkdownEntry` 中输出数据
4. 在 `BoxReportGenerator.GeneratePNG` 中绘制数据

---

## 许可证 (License)

本功能遵循 PKHeX 项目的开源许可证。
