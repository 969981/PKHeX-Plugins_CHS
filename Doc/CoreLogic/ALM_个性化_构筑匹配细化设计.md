# ALM 个性化构筑匹配细化设计

> 实施状态更新（2026-06-14）
>
> 本文档里的第一阶段已经落地：
> - `MatchRequestedBuild` 继续作为总开关保留
> - `RequestedNatureMatchPolicy` 已实装为 `Ignore / NativeOnly / AllowMintAdjusted`
> - `MatchRequestedEVs` 已实装
> - `ConstrainedIVStrategy` 已实装第一版
> - 已补充对应集成测试，覆盖忽略 EV、仅原生性格、允许薄荷性格，以及旧世代普通遭遇、高相关闪光场景、旧世代配信/特殊蛋场景下的高 IV 候选优化与 `0 Atk / 0 Spe` 保留
>
> 仍处于规划阶段的内容：
> - 更广泛的三四代配信本体与其它特殊来源的高 IV 候选优化

## 0. 下一轮扩面规划（2026-06-14）

这一轮不直接预设“配信本体 / 特殊交换 / 脚本赠送”一定还要补实现，而是先把它们拆成两个验证问题：

1. 旧世代 `Mystery Gift` 本体，是否已经完整走到 `GetLegalFromTemplate(...)` 的通用重采样评分逻辑？
2. 游戏内特殊交换、脚本赠送、Ranch Gift 一类来源，是否虽然进入主循环，但在更靠后的 `SetPINGA(...)` 或遭遇专用逻辑里被单独短路，从而形成另一类“尚未真正受控”的路径？

### 0.1 当前静态结论

从 `APILegality.GetLegalFromTemplate(...)` 当前实现可以先得到两个重要结论：

- 普通遭遇、旧世代配信本体、旧世代特殊交换，默认都会先进入同一个 `encounters` 枚举与合法性主循环。
- 当前“是否启用高 IV 取优”的入口判断仍然很宽：
  - `MatchRequestedBuild == true`
  - `RequestedNatureMatchPolicy != Ignore`
  - `ConstrainedIVStrategy != StrictRequestedIVs`
  - `enc.Generation is 3 or 4 or 5`

这意味着：

- 旧世代 `Mystery Gift` 本体理论上已经在覆盖面之内。
- 旧世代特殊交换 / 脚本赠送也理论上已经会触发“多次候选 + 评分取优”。

但“理论进入主循环”不等于“最终真的受同一策略控制”，因为后续还有遭遇专用分支。

### 0.2 旧世代 Mystery Gift 本体的静态分析

`Mystery Gift` 本体当前至少有两层特殊行为：

1. `HandleEggEncounters(...)`
   - 只处理“以蛋分发的 Mystery Gift”。
   - 这部分已经在上一轮通过 `GenerateEgg(...)` 扩面覆盖。
2. `SetPINGA(...)`
   - 当 `enc is MysteryGift` 且不是 `Manaphy` 时，会先把配信卡自身要求的固定 IV 写回到 `pk`。
   - 之后如果不是 Gen3/4，会直接返回。
   - 如果是 Gen3/4，则仍会继续进入后续 PID/IV 相关路径。

因此，旧世代 `Mystery Gift` 本体最需要确认的是：

- 在“先应用礼物自身 IV 约束”之后，Gen3/4 事件是否仍然会被通用重采样明显拉高。

### 0.3 2026-06-14 手工探针结果：旧世代 Mystery Gift 本体

为了避免下一轮 tracer bullet 选型踩空，已对若干明确的旧世代配信本体做过一次手工抽样。方法是：

- 强制 `EncounterMovesetGenerator.PriorityList = [EncounterTypeGroup.Mystery]`
- 保持 `MatchRequestedBuild = true`
- 保持 `RequestedNatureMatchPolicy = NativeOnly`
- 比较 `StrictRequestedIVs` 与 `PreferHighestLegalIVs`

样本结果如下（8 次平均 IV 总和）：

