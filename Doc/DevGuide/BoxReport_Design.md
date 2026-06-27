# 梦想佳 (DreamHome) 宝可梦盒子报告工具 - 设计文档

## 1. 概述 (Overview)
本功能旨在为"梦想佳 (DreamHome)"插件集增加一项新功能：**宝可梦盒子报告导出**。该功能允许用户导出选中范围内的宝可梦详细信息，包括基础数据、合法性检测报告以及精灵图片。

---

## 2. 功能需求 (Requirements)

### 2.1 交互入口 (Entry Point)
-   **位置**: 在"梦想佳小工具" (DreamHome / Custom Tools) 菜单下新增 "导出宝可梦报告 (Export Box Report)" 选项。
-   **交互**: 点击该选项后，弹出一个配置窗口 (Form)，即"报告生成器"。

---

### 2.2 配置选项 (Configuration Options)
在报告生成器窗口中，用户可以配置以下参数：

#### A. 导出范围 (Scope)
| 选项 | 说明 |
|------|------|
| 当前宝可梦 (Current Pokémon) | 仅导出主界面当前查看的宝可梦 |
| 当前队伍 (Party) | 导出队伍中的 6 只宝可梦 |
| 当前盒子 (Current Box) | 导出当前选中盒子内的所有宝可梦 |
| 全部盒子 (All Boxes) | 导出存档内所有盒子中的宝可梦 |
| 指定盒子 (Selected Boxes) | *(可选高级功能)* 允许勾选特定盒子 |

#### B. 导出内容 (Content) - 可多选
| 选项 | 包含内容 |
|------|----------|
| **基础信息** | 种类、昵称、等级、性别、**属性图片**、PID、性格、个性(Characteristic)、特性、**种族值**、个体值(IVs)、努力值(EVs)、**实际能力值** |
| **位置信息** | **盒子名称**、**槽位** |
| **招式信息** | 四个招式名称、**招式属性图片**、**PP 增幅 (PP Ups)**、**当前 PP / 最大 PP** |
| **图片** | 宝可梦的盒子图标/立绘 (Box Sprite)，包含游戏特殊标记 |
| **附加信息** | 昵称、原始性格、**修正性格(薄荷)**、亲密度、相遇等级、相遇日期、来源版本、相遇地点、精灵球、携带道具、是否孵化、是否命中注定 |
| **缎带 (Ribbons)** | 宝可梦拥有的所有缎带图片 |
| **合法性报告** | 见下方详细说明 |

##### 合法性报告选项 (Legality Report Mode)
| 模式 | 说明 |
|------|------|
| **简约模式 (Simple)** | 仅显示 "合法" 或 "不合法" 状态 |
| **详细模式 (Verbose)** | 显示完整的合法性检测报告，包含所有检测项目 (如截图所示) |

#### C. 导出格式 (Format) - 可多选
| 格式 | 说明 |
|------|------|
| **Markdown (.md)** | 图文混排的文本报告，适合网页展示或笔记 |
| **图片 (.png)** | 卡片模式 / 汇总长图模式 |
| **PDF (.pdf)** | 便携式文档格式。**新增子选项**: |
|   | ↳ **原生 PDF**: 直接生成矢量 PDF (清晰度高) |
|   | ↳ **图片转 PDF**: 将报告图片嵌入 PDF (兼容性好) |

#### D. 语言 (Language)
-   提供下拉菜单选择导出报告的语言 (支持 PKHeX 所有内置语言)。
-   默认为当前 PKHeX 界面语言。

---

## 3. 报告结构 (Report Structure)

### 3.1 报告摘要 (Summary Header)
报告开头需包含**存档摘要信息**：

