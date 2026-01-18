# RegenTemplate 与 ShowdownSet 对比及 Alpha 保存原理

本文档详细解释 `Legalizer` 过程中使用的两种模板构建方式的区别，以及为何 `RegenTemplate` 能够保存头目 (Alpha) 状态和其他扩展属性。

## 1. 核心及其区别

在批量合法化 (`Legalize`) 代码中，我们通常会看到以下两种用法：

```csharp
// 方式 A: 基本 ShowdownSet
var set = new ShowdownSet(pk);

// 方式 B: RegenTemplate (推荐)
var set = new RegenTemplate(pk, pk.Format);
```

### 1.1 ShowdownSet (PKM -> 文本 -> 模板)
`ShowdownSet(pk)` 的构造过程实际上是一个“降级”过程：
1.  它调用 `pk.ShowdownText` 将 `PKM` 对象转换为标准的 Pokemon Showdown 文本格式。
2.  Showdown 文本格式**仅包含竞技对战所需的信息**（种族、招式、努力值、性格、特性等）。
3.  **丢失的信息**包括但不限于：
    *   **头目状态 (Alpha)**: Showdown 文本中没有标准字段描述是否为头目。
    *   **闪光类型 (Square/Star)**: 文本通常只记录 `Shiny: Yes`，不区分方块闪与星星闪。
    *   **捕获信息**: 具体的捕获地点、日期、等级通常丢失（除非手动添加非标注释）。
    *   **奖章 (Ribbons)**: 大部分奖章信息不包含在 Showdown 文本中。
    *   **球种**: 虽然可以包含，但有时会被忽略或重置。

因此，如果使用 `new ShowdownSet(pk)` 作为合法化模板，ALM 会认为你只想要一个符合该 Showdown 文本的合法宝可梦。由于文本里没有写“我是头目”，生成的宝可梦通常就是普通版本（非头目）。

### 1.2 RegenTemplate (PKM -> RegenSet -> 模板)
`RegenTemplate(pk, format)` 是 ALM 专用的高级模板。
1.  它不仅包含了 `ShowdownSet` 的所有对战信息。
2.  它还初始化了一个 `RegenSet` 对象：`Regen = new RegenSet(pk);`。
3.  `RegenSet` **直接读取原始 PKM 对象的内存数据**，提取 Showdown 文本无法表达的额外属性。

## 2. Alpha (头目) 状态保存原理

ALM 能够保存头目状态的核心逻辑位于 `PKHeX.Core.AutoMod\AutoMod\Regeneration\RegenSet.cs` 的构造函数中。

### 关键代码解析

```csharp
// RegenSet.cs
public RegenSet(PKM pk) : this([], pk.Format)
{
    // ...
    
    // 1. 保存球种
    Extra.Ball = (Ball)pk.Ball;
    
    // 2. 保存具体的闪光类型 (方闪/星闪)
    Extra.ShinyType = pk.ShinyXor == 0 ? Shiny.AlwaysSquare : pk.IsShiny ? Shiny.AlwaysStar : Shiny.Never;
    
    // 3. 关键：保存 Alpha (头目) 状态
    // IAlphaReadOnly 接口用于判断宝可梦是否为头目 (PLA/ZA 等)
    if (pk is IAlphaReadOnly { IsAlpha: true })
        Extra.Alpha = true;
    
    HasExtraSettings = true;
    
    // 4. 保存原始训练家信息 (TID/SID/OT)
    var tr = new SimpleTrainerInfo(pk.Version) { OT = pk.OriginalTrainerName, TID16 = pk.TID16, SID16 = pk.SID16, ... };
    Trainer = tr;
    
    // 5. 将其他属性转换为批量指令 (Batch Instructions)
    // 这样合法化器在生成时会尝试重新应用这些属性
    List<string> modified = [];
    
    // 保存奖章
    var ribbons = RibbonInfo.GetRibbonInfo(pk);
    foreach (var rib in ribbons)
    {
        if (rib.HasRibbon)
            modified.Add($".{rib.Name}=true");
    }

    // 保存捕获信息
    modified.Add($".MetLocation={pk.MetLocation}");
    modified.Add($".MetDate={pk.MetDate}");
    modified.Add($".MetLevel={pk.MetLevel}");
    
    // ...
}
```

### 流程总结
1.  当你调用 `new RegenTemplate(pk)` 时，`RegenSet` 被创建。
2.  `RegenSet` 检查 `pk.IsAlpha`。如果是头目，它将 `Extra.Alpha` 设置为 `true`。
3.  在合法化生成过程中 (Generator)，ALM 会检查模板的 `Regen.Extra.Alpha` 属性。
4.  如果为 `true`，生成器会强制生成一个头目宝可梦（如果该物种/版本允许）。

## 3. 为什么修复使用了 RegenTemplate

在之前的代码中，`Legalize` 方法错误地使用了：
```csharp
var set = new ShowdownSet(pk); // 错误：丢弃了 Alpha 信息
```
这导致 ALM 拿到的是一个“干净”的文本模板，里面没有头目标记。于是 ALM 生成了一个合法的**非头目**宝可梦，覆盖了原始的头目状态。

由于我们将其修改为：
```csharp
var set = new RegenTemplate(pk, pk.Format); // 正确：RegenSet 捕获了 Alpha 信息
```
现在 ALM 知道原始宝可梦是头目，并且在生成新合法数据时会保留这一属性。

## 4. 总结

*   **ShowdownSet(pk)**: 适用于**纯文本导出**或**不论来源及其它属性，只保留对战配置**的场景。
*   **RegenTemplate(pk)**: 适用于**编辑/修复**现有宝可梦的场景。它尽可能保留原始宝可梦的所有特征（头目、闪光类型、奖章、球种、捕获时间等），只修改不合法的部分。

**在批量合法化 (Batch Legalize) 功能中，必须使用 `RegenTemplate` 以防止以合法化为名的"数据阉割"。**
