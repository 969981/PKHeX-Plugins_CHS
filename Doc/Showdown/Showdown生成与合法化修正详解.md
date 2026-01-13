# Showdown 生成与合法化修正详解

本文档详细解析如何从一段 Showdown 文本生成一个完全合法的 `PKM` 对象。区别于简单的属性赋值，ALM (AutoLegalityMod) 包含了一套复杂的**自我修正机制**，能够自动处理不合法或不完整的指令，使其尽可能地符合游戏内的合法性检查。

## 1. 核心流程：从文本到合法 PKM

整个转换过程由 `APILegality.GetLegalFromTemplate` 统筹，主要分为以下几个阶段：

```mermaid
graph TD
    A[Showdown 文本] -->|解析| B(ShowdownSet / RegenTemplate)
    B -->|寻找遭遇| C{Encounter 匹配}
    C -->|找到最佳匹配| D[生成基础 PKM]
    D -->|应用与修正| E[ApplySetDetails]
    E --> F[最终合法性检查]
```

最关键的“修正”步骤发生在 **`ApplySetDetails`** 方法中。

## 2. 深度解析：自动修正机制 (Auto-Correction)

当用户在 Showdown 中输入的数据在游戏中无法自然达成时（例如：“我要一只 6V 的 GBA 时代的急冻鸟”），ALM 不会报错，而是尝试通过**合法手段**（如皇冠锻炼、薄荷、特性胶囊）来实现或接近这一目标。

所有修正逻辑主要位于 `ShowdownEdits.cs` 和 `APILegality.cs`。

### 2.1 招式修正 (Moves)

**负责方法**: `ShowdownEdits.SetALMMoves`

当 Showdown 指定的招式不完整，或者包含无法自然学会的招式时，程序会进行修复：

1.  **应用请求**: 首先尝试将 Showdown 中的招式填入 PKM。
2.  **合法性预检**: 运行 `LegalityAnalysis`。
3.  **自动填充**:
    *   如果招式少于 4 个，ALM 会从“建议招式列表”（通常是升级招式）中自动填充剩余空位。
    *   这解释了为什么你只写了 1 个招式，生成的宝可梦却有 4 个招式。
4.  **剔除非法招式**:
    *   如果发现设置的招式非法（例如“通过蛋招式遗传了特定技能但当前遭遇不支持”），ALM 会尝试从 `GetSuggestedCurrentMoves` 中寻找替代品。
5.  **重学招式 (Relearn Moves)**:
    *   这是最关键的一步。对于 DexNav、原本自带蛋招式的遭遇，ALM 会自动设置正确的“重学招式”列表 (`RelearnMoves`)，确保回忆技能列表是合法的。

```csharp
// ShowdownEdits.cs 片段
if (la.Parsed && !pk.FatefulEncounter) // 针对非配信
{
    Span<ushort> moves = stackalloc ushort[4];
    la.GetSuggestedRelearnMoves(moves, enc); // 获取建议的重学招式
    pk.ClearRelearnMoves();
    pk.SetRelearnMoves(moves); // 修正重学招式
}
```

### 2.2 个体值与皇冠锻炼 (IVs & Hyper Training)

**负责方法**: `APILegality.SetHyperTrainingFlags`

这是处理“旧世代 6V 传说”等非法请求的核心逻辑。比如在 Gen 3/4，RNG 限制导致很多神兽无法同时拥有高 IV 和特定性格。

1.  **尝试直设**: 首先尝试直接将 IV 设为用户请求的值（例如全 31）。
2.  **验证**: 如果直接设置导致 PID 不合法（PID Mismatch），则回滚到遭遇生成的原始自然 IV（通常由 RNG 算法生成）。
3.  **启用皇冠**:
    *   如果当前等级满足要求（Gen 7+ 需 Lv100，Gen 9 需 Lv50），且用户请求了 31 IV 但实际无法达成。
    *   程序会将对应的 **Hyper Training (皇冠锻炼)** 标志设为 `true`。
    *   **结果**: 面板 IV 显示为绿色（锻炼后数值），虽然“原始”IV 很低，但实战效果等同于 6V，且完全合法。

