# ALM 个性化构筑匹配细化设计

## 1. 背景

当前仓库已经有一个总开关 `MatchRequestedBuild`，并且实现与测试都已存在：

- `AutoLegalityMod/PluginSettings.cs`
- `AutoLegalityMod/GUI/ShowdownSetLoader.cs`
- `PKHeX.Core.AutoMod/AutoMod/APILegality.cs`
- `AutoModTests/RequestedBuildMatchingSettingsTests.cs`

它的现有语义是：同时决定是否严格匹配请求的个体值、性格、努力值与招式。

这次需求不是再补一个总开关，而是把“请求构筑匹配”继续细化成更可控的个性化策略，重点覆盖三类诉求：

1. 尝试匹配请求性格
2. 尝试匹配请求努力值
3. 对三代、四代等相关性受限遭遇，在开启性格匹配时提供“尽可能高个体”的可配置策略

## 2. 现状结论

### 2.1 当前总开关已经落地

从现有代码可以确认：

- `ShowdownSetLoader.SetAPILegalitySettings(...)` 会把 `PluginSettings.MatchRequestedBuild` 同步到 `APILegality.MatchRequestedBuild`
- `APILegality.GetEffectiveTemplate(...)` 在关闭总开关时会放宽 `Nature / IV / Moves`
- `APILegality.ApplySetDetails(...)` 在关闭总开关时会跳过 `pk.SetEV(set)`
- `RequestedBuildMatchingSettingsTests.cs` 已覆盖：
  - 开启时保留请求构筑
  - 关闭时可放宽非法招式
  - 关闭时跳过请求 EV

结论：当前缺的不是“有无匹配”，而是“匹配维度太粗，无法分别调节性格、EV 与受限遭遇的 IV 策略”。

### 2.2 性格匹配已经是“尽量成功”，但缺乏显式配置

`ShowdownEdits.SetNature(...)` 现在已经体现出明显的“best effort”特征：

- 普通场景下会尝试应用请求性格
- 对部分不合法情况会回退
- Gen 8+ 会优先借助 `StatNature`
- Gen 3/4 则通过 `pk.SetNature(...) -> pk.SetPIDNature(...)` 进入 PID 相关逻辑

这意味着“匹配性格”更准确的仓库语言应是：

- **尝试匹配请求性格**

而不是：

- **强制改成请求性格**

### 2.3 EV 与遭遇搜索不是同一层问题

现有实现里：

- `Nature / IV / Moves` 会影响遭遇搜索、PID/IV 处理或后续合法性
- `EV` 主要是成功生成后的后处理赋值

因此把“性格匹配”和“EV 匹配”拆开是合理的：

- 前者属于“搜索与合法路径约束”
- 后者属于“生成后的应用策略”

### 2.4 三代、四代的痛点不只是“IV 低”，而是“约束冲突”

仓库里已经有直接证据说明这个问题：

- `EggTests.cs` 明确写了注释：Gen 3/4/5 的某些闪蛋场景需要放宽 IV，因为 shiny 依赖特定 PID/IV 关联
- `ShowdownEdits.SetNature(...)` 对 Gen 3/4 不走普通的回退分支，而是交由 PID/Nature 逻辑处理
- `APILegality.SetPINGA(...)` 对 Gen 3/4 的 IV 处理与其他世代分开

所以用户说的“尽可能高个体”，本质上不是“默认给满”，而是：

- 在相关性受限遭遇里，把请求性格保住之后，再在合法空间内找更高的天然 IV 方案

## 3. 设计目标

本次细化设计建议满足以下目标：

1. 保持现有默认行为不变
2. 允许单独控制“性格匹配”和“EV 匹配”
3. 给相关性受限遭遇增加一个“高 IV 策略”配置
4. 只细化这次用户明确要的维度，不一次性把所有构筑字段都拆成独立开关
5. 让测试仍然能通过 `sav.GetLegalFromSet(...)` 这类公共接口验证

## 4. 本次建议新增的设置

## 4.1 保留现有总开关

保留：

- `MatchRequestedBuild`

但调整其职责定义为：

- “启用请求构筑匹配能力族”

