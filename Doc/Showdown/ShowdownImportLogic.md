# Showdown 导入与宝可梦生成核心逻辑 (AutoLegalityMod)

本文档详细解析了 AutoLegalityMod 插件如何将 Showdown 文本格式转换为合法的 PKM 数据。

## 核心流程概览

整个导入过程可以分为以下几个关键阶段：
1.  **解析 (Parsing)**: 将文本转换为对象。
2.  **预处理 (Pre-processing)**: 构建再生模板 (RegenTemplate)。
3.  **合法化 (Legalization)**: 寻找匹配的遭遇 (Encounter) 并生成基础 PKM。
4.  **细节应用 (Detail Application)**: 根据 Showdown 设置调整 IVs, EVs, 招式等。
5.  **验证 (Verification)**: 最终合法性检查。

---

## 详细步骤分析

### 1. 输入与解析

入口点位于 `AutoLegalityMod\GUI\ShowdownSetLoader.cs`。

*   **用户输入**: 用户提供 Showdown 格式的文本。
*   **解析**: `ShowdownSetLoader.Import(source)` 调用 `PKHeX.Core` 的功能将文本解析为 `ShowdownSet` 对象列表。

### 2. 预处理 (RegenTemplate)

在 `ShowdownSetLoader.ImportSetToTabs` 中，插件会创建一个 `RegenTemplate` 对象。
*   **RegenTemplate**: 这是一个特殊的包装类 (`PKHeX.Core.AutoMod\Regeneration\RegenTemplate.cs`)。它不仅包含了 `ShowdownSet` 的信息，还处理了以下逻辑：
    *   **等级修正**: 如果设置了 `ForceLevel100for50`，会将 50 级的宝可梦视为 100 级处理。
    *   **再生设置 (RegenSet)**: 解析 Showdown 文本中非标准行（如 `Shiny: Always Star` 或 `Ball: Cherish Ball`），用于后续的高级生成控制。

### 3. 合法化核心 (Legalizer & APILegality)

核心逻辑由 `Legalizer.cs` 扩展方法 `sav.GetLegalFromSet(regen)` 触发，最终调用 `APILegality.GetLegalFromTemplate`。

#### A. 寻找遭遇 (Find Encounter)
`APILegality.cs` 中的 `GetAllEncounters` 方法是关键：
1.  **生成遭遇**: 它调用 `EncounterMovesetGenerator.GenerateEncounters` (PKHeX Core 功能)。这个方法会遍历数据库，寻找所有能够学会指定招式的遭遇 (Encounters)。
2.  **过滤**: 根据 `RegenTemplate` 中的设置（如限定版本、限定闪光类型等）过滤遭遇列表。
3.  **排序**: 如果有指定的原始遭遇 (`ogenc`) 或特定条件（如 Keldeo 闪光逻辑），会对遭遇列表进行排序。

#### B. 遍历与生成 (Iterate & Generate)
程序遍历筛选后的遭遇列表，尝试生成合法的 PKM：

1.  **有效性检查 (`IsEncounterValid`)**:
    *   检查等级限制（遭遇等级是否高于请求等级）。
    *   检查球种合法性（如果指定了球种）。
    *   检查闪光合法性（遭遇是否允许闪光）。
    *   检查 Alpha 属性（针对阿尔宙斯传说）。
    *   检查性别、版本是否存在等。

2.  **实例化 (`GetPokemonFromEncounter`)**:
    *   将遭遇模板转换为基础 PKM 对象。
    *   处理特殊情况（如 Jirachi 的语言限制、Wurmple 的进化分支）。

3.  **处理 PID/IV/种子 (`PreSetPIDIV`)**:
    *   对于 **Raid (太晶团体战)** 或 **Overworld (明雷)** 等基于种子的遭遇，使用 XOROSHIRO 算法反推或生成合法的 PID/IV/EncryptionConstant。
    *   调用 `FindTeraPIDIV` 或 `FindWildPIDIV8` 等方法，确保生成的数值在游戏中是可以自然产生的。
    *   对于 **Unown (未知图腾)**，根据 IV 设置形态。

4.  **跨世代转换**:
    *   如果目标格式与当前格式不同（例如生成 Gen 1 精灵导入到 Gen 7），调用 `EntityConverter.ConvertToType` 进行转换。

#### C. 应用细节 (ApplySetDetails)

一旦有了基础 PKM，`ApplySetDetails` 方法会将 ShowdownSet 的具体要求应用上去：

