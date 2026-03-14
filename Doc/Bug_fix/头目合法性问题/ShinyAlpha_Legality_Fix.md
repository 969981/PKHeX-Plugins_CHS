# 闪光头目合法性问题修复 / Shiny Alpha Legality Fix

## 问题描述 / Problem Description

用户反馈：在 ALM (Auto Legality Mod) 中生成 **闪光头目鲤鱼王** 和 **闪光头目独角虫** 时，
无论如何操作，生成的宝可梦始终不合法。单独的闪光（非头目）或单独的头目（非闪光）均不受影响。

Users reported that generating **Shiny Alpha Magikarp** and **Shiny Alpha Weedle** in ALM always
results in illegal Pokémon. Shiny-only (non-Alpha) or Alpha-only (non-Shiny) work fine.

**游戏版本 / Game Version**: Pokémon ZA (PA9)

---

## 根因分析 / Root Cause Analysis

### 技术背景 / Technical Background

ZA 遭遇 (`IEncounter9a`) 使用 **xoroshiro128+ 种子关联的 PID/IV 生成** (`LumioseRNG.TryApply64`)。
PID、IV、特性、性别、性格和体型大小全部由一个随机种子推导——修改其中任何值都会破坏合法性验证。

ZA encounters (`IEncounter9a`) use **xoroshiro128+ seed-correlated PID/IV generation** via
`LumioseRNG.TryApply64`. PID, IVs, ability, gender, nature, and scale are all determined
from a single seed — modifying any value breaks legality verification.

### Bug 触发流程 / Bug Trigger Flow

```
1. ConvertToPKM → SetPINGA → TryApply64
   尝试 100,000 个种子寻找闪光种子
   Tries 100,000 seeds to find one that produces shiny

2. ApplySetDetails → SetShinyBoolean
   如果 PKM 不是闪光但用户请求了闪光：
   If PKM is not shiny but user requested shiny:
   → 调用 pk.SetShiny() 直接修改 PID
   → Calls pk.SetShiny() which directly modifies PID
   → ❌ 破坏种子关联！/ Breaks seed correlation!

3. LegalityAnalysis → LumioseRNG.IsMatch
   → ❌ 找不到匹配被篡改 PID 的有效种子
   → ❌ Cannot find any valid seed matching the corrupted PID
```

### 关键代码路径 / Key Code Path

| 步骤 / Step | 文件 / File | 方法 / Method |
|---|---|---|
| 初始生成 / Generation | `EncounterSlot9a.cs` | `SetPINGA` → `TryApply64` |
| PID 篡改 / PID Corruption | `SimpleEdits.cs` | `SetShinyBoolean` → `pk.SetShiny()` |
| 合法检查 / Legality Check | `LumioseRNG.cs` | `IsMatch` → `GetAdaptedPID` |

---

## 修复方案 / Fix

### 修改文件 / Modified File

**`PKHeX.Core.AutoMod/AutoMod/Legalization/SimpleEdits.cs`** — `SetShinyBoolean` 方法

在 `SetShinyBoolean` 中为 ZA (`IEncounter9a`) 和 PLA (`EntityContext.Gen8a`) 遭遇添加 early return，
阻止对种子关联PID的篡改。闪光状态仅在初始生成时通过 `EncounterCriteria` + `TryApply64` 决定。

Added an early return in `SetShinyBoolean` for ZA (`IEncounter9a`) and PLA (`Gen8a`) encounters
to prevent corruption of seed-correlated PID. Shiny status is determined during initial
generation via `EncounterCriteria` + `TryApply64`.

```diff
 public static void SetShinyBoolean(this PKM pk, bool isShiny, IEncounterTemplate enc, ...)
 {
     if (IsShinyLockedSpeciesForm(pk.Species, pk.Form))
         return;

     if (pk.IsShiny == isShiny)
         return;

+    // ZA (IEncounter9a) and PLA (Gen8a) use seed-correlated PID via xoroshiro128+.
+    // Modifying PID here would break seed correlation and cause legality failure.
+    if (enc is IEncounter9a || enc.Context == EntityContext.Gen8a)
+        return;
+
     if (!isShiny)
     {
         pk.SetUnshiny();
```

