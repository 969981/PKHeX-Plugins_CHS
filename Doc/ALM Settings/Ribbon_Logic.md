# Ribbon & Mark Assignment Logic Analysis
# 宝可梦缎带与标记生成逻辑分析

This document explains how ALM (Auto Legality Mod) automatically applies ribbons and marks to Pokémon during the legalization process.
本文档详细分析了 ALM 在合法化过程中，如何自动为宝可梦添加缎带 (Ribbons) 和标记 (Marks)。

---

## 1. Entry Point & Global Setting (入口与全局设置)

The ribbon assignment is handled at the end of the legalization process in `ApplySetDetails`.
缎带分配在 `ApplySetDetails`（合法化过程的后期）中处理。

### 1.1 The "Set All Legal Ribbons" Toggle (全局开关)
In ALM Settings, there is a setting called `SetAllLegalRibbons` (根据合规性添加所有合法的缎带).
在 ALM 设置中，有一个名为 `SetAllLegalRibbons` 的选项。

**Key Code (关键代码): `APILegality.cs`**
```csharp
// Only applies if the global setting is enabled.
// 仅在全局设置开启时应用。
pk.SetSuggestedRibbons(set, enc, SetAllLegalRibbons);
```

---

## 2. Ribbon Application Strategy (缎带应用策略)

ALM uses a "Max Legal" strategy: it attempts to give the Pokémon every ribbon it is legally allowed to have.
ALM 采用“最大合法化”策略：尝试为宝可梦提供所有合规合法的缎带。

### 2.1 SetAllValidRibbons (设置所有合规缎带)
The core logic calls `RibbonApplicator.SetAllValidRibbons(pk)`, which performs a comprehensive check based on:
核心逻辑调用 `RibbonApplicator.SetAllValidRibbons(pk)`，它会基于以下内容进行全面检查：
- **Origin Game**: What ribbons can this Pokémon get in its original game? (出身游戏)
- **Transfer History**: What ribbons could it have picked up while moving through different regions? (传输历程)
- **Legality Rules**: Ensures event-exclusive or impossible ribbon combinations are avoided. (合法规则)

---

## 3. Marks Logic (Gen 8 & 9) (第 8、9 世代标记逻辑)

For modern generations, Pokémon can have "Marks" (标记) like the *Sociable Mark* or *Lunchtime Mark*. ALM handles these uniquely.
对于现代世代，宝可梦可以拥有“标记”（如社交标记、午餐标记）。ALM 对此进行了特殊处理。

### 3.1 Random Mark Assignment (随机标记分配)
If a Pokémon is from Gen 8 or 9, ALM will try to pick **one random valid mark** to give it, making it feel more like a natural catch.
如果宝可梦来自第 8 或 9 世代，ALM 会尝试随机选取**一个合法的标记**分配给它，使其看起来更像自然捕捉的。

**Key Code (关键代码): `LegalEdits.cs`**
```csharp
if (pk is PK8 pk8 && pk8.TryGetRandomValidMark(set, enc, out var mark))
    pk8.SetRibbonIndex(mark); // Apply the selected mark
```

### 3.2 Filtering "Disallowed" Marks (排除特定标记)
ALM avoids assigning certain marks randomly if they are tied to specific conditions (like weather) to maintain high legality standards.
为了保持高标准的合法性，ALM 会避免随机分配一些与特定条件（如天气）绑定的标记。

**Excluded Marks (排除的标记):**
- Rainy Mark (雨天标记)
- Stormy Mark (暴风雨标记)
- Snowy Mark (下雪标记)
- Sandstorm Mark (沙暴标记)
- etc.

---

## 4. Forcing Specific Ribbons (强制指定缎带)

You can override the "random" or "all" logic by using **Batch Settings** in your Showdown set.
您可以通过在 Showdown 配置中使用**批量设置 (Batch Settings)** 来覆盖随机或全部逻辑。

**Example (示例):**
```text
.RibbonMark=true
```
If this instruction is found, ALM will bypass the random selection and force the specified mark.
如果发现此指令，ALM 将绕过随机选择逻辑并强制应用指定的标记。

---

## 5. Summary (总结)

- **Main Goal**: To give the Pokémon as many legal decorations as possible.
  **主要目标**：为宝可梦提供尽可能多的合法装饰。
- **Modern Games**: Adds one random valid mark (Personality/Time marks) for Gens 8 & 9.
  **现代游戏**：为 8、9 代添加一个随机的合法标记（性格/时间标记）。
- **Customization**: Respects global settings and can be overridden by specific batch commands.
  **自定义**：尊重全局设置，且可以通过特定的批量命令进行覆盖。