*   **基础信息**: PID, 性别, 异色状态。
*   **能力**: 设置 IVs, EVs, 觉醒力量类型。
*   **招式**: 设置招式，并应用合法性修正（`SetALMMoves`）。
*   **训练家**: 应用目标存档的训练家信息（OT, TID, SID），或者保留遭遇的原始训练家（如果是配信等）。
*   **极巨化/勋章/球种**: 应用这些额外的美学或对战属性。
*   **皇冠 (Hyper Training)**: 如果 IV 要求为 31 但遭遇无法满足（如低 IV 传说），会自动开启皇冠锻炼 (`SetHyperTrainingFlags`)。

### 4. 验证与输出

生成的 PKM 会经过 `LegalityAnalysis` 进行最终检查：
*   **合法 (Valid)**: 如果检查通过，返回 `LegalizationResult.Regenerated` 和生成的 PKM。
*   **失败 (Failed)**: 如果当前遭遇生成的 PKM 不合法，继续尝试列表中的下一个遭遇。
*   **超时 (Timeout)**: 如果在规定时间（默认 15 秒）内未找到合法结果，停止尝试并报告超时。

---

## 关键类索引

| 类名                        | 位置                                      | 作用                                                                      |
| :-------------------------- | :---------------------------------------- | :------------------------------------------------------------------------ |
| `ShowdownSetLoader`         | `AutoLegalityMod\GUI`                     | 解析用户输入，包含导入流程的顶层逻辑。                                    |
| `Legalizer`                 | `PKHeX.Core.AutoMod\AutoMod\Legalization` | 连接 GUI 与核心逻辑的桥梁，处理导入到盒子等操作。                         |
| `APILegality`               | `PKHeX.Core.AutoMod\AutoMod`              | **核心引擎**。包含 `GetLegalFromTemplate`，负责调度生成、过滤和应用属性。 |
| `RegenTemplate`             | `PKHeX.Core.AutoMod\AutoMod\Regeneration` | 增强版的 ShowdownSet，包含 ALM 特有的生成指令 (Extra Settings)。          |
| `EncounterMovesetGenerator` | `PKHeX.Core` (引用)                       | PKHeX 的反向查找引擎，根据招式寻找可能的遭遇来源。                        |
---

## ALM 扩展语法 (Extended Syntax)

AutoLegalityMod 不仅支持标准的 Showdown 导入，还扩展了多种自定义指令，允许用户直接控制生成细节（如 MetDate, OT 等）。这些扩展逻辑主要在 `RegenSet` 和 `RegenSetting` 中实现。

### 1. 训练家信息 (Trainer Data)
ALM 允许在 Showdown 文本中直接指定训练家信息。这些行由 `RegenUtil.GetTrainerInfo` 解析。

*   **OT**: `OT: YourName`
*   **TID**: `TID: 12345`
*   **SID**: `SID: 54321`
*   **OTGender**: `OTGender: Female` (或 `F`)

> **注意**: 在 Gen 7+ 中，TID/SID 会自动根据打包规则处理。

### 2. 额外设置 (Extra Settings)
`RegenSetting` 类处理一些特定的生成属性：

*   **Shiny**: `Shiny: Star` 或 `Shiny: Square` (指定闪光类型)
*   **Ball**: `Ball: Cherish Ball` (强制球种)
*   **Language**: `Language: Japanese` (指定语言)
*   **Alpha**: `Alpha: Yes` (强制头目，PLA)
*   **Ability**: `Ability: Hidden` (强制隐藏特性，即使 Showdown 默认只写了特性名)

### 3. 批量指令 (Batch Commands)
以 `.` 开头的行会被解析为批量修改指令 (`BatchEditing`)。这些指令会在生成的最后阶段直接修改 PKM 的属性。
语法: `.Property=Value`

**常见示例**:
*   `.MetDate=20230101` (设置捕获日期)
*   `.MetLocation=123` (设置捕获地点 ID)
*   `.RibbonName=true` (强制添加特定奖章)
*   `.FormArgument=1` (设置形态参数，如 Furfrou 等)

### 4. 过滤器 (Filters)
以 `~` 开头的行用于过滤遭遇源。

*   **版本过滤**: `~Version=Sword` (强制只使用剑版来源)
*   **种子过滤**: `~Seed=0x1234ABCD` (指定 RNG 种子)
*   **通用过滤**: `~` 后接其他属性过滤，例如 `~Shiny=True` (仅在遭遇层面寻找闪光)

