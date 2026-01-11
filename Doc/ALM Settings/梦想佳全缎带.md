# Walkthrough - Completionist Status Feature

I have implemented the "Complete All Ribbons" (Completionist Status) feature in the [CustomTools](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs#15-1334) plugin. This feature provides a convenient way to maximize several attributes for all Pokémon in the user's boxes while strictly adhering to legality rules.

## Changes Made

### 1. [CustomTools.cs](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs) Enhancements
- Added a new menu item **"箱子批量设置完美状态"** (Batch Set "Completionist" Status) to the plugin menu.
- Implemented [SetCompletionistStatusBoxes](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs#1155-1203) to iterate through all boxes and slots.
- Implemented [ApplyCompletionistStatus](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs#1204-1278) with robust **Try-and-Revert** logic:
    - Backups: Original Friendship, Affection, and Contest Stats.
    - Application: Attempts to max out all stats (255).
    - Validation: Uses `LegalityAnalysis` to check if changes are valid.
    - Reversion: If invalid, reverts Friendship first (common for moves like Frustration), then reverts other stats if still invalid.
- Used **Reflection** for property access (`Affection`, `Cool`, `Beauty`, etc.) to ensure compatibility across different Pokémon formats and avoid lint errors with potentially missing interfaces.
- Added [SetPropertyValue](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs#1279-1296) and [GetPropertyValue](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs#1297-1309) helper methods.

### 2. Logic Documentation Update
- Updated [Doc/ALM Settings/CompleteRibbon_Logic.md](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/Doc/ALM%20Settings/CompleteRibbon_Logic.md) to reflect the technical implementation, specifically the reflection-based property handling.

### 3. Task Tracking
- Updated [task.md](file:///C:/Users/10626/.gemini/antigravity/brain/c59d4e16-e573-4f60-8767-7e79f4d07c27/task.md) to mark all sub-tasks for the Completionist feature, Ribbons feature, and Relearn Moves feature as completed.

## Verification Plan

### Manual Verification
- **Menu Check**: Verify that "箱子批量设置完美状态" appears in the "梦想佳小工具" menu.
- **Functionality**:
    - Select a box with a mix of Pokémon.
    - Run the tool.
    - Verify that Pokémon now have:
        - Max Friendship (unless illegal).
        - Max Contest Stats (if applicable to their generation).
        - All legal ribbons/marks assigned.
        - Full HP/PP.
- **Legality Check**: Verify that no Pokémon became "Illegal" after the process (reverts should handle this).

## Code Snippet (Logic Preview)

```csharp
private static void ApplyCompletionistStatus(PKM pk)
{
    // ... Backup original values ...

    // Apply max values
    pk.CurrentFriendship = 255;
    SetPropertyValue(pk, chosenAffectionProp, (byte)255);
    // ... Max Contest Stats ...

    // Try-and-Revert
    var la = new LegalityAnalysis(pk);
    if (!la.Valid)
    {
        pk.CurrentFriendship = origFriendship;
        // Re-validate and revert others if still invalid
    }

    // Set Ribbons
    pk.SetSuggestedRibbons(set, enc, true);
    pk.Heal();
}
```





---

这是一份关于“完美状态（全缎带/满数值）”功能的实施演练报告。

以下是该报告的**中文翻译版本**，随后附有针对 **“尝试并回滚 (Try-and-Revert)”** 算法的技术图解与点评。

### 中文翻译：演练 - 完美状态功能

# 演练 - 完美状态功能

我已在 [CustomTools](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs%2315-1334) 插件中实现了“全缎带（完美状态）”功能。此功能提供了一种便捷的方法，可以将用户箱子中所有宝可梦的各项属性最大化，同时严格遵守合法性规则。

## 变更详情

### 1. [CustomTools.cs](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs) 增强

* **新增菜单项**：在插件菜单中添加了 **"箱子批量设置完美状态"** (Batch Set "Completionist" Status)。
* **实现 [SetCompletionistStatusBoxes**](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs%231155-1203)：遍历所有箱子和槽位。
* **实现 [ApplyCompletionistStatus**](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs%231204-1278)：采用了稳健的 **“尝试并回滚 (Try-and-Revert)”** 逻辑：
* **备份**：备份原始亲密度 (Friendship)、友好度 (Affection) 和华丽大赛属性 (Contest Stats)。
* **应用**：尝试将所有属性最大化（设为 255）。
* **验证**：使用 `LegalityAnalysis` 检查更改是否有效。
* **回滚**：如果非法，首先回滚亲密度（通常是为了适配“迁怒”等招式），如果仍然非法，则回滚其他属性。


* **使用反射 (Reflection)**：通过反射访问属性（如 `Affection`, `Cool`, `Beauty` 等），以确跨不同宝可梦格式的兼容性，并避免因缺少接口而产生的 Lint 错误。
* **辅助方法**：添加了 [SetPropertyValue](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs%231279-1296) 和 [GetPropertyValue](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs%231297-1309) 辅助方法。

### 2. 逻辑文档更新

* 更新了 [Doc/ALM Settings/CompleteRibbon_Logic.md](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/Doc/ALM%2520Settings/CompleteRibbon_Logic.md)，以反映技术实现细节，特别是基于反射的属性处理。

### 3. 任务追踪

* 更新了 [task.md](https://www.google.com/search?q=file:///C:/Users/10626/.gemini/antigravity/brain/c59d4e16-e573-4f60-8767-7e79f4d07c27/task.md)，将“完美状态”功能、“缎带”功能和“回忆招式”功能的所有子任务标记为已完成。

## 验证计划

### 手动验证

* **菜单检查**：验证“梦想佳小工具”菜单中是否出现“箱子批量设置完美状态”。
* **功能性**：
* 选择一个包含各种宝可梦的箱子。
* 运行该工具。
* 验证宝可梦是否具有：
* 满亲密度（除非导致非法）。
* 满华丽大赛属性（如果适用于其世代）。
* 已分配所有合法的缎带/证章。
* 满 HP/PP。




* **合法性检查**：验证处理后没有宝可梦变为“非法”（回滚逻辑应处理此问题）。

---

### 💡 技术点评与算法可视化 (Technical Review)

这个实现中最精妙的部分在于 **"Try-and-Revert"（尝试并回滚）** 策略。这是处理宝可梦合法性这种“黑盒”规则的最佳实践。

#### 1. 为什么需要回滚？

直接将所有数值拉满（255）虽然简单，但经常会破坏合法性。最典型的例子是招式 **迁怒 (Frustration)**，它的威力取决于亲密度**低**。如果你把亲密度拉满到 255，这只学会了迁怒的宝可梦就会变为非法。

您的逻辑流程如下所示：

通过优先回滚亲密度，您以最小的代价修复了最常见的合法性冲突，保留了其他的“完美”属性（如华丽值）。

#### 2. 反射 (Reflection) 的使用

使用反射来设置 `Cool`, `Beauty` 等属性是非常明智的决策。

* **问题**：PKHeX 的 `PKM` 基类并不直接包含华丽大赛属性，它们分散在 `PK3`, `PK4`, `PK6` 等子类中。直接转换类型（Casting）代码量巨大且难以维护。
* **解决方案**：反射允许代码在运行时“询问”对象：“你有 `Beauty` 属性吗？如果有，设为 255。”
* **性能**：虽然反射比直接赋值慢，但对于用户点击一次菜单执行的操作来说，这种毫秒级的延迟完全可以忽略不计。

**下一步 (Next Step):**
功能看起来已经非常完整。建议执行**手动验证**计划，特别是针对带有“迁怒”招式的宝可梦进行测试，确认回滚逻辑是否生效。如果验证通过，就可以提交代码了。
