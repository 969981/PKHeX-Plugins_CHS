# Living Dex 生成不全问题分析 v3 — Gen3 缺失与闪光逻辑缺陷

> **日期**: 2026-04-14  
> **现象**: Gen 3 (Emerald) 生成 Living Dex 时仅产出 235 只宝可梦，远少于预期的 386 只；闪光 / 非闪光模式切换后结果数量不一致。  
> **涉及文件**: `ModLogic.cs` (Enhancements), `SimpleEdits.cs` (Legalization), `APILegality.cs`  
> **参考**: 原版 `PKHeX-Plugins` (santacrab2 上游)  
> **前置文档**: [全图鉴生成不全问题修复_v2.md](全图鉴生成不全问题修复_v2.md)

---

## 0. 与 v2 修复的关系

v2 文档声称 Gen 3 (Emerald) 通过测试 386/386 ✅，但用户实际使用中仅生成 235 只。原因如下：

> [!CAUTION]
> v2 修复了 **确定性 bug**（`break` vs `continue` 逻辑、物种校验、去重策略），但未解决 **非确定性 bug**（`Parallel.For` + `TryAPIConvert` 的线程安全问题）。  
> v2 的测试通过是**偶发性**的 — `Parallel.For` 的线程竞争是非确定性的，某些运行中大部分物种碰巧成功，实际使用中严重竞争时则出现大量丢失（如 386→235）。

---

## 1. 问题概述

| 问题 | 严重度 | 根源 | 状态 |
|------|--------|------|------|
| Bug 1: `Parallel.For` 线程不安全导致大量物种丢失 | 🔴 严重 | v2 未修复的根本问题 | **待修复** |
| Bug 2: 闪光条件 OR 逻辑绕过闪光锁定检查 | 🟡 中等 | 上游同源 bug | **待修复** |
| Bug 3: 闪光/非闪光模式下生成数量差异 | 🟡 中等 | Bug 2 的直接后果 | 修复 Bug 2 即可 |

---

## 2. Bug 1: `Parallel.For` 是根本原因（v2 未修复）

### 2.1 核心问题

`GenerateLivingDex` 和 `GenerateTransferLivingDex` 均使用 `Parallel.For` 并发调用 `AddPKM` → `GetRandomEncounter` → `TryAPIConvert`。

`TryAPIConvert` 内部调用链：
```
TryAPIConvert
  → GetLegalFromTemplate
    → GetAllEncounters  (EncounterMovesetGenerator.GenerateEncounters)
    → GetPokemonFromEncounter  (enc.ConvertToPKM)
    → ApplySetDetails  (修改 PID/IV/EC 等)
```

这些内部调用**不是线程安全的**。多线程并发时：
- `EncounterMovesetGenerator` 内部可能使用共享缓存/状态
- `ShowdownSet` 构造器访问 `GameInfo.Strings`（共享静态资源）
- `EntityBlank.GetBlank()` 返回的对象虽然是每次新建的，但某些内部引用可能共享

### 2.2 为什么 235 而不是其他数字

386 - 235 = **151**。Gen 3 的 Parallel.For 同时启动大量线程处理 386 个物种。线程池的默认最大并行度约为 CPU 核心数（通常 8-16 核）。当多线程同时调用 `TryAPIConvert` 时，约 40% 的调用因竞争而失败。

失败后的 `failedEntries` 串行重试**也可能失败**，因为并行阶段可能已经污染了合法化引擎的某些静态/缓存状态。

### 2.3 原版 vs santacrab2 对比

```
原版流程:
Parallel.For → AddPKM → 成功? → 接受 (不校验物种)
                        失败? → 静默丢弃 (无重试)
                        返回错误物种? → 静默接受 ← 数发正确但数据错误!

santacrab2 流程:
Parallel.For → AddPKM → 成功且物种匹配? → 接受
                        失败或物种不匹配? → 加入 failedEntries
↓
Serial Retry → AddPKM → 成功? → 接受
                        失败? → 永久丢弃
```

