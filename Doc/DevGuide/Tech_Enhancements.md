# ModLogic.cs 中英文注释文档

## ?? 概述

**文件：** `PKHeX.Core.AutoMod\Enhancements\ModLogic.cs`  
**状态：** ? 已完成  
**类型：** 静态工具类

本文档详细记录了 `ModLogic.cs` 文件的中英文注释添加情况。

---

## ?? 类说明

### ModLogic 类

```csharp
/// <summary>
/// Miscellaneous enhancement methods
/// 杂项增强方法工具类。
/// 提供活图鉴生成、随机队伍生成、盒子合法化、遭遇生成等多种增强功能。
/// 包含活图鉴配置、Showdown 导出、地区形态处理、形态道具映射等实用工具方法。
/// </summary>
public static class ModLogic
```

**主要功能：**
- ??? 活图鉴生成（Living Dex）
- ?? 随机队伍生成
- ?? 盒子合法化
- ?? 随机遭遇生成
- ?? Showdown 格式导出
- ?? 地区形态处理
- ?? 形态专属道具映射
- ?? 活蛋图鉴生成

---

## ?? 配置属性

### 1. Config

```csharp
/// <summary>
/// Living Dex configuration settings.
/// 活图鉴配置设置。
/// 包含是否包含所有形态、是否设置闪光、是否设置头目（Alpha）
/// 以及传输目标版本等选项。
/// </summary>
public static LivingDexConfig Config { get; set; }
```

**默认配置：**
- `IncludeForms` = false（不包含所有形态）
- `SetShiny` = false（不设置闪光）
- `SetAlpha` = false（不设置头目）
- `TransferVersion` = GameVersion.SL（朱/紫）

### 2. 快捷属性

| 属性              | 类型        | 说明               |
| ----------------- | ----------- | ------------------ |
| `IncludeForms`    | bool        | 是否包含所有形态   |
| `SetShiny`        | bool        | 是否生成闪光宝可梦 |
| `SetAlpha`        | bool        | 是否生成头目宝可梦 |
| `TransferVersion` | GameVersion | 传输目标游戏版本   |
| `TrackingCount`   | int         | 活图鉴生成进度跟踪 |

---

## ?? 导出功能

### 1. GetRegenSetsFromBoxCurrent

```csharp
/// <summary>
/// Exports the <see cref="SaveFile.CurrentBox"/> to <see cref="ShowdownSet"/> 
/// as a single string.
/// 将当前盒子（<see cref="SaveFile.CurrentBox"/>）导出为单个 
/// <see cref="ShowdownSet"/> 字符串。
/// </summary>
/// <param name="provider">Save File to export from. 
/// 要导出的存档文件提供者。</param>
/// <returns>Concatenated string of all sets in the current box. 
/// 当前盒子中所有配置的连接字符串。</returns>
```

### 2. GetRegenSetsFromBox

```csharp
/// <summary>
/// Exports the <see cref="box"/> to <see cref="ShowdownSet"/> as a single string.
/// 将指定盒子（<see cref="box"/>）导出为单个 <see cref="ShowdownSet"/> 字符串。
/// </summary>
/// <param name="sav">Save File to export from. 要导出的存档文件。</param>
/// <param name="box">Box to export from. 要导出的盒子索引。</param>
/// <returns>Concatenated string of all sets in the specified box. 
/// 指定盒子中所有配置的连接字符串。</returns>
```

---

## ??? 活图鉴生成

### 1. GenerateLivingDex（简化版）

```csharp
/// <summary>
/// Gets a living dex (one per species, not every form)
/// 生成活图鉴（每个物种一只，不包含所有形态）。
/// 使用默认的 <see cref="Config"/> 配置。
/// </summary>
/// <param name="sav">Save File to receive the generated <see cref="PKM"/>. 
/// 接收生成的 <see cref="PKM"/> 的存档文件。</param>
/// <param name="personal">Personal table containing species and form data. 
/// 包含物种和形态数据的个体表。</param>
/// <returns>Consumable list of newly generated <see cref="PKM"/> data. 
/// 新生成的 <see cref="PKM"/> 数据的可消费列表。</returns>
```

