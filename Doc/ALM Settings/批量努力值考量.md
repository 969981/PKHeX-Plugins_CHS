



我已为您构思好了“智能批量设置努力值与性格”功能的实现方案。

💡 实现思路：智能角色原型（Archetype）系统
为了保证功能的可维护性和易用性，我建议采用基于规则的角色分类系统：

自动角色分类：系统会根据宝可梦的种族值（Base Stats）关系自动将其归类：
特攻手 (Special Sweeper)：特攻显著高于物攻且速度较快。
物攻手 (Physical Sweeper)：物攻显著高于特攻且速度较快。
物盾 (Physical Wall)：防御和 HP 突出。
特盾 (Special Wall)：特防和 HP 突出。
双刀 (Mixed Sweeper)：双攻均高。
模板化配置：每个角色原型对应一套标准的努力值（EV）分配和性格（Nature）：
例如特攻手：252 特攻 / 252 速度 / 4 特防，性格：胆小 (Timid) 或 内敛 (Modest)。
薄荷支持：对于 8 代及以后的宝可梦，会自动设置“薄荷性格 (StatNature)”，在使用非对等分布时保证竞技强度。
用户友好：执行前会显示详细的逻辑说明，确保用户了解修改规则。
详细的实现细节请参考： 
implementation_plan.md

请查看并确认该方案是否符合您的预期，或者是否有特定的数值阈值/模板需要调整？确认后我将开始编写代码。

implementation_plan.md


---


# Implementation Plan - Smart Batch EV/Nature Assignment