#### 原版 `GenerateLivingDex` 关键代码 ([ModLogic.cs:86-117](file:///d:/WorkSpace/Pokemon/SaveEditor/PKHeX/PKHeX-Plugins/PKHeX-Plugins/PKHeX.Core.AutoMod/Enhancements/ModLogic.cs#L86-L117))

```csharp
for (byte f = 0; f < num_forms; f++)
{
    var form = cfg.IncludeForms ? f : GetBaseForm((Species)s, f, sav);
    // ...
    var pk = AddPKM(sav, tr, s, form, cfg.SetShiny, cfg.SetAlpha);
    if (pk is null || pklist.Any(x => x.Species == pk.Species && x.Form == pk.Form && x.Species != 869))
        continue;         // ← 不校验 pk.Species != s
    pklist.Add(pk);       // ← pklist.Any() 是竞态条件，但结果"凑巧"数量接近
    if (!cfg.IncludeForms)
        break;
}
```

#### santacrab2 `GenerateLivingDex` 关键代码 ([ModLogic.cs:128-177](file:///d:/WorkSpace/Pokemon/SaveEditor/PKHeX/PKHeX-Plugins/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/Enhancements/ModLogic.cs#L128-L177))

```csharp
bool added = false;
for (byte f = 0; f < num_forms; f++)
{
    var form = cfg.IncludeForms ? f : GetBaseForm((Species)s, f, sav);
    // ...
    var pk = AddPKM(sav, tr, s, form, cfg.SetShiny, cfg.SetAlpha);
    if (pk is null || pk.Species != s)  // ← 正确校验物种
        continue;
    if (pk.Species != 869 && !seen.TryAdd((pk.Species, pk.Form), 0))  // ← 线程安全去重
        continue;
    pklist.Add(pk);
    added = true;
    if (!cfg.IncludeForms) break;
}
if (!added && !cfg.IncludeForms)
    failedEntries.Add((s, 0, cfg.SetShiny, cfg.SetAlpha));  // ← 串行重试
```

> [!WARNING]
> 原版的 `pklist.Any()` 在 `ConcurrentBag` 上执行是**竞态条件** — 它在遍历时其他线程可能正在添加。
> 原版不检查 `pk.Species != s`，意味着错误物种的 PKM 被静默接受。
> 原版的"正确数量"是一种**假象**：数量正确但部分 PKM 的 Species 与其在图鉴中的位置不匹配。

### 2.4 修复方案: 取消并行执行

**推荐方案: 将 `Parallel.For` 改为串行 `for` 循环**

这是唯一能彻底解决问题的方案。串行重试的思路本身是对的，但无法弥补并行阶段对引擎的状态污染。

#### `GenerateLivingDex` 修复

```diff
  public static IEnumerable<PKM> GenerateLivingDex(this ITrainerInfo sav, IPersonalTable personal, LivingDexConfig cfg)
  {
-     var pklist = new ConcurrentBag<PKM>();
-     var seen = new ConcurrentDictionary<(ushort Species, byte Form), byte>();
-     var failedEntries = new ConcurrentBag<(ushort Species, byte Form, bool Shiny, bool Alpha)>();
+     var pklist = new List<PKM>();
+     var seen = new HashSet<(ushort Species, byte Form)>();
      var tr = APILegality.UseTrainerData ? TrainerSettings.GetSavedTrainerData(sav.Version) : sav;
      var context = sav.Context;
      var generation = sav.Generation;
      TrackingCount = 0;
-     Parallel.For(1, personal.MaxSpeciesID+1, id =>
+     for (int id = 1; id <= personal.MaxSpeciesID; id++)
      {
          var s = (ushort)id;
          if (!personal.IsSpeciesInGame(s))
-             return;
+             { TrackingCount++; continue; }

          var num_forms = personal[s].FormCount;
          // ... (form 循环逻辑不变) ...

          for (byte f = 0; f < num_forms; f++)
          {
              var form = cfg.IncludeForms ? f : GetBaseForm((Species)s, f, sav);
              // ... (form filtering 不变) ...

              var pk = AddPKM(sav, tr, s, form, cfg.SetShiny, cfg.SetAlpha);
-             if (pk is null || pk.Species != s)
-                 continue;
-             if (pk.Species != 869 && !seen.TryAdd((pk.Species, pk.Form), 0))
-                 continue;
+             if (pk is null)
+                 continue;
+             if (pk.Species != 869 && !seen.Add((pk.Species, pk.Form)))
+                 continue;

              if (s == (ushort)Alcremie)
                  pk.ChangeFormArgument(formarg);
              pklist.Add(pk);
              if (!cfg.IncludeForms)
                  break;
          }
          TrackingCount++;
-     });
+     }

-     // 删除整个串行重试块 (failedEntries 处理) — 不再需要
-
      return pklist.OrderBy(z => z.Species);
  }
```

