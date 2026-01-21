# 全图鉴蛋生成原理与核心代码分析 (Egg Generation Logic)

AutoMod 不仅支持生成常规的野生/定点遭遇宝可梦，还拥有通过 **遗传/繁殖 (Breeding)** 系统生成合法“蛋 (Egg)”的强大能力。这对于生成带有遗传招式 (Egg Moves) 或特定球种组合的宝可梦至关重要。

本文档将结合核心代码 (`PKHeX.Core.AutoMod`) 深入解析全图鉴蛋的生成方法与原理。

## 1. 核心流程概述

全图鉴蛋生成的本质是一个 **“反向匹配与正向生成”** 的过程：

1.  **模板化 (Templating)**: 将用户输入的 Showdown Set 转换为一个空白的 PKM 模板。
2.  **遭遇搜索 (Encounter Search)**: 在数据库中查找该物种所有可能的“蛋遭遇”数据 (EncounterEgg)。
3.  **筛选与迭代 (Filtering & Iteration)**: 遍历这些遭遇，寻找能满足用户要求（如性格、异色、球种）的匹配项。
4.  **生成与修正 (Generation & Fixing)**:
    *   将遭遇转化为具体 PKM。
    *   设置 **遗传招式 (Egg Moves)**。
    *   修正孵化周期、捕捉地（通信交换/无）等蛋特有属性。
5.  **合法性验证 (Verification)**: 使用 `LegalityAnalysis` 验证生成的蛋是否合法。如果合法，则返回；否则尝试下一个遭遇。

---

## 2. 核心代码切片分析

### 2.1 入口：`GenerateEgg` 方法

所有蛋的生成逻辑都汇聚在 `PKHeX.Core.AutoMod\AutoMod\APILegality.cs` 中的 `GenerateEgg` 扩展方法。

```csharp
// 位于 APILegality.cs
public static PKM GenerateEgg(this ITrainerInfo dest, RegenTemplate set, out LegalizationResult result)
{
    result = LegalizationResult.Failed;
    var template = EntityBlank.GetBlank(dest);
    template.ApplySetDetails(set); // 1. 应用基础信息（种族、等级等）
    
    // 2. 获取所有遭遇，并筛选出仅属于“蛋”的遭遇
    // IsEgg 属性确保我们只关注育种产生的来源，排除野生遇敌
    var encounters = GetAllEncounters(template, dest, template.Moves, dest.Version);
    encounters = encounters.Where(z => z.IsEgg);

    var peek = new PeekEnumerator<IEncounterable>(encounters);
    if (!peek.PeekIsNext()) 
    {
        return template; // 没有找到任何蛋遭遇
    }

    // 预计算遗传路径相关的“突变”建议 (Mutations)
    var mutations = EncounterMutationUtil.GetSuggested(dest.Context, set.Level);
    var criteria = EncounterCriteria.GetCriteria(set, template.PersonalInfo, mutations);

    // 3. 迭代所有可能的蛋遭遇
    while (peek.MoveNext())
    {
        var enc = peek.Current;
        criteria = SetSpecialCriteria(criteria, enc, set); // 处理特殊标准（如 Unown 形态）

        // 4. 从遭遇生成原始 PKM
        var raw = enc.GetPokemonFromEncounter(dest, criteria, set);
        raw.IsEgg = true; // 强制标记为蛋
        
        // 关键步骤：设置遗传招式
        raw.SetEggMoves(set, enc);
        
        // 设置孵化周期
        raw.CurrentFriendship = (byte)EggStateLegality.GetMinimumEggHatchCycles(raw);

        // 处理通信蛋 (Link Trade Egg) 逻辑
        if (raw.Format >= 4)
        {
            var sav = dest;
            bool isTraded = sav.OT != raw.OriginalTrainerName || sav.TID16 != raw.TID16 || sav.SID16 != raw.SID16;
            var loc = isTraded
                ? Locations.TradedEggLocation(sav.Generation, sav.Version)
                : LocationEdits.GetNoneLocation(raw);
            raw.MetLocation = loc;
        }

        // 其它清理工作...
        raw.Nickname = SpeciesName.GetEggName(raw.Language, raw.Format); // 设置昵称为 "Egg" / "蛋"
        if (raw.Format >= 5) raw.MetDate = null; // 蛋没有相遇日期
        
        // 5. 合法性验证
        if (new LegalityAnalysis(raw).Valid)
        {
            result = LegalizationResult.Regenerated;
            return raw; // 成功找到合法蛋！
        }
    }
    return template; // 所有遭遇都失败
}
```

### 2.2 遗传招式处理：`SetEggMoves`

蛋生成最复杂的部分是招式的遗传。`ShowdownEdits.SetEggMoves` 负责将用户请求的招式应用到蛋上，并处理特殊逻辑。

