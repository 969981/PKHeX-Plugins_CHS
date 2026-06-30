# 活体图鉴生成机制详解 (Living Dex Mechanics)

本文档详细解释了 "Generate Living Dex" (生成活体图鉴) 和 "Generate Living Dex (Egg)" (生成活蛋图鉴) 的底层工作原理，以及程序是如何遍历和处理每个游戏中的全图鉴形态的。

## 1. 核心流程概览 (Core Workflow)

活体图鉴生成的核心逻辑位于 `PKHeX.Core.AutoMod.Enhancements.ModLogic.cs` 中。它旨在为当前游戏生成一套合法、完整且可存储的宝可梦集合。

*   **串行流式生成 (Sequential Streaming)**: 为了避免合法化引擎的共享状态互相污染，核心循环按物种顺序生成；插件层可以在每只成功后立即写入盒子和更新进度。
*   **配置项 (Configuration)**:
    *   `IncludeForms`: 是否包含所有形态（如未知图腾A-Z，地区形态等）。若关闭，则每个物种只生成一只。
    *   `SetShiny`: 是否强制生成闪光。
    *   `SetAlpha`: 对于《传说 阿尔宙斯》和《Z-A》，是否强制生成头目 (Alpha)。

## 2. 全图鉴遍历逻辑 (Species & Form Iteration)

程序通过双重循环来覆盖所有宝可梦：**外层循环遍历物种**，**内层循环遍历形态**。

### 2.1 物种遍历 (Species Loop)
程序从 ID 1 (妙蛙种子) 遍历到当前游戏支持的最大 ID (例如 SV 中是 1000+)。
*   **有效性检查**: 调用 `personal.IsSpeciesInGame(s)` 检查该物种是否存在于当前游戏的数据库中。如果不存在（例如在剑盾中请求烈空坐），则直接跳过。

### 2.2 形态遍历 (Form Loop)
对于每个有效的物种，程序会获取其形态总数 `FormCount` 并进行迭代。

#### 形态数量判定
*   通常直接读取 `PersonalTable` 中的形态数。
*   **霜奶仙 (Alcremie) 特例**: 霜奶仙有 9 种口味 x 7 种糖饰 = 63 种组合。程序按 `FormCount * 7` 扩大迭代范围，并用 `FormArgument` 区分糖饰。

#### 基础形态选择 (`GetBaseForm`)
如果用户**未开启** "Include Forms"（只想要单只活体图鉴），程序需要决定生成哪一种形态。
*   默认情况：生成形态 0 (原始形态)。
*   **地区形态智能适配**: 程序会根据当前存档的游戏版本，自动选择"本土"形态，避免生成非法或不自然的宝可梦。
    *   **朱/紫 (SV)**: 肯泰罗 → 帕底亚样子；乌波 → 帕底亚样子。
    *   **传说 阿尔宙斯 (PLA)**: 卡蒂狗、霹雳电球、火暴兽、狙射树枭等 → 洗翠样子。
    *   **剑/盾 (SwSh)**: 喵喵、呆呆兽、双弹瓦斯、达摩狒狒等 → 伽勒尔样子。
    *   **日/月 (SM/USUM)**: 小拉达、雷丘、六尾、臭臭泥等 → 阿罗拉样子。

#### 无效形态过滤
即使 `FormCount` 显示有多个形态，某些形态也是不可生成的，会被跳过：
1.  **战斗专属形态 (Battle Only)**: 如 Mega 进化、原始回归、弱丁鱼(鱼群)、坚盾剑怪(刀剑)等。这些形态只能在战斗中出现，不能存入箱子。
2.  **融合形态 (Fused)**: 如 奈克洛兹玛(黄昏/拂晓)、酋雷姆(黑/白)、蕾冠王(骑马)。这些需要关键道具融合，通常不能直接生成在箱子中（除非游戏允许，如究极日月）。
3.  **霸主形态 (Totem)**: 除非是 Gen7 (日/月) 存档，否则跳过霸主体积形态。
4.  **未解禁形态**: 检查 `IsPresentInGame` 确保形态数据在当前游戏版本中实际可用。

