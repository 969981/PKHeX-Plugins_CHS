# Showdown 扩展指令实现原理详解

本文档旨在结合源代码，深入解析 AutoLegalityMod (ALM) 以及 PKHeX.Core.AutoMod 如何实现 Showdown 的扩展指令（如 `.MetDate`、`Ribbons`、`~Version` 等）。

## 1. 整体架构

Showdown 扩展指令的实现依赖于以下几个核心组件的协同工作：

1.  **解析层 (`ShowdownSet` & `RegenSet`)**: 识别并提取标准 Showdown 格式之外的指令。
2.  **存储层 (`StringInstructionSet`)**: 将提取的指令分类存储（批量修改指令、过滤器等）。
3.  **应用层 (`Legalizer` & `APILegality`)**: 在宝可梦生成过程中，适时地应用这些指令。
4.  **执行引擎 (`BatchEditing`)**: 利用反射机制，将指令映射到 PKM 对象的具体属性上。

---

## 2. 解析与提取 (Parsing)

也就是 Showdown 文本的导入过程。

### 2.1 识别无效行
`PKHeX.Core` 中的 `ShowdownSet` 类负责解析标准的 Showdown 文本。遇到无法识别的行（例如 `.MetDate=...` 或 `~Version=...`）时，它不会报错，而是将其存入 `InvalidLines` 列表。

### 2.2 RegenSet 的构建
ALM 引入了 `RegenSet` 类 (`PKHeX.Core.AutoMod\AutoMod\Regeneration\RegenSet.cs`)，它接受这些 `InvalidLines` 并试图解析它们。

```csharp
// RegenSet.cs (简化)
public RegenSet(IList<BattleTemplateParseError> lines, byte format, Shiny shiny = Shiny.Never)
{
    // 1. 尝试解析 RegenSetting (Extra) 如 Shiny, Ball, Language
    HasExtraSettings = Extra.SetRegenSettings(lines);

    // 2. 尝试解析 Trainer Info (OT, TID, SID)
    HasTrainerSettings = RegenUtil.GetTrainerInfo(lines, format, out var tr);

    List<StringInstruction> mods = [];
    List<StringInstruction> eFilter = [];
    
    // 3. 遍历剩余行，解析指令
    for (int i = 0; i < lines.Count;)
    {
        var line = lines[i];
        // 识别 .Property=Value 格式的批量指令
        if (StringInstruction.TryParseInstruction(sanitized, out var mod))
        {
            mods.Add(mod); // 存入 mods 列表
            lines.RemoveAt(i);
            continue;
        }
        // 识别 ~Filter=Value 格式的过滤器
        if (RegenUtil.IsEncounterFilter(sanitized, out var e))
        {
            eFilter.Add(e); // 存入 eFilter 列表
            lines.RemoveAt(i);
            continue;
        }
        i++;
    }
    
    // 最终存入 Batch 属性中
    Batch = new StringInstructionSet(filters: eFilter, instructions: mods);
}
```

任何以 `.` 开头的行都会被解析为 `StringInstruction` 并存入 `Batch.Instructions` 中。 这就是 `.MetDate=20230101` 被捕获的地方。

---

## 3. 具体实现分析

### 3.1 MetDate (.MetDate)

`MetDate` 的支持完全依赖于 PKHeX 的 **Batch Editor (批量编辑器)** 引擎。它不是被硬编码在 ALM 中的，而是通用的反射机制。

**代码流程**:

1.  **指令存储**: `.MetDate=20230101` 被 `RegenSet` 解析为一个 `StringInstruction`:
    *   `PropertyName`: "MetDate"
    *   `PropertyValue`: "20230101"

2.  **指令应用**:
    在 `PKHeX.Core.AutoMod\AutoMod\APILegality.cs` 的 `GetLegalFromTemplate` 方法中，当基础 PKM 生成并设为合法后，会执行以下代码：

    ```csharp
    // APILegality.cs
    
    // 检查是否允许使用 Batch Commands
    var batchedit = AllowBatchCommands && regen.HasBatchSettings;
    
    // ... (生成 PKM 的过程) ...
    
    // 在最后阶段应用 Batch Editor 指令
    if (batchedit)
    {
        pk.RefreshChecksum();
        var b = regen.Batch; // 获取之前解析的指令集
        
        // 调用 BatchEditing 引擎尝试修改 PKM
        // 这里会通过反射找到 pk.MetDate 属性并赋值
        var modified = BatchEditing.TryModify(pk, b.Filters, b.Instructions);
        
        if (!modified && b.Filters.Count > 0)
            continue; // 如果过滤条件未满足，则重新生成

        pk.ApplyPostBatchFixes();
    }
    ```