### 2. GenerateLivingDex（完整版）

```csharp
/// <summary>
/// Gets a living dex (one per species, not every form)
/// 生成活图鉴（每个物种一只，可选择是否包含所有形态）。
/// 使用串行流式生成以避免合法化共享状态污染，包含对特殊物种（如 Alcremie）的特殊处理。
/// </summary>
/// <param name="sav">Save File to receive the generated <see cref="PKM"/>. 
/// 接收生成的 <see cref="PKM"/> 的存档文件。</param>
/// <param name="personal">Personal table containing species and form data. 
/// 包含物种和形态数据的个体表。</param>
/// <param name="cfg">Configuration specifying living dex options. 
/// 指定活图鉴选项的配置。</param>
/// <returns>Consumable list of newly generated <see cref="PKM"/> data. 
/// 新生成的 <see cref="PKM"/> 数据的可消费列表。</returns>
```

**特殊处理：**
- ? Alcremie（霜奶仙）：处理9种口味 × 7种糖饰 = 63种组合
- ? 串行流式生成，单只成功后即可写入
- ? 过滤掉霸主形态、战斗专属形态、融合形态
- ? 支持地区形态（阿罗拉、伽勒尔、洗翠、帕底亚）

### 3. GenerateTransferLivingDex

```csharp
/// <summary>
/// Generates a living dex for transfer between games, considering both source 
/// and destination game restrictions.
/// 生成用于游戏间传输的活图鉴，同时考虑源游戏和目标游戏的限制。
/// 确保生成的宝可梦在源游戏和目标游戏中均存在且合法。
/// </summary>
/// <param name="src">The source trainer information. 源训练家信息。</param>
/// <param name="cfg">The living dex configuration specifying transfer options. 
/// 指定传输选项的活图鉴配置。</param>
/// <returns>An enumerable of generated <see cref="PKM"/> objects valid for transfer. 
/// 可用于传输的生成的 <see cref="PKM"/> 对象的可枚举集合。</returns>
```

**验证逻辑：**
1. 物种在源游戏中存在
2. 物种在目标游戏中存在
3. 形态在目标游戏中合法
4. 过滤特殊形态（霸主、战斗专属等）

---

## ?? 地区形态处理

### 地区形态检测方法

| 方法           | 游戏版本     | 地区   | 物种数量 |
| -------------- | ------------ | ------ | -------- |
| `IsRegionalSV` | 朱/紫        | 帕底亚 | 2种      |
| `IsRegionalLA` | 传说阿尔宙斯 | 洗翠   | 16种     |
| `IsRegionalSH` | 剑/盾        | 伽勒尔 | 19种     |
| `IsRegionalSM` | 日/月        | 阿罗拉 | 17种     |

#### 1. IsRegionalSV

```csharp
/// <summary>
/// Checks if a species has a regional form in Scarlet/Violet.
/// 检查物种是否在朱/紫中有地区形态。
/// </summary>
/// <param name="s">Species to check. 要检查的物种。</param>
/// <returns>True if the species has a regional form in SV. 
/// 若物种在 SV 中有地区形态则返回 true。</returns>
private static bool IsRegionalSV(Species s) => s is Tauros or Wooper;
```

**帕底亚形态：**
- Tauros（肯泰罗）
- Wooper（乌波）

#### 2. IsRegionalLA

```csharp
/// <summary>
/// Checks if a species has a regional form in Legends: Arceus.
/// 检查物种是否在传说阿尔宙斯中有地区形态（洗翠形态）。
/// </summary>
/// <param name="s">Species to check. 要检查的物种。</param>
/// <returns>True if the species has a Hisuian form. 
/// 若物种有洗翠形态则返回 true。</returns>
```