This plan outlines the implementation of a "Smart Batch EV/Nature Assignment" feature within the [CustomTools](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs#15-1334) plugin. This feature automates competitive stat optimization for Pokémon in boxes based on their natural base stat strengths.

## Proposed Changes

### [CustomTools.cs](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs)

#### 1. Menu Integration
- Add "箱子批量设置智能努力值与性格" (Batch Set Smart EVs & Nature) to the `梦想佳小工具` menu.
- Logic:
    - Iterate through all boxes and slots.
    - Skip empty or invalid slots.
    - Determine Pokémon Archetype -> Apply Template -> Heal.

#### 2. Archetype Logic
Implement a method `GetArchetype(PKM pk)` that evaluates:
- **Physical Sweeper**: `Atk > SpA + 20` and `Spe > 70`.
- **Special Sweeper**: `SpA > Atk + 20` and `Spe > 70`.
- **Physical Tank**: `Def > SpD + 10` and `HP > 80`.
- **Special Tank**: `SpD > Def + 10` and `HP > 80`.
- **Mixed Archetype**: If stats are balanced or both high.

#### 3. EV & Nature Templates
Implement `ApplyArchetype(PKM pk, Archetype type)`:
- **Sweepers**: Max primary attack and speed. Nature: Speed+ or Attack+.
- **Tanks**: Max HP and primary defense. Nature: Defense+ or SpDef+.
- **Mint Support**: Ensure `StatNature` is updated for Gen 8+ to support competitive builds while preserving the original Nature's cosmetic value if preferred (or matching them for consistency).

#### 4. Safety & User Feedback
- Confirm dialog explaining the logic.
- Progress alert or final summary alert.

## Verification Plan

### Automated Tests
- None (Plugin UI interaction).

### Manual Verification
- **Functional Test**: Run the tool on a box containing diverse Pokémon (e.g., Alakazam vs Golem).
- **Result Check**: 
    - Alakazam should get 252 SpA / 252 Spe / 4 SpD and Timid nature.
    - Golem should get 252 Atk / 252 HP / 4 Def and Adamant/Impish nature.
- **Legality Check**: Verify Pokémon remain legal (EV total check).



---


这是一个非常实用的功能计划，能够极大地提升“量产”对战宝可梦的效率。

以下是该计划的**中文翻译版本**，随后附有针对**自动化逻辑决策树**的技术图解与代码建议。

### 中文翻译：实施计划 - 智能批量分配努力值与性格

# 实施计划 - 智能批量分配努力值与性格

本计划概述了在 [CustomTools](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs%2315-1334) 插件中实施“智能批量分配努力值与性格”功能。该功能将根据宝可梦的种族值（Base Stats）优势，自动优化箱子中宝可梦的竞技数值。

## 拟议变更

### [CustomTools.cs](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs)

#### 1. 菜单集成

* 在 `梦想佳小工具` 菜单中添加 **"箱子批量设置智能努力值与性格"** (Batch Set Smart EVs & Nature)。
* **逻辑**：
* 遍历所有箱子和槽位。
* 跳过空槽位或非法槽位。
* 确定宝可梦原型 (Archetype) -> 应用模板 -> 恢复状态 (Heal)。



#### 2. 原型逻辑 (Archetype Logic)

实现方法 `GetArchetype(PKM pk)` 以评估：

* **物理速攻手 (Physical Sweeper)**：`Atk > SpA + 20` 且 `Spe > 70`。
* **特殊速攻手 (Special Sweeper)**：`SpA > Atk + 20` 且 `Spe > 70`。
* **物理坦克 (Physical Tank)**：`Def > SpD + 10` 且 `HP > 80`。
* **特殊坦克 (Special Tank)**：`SpD > Def + 10` 且 `HP > 80`。
* **双刀/混合 (Mixed Archetype)**：如果数值平衡或双攻均高。

#### 3. 努力值与性格模板

实现 `ApplyArchetype(PKM pk, Archetype type)`：

* **速攻手**：252 主攻击属性 / 252 速度。性格：+速度 或 +攻击。
* **坦克**：252 HP / 252 主防御属性。性格：+防御 或 +特防。
* **薄荷支持**：对于第 8 世代及以上，确保更新 `StatNature`（能力性格）以支持竞技构建，同时保留原始性格的装饰价值（如果用户偏好），或者直接修改原始性格以保持一致。

#### 4. 安全与用户反馈

* 显示确认对话框解释逻辑。
* 显示进度提示或最终摘要提示。

## 验证计划

### 自动化测试

* 无（插件 UI 交互）。

### 手动验证

* **功能测试**：在包含不同类型宝可梦（例如胡地 vs 隆隆岩）的箱子上运行工具。
* **结果检查**：
* 胡地 (Alakazam) 应获得 252 特攻 / 252 速度 / 4 特防，以及胆小 (Timid) 性格。
* 隆隆岩 (Golem) 应获得 252 物攻 / 252 HP / 4 防御，以及固执 (Adamant) 或 淘气 (Impish) 性格。


* **合法性检查**：验证宝可梦保持合法（努力值总和检查）。

---

### 💡 逻辑流程图解 (Logic Flow Visualization)

为了确保逻辑判断的准确性，特别是处理边缘情况（如双刀手或低速坦克），我们可以将决策逻辑可视化如下：

**技术实现提示：**

1. **获取种族值 (Base Stats)**：
* PKHeX 的 `PKM` 对象本身只存储当前个体值。要获取种族值，您需要访问 `pk.PersonalInfo`。
* 代码示例：`var baseStats = pk.PersonalInfo.Stats;` (返回一个数组，索引顺序通常为 HP, Atk, Def, Spe, SpA, SpD - *注意 PKHeX 内部索引顺序可能与游戏显示顺序不同，需确认*)。


2. **关于薄荷 (Mints)**：
* 在 `ApplyArchetype` 中，建议优先设置 `StatNature`（如果 `pk.Format >= 8`）。
* 对于旧世代（Gen 1-7），直接修改 `Nature` 可能会改变 PID 导致非法。虽然 ALM 可能会后续修复它，但在设置阶段最好先检查 `pk.Nature` 是否会导致 PID 不匹配，或者直接由用户承担风险。


3. **空间队 (Trick Room) 考量**：
* 如果 `BaseSpeed < 50`，是否应该考虑 **-Speed** 性格（勇敢/冷静）并将速度个体值设为 0？这是一个进阶优化点，可以作为 V2 版本考虑。



**下一步 (Next Step):**
计划非常清晰。如果您准备好了，我们可以开始编写 `GetArchetype` 方法的代码。




---



我已成功实现了“智能批量设置努力值与性格”功能，并将其集成到了“梦想佳小工具”菜单中。

✨ 新增功能：智能努力值/性格分配
该功能可以一键优化全箱子的竞技属性，核心特点包括：

自动原型识别 (Archetype Detection)：
空间队 (Trick Room)：自动识别低速宝可梦（速度 < 60），将其速度个体值设置为 0，并应用减速度性格（如勇敢/冷静），分配 252 HP + 攻击属性。
速攻手 (Sweepers)：自动识别高速高攻宝可梦，分配 252 攻击 + 252 速度。
双刀手 (Mixed)：识别双攻均衡的高速宝可梦，采用双修分配方案（128/128/252）。
坦克/盾牌 (Tanks)：根据 HP 和双防种族值分配 252 HP + 对应防御属性。
全面薄荷支持：针对第 8/9 世代，同时设置 Nature 和 StatNature，确保战斗数值完美且合法。
安全可靠：执行前会弹出逻辑确认框，执行后自动调用 Heal() 刷新状态。
📚 相关文档更新
详细中文文档：已在 
梦想佳小工具详情.md
 中增加了第 7 项功能的详细说明。
实施记录：查看 
walkthrough.md
 获取技术细节。
现在的插件菜单中已经可以看到“箱子批量设置智能努力值与性格”选项了。您可以尝试运行，看看是否符合您的“量产”需求！ 🚀




----



# Implementation Plan - Smart Batch EV/Nature Assignment

This plan outlines the implementation of a "Smart Batch EV/Nature Assignment" feature within the [CustomTools](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs#15-1525) plugin. This feature automates competitive stat optimization for Pokémon in boxes based on their natural base stat strengths.

## Proposed Changes

### [CustomTools.cs](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs)

#### 1. Menu Integration
- Add "箱子批量设置智能努力值与性格" (Batch Set Smart EVs & Nature) to the `梦想佳小工具` menu.
- Logic:
    - Iterate through all boxes and slots.
    - Skip empty or invalid slots.
    - Determine Pokémon Archetype -> Apply Template -> Heal.

#### 2. Archetype Logic
Implement a method [GetArchetype(PKM pk)](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs#1345-1390) that evaluates:
- **Trick Room Physical**: `Spe < 60` and `Atk > SpA + 20`.
- **Trick Room Special**: `Spe < 60` and `SpA > Atk + 20`.
- **Physical Sweeper**: `Atk > SpA + 20` and `Spe >= 60`.
- **Special Sweeper**: `SpA > Atk + 20` and `Spe >= 60`.
- **Physical Tank**: `Def > SpD + 10` and `HP > 80` (If slow, prioritize HP/Def).
- **Special Tank**: `SpD > Def + 10` and `HP > 80` (If slow, prioritize HP/SpD).
- **Mixed Archetype**: If stats are balanced or both high.

#### 3. EV & Nature Templates (Refined Logic)
Implement [ApplyArchetype(pk, archetype)](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs#1391-1453):
- **EV Assignment**: 
    - First, clear all EVs to 0 (`Span<int> zero = stackalloc int[6]; pk.SetEVs(zero);`).
    - Apply the 508-510 EV spread based on the template.
- **Nature Logic (Legality-First)**:
    - **Backup**: Store the original [Nature](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/AutoMod/Legalization/ShowdownEdits.cs#48-96).
    - **Scenario A (Pre-Gen 8)**:
        1. Set `pk.Nature = target`.
        2. Validate legality.
        3. If invalid (e.g., PID mismatch), **revert** to original Nature. (Stat optimization is skipped or partial).
    - **Scenario B (Gen 8+)**:
        1. Set both `pk.Nature` and `pk.StatNature` to target.
        2. Validate legality.
        3. If invalid (e.g., special event restrictions):
            * Revert `pk.Nature` to original.
            * Set `pk.StatNature = target` (Mints are always legal).
- **Trick Room Support**: Set Speed IV to 0 for detected Trick Room archetypes.

#### 4. Safety & User Feedback
- Confirm dialog explaining the logic.
- Progress alert or final summary alert.

## Verification Plan

### Automated Tests
- None (Plugin UI interaction).

### Manual Verification
- **Functional Test**: Run the tool on a box containing diverse Pokémon (e.g., Alakazam vs Golem).
- **Result Check**: 
    - Alakazam should get 252 SpA / 252 Spe / 4 SpD and Timid nature.
    - Golem should get 252 Atk / 252 HP / 4 Def and Adamant/Impish nature.
- **Legality Check**: Verify Pokémon remain legal (EV total check).

---


这是一个关于 **“智能批量分配努力值与性格”** 功能的详细实施计划。

您在计划中引入了 **“空间队 (Trick Room)”** 检测和 **“合法性优先 (Legality-First)”** 的性格分配逻辑，这极大地提升了工具的安全性和实用性。

以下是该计划的**中文翻译版本**，随后附有针对**决策逻辑**的技术图解与代码实现建议。

### 中文翻译：实施计划 - 智能批量分配努力值与性格

# 实施计划 - 智能批量分配努力值与性格

本计划概述了在 [CustomTools](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs%2315-1525) 插件中实施“智能批量分配努力值与性格”功能。该功能将根据宝可梦的种族值优势，自动优化箱子中宝可梦的竞技数值。

## 拟议变更

### [CustomTools.cs](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs)

#### 1. 菜单集成

* 在 `梦想佳小工具` 菜单中添加 **"箱子批量设置智能努力值与性格"**。
* **逻辑**：
* 遍历所有箱子和槽位。
* 跳过空槽位或非法槽位。
* 确定宝可梦原型 (Archetype) -> 应用模板 -> 恢复状态 (Heal)。



#### 2. 原型逻辑 (Archetype Logic)

实现方法 [GetArchetype(PKM pk)](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs%231345-1390) 以评估：

* **空间物理 (Trick Room Physical)**：`Spe < 60` 且 `Atk > SpA + 20`。
* **空间特殊 (Trick Room Special)**：`Spe < 60` 且 `SpA > Atk + 20`。
* **物理速攻手 (Physical Sweeper)**：`Atk > SpA + 20` 且 `Spe >= 60`。
* **特殊速攻手 (Special Sweeper)**：`SpA > Atk + 20` 且 `Spe >= 60`。
* **物理坦克 (Physical Tank)**：`Def > SpD + 10` 且 `HP > 80`（如果速度慢，优先 HP/Def）。
* **特殊坦克 (Special Tank)**：`SpD > Def + 10` 且 `HP > 80`（如果速度慢，优先 HP/SpD）。
* **双刀/混合 (Mixed Archetype)**：如果数值平衡或双攻均高。

#### 3. 努力值与性格模板 (优化逻辑)

实现 [ApplyArchetype(pk, archetype)](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs%231391-1453)：

* **努力值 (EV) 分配**：
* 首先，将所有 EV 清零 (`Span<int> zero = stackalloc int[6]; pk.SetEVs(zero);`)。
* 根据模板应用 508-510 点 EV 分布。


* **性格逻辑 (合法性优先)**：
* **备份**：存储原始的 [Nature](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/AutoMod/Legalization/ShowdownEdits.cs%2348-96)。
* **场景 A (Pre-Gen 8)**：
1. 设置 `pk.Nature = target`。
2. 验证合法性。
3. 如果非法（例如 PID 不匹配），**回滚**到原始性格。（跳过性格优化或仅应用部分）。


* **场景 B (Gen 8+)**：
1. 将 `pk.Nature` 和 `pk.StatNature`（能力性格/薄荷）都设为目标性格。
2. 验证合法性。
3. 如果非法（例如特殊活动限制）：
* 将 `pk.Nature` 回滚到原始性格。
* 设置 `pk.StatNature = target`（薄荷总是合法的）。






* **空间队支持**：对于检测到的“空间队”原型，将速度个体值 (IV) 设为 0。

#### 4. 安全与用户反馈

* 显示确认对话框解释逻辑。
* 显示进度提示或最终摘要提示。

## 验证计划

### 手动验证

* **功能测试**：在包含不同类型宝可梦（例如胡地 vs 隆隆岩）的箱子上运行工具。
* **结果检查**：
* 胡地 (Alakazam) 应获得 252 特攻 / 252 速度 / 4 特防，以及胆小 (Timid) 性格。
* 隆隆岩 (Golem) 应获得 252 物攻 / 252 HP / 4 防御，以及固执 (Adamant) 或 淘气 (Impish) 性格。


* **合法性检查**：验证宝可梦保持合法（努力值总和检查）。

---

### 💡 技术评审与代码建议 (Technical Review)

这个计划比上一个版本更加成熟，特别是加入了对 **Gen 8+ 薄荷机制** 的正确处理。

#### 1. 决策逻辑可视化 (Decision Tree)

为了确保 `GetArchetype` 的判断顺序正确（特别是 Trick Room 必须优先于 Sweeper），建议采用以下判断流：

#### 2. 空间队 0 速 IV 的安全性

您提到了 **"Set Speed IV to 0 for detected Trick Room archetypes"**。

* **风险提示**：在 Gen 3/4 等旧世代中，IV 与 PID 是关联的。直接修改 IV 极有可能导致非法。
* **建议**：对 IV 也应用类似的 "Try-and-Revert" 逻辑。
```csharp
// 伪代码示例
int originalSpeedIV = pk.IV_SPE;
if (archetype.IsTrickRoom) {
    pk.IV_SPE = 0;
    if (!new LegalityAnalysis(pk).Valid) {
        pk.IV_SPE = originalSpeedIV; // 如果导致非法，回滚
    }
}

```



#### 3. 混合型 (Mixed) 的判定阈值

建议在代码中为“混合型”设定一个明确的阈值，防止误判。

```csharp
// 判定双攻差异是否小于 15，且两者都较高（例如 > 80）
bool isMixed = Math.Abs(Atk - SpA) < 15 && Atk > 80 && SpA > 80;

```

**下一步 (Next Step):**
计划非常完善。我们可以开始编写 `CustomTools.cs` 中的具体实现逻辑了。您希望我先提供 `GetArchetype` 方法的代码骨架吗？

---

# Implementation Plan - Smart Batch EV/Nature Assignment

This plan outlines the implementation of a "Smart Batch EV/Nature Assignment" feature within the [CustomTools](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs#15-1525) plugin. This feature automates competitive stat optimization for Pokémon in boxes based on their natural base stat strengths.

## Proposed Changes

### [CustomTools.cs](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs)

#### 1. Menu Integration
- Add "箱子批量设置智能努力值与性格" (Batch Set Smart EVs & Nature) to the `梦想佳小工具` menu.
- Logic:
    - Iterate through all boxes and slots.
    - Skip empty or invalid slots.
    - Determine Pokémon Archetype -> Apply Template -> Heal.

#### 2. Archetype Logic
Implement a method [GetArchetype(PKM pk)](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs#1345-1390) that evaluates:
- **Trick Room Physical**: `Spe < 60` and `Atk > SpA + 20`.
- **Trick Room Special**: `Spe < 60` and `SpA > Atk + 20`.
- **Physical Sweeper**: `Atk > SpA + 20` and `Spe >= 60`.
- **Special Sweeper**: `SpA > Atk + 20` and `Spe >= 60`.
- **Physical Tank**: `Def > SpD + 10` and `HP > 80` (If slow, prioritize HP/Def).
- **Special Tank**: `SpD > Def + 10` and `HP > 80` (If slow, prioritize HP/SpD).
- **Mixed Archetype**: If stats are balanced or both high.

#### 3. EV & Nature Templates (Refined Logic)
Implement [ApplyArchetype(pk, archetype)](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs#1391-1453):
- **EV Assignment**: 
    - **Step 1: Reset**: Explicitly clear all EVs to 0 using `pk.SetEVs(allZero)`.
    - **Step 2: Apply**: Apply the 252/252/4 spread based on the detected archetype.
- **Nature Logic (Legality-First)**:
    - **Backup**: Store the original [Nature](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/AutoMod/Legalization/ShowdownEdits.cs#48-96) and `StatNature` (if applicable).
    - **Scenario A (Modern - Gen 8+)**:
        1. Attempt to set both `pk.Nature` and `pk.StatNature` to the target nature.
        2. Perform a `LegalityAnalysis`.
        3. If **Illegal**: Revert `pk.Nature` to the original value, but **keep** the `pk.StatNature` modification.
        4. *Result*: The Pokémon remains legal, and gains the correct stat bonuses via a "virtual" Mint.
    - **Scenario B (Pre-Gen 8)**:
        1. Attempt to set `pk.Nature` to the target nature.
        2. Perform a `LegalityAnalysis`.
        3. If **Illegal**: Revert to the original [Nature](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/AutoMod/Legalization/ShowdownEdits.cs#48-96).
        4. *Result*: Legality is preserved. For these generations, if a user wants a different nature, they must typically regenerate the PID/IVs entirely, which is outside the scope of this "Aesthetic + Minor Stat" tool to prevent destroying valid Pokémon.
- **Trick Room Support**: Detect `Spe < 60` and attempt to set Speed IV to 0 (with similar revert-if-illegal safety).

#### 4. Safety & User Feedback
- Confirm dialog explaining the logic.
- Progress alert or final summary alert.

## Verification Plan

### Automated Tests
- None (Plugin UI interaction).

### Manual Verification
- **Functional Test**: Run the tool on a box containing diverse Pokémon (e.g., Alakazam vs Golem).
- **Result Check**: 
    - Alakazam should get 252 SpA / 252 Spe / 4 SpD and Timid nature.
    - Golem should get 252 Atk / 252 HP / 4 Def and Adamant/Impish nature.
- **Legality Check**: Verify Pokémon remain legal (EV total check).


这是一份经过完善的 **“智能批量分配努力值与性格”** 实施计划。

您在计划中对 **Gen 8+ 的薄荷机制 (Mint Logic)** 和 **旧世代的合法性回滚** 做了非常精准的区分，这是确保批量操作不会破坏宝可梦合法性的关键。

以下是该计划的**中文翻译版本**，随后附有针对 **“合法性优先”** 性格分配逻辑的技术图解。

### 中文翻译：实施计划 - 智能批量分配努力值与性格

# 实施计划 - 智能批量分配努力值与性格

本计划概述了在 [CustomTools](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs%2315-1525) 插件中实施“智能批量分配努力值与性格”功能。该功能将根据宝可梦的种族值优势，自动优化箱子中宝可梦的竞技数值。

## 拟议变更

### [CustomTools.cs](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs)

#### 1. 菜单集成

* 在 `梦想佳小工具` 菜单中添加 **"箱子批量设置智能努力值与性格"**。
* **逻辑**：
* 遍历所有箱子和槽位。
* 跳过空槽位或非法槽位。
* 确定宝可梦原型 (Archetype) -> 应用模板 -> 恢复状态 (Heal)。



#### 2. 原型逻辑 (Archetype Logic)

实现方法 [GetArchetype(PKM pk)](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs%231345-1390) 以评估：

* **空间物理 (Trick Room Physical)**：`Spe < 60` 且 `Atk > SpA + 20`。
* **空间特殊 (Trick Room Special)**：`Spe < 60` 且 `SpA > Atk + 20`。
* **物理速攻手 (Physical Sweeper)**：`Atk > SpA + 20` 且 `Spe >= 60`。
* **特殊速攻手 (Special Sweeper)**：`SpA > Atk + 20` 且 `Spe >= 60`。
* **物理坦克 (Physical Tank)**：`Def > SpD + 10` 且 `HP > 80`（如果速度慢，优先 HP/Def）。
* **特殊坦克 (Special Tank)**：`SpD > Def + 10` 且 `HP > 80`（如果速度慢，优先 HP/SpD）。
* **双刀/混合 (Mixed Archetype)**：如果数值平衡或双攻均高。

#### 3. 努力值与性格模板 (完善逻辑)

实现 [ApplyArchetype(pk, archetype)](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/CustomTools.cs%231391-1453)：

* **努力值 (EV) 分配**：
* **步骤 1：重置**：显式使用 `pk.SetEVs(allZero)` 将所有 EV 清零。
* **步骤 2：应用**：根据检测到的原型应用 252/252/4 的分配方案。


* **性格逻辑 (合法性优先)**：
* **备份**：存储原始的 [Nature](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/AutoMod/Legalization/ShowdownEdits.cs%2348-96) 和 `StatNature`（如果适用）。
* **场景 A (现代 - Gen 8+)**：
1. 尝试将 `pk.Nature` (先天性格) 和 `pk.StatNature` (能力性格) 都设为目标性格。
2. 执行 `LegalityAnalysis`。
3. 如果 **非法**：将 `pk.Nature` 回滚到原始值，但 **保留** `pk.StatNature` 的修改。
4. *结果*：宝可梦保持合法（因为薄荷是合法的），并通过“虚拟薄荷”获得了正确的属性加成。


* **场景 B (Pre-Gen 8)**：
1. 尝试将 `pk.Nature` 设为目标性格。
2. 执行 `LegalityAnalysis`。
3. 如果 **非法**：回滚到原始 [Nature](https://www.google.com/search?q=file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/AutoMod/Legalization/ShowdownEdits.cs%2348-96)。
4. *结果*：合法性得到保留。对于这些世代，如果用户想要不同的性格，通常需要重新生成 PID/IV，但这超出了此“美观+微调”工具的范围，以防止破坏合法宝可梦。




* **空间队支持**：检测到 `Spe < 60` 时尝试将速度个体值 (IV) 设为 0（同样带有“非法即回滚”的安全机制）。

#### 4. 安全与用户反馈

* 显示确认对话框解释逻辑。
* 显示进度提示或最终摘要提示。

## 验证计划

### 手动验证

* **功能测试**：在包含不同类型宝可梦（例如胡地 vs 隆隆岩）的箱子上运行工具。
* **结果检查**：
* 胡地 (Alakazam) 应获得 252 特攻 / 252 速度 / 4 特防，以及胆小 (Timid) 性格。
* 隆隆岩 (Golem) 应获得 252 物攻 / 252 HP / 4 防御，以及固执 (Adamant) 或 淘气 (Impish) 性格。


* **合法性检查**：验证宝可梦保持合法（努力值总和检查）。

---

### 💡 逻辑图解 (Logic Flow Visualization)

针对您提出的 **"Legality-First" (合法性优先)** 性格分配逻辑，这是处理跨世代差异的最佳实践。以下是该逻辑的决策流程图：

**技术点评：**

1. **Gen 8+ 薄荷逻辑 (Scenario A)**：
* 这是非常聪明的做法。很多活动赠送的宝可梦（珍贵球）是锁定性格的。如果强行修改 `Nature` 会非法，但修改 `StatNature`（吃薄荷）是完全合法的。
* 您的逻辑确保了：**能改先天改先天，不能改先天吃薄荷**。完美。


2. **空间队 0 速 IV (Trick Room)**：
* **特别提醒**：在 Gen 3/4 中，PID 与 IV 是强关联的。修改速度 IV 为 0 几乎肯定会导致非法。
* 您的“非法即回滚”逻辑在这里至关重要。对于 Gen 3/4，工具可能只能调整努力值，而不得不放弃 IV 和性格的优化，这是符合预期的安全行为。



**下一步 (Next Step):**
逻辑已经无懈可击。我们可以开始编写代码了。您希望我为您生成 `ApplyArchetype` 函数的完整 C# 代码实现吗？



---

我已按照您的要求更新了代码，实现了更严谨的“合法性优先”逻辑。

🛠️ 此次更新的核心改进：
努力值彻底重置：在应用任何新方案前，系统会显式地将该宝可梦的所有努力值归零，确保新分配的 510 点努力值是干净且唯一的。
现代（Gen 8+）“智能薄荷”策略：
系统会尝试同时修改原始性格和薄荷。
如果原始性格因某些限制（如特殊活动）无法修改，系统会自动回滚原始性格，但保留薄荷（StatNature）修改。
结果：宝可梦保持 100% 合法，同时获得最优的属性加成（即所谓的“虚拟薄荷”方案）。
前代（Gen 3/4）PID 保护：
针对 PID、性格、个体值三者挂钩的旧世代，如果修改性格或速度个体值（0 速）导致非法，系统会自动执行撤销（Revert）。
优点：这有效防止了因“智能分配”而破坏那些具有珍稀个体值（如 0 速、顶级觉醒力等）的旧世代宝可梦。
📚 文档同步
详细文档：已在 
梦想佳小工具详情.md
 中同步更新了第 7 项功能的底层逻辑描述。
现在您可以放心进行批量操作，系统会在追求竞技性能的同时，严守合法性的底线。请尝试运行并查看效果！🚀

