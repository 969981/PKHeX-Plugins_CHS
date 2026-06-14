# `SetAllLegalRibbons` 与“箱子批量全缎带”实现对比

日期：2026-06-13

## 目的

这份记录用于回答一个很具体的问题：

- 设置页“个性化”里的 `SetAllLegalRibbons=True`
- 和我们现在做的“箱子批量添加全合法缎带 / 完美状态”

它们到底是不是一回事，如果不是，差在哪，是否值得调整全局逻辑。

---

## 先给结论

不是一回事。

`SetAllLegalRibbons` 是 **ALM 生成流程中的一个全局开关**，作用范围是：

- Showdown 导入
- ALM 合法化再生成
- Living Dex / Transfer Dex 等走 `APILegality` 的生成链路

它的行为是：

- 在生成过程末段调用 `SetSuggestedRibbons`
- 尽量给“当前这只正在生成的宝可梦”加上当下可判定为合法的缎带

它**不是**：

- 面向现有盒内成品宝可梦的增强工具
- 不会主动把亲密度、友好度、华丽值、BattleVersion、当前技能洗成更有利于拿缎带的状态

而“箱子批量全缎带”现在做的是：

- 针对**已存在于盒子里的宝可梦**
- 先补前置条件
- 再按需处理剑盾 `BattleVersion`
- 最后再补合法缎带

所以两者的设计目标就不同。

---

## 1. 设置页 `SetAllLegalRibbons` 是怎么接到核心逻辑里的

### 1.1 设置定义

位置：

- `AutoLegalityMod/PluginSettings.cs`

定义：

```csharp
public bool SetAllLegalRibbons { get; set; } = true;
public bool SetBattleVersion { get; set; } = true;
```

这两个都是“个性化”分类下的全局设置。

### 1.2 设置注入

位置：

- `AutoLegalityMod/GUI/ShowdownSetLoader.cs`

注入逻辑：

```csharp
APILegality.SetAllLegalRibbons = settings.SetAllLegalRibbons;
APILegality.SetBattleVersion = settings.SetBattleVersion;
```

这说明设置页改的是 `APILegality` 的全局静态开关。

---

## 2. 全局 `SetAllLegalRibbons` 实际做了什么

### 2.1 调用位置

位置：

- `PKHeX.Core.AutoMod/AutoMod/APILegality.cs`

在 `ApplySetDetails(...)` 里：

```csharp
pk.SetSuggestedRibbons(set, enc, SetAllLegalRibbons);
```

### 2.2 `SetSuggestedRibbons` 的真实内容

位置：

- `PKHeX.Core.AutoMod/AutoMod/Legalization/LegalEdits.cs`

实现：

```csharp
if (!allValid)
    return;

RibbonApplicator.SetAllValidRibbons(pk);
if (pk is PK8 ... && pk8.TryGetRandomValidMark(...))
    pk8.SetRibbonIndex(mark);
if (pk is PK9 ... && pk9.TryGetRandomValidMark(...))
    pk9.SetRibbonIndex(mark9);
```

也就是说，全局开关本质上只有两件事：

1. 调 `RibbonApplicator.SetAllValidRibbons(pk)`
2. 对 Gen8/9 额外给一个随机合法 Mark

它**没有**做这些事情：

- 不会主动拉满 OT/HT 亲密度
- 不会主动拉满 OT/HT 友好度
- 不会主动拉满华丽大赛属性
- 不会主动给你决定要不要洗当前技能
- 不会弹出任何交互问你“要不要激进一点”

---

## 3. `RibbonApplicator` 自己会补哪些“死锁前置”

位置：

- `PKHeX.Core/Editing/Applicators/RibbonApplicator.cs`

它不是完全“裸加缎带”，内部会做一部分死锁修正：

### 3.1 Gen6 训练缎带相关

```csharp
if (pk is ISuperTrain s && history.HasVisitedGen6)
{
    s.SuperTrainBitFlags = RibbonRules.SetSuperTrainSupremelyTrained(s.SuperTrainBitFlags);
    if (pk.Format == 6)
    {
        s.SecretSuperTrainingUnlocked = true;
        s.SuperTrainSupremelyTrained = true;
    }
    c6.RibbonTraining = true;
}
```