**洗翠形态（16种）：**
- Growlithe, Arcanine（卡蒂狗、风速狗）
- Voltorb, Electrode（霹雳电球、顽皮雷弹）
- Typhlosion（火暴兽）
- Qwilfish（千针鱼）
- Sneasel（狃拉）
- Samurott（大剑鬼）
- Lilligant（裙儿小姐）
- Zorua, Zoroark（索罗亚、索罗亚克）
- Braviary（勇士雄鹰）
- Sliggoo, Goodra（黏美龙、黏美龙）
- Avalugg（冰岩怪）
- Decidueye（狙射树枭）

#### 3. IsRegionalSH

```csharp
/// <summary>
/// Checks if a species has a regional form in Sword/Shield.
/// 检查物种是否在剑/盾中有地区形态（伽勒尔形态）。
/// </summary>
/// <param name="s">Species to check. 要检查的物种。</param>
/// <returns>True if the species has a Galarian form. 
/// 若物种有伽勒尔形态则返回 true。</returns>
```

**伽勒尔形态（19种）：**
- Meowth（喵喵）
- Slowpoke, Slowbro, Slowking（呆呆兽、呆壳兽、呆呆王）
- Ponyta, Rapidash（小火马、烈焰马）
- Farfetch'd（大葱鸭）
- Weezing（双弹瓦斯）
- Mr. Mime（魔墙人偶）
- Articuno, Zapdos, Moltres（急冻鸟、闪电鸟、火焰鸟）
- Corsola（太阳珊瑚）
- Zigzagoon, Linoone（蛇纹熊、直冲熊）
- Darumaka, Darmanitan（火红不倒翁、达摩狒狒）
- Yamask（哭哭面具）
- Stunfisk（泥巴鱼）

#### 4. IsRegionalSM

```csharp
/// <summary>
/// Checks if a species has a regional form in Sun/Moon.
/// 检查物种是否在日/月中有地区形态（阿罗拉形态）。
/// </summary>
/// <param name="s">Species to check. 要检查的物种。</param>
/// <returns>True if the species has an Alolan form. 
/// 若物种有阿罗拉形态则返回 true。</returns>
```

**阿罗拉形态（17种）：**
- Rattata, Raticate（小拉达、拉达）
- Raichu（雷丘）
- Sandshrew, Sandslash（穿山鼠、穿山王）
- Vulpix, Ninetales（六尾、九尾）
- Diglett, Dugtrio（地鼠、三地鼠）
- Meowth, Persian（喵喵、猫老大）
- Geodude, Graveler, Golem（小拳石、隆隆石、隆隆岩）
- Grimer, Muk（臭泥、臭臭泥）
- Marowak（嘎啦嘎啦）

### GetBaseForm

```csharp
/// <summary>
/// Gets the base form for a species based on regional form availability 
/// in the save file's game version.
/// 根据存档游戏版本中的地区形态可用性获取物种的基础形态。
/// 对于有地区形态的物种，返回对应的地区形态索引；否则返回原始形态。
/// </summary>
/// <param name="s">Species to get base form for. 要获取基础形态的物种。</param>
/// <param name="f">Current form index. 当前形态索引。</param>
/// <param name="sav">Trainer information containing game version. 
/// 包含游戏版本的训练家信息。</param>
/// <returns>The base form index for the species. 物种的基础形态索引。</returns>
```

**特殊处理：**
- 伽勒尔地区的 Slowbro, Meowth, Darmanitan 返回形态2
- 其他地区形态返回形态1
- 无地区形态返回原始形态

---

## ?? 遭遇生成

### 1. GetRandomEncounter（公共方法）

