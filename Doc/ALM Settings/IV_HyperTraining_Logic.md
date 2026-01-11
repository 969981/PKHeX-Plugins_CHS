# IV and Hyper Training Logic Analysis in ALM
# ALM 中的 IV 与 极限训练 (Hyper Training) 逻辑分析

This document explains why the Auto Legality Mod (ALM) sometimes generates Pokémon with Hyper Training (HT) instead of perfect 31 IVs, and how this relates to legal RNG heritage.
本文档解释了为什么 Auto Legality Mod (ALM) 有时会生成带有极限训练 (HT) 而非完美 31 IV 的宝可梦，以及这与合法 RNG 传承的关系。

---

## 1. Core Logic Overview (核心逻辑概述)

The generation process involves four main steps regarding IVs:
关于 IV 的生成过程主要涉及四个关键步骤：

1.  **`PreSetPIDIV`**: Generates a legal RNG seed (PID, EC, and base IVs) for the specific encounter.
    为特定遭遇生成合法的 RNG 种子（PID、EC 以及基础 IV）。
2.  **`IsPIDIVSet`**: Checks if the encounter type has a strict correlation between its RNG seed and IVs.
    检查该遭遇类型是否存在 RNG 种子与 IV 之间的严格关联。
3.  **`SetPINGA`**: Decides whether to keep the generated IVs or apply the ones from the Showdown set.
    决定是保留生成的 IV 还是应用 Showdown 配置中的 IV。
4.  **`SetHyperTrainingFlags`**: Applies Hyper Training if the base IVs do not match the requested perfect stats.
    如果基础 IV 与请求的完美属性不匹配，则应用极限训练。

---

## 2. Core Code Analysis (核心代码分析)

### 2.1 IsPIDIVSet: Identifying Correlated Encounters
This guard function identifies if an encounter's IVs are tied to its RNG seed (e.g., XOROSHIRO in Gen 8/9).
此守卫函数用于识别宝可梦的 IV 是否与其 RNG 种子绑定（例如第 8/9 世代的 XOROSHIRO）。

[APILegality.cs:L688](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/AutoMod/APILegality.cs#L688-L698)
```csharp
public static bool IsPIDIVSet(PKM pk, IEncounterTemplate enc) => enc switch
{
    // These encounters have PID/IV/EC strongly tied by RNG (Xoroshiro/MT/etc)
    // 这些遭遇的 PID/IV/EC 通过 RNG 强绑定
    WA9 or IEncounter9a or ITeraRaid9 or EncounterStatic8N or ... => true,
    IOverworldCorrelation8 o when o.GetRequirement(pk) == OverworldCorrelation8Requirement.MustHave => true,
    // ...
    _ => false,
};
```

### 2.2 SetPINGA: The "Safe Guard"
If `IsPIDIVSet` is true, ALM skips directly overwriting IVs to preserve "Seed Legality."
如果 `IsPIDIVSet` 为真，ALM 会跳过直接覆盖 IV 的步骤，以保持“种子合法性”。

[APILegality.cs:L951](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/AutoMod/APILegality.cs#L951-L952)
```csharp
// If PID and IV is handled in PreSetPIDIV (legal seed generation), don't set it here again
// 如果已经在 PreSetPIDIV 中生成了合法种子，则不在此处重复设置 IV
if (IsPIDIVSet(pk, enc) && !changeEC)
    return; 
```

### 2.3 SetHyperTrainingFlags: Bridging the Gap
This method bridges the gap between the "Natural" base IVs and the user's "Requested" perfect IVs.
此方法弥补了“天然”基础 IV 与用户“请求”的完美 IV 之间的差距。

[APILegality.cs:L803](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/AutoMod/APILegality.cs#L803-L815)
```csharp
private static void SetHyperTrainingFlags(this PKM pk, IBattleTemplate set, IEncounterTemplate enc, EncounterCriteria criteria)
{
    // ... (Verify HT availability for game/level)
    
    // Core call to set HT bits based on difference
    // 根据差异设置 HT 位元的核心调用
    t.HyperTrain(pk, set.IVs, criteria);
}
```

### 2.4 HyperTrain: The Final Implementation
[SimpleEdits.cs:L497](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/AutoMod/Legalization/SimpleEdits.cs#L497-L504)
```csharp
internal static void HyperTrain(this IHyperTrain t, PKM pk, ReadOnlySpan<int> ivs, EncounterCriteria criteria)
{
    // If base IV is not 31 AND it's not a fixed IV, set HT flag
    // 如果基础 IV 不是 31 且不是遭遇固定 IV，则设置 HT 标志
    t.HT_HP = pk.IV_HP != 31 && criteria.IV_HP is -1;
    // ... (Repeat for all stats)
}
```

---

## 3. Deep Dive Analysis (深度分析)

### Why Hyper Training is Used (为什么使用极限训练)
In modern generations, the base IVs are mathematically tied to the PID and Encryption Constant (EC). To maintain **Seed Legality**, ALM must preserve these base IVs. 
在现代世代中，基础 IV 在数学上与 PID 和加密常量 (EC) 绑定。为了保持**种子合法性 (Seed Legality)**，ALM 必须保留这些基础 IV。

**Example Scenario (示例场景):**
- **User Request**: 6V (31/31/31/31/31/31).
- **Legal RNG Seed**: Produces `14/31/5/22/31/31`.
- **ALM Action**: 
    - Keep `14`, `31`, `5`, `22`, `31`, `31` as base IVs.
    - Set Hyper Training for HP, Def, and SpAtk.
- **Result**: Indisputably legal + Perfect effective stats.
    - 结果：无可争议的合法性 + 完美的实战数值。

### Why Manual Override is "Legal" (为什么手动修改也是“合法”的)
PKHeX's legality checker sometimes treats these correlations as "soft" if the game engine doesn't strictly validate them. However, ALM's philosophy is to produce the **highest level of legality** (Matching the actual game's RNG mechanics).
如果游戏引擎不严格校验，PKHeX 有时会将这些关联视为“软性”约束。然而，ALM 的理念是产生**最高级别的合法性**（完全匹配游戏的实际 RNG 机制）。

---

## 4. Summary (总结)

- **Condition (条件)**: Encounter has strict RNG/Seed correlation (Raids, Gen 8/9 Wild).
  遭遇具有严格的 RNG/种子关联（如巢穴、第 8/9 世代野外）。
- **Strategy (策略)**: Try 31 IVs first; if illegal, preserve natural base IVs + Apply Hyper Training.
  优先尝试直接设置 31 IV；若不合法，则保留天然基础 IV + 应用极限训练。
- **Outcome (结果)**: Maximum natural 31 IVs + Perfect Stats + Perfect RNG Heritage.
  最大限度的天然 31 IV + 完美的属性数值 + 完美的 RNG 传承背景。