### 2.3 生成操作 (`AddPKM`)
确定了 Species (物种) 和 Form (形态) 后，程序调用核心生成器：
1.  **创建空白模板**: 根据游戏版本创建一个空白 PKM。
2.  **属性修正**:
    *   **性别锁定**: 对于超能妙喵 (Meowstic) 和 爱管侍 (Indeedee)，形态直接决定性别（雄性/雌性形态），程序会自动修正性别以匹配形态。
    *   **道具携带**: 自动携带形态变换所需的特定道具。
        *   **苍响/藏玛然特**: 携带 腐朽之剑/腐朽之盾 (Form 1)。
        *   **骑拉帝纳**: 携带 白金玉珠 (起源形态)。
        *   **阿尔宙斯**: 携带 对应属性的石板。
        *   **银伴战兽/盖诺赛克特**: 携带 存储碟/卡带。
3.  **AutoMod 生成**: 将物种、形态、等级(100)、属性信息转换为 **Showdown 文本格式**，然后调用 AutoMod 的核心算法 (`TryAPIConvert`) 寻找合法的遭遇数据 (Encounter) 并生成 PKM。
    *   这确保了生成的宝可梦拥有合法的精灵球、相遇地点、招式和 PID。

## 3. 全蛋图鉴生成机制 (Egg Living Dex Mechanics)

"Generate Living Egg Dex" 的逻辑相对简化。

*   **仅遍历物种**: 不遍历形态。
*   **逻辑**: 对每个有效物种，构建 Showdown 文本 `{Species}\nLevel: 1\nEgg: Yes`。
*   **调用生成器**: 调用 `tr.GenerateEgg`。
*   **结果**: 每个物种生成一个蛋。
    *   *注意*: 既然是蛋，就不存在"形态"的区别（通常蛋的形态数据为0）。孵化后的形态取决于游戏逻辑（如是否有不变之石锁定地区形态等，但这是孵化后的事）。
*   **失败处理**: 某些物种无法生蛋（如未发现组、神兽、或者是进化型但未退化），生成器会报告失败并跳过，不会导致程序崩溃。

## 4. 跨代与特殊机制 (Cross-Gen & Special)

*   **Gen 1 → Gen 2 模拟**: 如果在第二世代 (金/银/水晶) 存档中生成，且找不到合法的 Gen 2 遭遇，程序会尝试生成一个 Gen 1 (红/蓝/黄) 的合法的宝可梦，然后模拟 "时光胶囊" (Time Capsule) 将其转换为 Gen 2 格式。这保证了初代宝可梦在二代图鉴中的合法性。
*   **特殊招式**:
    *   **凯路迪欧 (Keldeo)**: 若生成觉悟样子 (Form 1)，自动教授 "神秘之剑" (Secret Sword)，因为这是维持该形态的必要条件。

## 5. 核心代码片段 (Core Code Snippets)

以下代码展示了关键的遍历和判断逻辑 (摘自 `PKHeX.Core.AutoMod.ModLogic`):

### 5.1 全物种与形态遍历 (Species & Form Iteration)

```csharp
for (int id = 1; id <= personal.MaxSpeciesID; id++)
{
    var s = (ushort)id;
    if (!personal.IsSpeciesInGame(s))
        continue;

    var num_forms = personal[s].FormCount;
    // ... (处理 Alcremie 等特殊情况)

    for (byte f = 0; f < num_forms; f++)
    {
        // 地区形态适配
        var form = cfg.IncludeForms ? f : GetBaseForm((Species)s, f, sav);
        
        // 过滤无效形态
        if (!personal.IsPresentInGame(s, form) || 
            FormInfo.IsLordForm(s, form, context) || 
            FormInfo.IsBattleOnlyForm(s, form, generation) || ... )
            continue;

        // 生成宝可梦并通过回调流式写入
        var pk = AddPKM(sav, tr, s, form, cfg.SetShiny, cfg.SetAlpha);
        
        // ... (校验目标命中后 onGenerated(pk))
    }
}
```