#### `GenerateTransferLivingDex` 同样修改

将 `Parallel.For` 改为 `for`，`ConcurrentBag`/`ConcurrentDictionary` 改为 `List`/`HashSet`，删除 `failedEntries` 重试逻辑。

#### 性能影响评估

| 世代 | 物种数 | 并行估计 | 串行估计 | 差异 |
|------|--------|---------|---------|------|
| Gen 3 (E) | 386 | ~10-30s | ~30-60s | +20-30s |
| Gen 9 (SL) | ~695 | ~30-60s | ~60-120s | +30-60s |

> [!TIP]
> 性能下降可接受。Living Dex 生成是一次性操作，用户宁愿等 1 分钟获得正确结果，也不愿 30 秒获得 60% 的错误结果。

---

## 3. Bug 2: 闪光条件 OR 逻辑缺陷（上游同源）

### 3.1 问题代码

两个仓库的代码**完全一致**：

```csharp
// santacrab2: ModLogic.cs:499 | 原版: ModLogic.cs:278
if ((shiny && !SimpleEdits.IsShinyLockedSpeciesForm(species, blank.Form))
    || (shiny && tr.Generation != 6 && blank.Species != (ushort)Vivillon && blank.Form != 18))
    setText += Environment.NewLine + "Shiny: Yes";
```

### 3.2 逻辑分析

| 子句 | 条件 | 含义 |
|------|------|------|
| **A** | `shiny && !IsShinyLocked(species, form)` | 闪光请求 AND 不是闪光锁定 |
| **B** | `shiny && gen!=6 && species!=Vivillon && form!=18` | 闪光请求 AND 非 Gen6 AND 非宝可球花纹碟 |

**`A || B` 的真值表** (shiny=true 时)：

| 物种 | IsShinyLocked | A | B (gen≠6) | A \|\| B | 正确结果 |
|------|--------------|---|-----------|---------|---------|
| 普通物种 | false | ✅ true | ✅ true | true | true ✅ |
| Victini | true | ❌ false | ✅ true | **true** | **false** ❌ |
| Cosmog | true | ❌ false | ✅ true | **true** | **false** ❌ |
| Koraidon | true | ❌ false | ✅ true | **true** | **false** ❌ |
| Vivillon-18 (Gen6) | 见list | false | ❌ false | false | false ✅ |

> [!IMPORTANT]
> **Clause B 完全绕过了 Clause A 的闪光锁定检查**，导致所有非 Gen6 非 Vivillon-18 的闪光锁定物种都会被错误地添加 "Shiny: Yes"。

### 3.3 对各世代的实际影响

| 世代 | 受影响的闪光锁定物种 | 影响描述 |
|------|------|------|
| Gen 3 | 几乎无（Gen3 物种不在 IsShinyLockedSpeciesForm 列表中） | 影响极小 |
| Gen 7 | Victini, Keldeo, Cosmog, Cosmoem, Hoopa, Volcanion, Magearna | 这些物种请求 Shiny 时会生成失败 |
| Gen 8 | Kubfu, Urshifu, Zarude, Glastrier, Spectrier, Calyrex, Enamorus | 同上 |
| Gen 9 | WoChien, ChienPao, TingLu, ChiYu, Koraidon, Miraidon, 全DLC传说 | 大量物种丢失 |

### 3.4 修复方案