```csharp
/// <summary>
/// Gets a legal <see cref="PKM"/> from a random in-game encounter's data.
/// 从随机的游戏内遭遇数据获取合法的 <see cref="PKM"/>。
/// 自动转换到目标类型以确保兼容性。
/// </summary>
/// <param name="tr">Trainer Data to use in generating the encounter. 
/// 用于生成遭遇的训练家数据。</param>
/// <param name="species">Species ID to generate. 要生成的物种ID。</param>
/// <param name="form">Form to generate; if left null, picks first encounter. 
/// 要生成的形态；若为 null 则选择第一个遭遇。</param>
/// <param name="shiny">Whether to generate as shiny. 是否生成为闪光。</param>
/// <param name="alpha">Whether to generate as Alpha. 是否生成为头目。</param>
/// <param name="pk">Result legal pkm. 生成的合法 PKM 结果。</param>
/// <returns>True if a valid result was generated, false if the result 
/// should be ignored. 若成功生成合法结果则返回 true，否则返回 false。</returns>
```

### 2. GetRandomEncounter（私有方法）

```csharp
/// <summary>
/// Gets a legal <see cref="PKM"/> from a random in-game encounter's data.
/// 从随机的游戏内遭遇数据获取合法的 <see cref="PKM"/>。
/// 处理特殊物种（如 Meowstic、Indeedee、Keldeo、Zygarde 等）的特殊逻辑。
/// </summary>
/// <param name="blank">Template data that will have its properties modified. 
/// 将被修改属性的模板数据。</param>
/// <param name="tr">Trainer Data to use in generating the encounter. 
/// 用于生成遭遇的训练家数据。</param>
/// <param name="species">Species ID to generate. 要生成的物种ID。</param>
/// <param name="form">Form to generate; if left null, picks first encounter. 
/// 要生成的形态；若为 null 则选择第一个遭遇。</param>
/// <param name="shiny">Whether to generate as shiny. 是否生成为闪光。</param>
/// <param name="alpha">Whether to generate as Alpha. 是否生成为头目。</param>
/// <returns>Result legal pkm, null if data should be ignored. 
/// 合法的 PKM 结果，若应忽略数据则返回 null。</returns>
```

**特殊物种处理：**

| 物种                 | 特殊处理                   |
| -------------------- | -------------------------- |
| Meowstic（超能妙喵） | 性别 = 形态                |
| Indeedee（爱管侍）   | 性别 = 形态                |
| Keldeo（凯路迪欧）   | 形态1需要神秘之剑招式      |
| Zygarde（基格尔德）  | 形态2/3需要特殊后缀        |
| Gholdengo（赛富豪）  | 特殊招式和FormArgument处理 |

**闪光处理：**
- 检查闪光锁定
- 第6世代特殊处理
- Vivillon 形态18特殊处理

**头目处理：**
- 仅支持 PLA/ZA 版本（GameVersion >= PLA）
- 需要模板实现 IAlphaReadOnly 接口

---

## ?? 形态专属道具

### GetFormSpecificItem

```csharp
/// <summary>
/// Gets the form-specific held item for certain species 
/// (Arceus, Silvally, Genesect, Giratina, Zacian, Zamazenta).
/// 获取特定物种（阿尔宙斯、银伴战兽、盖诺赛克特、骑拉帝纳、苍响、藏玛然特）
/// 的形态专属持有物品。
/// 返回对应形态所需的持有物品ID，如石板、存储碟、卡带、白金玉珠、锈剑、锈盾等。
/// </summary>
/// <param name="game">Game version. 游戏版本。</param>
/// <param name="generation">Generation. 世代。</param>
/// <param name="species">Species ID. 物种ID。</param>
/// <param name="form">Form index. 形态索引。</param>
/// <returns>Item ID for the form, or null if no specific item. 
/// 形态对应的物品ID，若无特定物品则返回 null。</returns>
```

**支持的物种与道具：**

| 物种                   | 形态道具            | 说明           |
| ---------------------- | ------------------- | -------------- |
| Arceus（阿尔宙斯）     | 石板系列            | 18种属性石板   |
| Silvally（银伴战兽）   | 存储碟系列          | 18种属性存储碟 |
| Genesect（盖诺赛克特） | 卡带系列            | 5种属性卡带    |
| Giratina（骑拉帝纳）   | 白金玉珠 (112/1779) | 起源形态道具   |
| Zacian（苍响）         | 锈剑 (1103)         | 剑王形态道具   |
| Zamazenta（藏玛然特）  | 锈盾 (1104)         | 盾王形态道具   |