### 5.2 地区形态判断 (Regional Form Logic)

```csharp
public static byte GetBaseForm(Species s, byte f, ITrainerInfo sav)
{
    var HasRegionalForm = sav.Version switch
    {
        // 朱/紫: 肯泰罗, 乌波
        GameVersion.VL or GameVersion.SL => IsRegionalSV(s),
        // 阿尔宙斯: 卡蒂狗, 霹雳电球, 火暴兽...
        GameVersion.PLA => IsRegionalLA(s),
        // 剑/盾: 喵喵, 呆呆兽, 双弹瓦斯...
        GameVersion.SH or GameVersion.SW => IsRegionalSH(s),
        // 日/月: 小拉达, 雷丘, 六尾...
        GameVersion.SN or GameVersion.MN or GameVersion.UM or GameVersion.US => IsRegionalSM(s),
        _ => false,
    };
    if (HasRegionalForm)
    {
        // ... (返回对应的地区形态索引)
        return 1; 
    }
    return f;
}
```

### 5.3 活蛋图鉴生成 (Egg Generation)

```csharp
for (int id = 1; id <= personal.MaxSpeciesID; id++)
{
    var s = (Species)id;
    if (!personal.IsSpeciesInGame((ushort)s))
        continue;

    // 构建 Showdown 文本，强制等级1且为蛋
    var showdownText = $"{s}\nLevel: 1\nEgg: Yes";
    var pk = tr.GenerateEgg(new RegenTemplate(new ShowdownSet(showdownText)), out var result);
    
    if (result == LegalizationResult.Regenerated && pk.IsEgg)
        onGenerated(pk);
}
```

## 6. 性能分析与优化 (Performance Analysis)

如果感觉生成速度较慢，通常是由以下几个因素共同作用导致的：

### 6.1 计算密集型任务 (CPU Bound)
生成一只**合法**的宝可梦并非简单的随机数生成，而是一个复杂的逆向工程过程：
*   **AutoMod 核心 (`TryAPIConvert`)**: 必须在纳秒级时间内验证 PID、加密常数、个体值 (IVs)、性格 (Nature) 和 遭遇条件 (Encounter Slot) 是否完美匹配游戏算法。
*   **招式合法性**: 需要检查遗传招式、教学招式、招式记录 (TR/TM) 在当前等级和版本是否可用。
*   **重试机制**: 对于某些生成难度高的宝可梦（如特定 PID 限制的旧世代神兽），生成器可能需要尝试数千次 RNG 种子才能找到一个合法的组合。若失败则会触发回退重试，显著增加单只耗时。

### 6.2 形态倍增效应 (Form Multiplication)
当开启 `Include Forms` 时，计算量不是线性增加，而是爆炸式增长。
*   **基数庞大**: 1000+ 种宝可梦。
*   **多形态物种**: 未知图腾 (28种), 彩粉蝶 (20种), 霜奶仙 (63种)。
*   **总量**: 包含所有可装盒形态的活体图鉴会显著多于普通图鉴；每只都需要完整的合法性校验循环。

### 6.3 内存与垃圾回收 (Memory & GC)
*   **短生命周期对象创建**: 每只目标都会创建 `PKM`, `ShowdownSet`, `RegenTemplate` 等临时对象。
*   **GC 压力**: 大量临时对象会给 .NET 的垃圾回收器 (Garbage Collector) 带来压力，导致程序不定期的微卡顿 (STW - Stop The World) 以清理内存。

### 6.4 优化建议 (Optimization Tips)
1.  **关闭 `Include Forms`**: 如果只需要全图鉴开眼，关闭此选项可将生成速度提升 2-3 倍。
2.  **使用高性能 CPU**: 当前核心路径以串行合法化为主，单线程性能和稳定的散热更重要。
3.  **分批生成**: 如果目标是全形态，可以先生成前 493 号 (Gen 1-4)，再生成后续世代，虽然插件本身是一键生成，但了解瓶颈有助于耐心等待。