| 样本 | 严格策略 | 高 IV 策略 |
| --- | ---: | ---: |
| Aura Mew | 99.00 | 135.50 |
| WISHMKR Jirachi | 83.62 | 133.50 |
| 10ANNIV Charizard | 85.50 | 130.88 |
| 10ANNIV Raikou | 83.25 | 142.12 |
| ROCKS Metang | 90.50 | 136.38 |

这组结果说明：

- 旧世代 `Mystery Gift` 本体当前**大概率已经被通用重采样完整覆盖**。
- 下一轮最合适的 tracer bullet 不是“为了发现 bug 而盲选”，而是“补一个自动化测试，把这件已经发生的事固定下来，防止未来回退”。

### 0.4 下一轮推荐的 Mystery Gift tracer bullet

推荐优先补：

- `WISHMKR Jirachi`

原因：

- 来源语义最明确，几乎不会和普通野生 / 定点来源混淆。
- 样本中严格策略与高 IV 策略差距足够大，测试信号强。
- 它属于典型的旧世代配信本体，正好能验证“旧世代 Mystery Gift 本体已被主循环重采样覆盖”这一判断。

备选：

- `Aura Mew`
- `10ANNIV Raikou`

### 0.5 特殊交换 / 脚本赠送的静态分析

对这类来源，关键不是“有没有经过 `GetLegalFromTemplate(...)`”，而是“进入主循环后，IV 是否又被专用逻辑重新接管”。

当前代码中，`SetPINGA(...)` 存在这段重要分支：

- `EncounterTrade3`
- `EncounterTrade4PID`
- `EncounterTrade4RanchGift`

它们会调用：

- `pk.SetEncounterTradeIVs()`

而 `SetEncounterTradeIVs()` 当前实现是：

- `pk.SetRandomIVs(minFlawless: 3);`

然后直接 `return`。

这意味着：

- 这些特殊交换 / 脚本赠送虽然仍在主循环里被多次尝试，
- 但它们的 IV 生成方式并不是普通旧世代遭遇那套，
- 而是“遭遇交易专用的随机 3V 下限逻辑”。

所以它们后续要回答的问题并不是：

- “有没有进入通用重采样？”

而是：

- “这个专用 trade IV 逻辑与当前的候选评分组合后，是否已经足够、是否稳定、是否仍有来源被固定模板短路掉？”

### 0.6 特殊交换 / 脚本赠送下一轮应如何选 tracer bullet

这里不建议直接用“物种名 + 等级 + 性格”的极简 Showdown 文本当 tracer bullet。

原因是 2026-06-14 的一次手工探针已经说明：

- 对 `EncounterTypeGroup.Trade` 强制优先后，
- 像 `Plusle / Abra / Onix / Eevee` 这种“只写物种”的测试文本，很多会直接落到 `Failed`，
- 这类失败更像是“测试文本没精确命中具体交换模板”，而不是“高 IV 策略有无生效”的有效信号。

因此下一轮更合理的做法是：

1. 直接从遭遇表抄一条完整的交换 / 赠送模板做测试输入。
2. 把版本、等级、必要招式、必要形态、必要球种一起写死。
3. 先确认该来源能稳定 `Regenerated`。
4. 再比较 `StrictRequestedIVs` 与 `PreferHighestLegalIVs` 的结果差。

推荐优先候选：

- `TradeGift_HGSS` 里的 `Webster's Spearow`
- `TradeGift_HGSS` 里的 `Kirk's Shuckle`
- `TradeGift_DPPtIngame` 里的 `Abra`
- `RanchGifts` 里带完整招式签名的 `Eevee / Pachirisu / Buneary`

### 0.7 下一轮实施顺序建议

建议按下面顺序推进，而不是并行乱扩：

1. 先补一个旧世代 `Mystery Gift` 本体自动化 tracer bullet。
   - 目标：把“旧世代配信本体已被通用重采样覆盖”固化成测试事实。
2. 再补一个“特殊交换 / 脚本赠送”可稳定再生的 tracer bullet。
   - 目标：确认这类来源是否仍能从现有评分中获益，还是被 trade 专用逻辑完全主导。
3. 最后才决定是否需要新增更细的 encounter 分类判断。
   - 只有在测试证明现有路径不够时，才值得继续改实现。

## 1. 背景