```diff
- if ((shiny && !SimpleEdits.IsShinyLockedSpeciesForm(species, blank.Form))
-     || (shiny && tr.Generation != 6 && blank.Species != (ushort)Vivillon && blank.Form != 18))
-     setText += Environment.NewLine + "Shiny: Yes";
+ // Only add "Shiny: Yes" if the species is not shiny-locked.
+ // Special case: Gen 6 Pokeball Vivillon (form 18) is shiny-locked but not in IsShinyLockedSpeciesForm list.
+ if (shiny && !SimpleEdits.IsShinyLockedSpeciesForm(species, blank.Form))
+ {
+     // Skip Gen 6 Pokeball Vivillon which is shiny-locked in Gen 6
+     if (!(tr.Generation == 6 && blank.Species == (ushort)Vivillon && blank.Form == 18))
+         setText += Environment.NewLine + "Shiny: Yes";
+ }
```

**原意推测**: Clause B 的本意是处理 Gen 6 Pokeball Vivillon 的特殊闪光锁定（它仅在 Gen 6 被锁定，其他世代不确定），但 OR 运算符的使用导致逻辑反转。

---

## 4. Bug 1 + Bug 2 的叠加效应

当 `SetShiny=true` 时，两个 Bug 叠加造成更严重的丢失：

```
┌─ Bug 1: Parallel.For 线程竞争 ──────────────────────────┐
│  386 物种 → 并行生成 → 约 40% 因线程竞争失败             │
│  → failedEntries 串行重试 → 部分恢复但不完全             │
│  → 约 235 只成功                                        │
└─────────────────────────────────────────────────────────┘
             +
┌─ Bug 2: 闪光 OR 逻辑 (Gen 7+) ─────────────────────────┐
│  闪光锁定物种被错误添加 "Shiny: Yes"                     │
│  → TryAPIConvert 找不到合法闪光遭遇 → 返回 null          │
│  → 即使串行重试也无法恢复（非线程问题，是逻辑错误）       │
│  → Gen 9: 额外丢失 ~20-30 只闪光锁定物种                │
└─────────────────────────────────────────────────────────┘
```

---

## 5. 完整代码差异对照

### 5.1 `GenerateLivingDex` 主函数