也就是：

- 它仍是总开关，默认 `true`
- 新增的细粒度设置仅在它为 `true` 时生效
- 这样可兼容现有配置文件与现有测试预期

不建议这次直接删除或废弃它，因为那会同时影响：

- 现有用户配置
- 文档措辞
- 测试命名
- UI 认知

## 4.2 新增 `TryMatchRequestedNature`

建议属性：

- `public bool TryMatchRequestedNature { get; set; } = true;`

建议中文说明：

- `尝试匹配导入模板中的请求性格；若该性格与合法来源冲突，则允许回退为合法性格。`

建议行为：

- `MatchRequestedBuild == false` 时忽略本项
- `TryMatchRequestedNature == true` 时：
  - 保留当前的性格匹配路径
  - 性格是“优先约束”，不是“绝对保证”
- `TryMatchRequestedNature == false` 时：
  - 生成入口把 `Nature` 视为 `Nature.Random`
  - 相关 criteria 也同步放宽

这样命名和代码现状最贴合，因为当前性格逻辑本来就是“尽量命中，必要时回退”。

## 4.3 新增 `MatchRequestedEVs`

建议属性：

- `public bool MatchRequestedEVs { get; set; } = true;`

建议中文说明：

- `在生成成功后应用导入模板中的请求努力值；关闭后不写入请求 EV。`

建议行为：

- `MatchRequestedBuild == false` 时忽略本项
- `MatchRequestedEVs == true` 时：
  - 保留现在的 `pk.SetEV(set)` 路径
  - 保留 EV 总和校验
- `MatchRequestedEVs == false` 时：
  - 跳过 `pk.SetEV(set)`
  - 遭遇有效性阶段不再把请求 EV 视作需要满足的约束

这里建议名称用 `MatchRequestedEVs` 而不是 `TryMatchRequestedEVs`，因为 EV 不需要像性格那样参与 PID/遭遇博弈；它更像“应用或不应用”的开关。

## 4.4 新增 `ConstrainedIVStrategy`

建议属性：

- `public CorrelationConstrainedIVStrategy ConstrainedIVStrategy { get; set; } = CorrelationConstrainedIVStrategy.StrictRequestedIVs;`

建议枚举：

```csharp
public enum CorrelationConstrainedIVStrategy
{
    StrictRequestedIVs = 0,
    PreferHighestLegalIVs = 1,
    PreferHighestLegalIVsPreserveCompetitiveZeroes = 2,
}
```

建议中文说明：

- `相关性受限遭遇的个体值策略。可保留严格请求，或在保持合法与优先性格的前提下选择更高的天然个体值。`

建议生效条件：

- `MatchRequestedBuild == true`
- `TryMatchRequestedNature == true`
- 当前遭遇属于相关性受限遭遇

原因是这项策略的核心价值恰好在于：

- “先尽量保住请求性格”
- “再在合法空间内挑高 IV”

如果连性格都不想匹配，那这项策略的意义会明显下降。

## 5. 为什么建议用枚举，不建议只做一个布尔值

用户口头需求看起来像一个布尔问题：“要不要尽可能高个体”。

但真正落地时，至少已经存在两种不同语义：

1. 严格保留请求 IV，失败就失败
2. 放弃请求 IV，改成“尽可能高”

而从对战体验看，还天然存在第三种合理变体：

3. 尽可能高，但保留明确表达竞争意图的低 IV 请求，例如 `0 Atk`、`0 Spe`

所以更稳的做法是一次设计成枚举。

这不会增加太多实现复杂度，却能避免布尔开关后续继续膨胀成二次重构。

## 6. 详细行为矩阵

| 总开关 | 匹配性格 | 匹配EV | 受限IV策略 | 建议行为 |
| --- | --- | --- | --- | --- |
| `false` | 忽略 | 忽略 | 忽略 | 保持当前 relaxed 行为，优先生成合法个体 |
| `true` | `true` | `true` | `StrictRequestedIVs` | 基本等同当前严格模式 |
| `true` | `true` | `true` | `PreferHighestLegalIVs` | 保住请求性格，受限遭遇放宽请求 IV，选择更高天然 IV |
| `true` | `true` | `true` | `PreferHighestLegalIVsPreserveCompetitiveZeroes` | 同上，但保留 `0 Atk / 0 Spe` 等明确竞争意图 |
| `true` | `true` | `false` | 任意 | 匹配性格；成功生成后不写请求 EV |
| `true` | `false` | `true` | 任意 | 不把性格当约束；成功生成后仍可写请求 EV |