```
================== 存档摘要 ==================
训练家名称: [OT Name]
TID/SID: [TID16] / [SID16]  (完整: [TrainerTID] / [TrainerSID])
游戏版本: [Game Version, e.g., Scarlet]
语言: [Language, e.g., CHS]
--------------------------------------------------
宝可梦总数: [Total Count]
  ├─ 公 (Male): [Male Count]
  ├─ 母 (Female): [Female Count]
  └─ 无性别 (Genderless): [Genderless Count]
来自不同版本的宝可梦: [Count by Origin Game]
  ├─ Scarlet: X
  ├─ Legends Arceus: Y
  └─ ...
闪光 (Shiny): [Shiny Count]
合法 (Legal): [Legal Count]
不合法 (Illegal): [Illegal Count]
==============================================
```

### 3.2 单只宝可梦报告 (Per-Pokémon Entry)

#### 基础信息区
```
┌─────────────────────────────────────────────────────┐
│ [Sprite/Image]  [Shiny Star?] [Alpha Icon?]         │
│                                                     │
│ #0025 皮卡丘 (Pikachu)           Lv. 50             │
│ 昵称: 小皮                                           │
│ 位置: 盒子 1 - 槽位 3                                │
│ 属性: [Electric Type Icon]                          │
│ 性别: ♂                                             │
│ 性格: 固执 (Adamant) -> 豪爽 (Jolly) [薄荷修正]      │
│ 个性: 喜欢恶作剧                                     │
│ 特性: 静电 (Static)                                 │
│ 持有物: 光之球 (Light Ball) [Item Icon]             │
│ 精灵球: [Poké Ball Icon]                            │
├─────────────────────────────────────────────────────┤
│ 种族值 | 个体值 | 努力值 | 能力值                     │
│ HP:  35  |  31  |  0   |  110                       │
│ 攻击: 55  |  31  | 252  |  134                       │
│ 防御: 40  |  31  |  0   |   80                       │
│ 特攻: 50  |  31  |  0   |  100                       │
│ 特防: 50  |  31  |  4   |  101                       │
│ 速度: 90  |  31  | 252  |  178                       │
└─────────────────────────────────────────────────────┘
```

#### 招式信息区
```
┌─────────────────────────────────────────────────────┐
│ 招式                                                │
├─────────────────────────────────────────────────────┤
│ 1. [Electric] 十万伏特      PP: 15/15 (+0)          │
│ 2. [Normal]   电光一闪      PP: 30/30 (+0)          │
│ 3. [Steel]    铁尾         PP:  8/24 (+3)          │
│ 4. [Electric] 打雷         PP: 10/10 (+0)          │
└─────────────────────────────────────────────────────┘
```

#### 附加信息区 (可选)
```
┌─────────────────────────────────────────────────────┐
│ 附加信息                                            │
├─────────────────────────────────────────────────────┤
│ 来源版本: Pokémon Scarlet                           │
│ 相遇地点: 南第一区                                   │
│ 相遇等级: Lv. 5                                     │
│ 相遇日期: 2024/01/15                                │
│ 亲密度: 255                                         │
│ 是否孵化: 否                                         │
│ 命中注定: 否                                         │
└─────────────────────────────────────────────────────┘
```

#### 游戏特殊属性区 (Game-Specific)
| 游戏 | 特殊属性 |
|------|----------|
| **Scarlet/Violet (朱紫)** | **原始太晶属性** [Type Icon] / **修正太晶属性** [Type Icon] |
| **Sword/Shield (剑盾)** | **极巨化等级** (0-10) / **超极巨化**: 是/否 |
| **Legends Arceus / Z-A** | **头目 (Alpha)** 图标 |

#### 缎带区 (可选)
```
┌─────────────────────────────────────────────────────┐
│ 缎带 (Ribbons)                                      │
├─────────────────────────────────────────────────────┤
│ [Ribbon1 Icon] [Ribbon2 Icon] [Ribbon3 Icon] ...   │
└─────────────────────────────────────────────────────┘
```

#### 合法性报告区

**简约模式:**
```
合法性: ✅ 合法
```