```csharp
// 位于 ShowdownEdits.cs
public static void SetEggMoves(this PKM pk, IBattleTemplate set, IEncounterTemplate enc)
{
    // 获取用户请求但当前 PKM 尚未拥有的招式
    var moverequests = set.Moves.Where(z => !pk.Moves.Contains(z) && z != 0).ToList();
    var moves = pk.Moves.Where(z => z != 0).ToList();

    // 特殊逻辑：皮丘 (Pichu) 的伏特攻击 (Volt Tackle)
    // 这是一个特殊的遗传招式，通常需要携带电气球
    var voltTackle = moverequests.Contains((ushort)Move.VoltTackle) && pk.Species == (ushort)Species.Pichu;
    moverequests.Remove((ushort)Move.VoltTackle);

    // 将请求的遗传招式填充到招式栏
    for (int i = 0; i < moverequests.Count; i++)
    {
        if (moves.Count == 4) moves.RemoveAt(0); // 移除旧招式以腾出空间
        moves.Add(moverequests[i]);
    }

    // 重新添加伏特攻击（如果存在）
    if (voltTackle)
    {
        if (moves.Count == 4) moves.RemoveAt(0);
        moves.Add((ushort)Move.VoltTackle);
    }
    
    if (moves.Count != 0)
        pk.SetMoves(moves.ToArray(), false);

    // 使用合法性分析器建议修正重学招式 (Relearn Moves)
    // 这一点对于 DexNav 或特定遗传链非常重要
    var la = new LegalityAnalysis(pk);
    if (la.Parsed && !pk.FatefulEncounter)
    {
        Span<ushort> Moves = stackalloc ushort[4];
        la.GetSuggestedRelearnMoves(Moves, enc);
        pk.ClearRelearnMoves();
        pk.SetRelearnMoves(Moves);
    }
}
```

---

## 3. 全图鉴蛋生成的关键点

### 覆盖面 (Coverage)
AutoMod 的 `GetAllEncounters` 会加载 `PKHeX.Core` 数据库中的所有遭遇数据。对于绝大多数可繁殖的宝可梦，数据库中都包含一个标准的 `EncounterEgg` 条目。这意味着只要该宝可梦能生蛋，AutoMod 就能尝试生成它。

### 遗传链 (Chain Breeding)
AutoMod **不需要** 模拟完整的遗传链（即不需要先生成父代 A 和 B）。
它利用 `PKHeX` 的 `LegalityAnalysis` 引擎来反向验证结果。只要生成的蛋包含的招式组合在理论上是可以通过某种遗传路径合法的，`LegalityAnalysis` 就会返回 `Valid`。AutoMod 不需要知道具体的父代是谁，只需要知道“存在这样一组父代”即可。

### 地区形态 (Regional Forms)
对于像 **阿罗拉 (Alolan)** 或 **洗翠 (Hisuian)** 形态的蛋，生成逻辑同样适用。`EncounterEgg` 数据中包含了形态信息。
- 例如，在 Gen 7 (Sun/Moon) 中生成阿罗拉六尾的蛋，`GetAllEncounters` 会返回对应的形态遭遇。
- `GenerateEgg` 内部会处理由于异地孵化（不同版本）可能导致的形态变化逻辑（如携带不变之石）。

### 单元测试验证
`AutoModTests/EggTests.cs` 就是专门用来验证这一逻辑的。它加载大量的 Showdown Sets（`Egg Tests/pk*.txt`），强制通过 `GenerateEgg` 路径生成，并断言结果合法。这保证了哪怕是跨世代迁移的蛋逻辑也能保持正确。

---

## 4. Showdown 导入语法 (Regen Syntax)

要让 AutoMod 生成一个蛋，你需要在 Showdown 文本中添加一行特定的指令。这些指令不属于标准 Showdown 语法，但在 AutoMod (RegenTemplate) 中会被识别和解析。

### 触发蛋生成
最关键的指令是 `Egg: Yes`。这告诉 AutoMod 不要生成野生的宝可梦，而是去尝试匹配“蛋遭遇”。

```text
Pichu
Level: 1
Egg: Yes
Moves:
- Volt Tackle
```

### 其他常用 Regen 指令
在使用蛋生成时，通常还会配合以下指令指定更多细节：

| 指令 | 示例 | 说明 |
| :--- | :--- | :--- |
| **Egg** | `Egg: Yes` | **必填**。指定生成目标为蛋。 |
| **Ball** | `Ball: Luxury Ball` | 指定遗传下来的球种。 |
| **Shiny** | `Shiny: Star` / `Square` | 指定星闪或方闪（仅 Gen 8+ 有效）。常规异色可用标准 Showdown 的 `Shiny: Yes`。 |
| **Language** | `Language: Japanese` | 指定生成的语言（影响昵称和某些异国判定）。 |
| **Alpha** | `Alpha: Yes` | 指定生成头目 (Alpha) 宝可梦（仅 PLA 有效）。 |

### 完整示例：遗传伏特攻击的皮丘

```text
Pichu @ Light Ball
Level: 1
Shiny: Star
Ball: Fast Ball
Nature: Jolly
Egg: Yes
Moves:
- Volt Tackle
- Fake Out
- Thunder Punch
- Encore
```

当导入这段文本时，AutoMod 会：
1.  识别 `Egg: Yes`，进入 `GenerateEgg` 流程。
2.  搜索 Pichu 的蛋遭遇。
3.  应用 `Fast Ball` (速度球)。
4.  设置 `Shiny: Star` (方块闪)。
5.  通过 `SetEggMoves` 逻辑，识别 `Volt Tackle` 是皮丘的特殊遗传技（需携带电珠，虽然 AutoMod 内部自动处理逻辑，但写上道具是个好习惯）。
6.  生成一只合法的 1 级皮丘蛋。