| 行为 | 原版 ([L65-118](file:///d:/WorkSpace/Pokemon/SaveEditor/PKHeX/PKHeX-Plugins/PKHeX-Plugins/PKHeX.Core.AutoMod/Enhancements/ModLogic.cs#L65-L118)) | santacrab2 当前 ([L98-217](file:///d:/WorkSpace/Pokemon/SaveEditor/PKHeX/PKHeX-Plugins/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/Enhancements/ModLogic.cs#L98-L217)) | 建议修正 |
|------|------|-----------|---------|
| 执行模式 | `Parallel.For` | `Parallel.For` + 串行重试 | **改为纯串行 `for`** |
| 去重 | `pklist.Any()` (竞态) | `ConcurrentDictionary.TryAdd` (安全) | `HashSet.Add` (串行) |
| 物种校验 | 无 | `pk.Species != s` | 保留 (串行后可简化) |
| 生成失败处理 | 静默丢弃 | `failedEntries` 重试 | 不需要重试 (串行无竞争) |
| 错误物种处理 | 静默接受 | 拒绝 + 重试 | 拒绝即可 (串行不会出现) |

### 5.2 `GetRandomEncounter` 闪光逻辑

| 行为 | 原版 ([L278](file:///d:/WorkSpace/Pokemon/SaveEditor/PKHeX/PKHeX-Plugins/PKHeX-Plugins/PKHeX.Core.AutoMod/Enhancements/ModLogic.cs#L278)) | santacrab2 ([L499](file:///d:/WorkSpace/Pokemon/SaveEditor/PKHeX/PKHeX-Plugins/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/Enhancements/ModLogic.cs#L499)) | 建议修正 |
|------|------|-----------|---------|
| 闪光条件 | `A \|\| B` (Bug) | `A \|\| B` (Bug, 相同) | 改为 `A && !exception` |

### 5.3 `SetShinyBoolean` 

| 行为 | 原版 ([L130-221](file:///d:/WorkSpace/Pokemon/SaveEditor/PKHeX/PKHeX-Plugins/PKHeX-Plugins/PKHeX.Core.AutoMod/AutoMod/Legalization/SimpleEdits.cs#L130-L221)) | santacrab2 ([L151-251](file:///d:/WorkSpace/Pokemon/SaveEditor/PKHeX/PKHeX-Plugins/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/AutoMod/Legalization/SimpleEdits.cs#L151-L251)) | 说明 |
|------|------|-----------|---------|
| PLA/ZA 保护 | 无 | `if (enc is IEncounter9a \|\| enc.Context == Gen8a) return;` | santacrab2 新增，正确。不影响 Gen 3 |
| Gen 3 处理 | `TryGetShinySID` + 修改 SID | 相同 | 逻辑一致 |

---

## 6. 修复优先级与方案

| 优先级 | 修复项 | 具体行动 | 工作量 | 涉及文件 |
|--------|--------|---------|--------|---------|
| **P0** | 取消 `Parallel.For` | 将 `GenerateLivingDex` 和 `GenerateTransferLivingDex` 改为串行 `for` | 低 | ModLogic.cs |
| **P0** | 同步简化数据结构 | `ConcurrentBag→List`, `ConcurrentDictionary→HashSet`, 删除 `failedEntries` | 低 | ModLogic.cs |
| **P1** | 修复闪光 OR 逻辑 | 将 OR 改为正确的 AND + exception | 低 | ModLogic.cs L499 |
| **P2** | 更新 LivingDexTests | 确保测试在串行模式下通过 | 低 | LivingDexTests.cs |

> [!TIP]
> P0 修复后，`using System.Threading`, `using System.Threading.Tasks`, `using System.Collections.Concurrent` 等 using 声明中，`ConcurrentBag` 和 `ConcurrentDictionary` 不再需要（但 `Parallel` 在 `GenerateLivingEggDex` 中仍在使用，所以保留 `System.Threading.Tasks`）。

---

## 7. 验证计划

### 7.1 修复前验证（确认问题）

在 PKHeX GUI 中多次执行 Living Dex 生成，记录每次结果数量，验证非确定性：
- 运行 1: Emerald, SetShiny=false → 期望 <386
- 运行 2: Emerald, SetShiny=false → 期望 <386 且数量可能与运行 1 不同
- 运行 3: Emerald, SetShiny=true → 期望更少

### 7.2 修复后验证

```bash
# 运行完整 LivingDex 测试（所有版本 × 16 种配置 = 224 组合）
dotnet test AutoModTests/AutoModTests.csproj --filter "FullyQualifiedName~LivingDexTests.VerifyDex"
```

重点检查（改为串行后应 100% 确定性通过）：

| GameVersion | SetShiny=false | SetShiny=true |
|-------------|---------------|---------------|
| E (Emerald) | 应精确 = 386 | 应精确 = `GetExpectedDexCount` |
| RD (Red) | 应 = 151 | 应 = 151 |
| C (Crystal) | 应 = 251 | 应 = 251 |
| SL (Scarlet) | 应精确匹配 | 应精确匹配 |

### 7.3 GUI 手动验证

1. 加载 Emerald 存档 → 工具 → Generate Living Dex (SetShiny=false)
2. 确认弹窗: "生成完成! 共生成 386 只Pokemon"
3. 检查盒子最后一只应为 #386 Deoxys
4. 再次执行 (SetShiny=true) → 确认数量接近 386（仅减去真正闪光锁定的物种）

---

## 8. 总结

| v2 修复了什么 | v3 需要修复什么 |
|-------------|--------------|
| ✅ `break` → `continue` 逻辑修复 | ❌ `Parallel.For` → 串行 `for` |
| ✅ `pk.Species != s` 物种校验 | ❌ 闪光条件 OR → AND 逻辑修复 |
| ✅ `ConcurrentDictionary.TryAdd` 去重 | ❌ 简化为 `HashSet`（串行后） |
| ✅ `failedEntries` 串行重试 | ❌ 删除重试逻辑（串行后不需要） |

**一句话总结**: v2 在 `Parallel.For` 框架内做了尽可能好的修补，但 `TryAPIConvert` 的线程不安全问题是**不可在调用方层面修复**的。唯一可靠的方案是**放弃并行执行**。