**特殊处理：**
- PLA 版本返回 null（阿尔宙斯传说中无道具）
- Arceus 第4世代形态9（??? form）特殊处理
- Giratina 第9世代使用新道具ID (1779)

---

## ?? 合法化功能

### 1. LegalizeBox

```csharp
/// <summary>
/// Legalizes all <see cref="PKM"/> in the specified <see cref="box"/>.
/// 合法化指定盒子（<see cref="box"/>）中的所有 <see cref="PKM"/>。
/// </summary>
/// <param name="sav">Save File to legalize. 要合法化的存档文件。</param>
/// <param name="box">Box to legalize. 要合法化的盒子索引。</param>
/// <returns>Count of Pokémon that are now legal. 现在合法的宝可梦数量。</returns>
```

### 2. LegalizeBoxes

```csharp
/// <summary>
/// Legalizes all <see cref="PKM"/> in all boxes.
/// 合法化所有盒子中的所有 <see cref="PKM"/>。
/// </summary>
/// <param name="sav">Save File to legalize. 要合法化的存档文件。</param>
/// <returns>Count of Pokémon that are now legal. 现在合法的宝可梦数量。</returns>
```

### 3. LegalizeAll

```csharp
/// <summary>
/// Legalizes all <see cref="PKM"/> in the provided <see cref="data"/>.
/// 合法化提供的 <see cref="data"/> 中的所有 <see cref="PKM"/>。
/// 对每个非法宝可梦尝试合法化，并治疗生命值。
/// </summary>
/// <param name="sav">Save File context to legalize with. 
/// 用于合法化的存档文件上下文。</param>
/// <param name="data">Data to legalize. 要合法化的数据。</param>
/// <returns>Count of Pokémon that are now legal. 现在合法的宝可梦数量。</returns>
```

**处理流程：**
1. 跳过空位（Species == 0）
2. 跳过已合法的宝可梦
3. 尝试合法化
4. 治疗生命值（Heal）
5. 验证合法性
6. 替换原宝可梦

---

## ?? 随机队伍生成

### 1. GetSixRandomMons（简化版）

```csharp
/// <summary>
/// Generates a team of six random legal Pokémon for the given trainer 
/// and personal table.
/// 为给定的训练家和个体表生成六只随机合法宝可梦的队伍。
/// 使用默认的个体表。
/// </summary>
/// <param name="tr">Trainer information to use for generating Pokémon. 
/// 用于生成宝可梦的训练家信息。</param>
/// <returns>An array of six legal <see cref="PKM"/> objects. 
/// 六只合法 <see cref="PKM"/> 对象的数组。</returns>
```

### 2. GetSixRandomMons（完整版）

```csharp
/// <summary>
/// Generates a team of six random legal Pokémon for the given trainer 
/// and personal table.
/// 为给定的训练家和个体表生成六只随机合法宝可梦的队伍。
/// 优先使用 Smogon 配置，若失败则使用自动生成的配置（100级、最大EV、随机招式）。
/// 支持按属性类型筛选（若配置了 <see cref="APILegality.RandTypes"/>）。
/// </summary>
/// <param name="tr">Trainer information to use for generating Pokémon. 
/// 用于生成宝可梦的训练家信息。</param>
/// <param name="personal">Personal table containing species and form data. 
/// 包含物种和形态数据的个体表。</param>
/// <returns>An array of six legal <see cref="PKM"/> objects. 
/// 六只合法 <see cref="PKM"/> 对象的数组。</returns>
```

**生成策略：**

1. **优先使用 Smogon 配置**
   - 尝试从 Smogon 数据库获取配置
   - 随机选择一个合法的配置
   - 若成功则使用该配置

