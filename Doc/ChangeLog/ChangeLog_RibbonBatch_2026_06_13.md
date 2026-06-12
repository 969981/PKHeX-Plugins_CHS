# Ribbon Batch / Completionist 实施记录

日期：2026-06-13

## 背景

用户现有的“箱子批量添加全合法缎带”功能，能够调用 `SetSuggestedRibbons` 自动补合法缎带，但还缺少几类关键前置条件处理：

- 第六世代超级锻炼没有真正写入实现，导致 `RibbonTraining` 这类缎带可能补不出来。
- 友好度 / 华丽大赛属性虽然在 `Completionist` 文档里有规划，但“全缎带”菜单本身并不会主动补前置条件。
- 《剑 / 盾》下，部分前代或 3DS 转入宝可梦需要 `BattleVersion` 才能满足大师级缎带相关条件。
- 对于需要“战斗就绪洗技能”的用户，之前没有提供“可洗 / 不洗”的交互分支。

## 本次改动

### 代码

- 新增共享实现文件：
  - `AutoLegalityMod/Plugins/CustomTools/CustomTools.RibbonBatch.cs`
- 接入共享实现的入口：
  - `AutoLegalityMod/Plugins/CustomTools/CustomTools.Ribbons.cs`
  - `AutoLegalityMod/Plugins/CustomTools/CustomTools.Completionist.cs`
- 新增测试：
  - `AutoModTests/RibbonBatchTests.cs`

### 行为变化

`箱子批量添加全合法缎带`

- 新增“是否补齐缎带前置条件”提示。
- 在《剑 / 盾》存档下，新增：
  - 是否设置 `BattleVersion`
  - 是否同步清洗当前技能为剑盾对战就绪状态

`箱子批量设置完美状态`

- 固定启用缎带前置条件补齐。
- 在《剑 / 盾》存档下，同样支持 `BattleVersion / 洗技能` 选择。

## 实现要点

### 1. 缎带前置条件补齐

共享逻辑会按合法性保护方式尝试应用以下状态：

- `OriginalTrainerFriendship = 255`
- `HandlingTrainerFriendship = 255`
- `OriginalTrainerAffection = 255`
- `HandlingTrainerAffection = 255`
- `ContestCool/Beauty/Cute/Smart/Tough/Sheen = 255`
- Gen6 `SuperTrain` 全主线 / 秘密课程完成状态

如果某一类前置条件会把“原本合法”的个体改成非法，则只回滚那一类，不影响其他已成功应用的前置条件。

### 2. 剑盾对战版本

当目标存档是 `SW/SH` 时：

- 可仅设置 `BattleVersion` 并清空重学技能，不动当前技能。
- 也可直接调用 `AdaptToBattleVersion`，同步清洗当前技能与重学技能，尽量满足剑盾对战就绪状态。

如果设置后导致原本合法的个体变为非法，则整段 `BattleVersion` 变更回滚。

### 3. 缎带应用顺序

顺序改为：

1. 先补前置条件
2. 再按需处理 `BattleVersion`
3. 最后调用 `SetSuggestedRibbons`

这样可以让 `SetSuggestedRibbons` 在判断大师级缎带、训练缎带、华丽大赛缎带时拿到更完整的上下文。

## 风险与已知边界

- 如果原始个体本身已经非法，共享逻辑不会替你先合法化；这类个体最多只能做“尽量补状态”，不保证最终全绿。
- 选择“不洗当前技能”时，前代转入剑盾的宝可梦若当前技能组本身不满足剑盾对战就绪要求，相关对战缎带仍可能不会补齐。
- 目前只对《剑 / 盾》开放 `BattleVersion` 交互，因为 PKHeX 当前对 `BattleVersion` 的合法判断就是围绕 SW/SH 规则实现的。
