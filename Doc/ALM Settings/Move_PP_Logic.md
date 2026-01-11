# Move PP Logic Analysis
# 技能 PP 逻辑分析

This document explains how ALM handles Power Points (PP) and PP Ups (提高剂) when assigning moves to a Pokémon.
本文档解释了 ALM 在为宝可梦分配技能时，如何处理 PP 和 PP 提高剂。

 ---

## 1. Core Logic: "Max if Legal" (核心逻辑：合规即最大化)

ALM follows a simple rule: if a game supports PP Ups, ALM will **automatically set all assigned moves to maximum PP Ups** (3 for each move).
ALM 遵循一个简单的规则：如果游戏支持 PP 提高剂，ALM 会**自动将所有分配的技能设为最大 PP 提高剂**（每个技能 3 个）。

### 1.1 Implementation (代码实现)
In `ShowdownEdits.cs`, every time a moveset is applied, ALM checks if PP Ups are available for that specific Pokémon.
在 `ShowdownEdits.cs` 中，每次应用技能组时，ALM 都会检查该特定宝可梦是否可以使用 PP 提高剂。

**Key Code (关键代码):**
```csharp
// The second parameter is 'maxPP'. It uses 'IsPPUpAvailable' to decide.
// 第二个参数是 'maxPP'。它使用 'IsPPUpAvailable' 来决定是否最大化。
pk.SetMoves(movesArr, Legal.IsPPUpAvailable(pk));
```

### 1.2 "IsPPUpAvailable" Explained (合规性检查)
-   **True**: For most games (Gens 1-8, Gen 9 SV), PP Ups are a standard mechanic. ALM will set `PP_Up = 3` for all moves.
    **开启**：对于绝大多数游戏（1-8 代，9 代朱紫），PP 提高剂是标准机制。ALM 会将所有技能的 `PP_Up` 设为 3。
-   **False**: In games like **Pokémon Legends: Arceus (PLA/PA8)**, PP Ups do not exist. In these cases, the logic returns `false`, and only base PP is used.
    **关闭**：在像**宝可梦传说：阿鲁宙斯 (PLA)** 这样的游戏中，不存在 PP 提高剂。在这种情况下，逻辑返回 `false`，仅使用基础 PP。

---

## 2. Refilling Current PP (恢复当前 PP)

Setting PP Ups increases the **Max PP** capacity. To ensure the Pokémon starts with full PP, ALM calls the `Heal()` method.
设置 PP 提高剂会增加 **最大 PP** 容量。为了确保宝可梦在开始时拥有满 PP，ALM 会调用 `Heal()` 方法。

**Process (流程):**
1.  **Set Moves**: Moves are learned and `PP_Up` flags are set to 3.
    **设置技能**：学习技能并将 `PP_Up` 标记设为 3。
2.  **Heal**: Current PP is refilled to match the new Max PP.
    **治疗**：恢复当前 PP 以匹配新的最大 PP。

---

## 3. Summary (总结)

-   **Automatic Maxing**: If you generate a Living Dex or a Showdown set, you don't need to manually request "Max PP". ALM does it automatically if the game allows it.
    **自动最大化**：生成活体图鉴或 Showdown 配置时，您不需要手动请求“最大 PP”。只要游戏允许，ALM 会自动完成。
-   **No User Setting**: There is currently no toggle to "turn off" max PP in ALM, as maxing PP is considered a standard optimization for legal competitive Pokémon.
    **无用户设置**：ALM 目前没有“关闭”最大 PP 的开关，因为最大化 PP 被认为是合规竞赛宝可梦的标准优化。