**总结**: `MetDate` 之所以能工作，是因为 `PKM` 对象有一个名为 `MetDate` 的属性，而 `BatchEditing.TryModify` 能够通过字符串名称找到并修改它。

### 3.2 Ribbons (缎带)

缎带的处理稍微复杂一些，分有两种情况：自动建议和手动指定。

#### A. 自动建议 (Suggested Ribbons)
默认情况下，ALM 会尝试给生成的宝可梦加上所有合法的缎带（例如由 `SetAllLegalRibbons` 设置控制）。

**代码位置**: `PKHeX.Core.AutoMod\AutoMod\Legalization\LegalEdits.cs`

```csharp
// LegalEdits.cs
public static void SetSuggestedRibbons(this PKM pk, IBattleTemplate set, IEncounterTemplate enc, bool allValid)
{
    if (!allValid)
        return;

    // 自动为 PKM 添加所有基于其来源合法的缎带
    RibbonApplicator.SetAllValidRibbons(pk);
    
    // 如果是 Gen 8/9，还会处理佩戴的证章/缎带索引
    if (pk is PK8 { Species: not (int)Species.Shedinja } pk8 && pk8.TryGetRandomValidMark(set, enc, out var mark))
        pk8.SetRibbonIndex(mark);
    // ...
}
```
此方法在 `APILegality.ApplySetDetails` 中被调用，早于 Batch Editor 指令的应用。

#### B. 手动指定 (.RibbonName=true)
如果你想强制添加或移除某个缎带，可以在 Showdown 文本中使用批量指令，例如 `.RibbonChampion=true`。

**实现原理**:
同 `MetDate` 一样，这通过 `BatchEditing` 引擎实现。
1.  PKM 对象拥有如 `RibbonChampion` (bool) 这样的属性。
2.  `.RibbonChampion=true` 被解析为指令。
3.  `BatchEditing.TryModify` 覆盖之前自动设置的值。

---

## 4. 过滤器实现 (~Filter)

以 `~` 开头的指令（如 `~Version=Sword`）被存储为 `EncounterFilters`。它们不是用来修改 PKM 的，而是用来**筛选遭遇源**。

**代码流程**:
```csharp
// APILegality.cs

// 获取所有可能的遭遇
var encounters = GetAllEncounters(pk: template, ...);

// 如果存在过滤器，直接对 encounters 集合进行 Where 筛选
if (regen.EncounterFilters.Any())
    encounters = encounters.Where(enc => BatchEditing.IsFilterMatch(regen.EncounterFilters, enc));
```

`BatchEditing.IsFilterMatch` 会检查遭遇对象 (`IEncounterable`) 是否满足条件（例如 `enc.Version == GameVersion.SW`）。如果不满足，该遭遇直接被丢弃，不会用于生成。

## 5. 总结

| 功能                 | 语法示例               | 实现机制                 | 关键代码类                               |
| :------------------- | :--------------------- | :----------------------- | :--------------------------------------- |
| **MetDate**          | `.MetDate=20230101`    | **Batch Editing (反射)** | `RegenSet` (解析), `BatchEditing` (应用) |
| **Ribbons (Auto)**   | (无，自动应用)         | **Auto Mod Logic**       | `LegalEdits.SetSuggestedRibbons`         |
| **Ribbons (Manual)** | `.RibbonChampion=true` | **Batch Editing (反射)** | `RegenSet` (解析), `BatchEditing` (应用) |
| **Version Filter**   | `~Version=Sword`       | **Encounter Filtering**  | `APILegality.GetAllEncounters`           |
| **Seed**             | `~Seed=0x123ABC`       | **RNG Generation**       | `APILegality` (调用 `GenerateSeed` 接口) |

通过这种架构，ALM 无需为每个新属性编写特定的解析代码，只要 PKHeX 的 `PKM` 对象支持该属性，理论上都可以通过 `.Property=Value` 的方式在 Showdown 文本中进行设置。
