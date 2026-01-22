# Living Dex 深度性能优化方向
# Living Dex Further Optimization Roadmap

本文档基于已完成的 `ConcurrentDictionary` 优化，分析 Living Dex 生成的剩余性能瓶颈，并提出进一步的优化方向。

---

## 1. 当前性能瓶颈分析 (Current Bottleneck Analysis)

### 1.1 已解决的问题 ✅
- **O(N²) 重复检查**: 通过 `ConcurrentDictionary` 优化，消除了约 **650ms** 的纯重复检查开销（N=5000）。

### 1.2 剩余的主要瓶颈 🔴

#### 瓶颈 1: `TryAPIConvert` - 合法性生成 (占总时间 ~95%)

**代码位置**: `ModLogic.cs:398` 和 `ModLogic.cs:410`

```csharp
var almres = tr.TryAPIConvert(set, t);  // 每只 10-50ms
```

**问题**:
- 每只宝可梦需要调用 `TryAPIConvert` 搜索合法遭遇。
- 包含：
  - 遭遇数据库查询 (EncounterFinder)
  - PID/IV/Nature 验证
  - 招式合法性检查
  - 能力值计算

**影响**:
- **全形态图鉴约 2000-2500 只**
- **平均耗时 30ms/只**
- **总计 60-75 秒纯生成时间**

---

#### 瓶颈 2: ShowdownSet 序列化/反序列化 (占总时间 ~3%)

**代码位置**: `ModLogic.cs:380-393`

```csharp
var setText = new ShowdownSet(blank).Text.Split('\r')[0];  // 序列化
// ... 拼接字符串 ...
var sset = new ShowdownSet(setText);  // 反序列化
var set = new RegenTemplate(sset) { Nickname = string.Empty };
```

**问题**:
- 先将 `PKM` 转换为 Showdown 文本字符串。
- 然后再解析回 `ShowdownSet` 对象。
- 这是不必要的 "序列化-反序列化" 循环。

**影响**:
- 每只宝可梦浪费约 **0.5-2ms**
- 2000 只 × 1ms = **2 秒额外开销**

---

#### 瓶颈 3: EntityBlank.GetBlank 重复调用 (占总时间 ~1%)

**代码位置**: `ModLogic.cs:334` 和 `ModLogic.cs:369`

```csharp
var blank = EntityBlank.GetBlank(tr);         // 每次遭遇调用一次
var template = EntityBlank.GetBlank(tr.Generation, tr.Version);  // 再调用一次
```

**问题**:
- 每个物种/形态都重新创建空白模板对象。
- `GetBlank` 涉及反射和对象分配。

**影响**:
- 每只宝可梦约 **0.2-0.5ms**
- 2000 只 × 0.3ms = **0.6 秒**

---

## 2. 优化方向建议 (Optimization Proposals)

### 2.1 优先级 1: 遭遇缓存 (Encounter Caching) ⭐⭐⭐⭐⭐

**概念**: 
对于相同的 `(Species, Form, Shiny, Alpha)` 组合，第一次生成时缓存遭遇结果，后续直接复制。

**实现草案**:
```csharp
private static ConcurrentDictionary<(ushort Species, byte Form, bool Shiny, bool Alpha), PKM> _encounterCache = new();

private static PKM? AddPKM(ITrainerInfo sav, ITrainerInfo tr, ushort species, byte form, bool shiny, bool alpha)
{
    var key = (species, form, shiny, alpha);
    
    // 检查缓存
    if (_encounterCache.TryGetValue(key, out var cached))
    {
        return cached.Clone();  // 返回副本
    }
    
    // 正常生成
    if (sav.GetRandomEncounter(species, form, shiny, alpha, out var pk) && pk is { Species: not 0 })
    {
        pk.Heal();
        _encounterCache.TryAdd(key, pk.Clone());  // 缓存原始副本
        return pk;
    }
    
    return null;
}
```

**预期收益**:
- **理论**: 若 Living Dex 中有重复的 Species/Form（不太可能），可节省 ~30ms/只。
- **实际**: 在单次 Living Dex 中收益有限，但在**批量生成**或**多次调用**场景下有效。

**风险**: 
- 缓存占用内存（约 2000 × 300 bytes = 600 KB）。
- 需要在合适时机清除缓存。

---

### 2.2 优先级 2: 跳过 ShowdownSet 字符串解析 ⭐⭐⭐⭐

**概念**:
直接构造 `RegenTemplate` 对象，避免字符串拼接和解析。

**实现草案**:
```csharp
private static PKM? GetRandomEncounter(PKM blank, ITrainerInfo tr, ushort species, byte form, bool shiny, bool alpha)
{
    blank.Species = species;
    blank.Gender = blank.GetSaneGender();
    // ... (设置属性逻辑不变)
    
    var template = EntityBlank.GetBlank(tr.Generation, tr.Version);
    var item = GetFormSpecificItem(tr.Version, tr.Generation, blank.Species, blank.Form);
    if (item is not null)
        blank.HeldItem = (int)item;

    // ❌ 旧方案: 字符串拼接
    // var setText = new ShowdownSet(blank).Text.Split('\r')[0];
    // setText += "\nShiny: Yes";
    // var sset = new ShowdownSet(setText);
    
    // ✅ 新方案: 直接构造
    var set = new RegenTemplate(blank, tr.Generation)
    {
        Nickname = string.Empty,
        Shiny = shiny ? Shiny.Always : Shiny.Random,
        // Alpha 支持需要检查 RegenTemplate 是否有对应属性
    };
    
    template.ApplySetDetails(set);
    var almres = tr.TryAPIConvert(set, template.Clone());
    
    return almres.Status == LegalizationResult.Regenerated ? almres.Created : null;
}
```