**特殊保护**:
针对 **异兽提升 (Beast Boost)** 特性（如 Kartana 纸御剑、Stakataka 垒磊石），如果为了控制能力值排名而故意设置了低 IV（例如纸御剑为了提速而降低攻击 IV），程序会**智能跳过**该项的皇冠锻炼。

```csharp
// APILegality.cs 片段
case (int)Species.Kartana when pk.Nature == Nature.Timid && set.IVs[1] <= 21:
    t.HT_ATK = false; // 纸御剑胆小性格且攻击IV低时，不进行攻击项的皇冠锻炼
    break;
```

### 2.3 性格修正 (Nature & Mints)

**负责方法**: `ShowdownEdits.SetNature`

1.  **Toxtricity (颤弦蝾螈)**: 它的高音/低音形态由性格决定。ALM 会强制修正性格以匹配 Showdown 中指定的形态。
2.  **薄荷 (Mints)**:
    *   在 Gen 8+，如果遭遇生成的原始性格（由 PID 决定）与 Showdown 请求的不一致。
    *   程序会保持原始性格不变（为了 PID 合法），但修改 **StatNature (能力性格)** 字段，相当于自动使用了“薄荷”。

### 2.4 特性修正 (Automated Ability Capsules)

**负责方法**: `ShowdownEdits.SetAbility`

*   **特性胶囊**: 如果请求的是普通特性 2，但遭遇生成的是普通特性 1，ALM 会自动切换特性索引（相当于使用了特性胶囊）。
*   **特性膏药**: 如果请求隐藏特性 (Hidden Ability)，且游戏版本支持特性膏药（Gen 8+），程序会尽可能启用隐藏特性。

### 2.5 捕获等级修正 (Met Level)

**负责方法**: `ShowdownEdits.SetCorrectMetLevel`

有些招式只有在特定等级后才能学会。
*   如果遭遇生成的捕获等级（例如 Lv 5）过低，导致某些当前拥有的招式被判定为非法（因为在 Lv 5 时不可能学会）。
*   ALM 会自动**提升捕获等级**，或者在允许的范围内调整，以消除“该等级无法学会此招式”的非法错误。

---

## 3. 常见非法指令及处理机制

Showdown 中经常包含一些与实际游戏机制冲突的指令，ALM 采用以下策略处理：

| Showdown 指令示例         | 问题描述                          | ALM 修正策略                                                                                |
| :------------------------ | :-------------------------------- | :------------------------------------------------------------------------------------------ |
| `IVs: 31 HP / 31 Atk ...` | Gen 3/4 某些遭遇无法达成 6V       | **保留合法 RNG IV，开启皇冠锻炼** (若等级允许)。                                            |
| `Nature: Modest`          | PID 绑定的遭遇生成了 Hardy 性格   | **保留 Hardy 性格，修改 StatNature (薄荷)**。                                               |
| `Moves: ...` (仅 1 个)    | 游戏内必定有 4 个招式             | **自动补全**剩余的 3 个升级招式。                                                           |
| `Gender: Female`          | 这是一个固定性别的物种 (如肯泰罗) | **忽略** Showdown 指令，强制使用合法性别。                                                  |
| `Shiny: Yes`              | 该神兽当前版本锁闪                | **忽略闪光请求**，生成不闪的版本（除非开启非法模式）。                                      |
| `Ball: Cherish Ball`      | 该遭遇不可能在贵重球中            | 如果开启 `ForceSpecifiedBall`，强制修改（会导致非法）；否则**回滚到合法的球**（如红白球）。 |

## 4. 总结

ALM 的设计哲学是 **"Best Effort Legality" (尽力合法化)**。

它不会盲目地通过内存修改将所有属性强行改为 Showdown 的值（那样会得到非法的“魔法产物”），而是模拟正常玩家在游戏内的操作：
*   孵蛋
*   喂薄荷
*   使用皇冠
*   使用特性胶囊/膏药
*   回忆招式

通过这些模拟操作，它能在不破坏数据合法性的前提下，生成与 Showdown 文本描述最接近的宝可梦。这意味着如果你的 Showdown 文本描述了一个**绝对不可能**存在的组合（例如“学会断崖之剑的皮卡丘”），ALM 最终生成的也将是不合法的，或者会自动移除该非法招式，具体取决于配置。