额外说明：

- 本轮不拆 `Moves`，仍由 `MatchRequestedBuild` 统一控制
- 这样能满足这次需求，又不把 UI 一次性拆得过细

## 7. 相关性受限遭遇的判定建议

建议不要把该策略硬编码成“只对 Gen 3/4 生效”。

更合适的定义是：

- **凡是请求性格、请求 IV 与合法来源的相关性规则会互相牵制的遭遇，都属于相关性受限遭遇**

但本轮实现上可以先采用“保守识别”：

1. 先覆盖现有代码里已经明确特殊处理的 Gen 3/4 路径
2. 再允许未来把范围扩展到其他带强相关性的来源

原因：

- 用户痛点主要来自三代、四代
- 但仓库语义应避免把问题永久钉死在“老世代专属特例”

## 8. “尽可能高个体”应如何定义

这个词必须先收紧，否则后面实现一定会变成歧义源。

本设计建议：

- “尽可能高个体”统一指 **最大合法个体方案**

也就是：

1. 不破坏该遭遇的相关性规则
2. 优先保住请求性格
3. 在此基础上，让天然 IV 尽可能高
4. 若选择带保留竞争低 IV 的策略，则把显式 `0 Atk / 0 Spe` 视作更高优先级约束

### 8.1 推荐评分顺序

如果选择“尽可能高”策略，建议用统一打分，而不是“生成到第一个合法就返回”：

1. 是否满足请求性格
2. 是否满足需要保留的竞争低 IV 约束
3. 天然 `31` 的数量
4. 天然 IV 总和
5. 若仍相同，再按 `HP / Atk / Def / SpA / SpD / Spe` 字典序稳定决策

这样“尽可能高”就不是模糊话术，而是可复现的规则。

## 9. 推荐代码落点

## 9.1 设置层

建议修改：

- `AutoLegalityMod/PluginSettings.cs`
- `AutoLegalityMod/app.config`
- `AutoLegalityMod/Resources/text/almlang_*.txt`

新增的 UI 项建议仍放在：

- `Customization / 个性化`

推荐顺序：

1. `MatchRequestedBuild`
2. `TryMatchRequestedNature`
3. `MatchRequestedEVs`
4. `ConstrainedIVStrategy`

## 9.2 设置注入层

建议修改：

- `AutoLegalityMod/GUI/ShowdownSetLoader.cs`

把新增设置同步到 `APILegality`。

如果不想继续新增很多散装静态字段，建议在核心层引入一个小型选项对象，例如：

```csharp
internal sealed record RequestedBuildOptions(
    bool Enabled,
    bool TryMatchNature,
    bool MatchEVs,
    CorrelationConstrainedIVStrategy ConstrainedIVStrategy);
```

UI 与配置层仍保持独立字段，核心层再把它们组装起来。

## 9.3 核心逻辑层

建议修改：

- `PKHeX.Core.AutoMod/AutoMod/APILegality.cs`
- 如有必要，少量调整 `PKHeX.Core.AutoMod/AutoMod/Legalization/ShowdownEdits.cs`

建议把现有单一的 `MatchRequestedBuild` 分支演进为三层判断：

1. **有效模板层**
   - 控制是否放宽 `Nature`
   - 控制是否放宽 `IV`
   - 保持 `Moves` 暂时仍跟总开关走
2. **criteria 层**
   - 与模板放宽保持一致
   - 避免“搜索时严格，落值时放宽”的割裂
3. **后处理层**
   - 控制 `pk.SetEV(set)` 是否执行

## 9.4 候选选择层

当前 `APILegality` 的主循环是：

- 遍历遭遇
- 一旦得到第一个合法结果就返回