当前仓库已经有一个总开关 `MatchRequestedBuild`，并且实现与测试都已存在：

- `AutoLegalityMod/PluginSettings.cs`
- `AutoLegalityMod/GUI/ShowdownSetLoader.cs`
- `PKHeX.Core.AutoMod/AutoMod/APILegality.cs`
- `AutoModTests/RequestedBuildMatchingSettingsTests.cs`

它的现有语义是：同时决定是否严格匹配请求的个体值、性格、努力值与招式。

这次需求不是再补一个总开关，而是把“请求构筑匹配”继续细化成更可控的个性化策略。结合这轮补充需求，建议把诉求拆成四块：

1. 尝试匹配请求性格
2. 在支持能力修正的版本里，允许“薄荷性格匹配”
3. 尝试匹配请求努力值
4. 对三代、四代等相关性受限遭遇，在开启性格匹配时提供“尽可能高个体”的可配置策略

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

同时，这轮需求把“性格匹配”进一步拆成了两个层次：

- **原生性格匹配**：`Nature` 本身命中请求性格
- **薄荷性格匹配**：若目标格式支持 `StatNature`，允许 `Nature` 保持合法原值，但 `StatNature` 命中请求性格

这两个概念不宜继续混用成同一个布尔开关。

### 2.3 EV 与遭遇搜索不是同一层问题

现有实现里：

- `Nature / IV / Moves` 会影响遭遇搜索、PID/IV 处理或后续合法性
- `EV` 主要是成功生成后的后处理赋值

因此把“性格匹配”和“EV 匹配”拆开是合理的：

- 前者属于“搜索与合法路径约束”
- 后者属于“生成后的应用策略”

更进一步地说，“薄荷性格匹配”和 EV 之间还存在一个明确的优先级问题：

- 若原生性格不可合法命中，但目标格式支持 `StatNature`
- 那么应该先尝试保住“性格效果”
- 只有当“原生性格”和“薄荷性格”都无法稳定满足时，才退回到“只匹配 EV”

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
2. 明确区分“原生性格匹配”和“薄荷性格匹配”
3. 明确性格匹配与 EV 匹配的优先级与回退顺序
4. 给相关性受限遭遇增加一个“高 IV 策略”配置
5. 只细化这次用户明确要的维度，不一次性把所有构筑字段都拆成独立开关
6. 让测试仍然能通过 `sav.GetLegalFromSet(...)` 这类公共接口验证

## 4. 需求拆分建议

建议把这次需求拆成四个可实施子项，而不是一次性做一个“大而全”的请求构筑重构。

### 4.1 子项 A：重构设置语义

目标：

- 把“是否匹配性格”从单一布尔，升级成可表达原生性格与薄荷性格差异的策略
- 保留 `MatchRequestedBuild` 兼容现有用户与测试

交付物：

- 设置模型
- 资源文案
- 术语对齐

### 4.2 子项 B：确定性格与 EV 的优先级链

目标：

- 定死“性格优先还是 EV 优先”
- 定死“原生性格失败后是否先尝试薄荷性格”

推荐结论：

1. 合法性
2. 原生性格匹配
3. 薄荷性格匹配
4. EV 匹配
5. 相关性受限遭遇下的 IV 优化

说明：

- 这里的 IV 优化只针对“天然 IV 如何选更好”
- EV 仍是后处理应用，不应反过来主导遭遇搜索

### 4.3 子项 C：版本能力边界

目标：

- 明确哪些目标格式允许“薄荷性格匹配”

推荐结论：

- 从当前代码能力出发，以“最终目标格式可写 `StatNature`”作为支持边界
- 文档层可直接举例：`SWSH / BDSP / PLA / SV`
- 实现层建议统一封装为 `SupportsMintAdjustedNature(pk)` 或等价能力判定，而不是在业务逻辑里散落 `if (Format >= 8)`

### 4.4 子项 D：相关性受限遭遇的高 IV 策略

目标：

- 在“性格决策已经完成”后，再决定受限遭遇里的 IV 是严格保留，还是尽可能高

推荐结论：

- 先完成性格策略与 EV 回退
- 再叠加“最大合法个体方案”

这样实现风险最低，也更容易测试。

