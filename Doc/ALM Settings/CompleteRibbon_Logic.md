# Complete All Ribbons Feature Logic Analysis (全缎带功能逻辑分析)

This document details the intended logic for the "Complete All Ribbons" (全缎带) feature within the `CustomTools` plugin. This feature automates several cosmetic and competitive status flags based on the Pokémon's generation.

本文档详细说明了 `CustomTools` 插件中“全缎带”功能的预期逻辑。该功能根据宝可梦的世代自动应用多项装饰性及竞技状态标志。

---

## 1. Generation-Based Logic (各世代逻辑分配)

The feature adapts its behavior based on the Pokémon's format/generation to maintain legality and maximize completeness.
该功能根据宝可梦的格式/世代调整其行为，以维持合法性并实现最大程度的完整性。

### 1.1 All Generations (通用/全世代)
-   **Friendship (亲密度)**: Set to 255. (除非是极少数不支持亲密度的版本)
-   **Affection (友好度/羁绊)**: Set to 255 (Gen 6+).
-   **Heal (治疗)**: Full restore and refresh checksum. (完全恢复并刷新校验和)

### 1.2 Gen 3, 4, 6 (Contest Stats - 华丽大赛属性)
For versions that support Contests (RSE, DPPt, ORAS), individual contest stats will be maxed or suggested.
对于支持华丽大赛的版本，华丽大赛属性将被设置为最大值或建议值。
-   **Cool, Beauty, Cute, Smart, Tough**: Set to 255 if supported.
-   **Sheen (光泽)**: Set to 255 (Gen 3/4).

### 1.3 Gen 6 Exclusive: Super Training (超级锻炼)
Super Training flags are specific to Gen 6 and are required for certain "Battle Ready" or completionist statuses.
超级锻炼标志是 6 代特有的，对于某些“战斗就绪”或完美主义状态是必需的。
-   **Enabled Flags**: Set all specific Super Training completion flags to `true`.
-   **Included Medals**: All training medals (Attack, Defense, etc.) for all tiers.

### 1.4 Ribbon Application (缎带与标记)
-   **Method**: `pk.SetSuggestedRibbons(set, enc, true);`
-   **Behavior**:
    -   Automatically identifies all legal ribbons for the current save file context.
    -   For Gen 8/9, assigns a random legal Mark (标记) if one isn't already present.

### 1.5 Safe Modification (Try-and-Revert) (安全修改策略)
To prevent creating illegal Pokémon (e.g., specific event limits or move-based friendship requirements like Frustration), we use a reflection-based "Try-and-Revert" approach:
为了防止创建不合法的宝可梦（例如特定活动限制或基于技能的亲密度要求，如“报恩/迁怒”），我们使用基于反射的“尝试并撤销”方法：

1.  **Backup**: Store original Friendship, Affection, and Contest Stats using reflection to handle version-specific internal names. (使用反射备份原始值)
2.  **Apply**: Set values to 255. (应用 255)
3.  **Validate**: Run `LegalityAnalysis`. (运行合法性分析)
4.  **Revert**: If illegal, restore the backup. (如果不合法，则恢复备份)

---

## 2. Implementation Plan in CustomTools.cs (实现方案)

### 2.2 Core Logic (核心逻辑细节)
```csharp
// 1. Backup using reflection
var backupFriendship = pk.CurrentFriendship;
var backupHTFriendship = pk.HandlingTrainerFriendship;
var backupAffection = GetPropertyValue(pk, "Affection") ?? 0;
// ... (backup contest stats)

// 2. Apply max
pk.CurrentFriendship = 255;
pk.HandlingTrainerFriendship = 255;
SetPropertyValue(pk, "Affection", 255);
// ... (max contest stats)

// 3. Validate & Revert
var la = new LegalityAnalysis(pk);
if (!la.Valid)
{
    pk.CurrentFriendship = backupFriendship;
    // ... (re-validate and revert others if needed)
}

// 4. Ribbons & Marks
pk.SetSuggestedRibbons(set, enc, true);
```

---

## 3. Summary of Benefits (功能总结)
-   **One-Click Completion**: Instantly upgrades all Pokémon in boxes to "Perfect" status.
    **一键全满**：立即将箱子中的宝可梦升级为“完美”状态。
-   **Safe Legality**: Uses ALM's `SetSuggestedRibbons` to avoid illegal ribbon combinations.
    **安全合法**：使用 ALM 的 `SetSuggestedRibbons` 避免非法的缎带组合。
-   **Cross-Gen Support**: Tailors settings to the Pokémon's origin and current format.
    **跨世代支持**：根据宝可梦的来源及当前格式量身定制设置。