这些扩展语法使得 Showdown 文本不仅仅是战斗配置，更像是一个完整的 PKM 生成脚本。

---

## 扩展语法实现细节 (Implementation Details)

ALM 的扩展语法并非简单的字符串替换，而是通过一套完整的解析管道实现的。以下是基于代码的详细解析：

### 1. 解析管道 (The Parsing Pipeline)
Showdown 文本首先不仅被解析为 `ShowdownSet`，还会被传递给 `RegenSet` 的构造函数。
`RegenSet` 负责处理所有标准 Showdown 解析器无法识别的“无效行” (Invalid Lines)。

```csharp
// RegenSet.cs 中的构造逻辑
public RegenSet(IList<BattleTemplateParseError> lines, byte format, Shiny shiny = Shiny.Never)
{
    // step 1: 尝试解析 RegenSetting (Extra)
    HasExtraSettings = Extra.SetRegenSettings(lines);

    // step 2: 尝试解析 Trainer Info
    HasTrainerSettings = RegenUtil.GetTrainerInfo(lines, format, out var tr);

    // step 3: 循环处理剩余行，识别过滤器和批量指令
    for (int i = 0; i < lines.Count;) {
        // ... (识别 ~ 开头的过滤器)
        // ... (识别以 . 开头的批量指令)
        // ... (识别 Showdown 兼容的逻辑操作符)
    }
}
```

### 2. 训练家解析原理
`RegenUtil.GetTrainerInfo` 方法会扫描未知行，寻找特定的键值对：
*   **实现方式**: 使用 `TrySplit` 方法按冒号 `:` 分割行。
*   **支持键**: `OT`, `TID`, `SID`, `OTGender`。
*   **智能打包**: 对于 Gen 7 及以上，TID 和 SID 会被重新打包为 32-bit 的 `TID32` (尽管代码中仍分别存储为 16-bit 属性以保持兼容)。

### 3. RegenSetting (Extra)
`RegenSetting.cs` 负责处理 AutoLegalityMod 特有的生成开关。
这些设置不直接修改 PKM 的二进制数据，而是改变生成器的**搜索条件**或**后处理逻辑**。
例如 `Language: Japanese`，通过 `Extra.SetRegenSettings` 解析后，会影响寻找遭遇时的语言过滤。

### 4. 批量修改 (Batch Editing)
`BatchEditing` 是最强大的功能，允许通过反射直接修改 PKM 的属性。

*   **识别**: 任何以 `.` 开头的行都会被识别为 `StringInstruction`。
*   **应用时机**: 发生在 `APILegality.GetLegalFromTemplate` 的**最后阶段**，即在生成了合法的 PKM 之后，但在最终返回之前。
*   **代码逻辑**:
    ```csharp
    // APILegality.GetLegalFromTemplate
    if (batchedit) {
       // ...
       BatchEditing.TryModify(pk, b.Filters, b.Instructions);
       pk.ApplyPostBatchFixes(); // 修复校验和等
    }
    ```
    `BatchEditing` 引擎会使用反射（Reflection）找到 `PKM` 对象中与指令同名的属性，并将字符串值转换为对应类型后赋值。这也就是为什么可以设置 `.MetDate=20230101` 这样的属性，因为 PKM 对象确实有名为 `MetDate` 的属性。

### 5. 过滤器实现 (Filters)
过滤器（如 `~Version=Sword`）被解析为 `EncounterFilters`。
在 `APILegality.GetAllEncounters` 中，这些过滤器被用来直接筛选遭遇列表：
```csharp
// APILegality.GetLegalFromTemplate
if (regen.EncounterFilters.Any())
    encounters = encounters.Where(enc => BatchEditing.IsFilterMatch(regen.EncounterFilters, enc));
```
这意味着如果遭遇无法满足过滤器条件，它连“尝试生成”的机会都没有，这大大提高了生成特定条件宝可梦的效率。

---

## 综合示例解析 (Case Study)

假设我们有以下一段 Showdown 文本：

```text
Pikachu
Level: 100
Shiny: Square
OT: Alice
~Version=Sword
.MetDate=20230101
.MetLocation=1
moves:
- Thunderbolt
```

**AutoLegalityMod 的处理流程如下**:

1.  **初始解析**:
    *   `ShowdownSetLoader` 识别出 `Pikachu`, `Level: 100`, `moves` 为标准 Showdown 属性。
    *   `Shiny: Square`, `OT: Alice`, `~Version=Sword`, `.MetDate=20230101`, `.MetLocation=1` 被标记为 **Invalid Lines** (无效行)。

2.  **构建 RegenSet**:
    *   **Extra**: 识别 `Shiny: Square`，设置 `RegenSetting.ShinyType = Shiny.AlwaysSquare`。
    *   **Trainer**: 识别 `OT: Alice`，构建 `SimpleTrainerInfo { OT = "Alice" }`。
    *   **Filters**: 识别 `~Version=Sword`，创建 `StringInstruction { Property: "Version", Value: "Sword", Comparer: Equal }` 并加入 `VersionFilters`。
    *   **Batch**: 识别 `.MetDate=20230101` 和 `.MetLocation=1`，加入 `Batch.Instructions`。

3.  **合法化 (Legalization)**:
    *   `APILegality.GetAllEncounters`: 生成 Pikachu 的遭遇列表。
    *   **过滤**: 应用 `VersionFilters`，直接丢弃所有非剑版 (Sword) 的遭遇（如 Let's Go, BDSP 等来源）。
    *   **筛选**: 筛选出符合 `Shiny: Square` 的遭遇（如果有）。

4.  **生成与后处理**:
    *   从剑版遭遇生成一个基础 Pikachu。
    *   **Trainer**: 如果遭遇允许（非固定训练家），应用 `OT: Alice`。
    *   **Batch Apply**: 使用反射找到 PKM 的 `MetDate` 属性并设为 `2023-01-01`，找到 `MetLocation` 设为 `1`。

5.  **最终结果**:
    *   生成了一只 100 级、方块闪光、训练家为 Alice、来自剑版、且捕获日期和地点被特定修改过的 Pikachu。

---

## Seed 过滤器实现细节 (Seed Implementation Deep Dive)

"Seed 过滤器" (`~Seed=...`) 是一个非常特殊的指令，因为它不仅仅是过滤，它直接介入了 PID/IV 的生成生成过程。

### 1. 解析 (Parsing)
在 `RegenUtil.cs` 中，以 `~Seed=` 开头的行被识别为种子过滤器。
*   它会移除前缀，只保留种子数值部分（通常预期为十六进制字符串，如 `0xFFFF`）。
*   解析后的种子字符串存储在 `RegenSet.SeedFilters` 列表中。

### 2. 遭遇筛选 (Encounter Filtering)
在 `APILegality.GetLegalFromTemplate` 获取遭遇列表后，如果存在 SeedFilters，会进行极其严格的筛选：

```csharp
// APILegality.cs
if (regen.SeedFilters.Any())
    encounters = encounters.Where(enc => enc is (IGenerateSeed32 or IGenerateSeed64));
```

**关键点**:
*   只有实现了 `IGenerateSeed32` 或 `IGenerateSeed64` 接口的遭遇才会被保留。
*   这意味着你**不能**对所有遭遇使用 Seed。例如，普通孵蛋或无法逆向 RNG 的遭遇会被直接过滤掉。这通常仅适用于 **Raid (巢穴)**, **Overworld (明雷)**, 或特定**定点遭遇**。

### 3. 基于种子的生成 (Generation from Seed)
如果在 `PreSetPIDIV` 阶段发现存在 SeedFilters，程序将不会随机生成 PID/IV，而是通过种子逆向生成特定的个体。

```csharp
// APILegality.cs
if (enc is (IGenerateSeed32 or IGenerateSeed64) && regen.SeedFilters.Any())
{
    switch (enc)
    {
        case IGenerateSeed32 GS32:
            var converted = Convert.ToUInt32(regen.SeedFilters[0], 16);
            GS32.GenerateSeed32(raw, converted);
            // 这里还会处理 Tera Raid 的特殊情况（如根据种子确定太晶属性）
            break;
        case IGenerateSeed64 GS64:
            var converted64 = Convert.ToUInt64(regen.SeedFilters[0], 16);
            GS64.GenerateSeed64(raw, converted64); 
            break;
    }
}
```

### 总结
Seed 过滤器的流程是：**指定种子 -> 剔除不支持种子的遭遇 -> 使用指定种子调用生成算法 -> 得到确定的个体**。这对于重现特定的 Raid 或 RNG 滥用结果至关重要。