## 5. 本次建议新增的设置

## 5.1 保留现有总开关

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

## 5.2 用枚举替代 `TryMatchRequestedNature`

这轮补充需求后，单一布尔 `TryMatchRequestedNature` 已经不够表达语义。

更推荐直接设计成枚举：

```csharp
public enum RequestedNatureMatchPolicy
{
    Ignore = 0,
    NativeOnly = 1,
    AllowMintAdjusted = 2,
}
```

建议属性：

- `public RequestedNatureMatchPolicy RequestedNatureMatchPolicy { get; set; } = RequestedNatureMatchPolicy.AllowMintAdjusted;`

已实施说明：

- 为了保持此前现代世代对 `StatNature` 的默认兼容行为不回退，当前实现默认值采用 `AllowMintAdjusted`
- `NativeOnly` 仍保留，作为更严格的原生性格模式

建议中文说明：

- `控制请求性格的匹配方式：忽略、仅匹配原生性格，或在支持能力修正的版本中允许薄荷性格匹配。`

建议行为：

- `MatchRequestedBuild == false` 时忽略本项
- `Ignore`：
  - 生成入口把 `Nature` 视为 `Nature.Random`
  - 不再为请求性格保留额外候选优先级
- `NativeOnly`：
  - 保留当前“尽量命中请求性格”的路径
  - 若命不中，则继续生成，但不使用 `StatNature` 兜底
- `AllowMintAdjusted`：
  - 先尝试原生性格匹配
  - 若原生性格无法稳定满足，且目标格式支持 `StatNature`
  - 则允许进入薄荷性格匹配路径
  - 若连薄荷性格匹配也不成立，再退回 EV 匹配/合法个体优先路径

这样设计比布尔更贴近这轮真实需求，也更能覆盖 `SWSH` 等现代版本场景。

## 5.3 保留 `MatchRequestedEVs`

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

### EV 的优先级定义

建议明确规定：

- `MatchRequestedEVs` 不参与“性格 vs EV”抢优先级
- 它只决定在性格策略完成后，是否继续落请求 EV

也就是说：

1. 先决定是否命中原生性格
2. 再决定是否命中薄荷性格
3. 若都失败，仍可单独保留 EV 匹配
4. 若 `MatchRequestedEVs == false`，则不管性格结果如何都不落请求 EV

这是最符合当前代码层次的做法。

## 5.4 新增 `ConstrainedIVStrategy`

当前状态：

- 本项已实施第一版
- 当前默认值仍为 `StrictRequestedIVs`，保持旧行为兼容
- `PreferHighestLegalIVs` 已接入设置层与核心逻辑
- 当前已覆盖旧世代普通遭遇，以及旧世代高相关闪光场景：当开启请求性格匹配时，不再在第一个合法候选处提前返回，而是会继续抽样并优先保留天然 IV 更高的合法结果
- `PreferHighestLegalIVsPreserveCompetitiveZeroes` 已完成第一版，当前会在已覆盖的旧世代场景里优先保留显式请求的 `0 Atk / 0 Spe`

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
- `RequestedNatureMatchPolicy != Ignore`
- 当前遭遇属于相关性受限遭遇

原因是这项策略的核心价值恰好在于：

- “先尽量保住请求性格”
- “再在合法空间内挑高 IV”

如果连性格都不想匹配，那这项策略的意义会明显下降。

## 6. 性格与 EV 的优先级建议

这部分是这轮需求新增的核心决策，建议在规划里明确写死，而不是让用户再面对一个“性格优先 / EV 优先”的额外开关。

### 6.1 推荐固定优先级

推荐顺序：

1. **合法性优先**
2. **原生性格匹配优先**
3. **薄荷性格匹配次优先**
4. **EV 匹配再次之**
5. **相关性受限遭遇下的高 IV 优化最后处理**

原因：

- 性格会影响遭遇搜索与合法路径
- 薄荷性格匹配虽然不要求原生性格命中，但仍比 EV 更贴近用户的“对战定位”意图
- EV 是后处理值，最适合做回退保留
- IV 优化是锦上添花，不应反过来压过性格与 EV

### 6.2 推荐回退链