---

## 单元测试 / Unit Tests

### 新增测试 / New Tests

**文件 / File**: `AutoModTests/AlphaShinyDiagnosticTests.cs`

| 测试方法 / Test Method | 说明 / Description | 结果 / Result |
|---|---|---|
| `ZAShinyAlphaMagikarp_ShouldBeLegal` | 闪光头目鲤鱼王 / Shiny Alpha Magikarp | ✅ 通过 |
| `ZAShinyAlphaWeedle_ShouldBeLegal` | 闪光头目独角虫 / Shiny Alpha Weedle | ✅ 通过 |
| `ZAShinyNonAlpha_ShouldBeLegal` | 闪光非头目（对照） / Shiny non-Alpha (control) | ✅ 通过 |
| `ZAAlphaNonShiny_ShouldBeLegal` | 非闪光头目（对照） / Non-shiny Alpha (control) | ✅ 通过 |

### 运行测试 / Running Tests

```powershell
# 运行 ZA 闪光测试 / Run ZA shiny tests
dotnet test AutoModTests\AutoModTests.csproj --filter "FullyQualifiedName~ZAShiny" -v n

# 运行全部 Alpha 诊断测试 / Run all Alpha diagnostic tests
dotnet test AutoModTests\AutoModTests.csproj --filter "FullyQualifiedName~AlphaShiny" -v n
```

---

## 变更文件清单 / Changed Files

| 文件 / File | 变更类型 / Change |
|---|---|
| `SimpleEdits.cs` | 新增 `IEncounter9a / Gen8a` 守卫条件 |
| `AlphaShinyDiagnosticTests.cs` | 新增 4 个 ZA 闪光头目测试 |

---

## 相关技术细节 / Technical Details

### 为什么 `IsPIDIVSet` 不够？/ Why isn't `IsPIDIVSet` sufficient?

`IsPIDIVSet` 已经正确地为 `IEncounter9a` 返回 `true`，跳过了 `SetPINGA` 的重新应用。
但 `SetShinyBoolean` 是在 `ApplySetDetails` 中**独立调用**的，它没有检查种子关联性。

`IsPIDIVSet` already correctly returns `true` for `IEncounter9a`, skipping `SetPINGA` re-application.
However, `SetShinyBoolean` is called **independently** in `ApplySetDetails` and had no seed
correlation guard.

### 头目闪光的 RNG 机制 / Alpha Shiny RNG Mechanism

头目遭遇 (`IsAlpha=true`) 使用 `LumioseCorrelation.PreApplyIVs`，这意味着 3 个完美IV 
在种子序列之外预先填充。`TryApply64` 使用 100,000 次迭代搜索满足闪光条件的种子。
对于非超空间遭遇，闪光只有 1 roll (`rollCount=1`)，但当 `criteria.Shiny.IsShiny()` 为 `true` 时，
`EncounterSlot9a.GetParams` 会启用 `shinyCharm=true`（+3 rolls），使 `rollCount=4`。

Alpha encounters (`IsAlpha=true`) use `LumioseCorrelation.PreApplyIVs`, meaning 3 flawless IVs
are pre-filled outside the seed sequence. `TryApply64` searches 100,000 iterations for a seed
satisfying shiny criteria. For non-Hyperspace encounters, shiny has only 1 roll, but when
`criteria.Shiny.IsShiny()` is `true`, `GetParams` enables `shinyCharm=true` (+3 rolls),
increasing `rollCount` to 4.



---


```md
✅ 全部完成！

修复内容：

SimpleEdits.cs — 在 SetShinyBoolean 中添加 IEncounter9a || Gen8a 守卫条件，阻止破坏种子关联 PID
AlphaShinyDiagnosticTests.cs — 新增 4 个测试，全部通过
测试结果：

测试	结果
闪光头目鲤鱼王	✅
闪光头目独角虫	✅
闪光非头目（对照）	✅
非闪光头目（对照）	✅
文档已生成，请查看。

```



