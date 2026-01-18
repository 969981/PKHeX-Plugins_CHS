# 宝可梦批量合法化实现详解

## 概述

批量合法化功能用于将箱子中的非法宝可梦转换为合法状态，同时尽可能保留原始宝可梦的特征（如闪光、头目状态、精灵球等）。

## 核心调用流程

```mermaid
graph TD
    A[梦想佳小工具<br/>箱子批量合法化] --> B[SaveFile.LegalizeBoxes]
    B --> C[SaveFile.LegalizeBox]
    C --> D[SaveFile.LegalizeAll]
    D --> E[Legalizer.Legalize]
    E --> F[RegenTemplate 创建]
    F --> G[RegenSet 保存扩展属性]
    G --> H[APILegality.GetLegalFromTemplate]
    H --> I[遭遇匹配与生成]
```

## 关键类说明

### 1. RegenTemplate

`RegenTemplate` 是用于重新生成宝可梦的模板类，继承 `IBattleTemplate`。

**从 PKM 构造时会保存的属性：**

```csharp
public RegenTemplate(PKM pk, byte gen = Latest.Generation) : this(new ShowdownSet(pk), gen)
{
    this.FixGender(pk.PersonalInfo);
    if (!pk.IsNicknamed)
        Nickname = string.Empty;

    Regen = new RegenSet(pk);  // ← 核心：保存扩展属性
    Shiny = Regen.Extra.IsShiny;
}
```

### 2. RegenSet

`RegenSet` 负责保存 Showdown 格式无法表达的扩展属性：

```csharp
public RegenSet(PKM pk) : this([], pk.Format)
{
    Extra.Ball = (Ball)pk.Ball;                    // 精灵球
    Extra.ShinyType = pk.ShinyXor == 0 ? Shiny.AlwaysSquare 
                    : pk.IsShiny ? Shiny.AlwaysStar 
                    : Shiny.Never;                 // 闪光类型
    
    if (pk is IAlphaReadOnly { IsAlpha: true })
        Extra.Alpha = true;                        // ★ 头目状态保存
    
    HasExtraSettings = true;
    // ... 训练家信息、缎带、相遇地点等
}
```

### 3. RegenSetting

存储额外的生成设置：

| 属性        | 类型           | 说明                       |
| ----------- | -------------- | -------------------------- |
| `Alpha`     | bool           | 是否为头目宝可梦（PLA/ZA） |
| `Ball`      | Ball           | 精灵球类型                 |
| `ShinyType` | Shiny          | 闪光类型（星闪/方闪）      |
| `Language`  | LanguageID?    | 语言                       |
| `Ability`   | AbilityRequest | 特性请求                   |

## 头目状态保存原理

### 问题场景
ZA 和 LA 游戏中的头目（Alpha）宝可梦在批量合法化后会变成普通宝可梦。

### 根本原因
之前 `Legalizer.Legalize()` 使用 `ShowdownSet(pk)` 创建模板，而 `ShowdownSet` 不支持 Alpha 属性。

### 解决方案
改用 `RegenTemplate(pk, pk.Format)` 创建模板：

```csharp
// 修改前（有问题）
var set = new ShowdownSet(pk);  // ❌ 不保存 Alpha 状态

// 修改后（正确）
var set = new RegenTemplate(pk, pk.Format);  // ✅ 通过 RegenSet 保存 Alpha 状态
```

## Alpha 验证逻辑

在遭遇匹配时，会验证 Alpha 请求是否与遭遇兼容：

```csharp
// APILegality.IsRequestedAlphaValid
public static bool IsRequestedAlphaValid(IBattleTemplate set, IEncounterTemplate enc)
{
    if (set is not RegenTemplate rt)
        return true;  // 非 RegenTemplate 跳过检查

    var requested = rt.Regen.Extra.Alpha;
    
    // 遭遇必须是 Alpha 类型才能生成 Alpha 宝可梦
    return enc is not IAlphaReadOnly a ? !requested : a.IsAlpha == requested;
}
```

## 支持 Alpha 的游戏版本

| 游戏          | 版本代码 | 是否支持头目 |
| ------------- | -------- | ------------ |
| 传说 阿尔宙斯 | PLA      | ✅            |
| 传说 Z-A      | ZA       | ✅            |
| 朱紫          | SL/VL    | ❌            |
| 剑盾          | SW/SH    | ❌            |

## 相关文件

| 文件                                                                                                                                       | 说明           |
| ------------------------------------------------------------------------------------------------------------------------------------------ | -------------- |
| [Legalizer.cs](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/AutoMod/Legalization/Legalizer.cs)         | 合法化入口     |
| [RegenTemplate.cs](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/AutoMod/Regeneration/RegenTemplate.cs) | 再生成模板     |
| [RegenSet.cs](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/AutoMod/Regeneration/RegenSet.cs)           | 扩展属性保存   |
| [RegenSetting.cs](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/AutoMod/Regeneration/RegenSetting.cs)   | 设置属性定义   |
| [APILegality.cs](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/AutoMod/APILegality.cs)                  | Alpha 验证逻辑 |
| [ModLogic.cs](file:///e:/Github/Pokemon/SaveEditor/PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/Enhancements/ModLogic.cs)                   | 批量操作扩展   |




```md
✅ 修复完成！
代码修改
在 Legalizer.cs 中将 ShowdownSet(pk) 改为 RegenTemplate(pk, pk.Format)，以保留头目状态和其他扩展属性。

验证结果
✅ 项目构建成功
✅ LegalityTests 测试通过
新增文档
创建了详细技术文档解释批量合法化的实现原理。

```