当 `RequestedNatureMatchPolicy = AllowMintAdjusted` 且 `MatchRequestedEVs = true` 时，推荐回退链如下：

1. 先尝试 **原生性格匹配 + EV 匹配**
2. 若原生性格不可稳定合法命中，则尝试 **薄荷性格匹配 + EV 匹配**
3. 若薄荷性格匹配也不可行，则尝试 **忽略性格，仅保留 EV 匹配**
4. 若 EV 也应放弃，最后才进入当前 relaxed 行为

这正好对应你的补充要求：

- “只要修正性格匹配也可以设置”
- “如果没有那个合法的性格的话，就按照 EV 来匹配”

### 6.3 不建议额外暴露“EV 优先 / 性格优先”开关

虽然理论上可以把优先级再做成枚举，但这轮不建议。

原因：

- 会显著增加组合数量
- 让测试矩阵快速膨胀
- 现有代码结构天然更适合“性格先决、EV 后应用”

所以本轮最稳的产品决策是：

- **优先级固定，不再暴露额外优先级开关**

## 7. 为什么建议用枚举，不建议只做一个布尔值

用户口头需求看起来像一个布尔问题：“要不要尽可能高个体”。

但真正落地时，至少已经存在两种不同语义：

1. 严格保留请求 IV，失败就失败
2. 放弃请求 IV，改成“尽可能高”

而从对战体验看，还天然存在第三种合理变体：

3. 尽可能高，但保留明确表达竞争意图的低 IV 请求，例如 `0 Atk`、`0 Spe`

所以更稳的做法是一次设计成枚举。

这不会增加太多实现复杂度，却能避免布尔开关后续继续膨胀成二次重构。

## 8. 详细行为矩阵

| 总开关 | 性格策略 | 匹配EV | 受限IV策略 | 建议行为 |
| --- | --- | --- | --- | --- |
| `false` | 忽略 | 忽略 | 忽略 | 保持当前 relaxed 行为，优先生成合法个体 |
| `true` | `NativeOnly` | `true` | `StrictRequestedIVs` | 基本等同当前严格模式 |
| `true` | `AllowMintAdjusted` | `true` | `StrictRequestedIVs` | 先尝试原生性格；失败后允许薄荷性格；仍保留请求 EV |
| `true` | `AllowMintAdjusted` | `true` | `PreferHighestLegalIVs` | 先保住性格效果，再在受限遭遇里挑更高天然 IV |
| `true` | `AllowMintAdjusted` | `true` | `PreferHighestLegalIVsPreserveCompetitiveZeroes` | 同上，但保留 `0 Atk / 0 Spe` 等竞争性低 IV |
| `true` | `NativeOnly` 或 `AllowMintAdjusted` | `false` | 任意 | 性格按策略处理；成功生成后不写请求 EV |
| `true` | `Ignore` | `true` | 任意 | 不把性格当约束；成功生成后仍可写请求 EV |

额外说明：

- 本轮不拆 `Moves`，仍由 `MatchRequestedBuild` 统一控制
- 这样能满足这次需求，又不把 UI 一次性拆得过细

## 9. 支持薄荷性格匹配的版本边界

用户点名了 `SWSH`，但规划里不建议把它写成单一游戏特判。

更合适的规则是：

- **当最终目标格式支持能力性格修正时，才允许薄荷性格匹配**

从当前仓库代码看，最自然的实现边界是：

- 以 `StatNature` 可用为准
- 当前可先按 `pk.Format >= 8` 建模

文档中的用户语言可以写成：

- `SWSH / BDSP / PLA / SV 等支持能力性格修正的版本`

而实现语言建议写成：

- `SupportsMintAdjustedNature`

这样以后即使支持边界微调，也不用重写整个设置语义。

## 10. 相关性受限遭遇的判定建议

更合适的定义是：

- **凡是请求性格、请求 IV 与合法来源的相关性规则会互相牵制的遭遇，都属于相关性受限遭遇**

但本轮实现上可以先采用“保守识别”：

1. 先覆盖现有代码里已经明确特殊处理的 Gen 3/4 路径
2. 再允许未来把范围扩展到其他带强相关性的来源

原因：