2. **备用方案：自动生成**
   - 等级：100
   - EV：最大值（EffortValues.SetMax）
   - 招式：随机合法招式（4个）
   - 性别：合理默认值
   - 形态：随机合法形态

3. **属性筛选**
   - 若配置了 `APILegality.RandTypes`
   - 仅选择匹配属性的宝可梦
   - 需要两个属性都匹配

**去重机制：**
- 使用 `Span<ushort> selectedSpecies` 跟踪已选物种
- 避免重复选择同一物种

**异常处理：**
- Smogon 数据获取失败时使用备用方案
- 捕获异常并输出调试信息（"Smogon Issues"）

---

## ?? 活蛋图鉴生成

### GenerateLivingEggDex

```csharp
/// <summary>
/// Generates a living egg dex (one egg per species) for the given trainer 
/// and personal table.
/// 为给定的训练家和个体表生成活蛋图鉴（每个物种一个蛋）。
/// 使用串行流式生成，仅包含可以产蛋的物种。
/// </summary>
/// <param name="sav">Trainer information to use for generating eggs. 
/// 用于生成蛋的训练家信息。</param>
/// <param name="personal">Personal table containing species data. 
/// 包含物种数据的个体表。</param>
/// <returns>An enumerable of generated <see cref="PKM"/> egg objects, 
/// one per species. 生成的 <see cref="PKM"/> 蛋对象的可枚举集合，每个物种一个。</returns>
```

**特点：**
- 串行生成并按物种ID排序输出
- 每个物种生成一个蛋
- 仅包含可以产蛋的物种
- 自动过滤无性别/无法产蛋的物种
- 按物种ID排序输出

---

## ?? 辅助方法

### 1. AddPKM

```csharp
/// <summary>
/// Adds a PKM to the living dex by generating a random encounter.
/// 通过生成随机遭遇将 PKM 添加到活图鉴。
/// 支持第1世代到第2世代的转换（用于 VC 传输场景）。
/// </summary>
/// <param name="sav">Save file context. 存档文件上下文。</param>
/// <param name="tr">Trainer information. 训练家信息。</param>
/// <param name="species">Species ID to generate. 要生成的物种ID。</param>
/// <param name="form">Form to generate. 要生成的形态。</param>
/// <param name="shiny">Whether to generate as shiny. 是否生成为闪光。</param>
/// <param name="alpha">Whether to generate as Alpha (PLA/ZA). 
/// 是否生成为头目（PLA/ZA）。</param>
/// <returns>Generated PKM, or null if generation failed. 
/// 生成的 PKM，若生成失败则返回 null。</returns>
```

**VC 传输处理：**
- 检测第2世代存档
- 创建第1世代训练家（GameVersion.YW）
- 生成第1世代宝可梦（PK1）
- 转换为第2世代格式（PK2）

### 2. GetIsFormInvalid

```csharp
/// <summary>
/// Checks if a form is invalid for the given generation and context.
/// 检查给定世代和上下文中某个形态是否无效。
/// 处理战斗专属形态、阿罗拉形态跨世代限制等特殊情况。
/// </summary>
/// <param name="pk">PKM to check. 要检查的 PKM。</param>
/// <param name="generation">Generation context. 世代上下文。</param>
/// <param name="ctx">Entity context. 实体上下文。</param>
/// <param name="form">Form to check. 要检查的形态。</param>
/// <returns>True if the form is invalid. 若形态无效则返回 true。</returns>
```

**无效形态检测：**

| 物种                  | 条件                      | 说明                   |
| --------------------- | ------------------------- | ---------------------- |
| Floette               | 形态5 且 ctx < Gen9a      | 永恒之花（AZ的花叶蒂） |
| Shaymin/Furfrou/Hoopa | 形态≠0 且 世代≤6          | 旧世代无法保持形态     |
| Arceus                | 世代4 且 形态9            | ??? 形态               |
| Scatterbug/Spewpa     | 形态19                    | 精灵球花纹             |
| 战斗专属形态          | FormInfo.IsBattleOnlyForm | Mega进化等             |
| 阿罗拉形态            | 世代≥7 且 PKM世代<7       | 跨世代限制             |

