# Living Dex Move Assignment Logic Analysis
# 活体图鉴技能生成逻辑分析

This document explains why Pokémon generated via the "Generate Living Dex" feature often have only 1 or 2 moves, and how this has been improved.
本文档详细分析了为什么通过“生成活体图鉴”功能生成的宝可梦通常只有 1 到 2 个技能，以及我们是如何对此进行改进的。

---

## 1. The Root Cause (核心原因)

The issue stems from how ALM constructs the request for each Pokémon in the Living Dex and how the legalization engine handles empty move slots.
问题的根源在于 ALM 如何构建活体图鉴中每只宝可梦的生成请求，以及合法化引擎如何处理空的技能位。

### 1.1 Minimal Showdown Set (极简 Showdown 配置)
When generating a Living Dex, ALM creates a `ShowdownSet` using **only the species name**. 
在生成活体图鉴时，ALM 仅使用**物种名称**创建一个 `ShowdownSet`。

**Key Code (关键代码): `ModLogic.cs`**
```csharp
// Line 372: Only species (and potentially form/shiny) is passed to the set text.
// 仅将物种（以及可能的形态/闪光标识）传递给配置文本。
var setText = new ShowdownSet(blank).Text.Split('\r')[0]; 
var sset = new ShowdownSet(setText);
```
Because the moves are not specified in the text, the `sset.Moves` array is filled with `0` (empty).
由于文本中未指定技能，`sset.Moves` 数组被填充为 `0`（为空）。

### 1.2 "Preserve Encounter Moves" Strategy (保留遭遇技能策略)
The core legalization logic in `SetALMMoves` is designed to respect the requested moves. If **no moves** are requested, it defaults to whatever the encounter provides.
`SetALMMoves` 中的核心合法化逻辑旨在尊重请求的技能。如果**未请求技能**，它将默认使用遭遇模板提供的任何技能。

**Key Code (关键代码): `ShowdownEdits.cs`**
```csharp
public static void SetALMMoves(this PKM pk, IBattleTemplate set, IEncounterTemplate enc)
{
    // If no moves are requested (Moves[0] == 0), the block is skipped.
    if (set.Moves[0] != 0) 
        pk.SetMoves(set.Moves, Legal.IsPPUpAvailable(pk));
    
    // ...
}
```

---

## 2. The Solution: Universal Auto-Fill (解决方案：全世代自动补全)

We have modified the logic to ensure that Pokémon generated at high levels (like those in a Living Dex) receive a full moveset regardless of the generation.
我们改进了逻辑，确保高等级生成的宝可梦（如活体图鉴）无论处于哪个世代，都能获得完整的技能组。

### 2.1 Universal Move Recommendation (全世代技能建议)
By removing the generation-specific restriction, ALM now automatically fills missing move slots using the `GetSuggestedCurrentMoves` API for all games.
通过移除世代限制，ALM 现在对所有游戏都使用 `GetSuggestedCurrentMoves` API 自动填补缺失的技能位。

**Updated Code (更新后的代码): `ShowdownEdits.cs` (L368)**
```csharp
public static void SetALMMoves(this PKM pk, IBattleTemplate set, IEncounterTemplate enc)
{
    // Now universal for all generations
    // 现在对所有世代通用
    if (set.Moves.Count(z => z != 0) < 4)
    {
        Span<ushort> suggmoves = stackalloc ushort[4];
        la.GetSuggestedCurrentMoves(suggmoves); // Fills moves legally based on level
        // ... (Logic to merge suggested moves into the incomplete set)
    }
}
```

---

## 3. Results & Recommendations (效果与建议)

- **Living Dex Improvement**: Level 100 Pokémon from Gens 1-8 will now correctly have 4 level-appropriate moves instead of just 1-2 starting moves.
  **活体图鉴改进**：1-8 代的 100 级宝可梦现在将正确拥有 4 个与其等级匹配的技能，而不仅仅是 1-2 个初始技能。
- **Batch Tool**: If you have already generated a Living Dex with missing moves, you can still use the **"Batch Set All Legal Relearn Moves"** tool in `CustomTools` to fix them in bulk.
  **批量工具**：如果您已经生成了缺失技能的图鉴，仍可使用“箱子批量设置全合规重学技能”工具进行一键修复。

---

## 4. Summary (总结)
- **Problem**: Incomplete movesets in high-level Living Dex generation.
  **现象**：高等级活体图鉴生成时技能组不完整。
- **Fix**: Enabled universal move auto-fill in `SetALMMoves`.
  **修复**：在 `SetALMMoves` 中启用了全世代通用的技能自动补全。
- **Result**: Perfect, level-appropriate movesets for all generated Pokémon.
  **结果**：所有生成的宝可梦都将拥有完美的、与其等级匹配的技能组。