- 用户痛点主要来自三代、四代
- 但仓库语义应避免把问题永久钉死在“老世代专属特例”

## 11. “尽可能高个体”应如何定义

这个词必须先收紧，否则后面实现一定会变成歧义源。

本设计建议：

- “尽可能高个体”统一指 **最大合法个体方案**

也就是：

1. 不破坏该遭遇的相关性规则
2. 优先保住请求性格
3. 在此基础上，让天然 IV 尽可能高
4. 若选择带保留竞争低 IV 的策略，则把显式 `0 Atk / 0 Spe` 视作更高优先级约束

### 11.1 推荐评分顺序

如果选择“尽可能高”策略，建议用统一打分，而不是“生成到第一个合法就返回”：

1. 是否满足原生性格匹配
2. 是否满足薄荷性格匹配
3. 是否满足请求 EV
4. 是否满足需要保留的竞争低 IV 约束
5. 天然 `31` 的数量
6. 天然 IV 总和
7. 若仍相同，再按 `HP / Atk / Def / SpA / SpD / Spe` 字典序稳定决策

这样“尽可能高”就不是模糊话术，而是可复现的规则。

## 12. 推荐代码落点

## 12.1 设置层

建议修改：

- `AutoLegalityMod/PluginSettings.cs`
- `AutoLegalityMod/app.config`
- `AutoLegalityMod/Resources/text/almlang_*.txt`

新增的 UI 项建议仍放在：

- `Customization / 个性化`

推荐顺序：

1. `MatchRequestedBuild`
2. `RequestedNatureMatchPolicy`
3. `MatchRequestedEVs`
4. `ConstrainedIVStrategy`

## 12.2 设置注入层

建议修改：

- `AutoLegalityMod/GUI/ShowdownSetLoader.cs`

把新增设置同步到 `APILegality`。

如果不想继续新增很多散装静态字段，建议在核心层引入一个小型选项对象，例如：

```csharp
internal sealed record RequestedBuildOptions(
    bool Enabled,
    RequestedNatureMatchPolicy NaturePolicy,
    bool MatchEVs,
    CorrelationConstrainedIVStrategy ConstrainedIVStrategy);
```

UI 与配置层仍保持独立字段，核心层再把它们组装起来。

## 12.3 核心逻辑层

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

同时建议补一个明确的性格能力判断层：

4. **性格效果层**
   - 当 `NaturePolicy = AllowMintAdjusted` 且目标格式支持时
   - 允许把“请求性格”拆成：
     - 原生性格是否命中
     - `StatNature` 是否命中
   - 候选排序时应优先“原生性格命中”，其次“薄荷性格命中”

## 12.4 候选选择层

当前 `APILegality` 的主循环是：

- 遍历遭遇
- 一旦得到第一个合法结果就返回

如果引入“薄荷性格匹配”或“尽可能高个体”策略，建议只在这些策略激活时切换为：

- 保留若干合法候选
- 对候选打分
- 返回得分最高者

这一步不要全局改成“总是搜最优”，否则会平白增加耗时。

## 13. 为什么不建议这次把 Move 也拆掉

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

## 14. TDD 落地建议

这次如果后续要实装，建议继续坚持纵向切片，不要一次把三四个开关全写完。

### 第一轮：保持默认行为不变

当前状态：已完成

新增或调整集成测试，断言默认配置下：

- 现有 `RequestedBuildMatchingSettingsTests` 继续通过
- 新增设置的默认值不会改变老行为

目标：

- 先拿到“可重构但不改行为”的安全网

### 第二轮：先把性格策略从布尔改成枚举

当前状态：已完成

新增测试：

- `RequestedNatureMatchPolicy = Ignore`
- `MatchRequestedBuild = true`
- 结果不再要求请求性格
- 结果仍应合法

目标：

- 先把“搜索约束维度拆分”做通

### 第三轮：加入薄荷性格匹配

当前状态：已完成

新增测试：

- 目标格式选择支持 `StatNature` 的版本，例如 `SWSH`
- `RequestedNatureMatchPolicy = AllowMintAdjusted`
- 构造一个原生性格难以稳定命中，但薄荷性格应可命中的样例
- 断言：
  - 最终个体合法
  - 原生 `Nature` 可不同
  - `StatNature` 命中请求性格