这意味着：

- 训练缎带相关的超级锻炼，它会补一部分
- 但这是为了让“训练缎带本身”不死锁
- 不是完整地把你旧批量脚本里那套 `SuperTrain1~8` 课程状态都当成一个用户可控流程来做

### 3.2 Contest Star 死锁

```csharp
if (desiredState)
    c6.RibbonContestStar = c6.HasAllContestRibbons();
```

也就是说它会处理：

- 五个 Master Contest Ribbon 都有了
- 那么 `Contest Star` 一并补上

但前提仍是：那五个 Master Ribbon 本身得先能合法成立。

---

## 4. 设置页这套逻辑的几个关键局限

这里是最值得你决定要不要调的部分。

### 4.1 它只影响“生成中的宝可梦”，不影响盒内现货

全局设置走的是 `APILegality.ApplySetDetails(...)`。

这条链路适用于：

- 重新生成
- 导入
- 合法化

不适用于：

- 你已经在盒子里的老宝可梦，直接原地强化

所以从目标上看，它和批量工具本来就不是一层。

### 4.2 `SetBattleVersion` 的执行顺序在 `SetSuggestedRibbons` 之后

`APILegality.ApplySetDetails(...)` 当前顺序是：

```csharp
pk.SetSuggestedRibbons(set, enc, SetAllLegalRibbons);
pk.SetBelugaValues();
pk.SetSuggestedContestStats(enc);
pk.FixEdgeCases(enc);
...
pk.ApplyBattleVersion(handler);
```

这意味着：

- 先判断并添加缎带
- 后设置 `BattleVersion`

#### 直接后果

如果某个缎带的合法判断依赖 `BattleVersion`，例如剑盾大师级缎带路径，那么：

- 这次生成时，`SetAllLegalRibbons=True`
- 即使 `SetBattleVersion=True`
- 也**未必能在同一轮加上本来依赖 BattleVersion 的缎带**

因为判断缎带时，`BattleVersion` 还没写进去。

这是一个非常实在的实现差异，不是理解偏差。

### 4.3 `SetSuggestedContestStats` 也在缎带之后

当前顺序里，华丽值建议设置也是在 `SetSuggestedRibbons` 之后才跑。

因此：

- 依赖 Contest Stats / Affection 的缎带判断
- 在这一轮里也拿不到“先补完前置，再判缎带”的顺序优势

虽然 `RibbonApplicator` 会处理一部分死锁，但**它不是完整前置链路**。

### 4.4 全局 `SetBattleVersion` 不会洗当前技能

位置：

- `PKHeX.Core.AutoMod/AutoMod/APILegality.cs`

实现：

```csharp
pk8.ClearRelearnMoves();
pk8.BattleVersion = trainer.Version == GameVersion.SWSH ? GameVersion.SW : trainer.Version;
```

失败时回滚：

```csharp
pk8.BattleVersion = GameVersion.Any;
pk8.SetRelearnMoves(relearn);
```

注意这里做的是：

- 清空重学技能
- 设置 `BattleVersion`
- 检查是否合法
- 不合法就回滚

它**没有**做：

- `AdaptToBattleVersion`
- 不会重置当前四个技能
- 不会把当前技能洗成剑盾对战就绪技能组

所以如果你的需求是：

- “前代 3DS 来的，想补剑盾相关缎带”
- “但要区分洗技能 / 不洗技能”

那么设置页这套逻辑是不够的。

---

## 5. 我们现在的“箱子批量全缎带”做了什么额外工作

位置：

- `AutoLegalityMod/Plugins/CustomTools/CustomTools.RibbonBatch.cs`

### 5.1 作用对象不同

它面向的是：

- 已经在盒子里的现货宝可梦

不是重新生成。

### 5.2 顺序不同

当前顺序是：

1. 可选补齐缎带前置条件
2. 可选处理剑盾 `BattleVersion`
3. 再调用 `SetSuggestedRibbons`

这和全局设置恰好相反。

### 5.3 前置条件更完整

它可选补：