**详细模式:**
```
┌─────────────────────────────────────────────────────┐
│ 合法性检查                                          │
├─────────────────────────────────────────────────────┤
│ ✅ 合法。                                           │
│                                                     │
│ 合法招式1: PLA-通过升级学会。 @ Lv21                │
│ 合法招式2: PLA-通过升级学会。 @ Lv29                │
│ ...                                                 │
│ 可疑: 垃圾字节应被清除。                             │
│ 合法: 昵称与种类名一致。                             │
│ ...                                                 │
│ 遭遇类型: Wild Encounter (PLA) Standard (勒克猫)    │
│ 地点: 黑曜原野                                      │
│ PID类型: None                                       │
└─────────────────────────────────────────────────────┘
```

---

## 4. 技术实现方案 (Technical Design)

### 4.1 核心类结构 (Class Structure)

| 类名 | 职责 |
|------|------|
| `BoxReportPlugin` | 插件入口，注册菜单项 |
| `BoxReportDialog` | WinForms 配置窗口 |
| `ReportOptions` | 数据类，保存用户选择的配置 |
| `ReportDataCollector` | 收集宝可梦数据和统计信息 |
| `ReportGenerator` | 根据格式生成报告 |
| `MarkdownReportBuilder` | 生成 Markdown 格式报告 |
| `ImageReportBuilder` | 生成 PNG 图片报告 |
| `PdfReportBuilder` | 生成 PDF 报告 (支持原生/图片模式) |

### 4.2 数据获取 (Data Retrieval)

```csharp
// 获取宝可梦列表
IEnumerable<PKM> GetTargets(Scope scope, SaveFile sav);

// 统计信息
ReportSummary GetSummary(IEnumerable<PKM> data, SaveFile sav) {
    return new ReportSummary {
        TrainerName = sav.OT,
        TID16 = sav.TID16,
        SID16 = sav.SID16,
        TrainerTID = sav.TrainerTID7,
        TrainerSID = sav.TrainerSID7,
        GameVersion = sav.Version,
        Language = sav.Language,
        TotalCount = data.Count(),
        MaleCount = data.Count(p => p.Gender == 0),
        FemaleCount = data.Count(p => p.Gender == 1),
        GenderlessCount = data.Count(p => p.Gender == 2),
        ShinyCount = data.Count(p => p.IsShiny),
        LegalCount = data.Count(p => new LegalityAnalysis(p).Valid),
        // ... 按来源版本分组统计
    };
}
```

### 4.3 游戏特殊属性 (Game-Specific Properties)

```csharp
// Scarlet/Violet - Tera Type
if (pkm is ITeraType tera) {
    var originalTera = tera.TeraTypeOriginal;
    var currentTera = tera.TeraType;
    // 获取对应图标
}

// Sword/Shield - Dynamax
if (pkm is IDynamaxLevel dmax) {
    var dmaxLevel = dmax.DynamaxLevel;
    var canGigantamax = dmax.CanGigantamax;
}

// Legends Arceus - Alpha
if (pkm is IAlpha alpha) {
    var isAlpha = alpha.IsAlpha;
}
```

### 4.4 图片资源获取

| 资源类型 | 来源 |
|----------|------|
| 宝可梦 Sprite | `PKHeX.Drawing.PokeSprite.SpriteUtil.GetSprite()` |
| 属性图标 (Type) | 内置资源或自定义 `Resources.type_electric` |
| 精灵球图标 | `PKHeX.Drawing.PokeSprite` 或 `Resources.ball_*` |
| 缎带图标 | `PKHeX.Drawing.Misc` 或自定义资源 |
| 道具图标 | `PKHeX.Drawing.Misc.ItemSpriteUtil` |

### 4.5 PDF 生成策略