目标：

- 证明“修正性格匹配”不是口头概念，而是真有一条可验证的策略路径

### 第四轮：只拆 EV 开关

当前状态：已完成

新增测试：

- `MatchRequestedEVs = false`
- 性格策略仍可开启
- 结果合法
- 请求 EV 不再落值

目标：

- 把“后处理层开关”独立落地

### 第五轮：验证“性格失败后保 EV”

当前状态：部分完成

- 目前已经把“性格策略”和“EV 写入”拆开
- 但“原生性格失败、薄荷性格也失败后仍保 EV”的专项样例，还需要后续补一个更稳定的测试素材

新增测试：

- `RequestedNatureMatchPolicy = AllowMintAdjusted`
- `MatchRequestedEVs = true`
- 构造一个原生性格与薄荷性格都不稳定满足的样例
- 断言：
  - 结果仍合法
  - 不再强求性格命中
  - 请求 EV 仍保留

目标：

- 锁住这轮新增的回退链

### 第六轮：加入严格受限 IV 策略

当前状态：已完成

新增测试：

- 使用一个 Gen 3/4 相关性明显的集合
- `ConstrainedIVStrategy = StrictRequestedIVs`
- 行为与当前严格模式一致

目标：

- 先锁住兼容路径

### 第七轮：加入“尽可能高个体”策略

当前状态：部分完成

新增测试：

- 同一个 Gen 3/4 相关性受限样例
- `RequestedNatureMatchPolicy != Ignore`
- `ConstrainedIVStrategy = PreferHighestLegalIVs`
- 结果合法
- 结果至少保持原生性格或薄荷性格中的有效命中
- 天然 IV 总和高于严格模式或高于一个约定下限

目标：

- 证明新策略真的创造了用户价值
- 当前进展：
  - 已覆盖旧世代普通遭遇
  - 已覆盖旧世代高相关闪光样例
  - 配信、蛋与其它特殊来源仍待继续扩面

### 第八轮：保留竞争低 IV 的策略

当前状态：部分完成

新增测试：

- 模板显式请求 `0 Atk` 或 `0 Spe`
- 使用 `PreferHighestLegalIVsPreserveCompetitiveZeroes`
- 结果仍合法
- 被保留的低 IV 继续成立

目标：

- 避免“尽可能高”误伤 Trick Room、Foul Play、Hidden Power 等对战意图

## 15. 推荐测试文件

建议新增或扩展：

- `AutoModTests/RequestedBuildMatchingSettingsTests.cs`

如测试体量明显变大，再拆成：

- `AutoModTests/RequestedNaturePolicyTests.cs`
- `AutoModTests/RequestedEVSettingsTests.cs`
- `AutoModTests/MintAdjustedNatureTests.cs`
- `AutoModTests/CorrelationConstrainedIVStrategyTests.cs`

测试尽量继续走：

- `sav.GetLegalFromSet(...)`

不建议把主要验证建立在私有 helper 上，否则后续重构会很容易把测试一起绑死。

## 16. 最终建议

如果从“投入最小、收益最大、风险最可控”的角度选一版方案，我建议这样定稿：

1. 保留现有 `MatchRequestedBuild` 作为兼容总开关
2. 用 `RequestedNatureMatchPolicy` 取代布尔型的性格匹配设想
3. 将“修正性格匹配”正式定义为**薄荷性格匹配**
4. 保留 `MatchRequestedEVs`，并规定其排在性格策略之后
5. 保留枚举型 `ConstrainedIVStrategy`
6. 本轮不拆 `Moves`
7. “尽可能高个体”统一定义为 **最大合法个体方案**
8. 只在薄荷性格匹配或高 IV 优化激活时，从“第一个合法结果”切换为“候选打分后取最优”

这个方案的优点是：

- 完全贴合仓库当前结构
- 不破坏默认行为
- 正好覆盖你这次点名的“性格优先级 / EV 回退 / SWSH 等版本的修正性格匹配 / 受限遭遇高 IV”
- 后续真要实现时，能自然拆成几轮 TDD 迭代