如果引入“尽可能高个体”策略，建议只在该策略激活时切换为：

- 保留若干合法候选
- 对候选打分
- 返回得分最高者

这一步不要全局改成“总是搜最优”，否则会平白增加耗时。

## 10. 为什么不建议这次把 Move 也拆掉

当前用户明确点名的是：

- 性格
- 努力值
- 受限遭遇下的高 IV 策略

如果这次把 `Moves` 也拆成独立开关，会立刻带来更多组合语义：

- 只匹配招式，不匹配性格
- 只匹配招式，不匹配 IV
- 招式参与 encounter filtering，但性格不参与

这会让本轮文档和测试面一起膨胀。

所以推荐本轮先明确：

- `Moves` 继续挂在 `MatchRequestedBuild`
- 等这轮需求稳定后，再决定是否拆 `MatchRequestedMoves`

## 11. TDD 落地建议

这次如果后续要实装，建议继续坚持纵向切片，不要一次把三四个开关全写完。

### 第一轮：保持默认行为不变

新增或调整集成测试，断言默认配置下：

- 现有 `RequestedBuildMatchingSettingsTests` 继续通过
- 新增设置的默认值不会改变老行为

目标：

- 先拿到“可重构但不改行为”的安全网

### 第二轮：只拆性格开关

新增测试：

- `TryMatchRequestedNature = false`
- `MatchRequestedBuild = true`
- 结果不再要求请求性格
- 结果仍应合法

目标：

- 先把“搜索约束维度拆分”做通

### 第三轮：只拆 EV 开关

新增测试：

- `MatchRequestedEVs = false`
- 性格匹配仍可开启
- 结果合法
- 请求 EV 不再落值

目标：

- 把“后处理层开关”独立落地

### 第四轮：加入严格受限 IV 策略

新增测试：

- 使用一个 Gen 3/4 相关性明显的集合
- `ConstrainedIVStrategy = StrictRequestedIVs`
- 行为与当前严格模式一致

目标：

- 先锁住兼容路径

### 第五轮：加入“尽可能高个体”策略

新增测试：

- 同一个 Gen 3/4 相关性受限样例
- `TryMatchRequestedNature = true`
- `ConstrainedIVStrategy = PreferHighestLegalIVs`
- 结果合法
- 结果性格保持请求性格
- 天然 IV 总和高于严格模式或高于一个约定下限

目标：

- 证明新策略真的创造了用户价值

### 第六轮：保留竞争低 IV 的策略

新增测试：

- 模板显式请求 `0 Atk` 或 `0 Spe`
- 使用 `PreferHighestLegalIVsPreserveCompetitiveZeroes`
- 结果仍合法
- 被保留的低 IV 继续成立

目标：

- 避免“尽可能高”误伤 Trick Room、Foul Play、Hidden Power 等对战意图

## 12. 推荐测试文件

建议新增或扩展：

- `AutoModTests/RequestedBuildMatchingSettingsTests.cs`

如测试体量明显变大，再拆成：

- `AutoModTests/RequestedNatureSettingsTests.cs`
- `AutoModTests/RequestedEVSettingsTests.cs`
- `AutoModTests/CorrelationConstrainedIVStrategyTests.cs`

测试尽量继续走：

- `sav.GetLegalFromSet(...)`

不建议把主要验证建立在私有 helper 上，否则后续重构会很容易把测试一起绑死。

## 13. 最终建议

如果从“投入最小、收益最大、风险最可控”的角度选一版方案，我建议这样定稿：

1. 保留现有 `MatchRequestedBuild` 作为兼容总开关
2. 新增 `TryMatchRequestedNature`
3. 新增 `MatchRequestedEVs`
4. 新增枚举型 `ConstrainedIVStrategy`
5. 本轮不拆 `Moves`
6. “尽可能高个体”统一定义为 **最大合法个体方案**
7. 只在新策略激活时，从“第一个合法结果”切换为“候选打分后取最优”

这个方案的优点是：

- 完全贴合仓库当前结构
- 不破坏默认行为
- 正好覆盖你这次点名的三个配置方向
- 后续真要实现时，能自然拆成几轮 TDD 迭代