- `OriginalTrainerFriendship = 255`
- `HandlingTrainerFriendship = 255`
- `OriginalTrainerAffection = 255`
- `HandlingTrainerAffection = 255`
- `ContestCool/Beauty/Cute/Smart/Tough/Sheen = 255`
- Gen6 完整超级锻炼课程状态

并且每一类都有：

- “原本合法 -> 改完非法则回滚该类”的保护

### 5.4 `BattleVersion` 支持两种模式

它支持：

- 只设 `BattleVersion`，不动当前技能
- 调 `AdaptToBattleVersion`，把当前技能和重学技能一起洗到对战就绪

这正是设置页全局开关当前做不到的。

---

## 6. 两套逻辑的差异表

| 对比项 | 设置页 `SetAllLegalRibbons` | 箱子批量全缎带 |
|---|---|---|
| 面向对象 | 生成中的宝可梦 | 盒内已有宝可梦 |
| 触发位置 | `APILegality.ApplySetDetails` | `CustomTools.RibbonBatch` |
| 是否自动补亲密度/友好度 | 否 | 可选/默认补 |
| 是否自动补华丽值 | 只在更后面建议设置，且晚于缎带 | 可先补再判缎带 |
| 是否自动补 Gen6 超级锻炼 | `RibbonApplicator` 只补一部分死锁状态 | 显式完整补课程状态 |
| 是否支持 `BattleVersion` | 支持，但在缎带之后应用 | 支持，并在缎带之前应用 |
| 是否支持洗当前技能 | 不支持 | 支持可选洗/不洗 |
| 是否有交互分支 | 无 | 有 |
| 设计目标 | 低惊讶、生成时顺带美化 | 面向收藏党/成品批处理 |

---

## 7. 是否建议调整全局逻辑

我建议分三档看。

### 方案 A：不改语义，只修顺序

最稳的改法是：

- 把 `ApplyBattleVersion(handler)` 提前到 `SetSuggestedRibbons(...)` 之前
- 视需要把 `SetSuggestedContestStats(enc)` 也提前到 `SetSuggestedRibbons(...)` 之前

优点：

- 不改变“全局设置只是一个轻量开关”的定位
- 但能让它至少在同一轮生成里真正吃到 `BattleVersion / ContestStats` 前置

这是我最推荐先考虑的方案。

### 方案 B：让全局设置更强，但不要直接等同于批量工具

可以新增一个更明确的设置，比如：

- `SetAllLegalRibbonPrerequisites`
- `AggressiveRibbonCompletion`

这样：

- `SetAllLegalRibbons` 仍保持轻量
- 激进补前置条件的行为单独可控

优点：

- 不会让原有用户因为“只是开了全缎带，结果技能也被洗了”而惊讶

### 方案 C：把全局设置直接做成和批量工具一样激进

我不太推荐直接这么做。

原因：

- 全局设置作用范围大，影响导入、合法化、Living Dex 等所有生成链路
- 一旦它开始主动拉满友好度、华丽值、甚至洗技能，行为就会变得“很重”
- 用户对“设置页一个 bool”的预期，通常是轻量开关，而不是强干预流程

---

## 8. 我的建议

如果你现在要决定下一步，我建议优先级是：

1. **先修顺序**
   - 把 `BattleVersion` 提前到 `SetSuggestedRibbons` 之前
   - 评估 `ContestStats` 是否也应前移
2. **再决定是否新增一个更激进的全局开关**
   - 而不是直接把 `SetAllLegalRibbons` 改成“收藏党增强模式”
3. **盒子批量工具继续保留为高干预模式**
   - 因为它天然更适合做“要不要洗技能”“要不要补前置”的交互

---

## 9. 一句话总结

设置页里的 `SetAllLegalRibbons` 现在更像：

- “生成时顺手加能加的合法缎带”

而你要的盒内全缎带更像：

- “为了尽量补齐合法缎带，先把所有相关前置状态准备好，再做缎带判定”

两者目标不同。

如果要调整，我建议先修 `APILegality.ApplySetDetails(...)` 的顺序问题，再决定要不要扩大它的语义范围。