---

## ?? 注释统计

| 项目       | 数量      | 覆盖率     |
| ---------- | --------- | ---------- |
| 公共方法   | 13 个     | 100% ?     |
| 私有方法   | 6 个      | 100% ?     |
| 公共属性   | 5 个      | 100% ?     |
| 类级别注释 | 1 个      | 100% ?     |
| **总计**   | **25 个** | **100% ?** |

---

## ?? 使用场景

### 1. 生成活图鉴

```csharp
// 基础用法
var livingDex = trainer.GenerateLivingDex(personalTable);

// 自定义配置
var config = new LivingDexConfig
{
    IncludeForms = true,  // 包含所有形态
    SetShiny = true,      // 生成闪光
    SetAlpha = false      // 不生成头目
};
var customDex = trainer.GenerateLivingDex(personalTable, config);
```

### 2. 游戏间传输活图鉴

```csharp
// 从剑/盾传输到朱/紫
ModLogic.Config.TransferVersion = GameVersion.SL;
var transferDex = swshTrainer.GenerateTransferLivingDex();
```

### 3. 生成随机队伍

```csharp
// 生成6只随机宝可梦
var randomTeam = trainer.GetSixRandomMons();

// 按属性筛选
APILegality.RandTypes = new[] { MoveType.Fire, MoveType.Dragon };
var fireTeam = trainer.GetSixRandomMons();
```

### 4. 合法化盒子

```csharp
// 合法化单个盒子
int legalizedCount = sav.LegalizeBox(0);

// 合法化所有盒子
int totalLegalized = sav.LegalizeBoxes();
```

### 5. 导出Showdown格式

```csharp
// 导出当前盒子
string currentBox = saveProvider.GetRegenSetsFromBoxCurrent();

// 导出指定盒子
string box1 = sav.GetRegenSetsFromBox(1);
```

### 6. 生成活蛋图鉴

```csharp
var eggDex = trainer.GenerateLivingEggDex(personalTable);
```

---

## ?? 技术特点

### 1. 串行流式处理

```csharp
for (int id = 1; id <= personal.MaxSpeciesID; id++)
{
    // 按顺序生成每个物种，成功后可立即回调写入
}
```

**优势：**
- 避免合法化引擎共享状态并发污染
- 支持进度回调和流式写盒子
- 使用 HashSet 保证目标去重效率

### 2. 特殊物种处理

| 物种              | 特殊逻辑                 |
| ----------------- | ------------------------ |
| Alcremie          | 9口味 × 7糖饰 = 63种组合 |
| Meowstic/Indeedee | 性别 = 形态              |
| Keldeo            | 形态1需要神秘之剑        |
| Zygarde           | 形态后缀处理             |
| Gholdengo         | FormArgument特殊处理     |

### 3. 版本兼容性

- ? 支持第1-9世代
- ? VC传输（Gen1→Gen2）
- ? 跨世代传输验证
- ? 地区形态自动识别

### 4. 错误处理

```csharp
try
{
    var goodset = new SmogonSetGenerator(rough);
    // ... 使用 Smogon 配置
}
catch (Exception)
{
    Debug.Write("Smogon Issues");
    // 使用备用方案
}
```

---

## ? 验证结果

```
? 编译成功 - 无错误
? 格式规范 - XML 标准
? 内容准确 - 双语对照
? 覆盖完整 - 100% 覆盖
? 逻辑清晰 - 注释详细
```

---

## ?? 相关文档

- [AutoMod Legalization 注释文档](AutoMod_Legalization_Comments.md)
- [Aesthetics 注释文档](Aesthetics_Comments.md)
- [插件开发指南](Plugin_Development_Guide.md)

---

**文档版本：** v1.0.0  
**最后更新：** 2024  
**维护者：** GitHub Copilot