| 方案 | 实现方式 | 优点 | 缺点 |
|------|----------|------|------|
| **原生 PDF** | 使用 `PdfSharp` 或类似库直接绘制 | 矢量图形，清晰度高 | 需要引入外部库 |
| **图片转 PDF** | 生成高分辨率 PNG，嵌入 PDF 容器 | 无需外部库，实现简单 | 放大可能模糊 |

**推荐**: 提供选项让用户选择。默认使用"图片转 PDF"以保证兼容性，高级用户可选择"原生 PDF"。

---

## 5. 界面原型 (UI Mockup)

```
+---------------------------------------------------------------+
|  宝可梦报告生成器 (Box Report Generator)                       |
+---------------------------------------------------------------+
|  ┌─ 导出范围 ─────────────────────────────────────────────┐   |
|  │ (o) 当前宝可梦   ( ) 当前队伍                           │   |
|  │ ( ) 当前盒子     ( ) 全部盒子     ( ) 指定盒子...       │   |
|  └─────────────────────────────────────────────────────────┘   |
|                                                               |
|  ┌─ 导出内容 ─────────────────────────────────────────────┐   |
|  │ [x] 基础信息     [x] 位置信息     [x] 招式信息          │   |
|  │ [x] 图片         [x] 附加信息     [x] 缎带              │   |
|  │                                                         │   |
|  │ 合法性报告: (o) 简约   ( ) 详细                         │   |
|  └─────────────────────────────────────────────────────────┘   |
|                                                               |
|  ┌─ 导出格式 ─────────────────────────────────────────────┐   |
|  │ [x] Markdown     [x] PNG 图片                           │   |
|  │ [x] PDF          ↳ (o) 原生PDF  ( ) 图片转PDF           │   |
|  └─────────────────────────────────────────────────────────┘   |
|                                                               |
|  ┌─ 语言选择 ─────────────────────────────────────────────┐   |
|  │ [ 简体中文 (CHS)                                    v ] │   |
|  └─────────────────────────────────────────────────────────┘   |
|                                                               |
|                        [ 开始导出 ]                           |
+---------------------------------------------------------------+
```

---

## 6. 多语言支持 (i18n)

所有 UI 文本和报告文本需进行多语言适配：

| Key | CHS | ENG |
|-----|-----|-----|
| `BoxReport_Title` | 宝可梦报告生成器 | Box Report Generator |
| `BoxReport_Scope_Current` | 当前宝可梦 | Current Pokémon |
| `BoxReport_Scope_Party` | 当前队伍 | Party |
| `BoxReport_Summary_Total` | 宝可梦总数 | Total Pokémon |
| `BoxReport_Legal` | 合法 | Legal |
| `BoxReport_Illegal` | 不合法 | Illegal |
| ... | ... | ... |

---

## 7. 文件结构 (File Structure)

```
AutoLegalityMod/
├── Plugins/
│   └── BoxReportPlugin.cs          # 插件入口
├── GUI/
│   ├── BoxReportDialog.cs          # 配置窗口
│   └── BoxReportDialog.Designer.cs
├── Logic/
│   ├── ReportOptions.cs            # 配置数据类
│   ├── ReportDataCollector.cs      # 数据收集
│   ├── ReportGenerator.cs          # 报告生成主逻辑
│   ├── MarkdownReportBuilder.cs    # Markdown 生成
│   ├── ImageReportBuilder.cs       # PNG 生成
│   └── PdfReportBuilder.cs         # PDF 生成
└── Resources/
    └── (Type Icons, Ball Icons, Ribbon Icons, etc.)
```

---

## 8. 后续计划 (Next Steps)

1.  ✅ 确认功能需求和设计文档
2.  [ ] 开发 `BoxReportDialog` 配置界面
3.  [ ] 实现 `ReportDataCollector` 数据收集逻辑
4.  [ ] 实现 Markdown 导出
5.  [ ] 实现 PNG 图片导出
6.  [ ] 实现 PDF 导出 (双模式)
7.  [ ] 多语言资源文件
8.  [ ] 测试与验证
