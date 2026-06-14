# Wigglytuff 导入诊断记录

日期：2026-06-13

## 原始请求

```text
Wigglytuff (F)
Shiny: Yes
Ball: Dream Ball
Language: ChineseT
IVs: 21 HP / 0 Atk / 13 Def / 14 SpA / 6 SpD / 27 Spe
Brave Nature
.MetDate=20251225
.RibbonMarkJoyful=true
.HeightScalar=0
.WeightScalar=0
.Moves=$suggest
```

## 诊断环境

- 目标游戏：`GameVersion.SW`
- 版本优先策略：`GameVersionPriorityType.NativeOnly`
- `MatchRequestedBuild = true`
- `ForceSpecifiedBall = true`
- `SetMatchingBalls = true`
- `UseTrainerData = true`
- 复现测试：`AutoModTests/WigglytuffDiagnosticTests.cs`

## 复现结果

### 原始请求

- 状态：`Failed`
- 当时旧版 `SetAnalysis(...)` 返回：
  - `没有可用的匹配遭遇：已耗尽 0/84 个可能的遭遇。`
- 实际合法性结果：
  - `Encounter: Wild Encounter (SH)`
  - `Invalid: PID+ correlation does not match what was expected for the Encounter's type.`

说明：
- 当前 `SetAnalysis(...)` 给出的“耗尽 0/84”提示不够直观，不能直接指出真正冲突字段。
- 真实失败表现是：ALM 最后落到了一个不合法的野外遭遇结果上，PID 关联不成立。

## 逐项去约束诊断

| 变体 | 修改项 | 结果 | 遭遇类型 | 结论 |
| --- | --- | --- | --- | --- |
| `without_mark` | 去掉 `.RibbonMarkJoyful=true` | `Regenerated` | `Egg` | 合法 |
| `without_ball` | 去掉 `Ball: Dream Ball` | `Failed` | `Wild Encounter (SH)` | 仍非法 |
| `without_size` | 去掉 `.HeightScalar=0` 和 `.WeightScalar=0` | `Regenerated` | `Static Encounter` | 合法 |
| `without_metdate` | 去掉 `.MetDate=20251225` | `Failed` | `Wild Encounter (SH)` | 仍非法 |
| `without_shiny` | 去掉 `Shiny: Yes` | `Failed` | `Wild Encounter (SH)` | 仍非法 |
| `mark_and_ball_removed` | 去掉 `Joyful Mark` 与 `Dream Ball` | `Regenerated` | `Egg` | 合法 |

## 结论

这只 `Wigglytuff` 的核心冲突不是单独的：

- `Dream Ball`
- `Shiny: Yes`
- `.MetDate=20251225`

而是 **`Joyful Mark` 与 `HeightScalar/WeightScalar=0` 的组合约束** 在当前 `SW + NativeOnly` 的原生遭遇池里无法同时成立。

更具体地说：

1. 保留体型约束，去掉 `Joyful Mark`：
   - 可以走 `Egg` 路径，生成合法个体。
2. 保留 `Joyful Mark`，去掉体型约束：
   - 可以走 `Static Encounter` 路径，生成合法个体。
3. 同时要求：
   - `Joyful Mark`
   - `.HeightScalar=0`
   - `.WeightScalar=0`
   - 以及其余原始约束
   - 当前源码下无法找到合法原生遭遇组合。

## 可操作建议

如果你想优先保留外观与个体值：

- 删除 `.RibbonMarkJoyful=true`
- 保留 `Dream Ball`、闪光、日期、体型约束

如果你想优先保留 `Joyful Mark`：

- 删除 `.HeightScalar=0`
- 删除 `.WeightScalar=0`

## 后续实现状态

- 2026-06-13 已继续改进 `SetAnalysis(...)`。
- 当前会优先输出“标记约束与体型约束可能无法同时满足”这类主结论，而不再把“遭遇耗尽”作为首要提示。
- 同时补充了更细的排查详情：
  - 当前分析路径剩余的候选遭遇数
  - 最终非法结果的首条合法性原因
  - 去掉哪一组批量约束后可以重新生成合法个体
- 对合法性报告的原因提取也补了中英文兼容，避免只识别 `Invalid:` 而漏掉 `非法：...` 这类前缀。