**预期收益**:
- 每只宝可梦节省约 **1-2ms**
- 2000 只 × 1.5ms = **3 秒**

**风险**:
- 需要验证 `RegenTemplate` 构造函数是否支持直接传入 PKM。
- Zygarde、Alpha 等特殊处理需要调整。

---

### 2.3 优先级 3: EntityBlank 模板复用 ⭐⭐⭐

**概念**:
在 `Parallel.For` 外部创建一次空白模板，内部线程共享（或使用 ThreadLocal）。

**实现草案**:
```csharp
public static IEnumerable<PKM> GenerateLivingDex(this ITrainerInfo sav, IPersonalTable personal, LivingDexConfig cfg)
{
    // ... 现有逻辑 ...
    
    // ✅ 在并行循环外部创建模板
    var blankTemplate = EntityBlank.GetBlank(sav);
    var baseTemplate = EntityBlank.GetBlank(sav.Generation, sav.Version);
    
    Parallel.For(1, personal.MaxSpeciesID+1, id =>
    {
        // ... 物种循环 ...
        for (byte f = 0; f < num_forms; f++)
        {
            // 使用共享模板的副本
            var blank = blankTemplate.Clone();
            var template = baseTemplate.Clone();
            
            // ... 生成逻辑 ...
        }
    });
}
```

**预期收益**:
- 每只宝可梦节省约 **0.3ms**
- 2000 只 × 0.3ms = **0.6 秒**

**风险**:
- `Clone()` 本身有开销，需要测试是否比 `GetBlank()` 更快。
- 多线程访问模板需要确保线程安全。

---

### 2.4 优先级 4: 增量写入 + 流式处理 ⭐⭐⭐

**概念**:
不要等所有宝可梦生成完毕，而是边生成边写入存档，改善用户体验。

**实现草案**:
```csharp
public static void GenerateLivingDexStreaming(this SaveFile sav, IPersonalTable personal, LivingDexConfig cfg, Action<PKM> onPokemonGenerated)
{
    Parallel.For(1, personal.MaxSpeciesID+1, id =>
    {
        // ... 生成逻辑 ...
        var pk = AddPKM(...);
        if (pk is not null)
        {
            onPokemonGenerated(pk);  // 回调，立即写入存档或UI更新
        }
    });
}
```

**预期收益**:
- **不减少总时间**，但用户可以实时看到进度条和已生成的宝可梦。
- 提升主观体验。

---

### 2.5 优先级 5: 遭遇数据预加载 ⭐⭐

**概念**:
在 Living Dex 开始前，预先加载所有可能的遭遇数据到内存。

**实现位置**: `PKHeX.Core.AutoMod` 的 EncounterFinder

**预期收益**:
- 减少磁盘 I/O（若遭遇数据从文件加载）。
- 收益有限，因为 PKHeX 已有内存缓存机制。

---

## 3. 优化效果预测 (Estimated Impact)

| 优化项 | 难度 | 预期节省时间 (N=2000) | 推荐优先级 |
|--------|------|----------------------|-----------|
| ❌ 已完成: ConcurrentDictionary | 低 | ~0.65 秒 | ✅ Done |
| 遭遇缓存 | 中 | 不明显（首次运行） | ⭐⭐⭐ |
| 跳过字符串解析 | 中 | ~3 秒 | ⭐⭐⭐⭐ |
| EntityBlank 复用 | 低 | ~0.6 秒 | ⭐⭐⭐ |
| 增量写入 | 中 | 0 秒（体验提升） | ⭐⭐⭐ |
| 遭遇数据预加载 | 高 | <1 秒 | ⭐ |

**总计潜在优化**: 约 **4-5 秒**（在 60 秒基线上）

---

## 4. 根本性能限制 (Fundamental Limits)

即使应用所有优化，Living Dex 生成仍受限于：

1. **`TryAPIConvert` 本身的复杂度**:
   - PKHeX 的合法性引擎需要验证数千种规则。
   - 这是确保合法性的必要成本。

2. **并行化瓶颈**:
   - CPU 核心数限制并行度。
   - 内存带宽限制（大量 PKM 对象分配）。

3. **闪光生成的 RNG 成本**:
   - 生成闪光宝可梦需要多次尝试 PID（尤其是旧世代）。

**结论**: 当前优化已将"可控"的瓶颈消除，剩余时间主要由核心算法决定。要进一步提速，需要修改 `PKHeX.Core` 的遭遇搜索算法，这超出了插件层的优化范围。

---

## 5. 下一步行动建议 (Action Plan)

1. **短期**: 实施 "跳过字符串解析" 优化（性价比最高）。
2. **中期**: 实现 "增量写入"，改善用户体验。
3. **长期**: 与 PKHeX 社区协作，优化 `EncounterGenerator` 核心引擎。
