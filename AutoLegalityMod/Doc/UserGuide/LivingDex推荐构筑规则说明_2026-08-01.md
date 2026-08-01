# Living Dex 推荐构筑规则说明

- 日期：2026-08-01
- 适用功能：`自动合法插件 -> 梦想佳小工具 -> 全图鉴生成`
- 规则实现：`PKHeX.Core.AutoMod/Enhancements/LivingDexRecommendedBuild.cs`
- 应用实现：`PKHeX.Core.AutoMod/Enhancements/ModLogic.cs`

## 一、推荐构筑是什么

推荐构筑不是从 Smogon、对战网站或外部数据库读取的配装，也不是随机生成。当前实现是一个基于宝可梦种族值的固定启发式规则：

1. 读取当前物种/形态的 `PersonalInfo` 种族值。
2. 按固定顺序判断它更接近坦克、空间打手、混合打手、物攻手或特攻手。
3. 为命中的类型选择固定性格、努力值和个体值模板。
4. 将模板追加到内部 Showdown 文本，再交给 PKHeX 合法化引擎生成。

因此，同一游戏版本下，同一物种/形态通常会得到同一类推荐；不同形态如果种族值不同，会按该形态自己的种族值重新判断。

## 二、设置开关及生效条件

插件设置中的 Living Dex 选项如下：

| 设置 | 默认值 | 作用 |
| --- | --- | --- |
| `UseRecommendedBattleBuild` | `true` | 推荐构筑总开关 |
| `UseRecommendedBattleNature` | `true` | 是否追加推荐性格 |
| `UseRecommendedBattleIVs` | `true` | 是否追加推荐个体值 |
| `UseRecommendedBattleEVs` | `true` | 是否追加推荐努力值 |
| `UseRecommendedBattleMoves` | `true` | 是否追加推荐招式 |

总开关关闭时，下面四个子开关全部不生效。总开关打开后，子开关可以分别关闭。例如：

- 只想要推荐性格：总开关和 `UseRecommendedBattleNature` 打开，其余子开关关闭。
- 想要性格、IV、EV，但不改招式：关闭 `UseRecommendedBattleMoves`。

插件启动或设置保存时，`ShowdownSetLoader.SetAPILegalitySettings` 会把这些设置映射到 `ModLogic.Config`。插件设置类和核心默认配置都将推荐构筑设为开启；配置文件如果明确保存了 `UseRecommendedBattleBuild: false`，仍然尊重这个显式关闭值。

### 直接调用核心 API 时的注意事项

`LivingDexConfig` 是一个结构体。使用 `new LivingDexConfig()` 时，性格、IV、EV、招式四个子开关会初始化为 `true`；使用 `default(LivingDexConfig)` 时，C# 会得到全为 `false` 的结构体默认值。因此，测试或其他插件直接调用 API 时应显式写出：

```csharp
var config = new LivingDexConfig
{
    UseRecommendedBattleBuild = true,
    UseRecommendedBattleNature = true,
    UseRecommendedBattleIVs = true,
    UseRecommendedBattleEVs = true,
    UseRecommendedBattleMoves = true,
};
```

## 三、按种族值选择推荐类型

判定使用的字段为：

`HP`、`ATK`、`DEF`、`SPA`、`SPD`、`SPE`

所有比较都是源码中的严格比较；例如 `SPE < 60` 不包含速度正好为 60，`DEF > SPD + 15` 不包含刚好相差 15。判定顺序非常重要，先命中的类型立即返回，不会继续判断后面的类型。

### 1. 物理坦克 `PhysicalTank`

```text
DEF > 120 且 DEF > SPD + 15
```

推荐：

- 性格：`Impish`（淘气）
- EV：`252 HP / 252 Def / 4 SpD`
- IV：`31 HP / 31 Atk / 31 Def / 31 SpA / 31 SpD / 31 Spe`

### 2. 特殊坦克 `SpecialTank`

```text
SPD > 120 且 SPD > DEF + 15
```

推荐：

- 性格：`Careful`（慎重）
- EV：`252 HP / 4 Def / 252 SpD`
- IV：全 31

### 3. 速度空间物攻手 `TrickRoomPhysical`

```text
SPE < 60 且 ATK > SPA + 15
```

推荐：

- 性格：`Brave`（勇敢）
- EV：`252 HP / 252 Atk / 4 Def`
- IV：`0 Spe`，其余 31

这里的低速目标是为了适配戏法空间思路，当前规则不会额外判断是否真的拥有空间战术招式。

### 4. 速度空间特攻手 `TrickRoomSpecial`

```text
SPE < 60 且 SPA > ATK + 15
```

推荐：

- 性格：`Quiet`（冷静）
- EV：`252 HP / 252 SpA / 4 SpD`
- IV：`0 Atk / 0 Spe`，其余 31

### 5. 混合攻击手 `MixedSweeper`

```text
ATK > 90 且 SPA > 90 且 |ATK - SPA| <= 10
```

推荐：

- 性格：`Hasty`（急躁）
- EV：`128 Atk / 252 SpA / 128 Spe`
- IV：全 31

### 6. 物理攻击手 `PhysicalSweeper`

```text
ATK > SPA + 15 且 (SPE >= 70 或 ATK > 100)
```

推荐：

- 性格：`Jolly`（爽朗）
- EV：`252 Atk / 4 SpD / 252 Spe`
- IV：全 31

### 7. 特殊攻击手 `SpecialSweeper`

```text
SPA > ATK + 15 且 (SPE >= 70 或 SPA > 100)
```

推荐：

- 性格：`Timid`（胆小）
- EV：`252 SpA / 4 SpD / 252 Spe`
- IV：`0 Atk`，其余 31

### 8. 平衡型 `Balanced`

如果前面的条件都没有命中，但满足下面的体质条件：

```text
HP > 80 或 DEF > 80 或 SPD > 80
```

程序会再次判断：

- `DEF > SPD + 15`：物理坦克
- `SPD > DEF + 15`：特殊坦克
- 否则：平衡型

如果连体质条件也不满足，最终仍然使用平衡型。

推荐：

- 性格：`Serious`（认真）
- EV：`252 HP / 128 Def / 128 Spe`
- IV：全 31

## 四、规则命中示例

以下示例使用对应物种的当前种族值，实际形态会以该形态的 `PersonalInfo` 为准。

### Blastoise 水箭龟

种族值大致为：

```text
HP 79 / Atk 83 / Def 100 / SpA 85 / SpD 105 / Spe 78
```

它不满足特攻手、物攻手或坦克的差值条件，最后进入平衡型：

```text
Serious Nature
252 HP / 128 Def / 128 Spe
```

所以水箭龟当前规则推荐的是中性性格 `Serious`，不是 `Modest` 或 `Calm`。这属于规则计算结果，不是随机性格。

### Blissey 吉利蛋

特殊防御超过 120 且明显高于物防，命中特殊坦克：

```text
Careful Nature
252 HP / 4 Def / 252 SpD
```

### Mewtwo 超梦

特攻明显高于物攻且速度足够高，命中特攻手：

```text
Timid Nature
252 SpA / 4 SpD / 252 Spe
```

### Snorlax 卡比兽

速度低于 60 且物攻明显高于特攻，命中速度空间物攻手：

```text
Brave Nature
252 HP / 252 Atk / 4 Def
0 Spe IV
```

## 五、推荐数据如何写入生成模板

生成每一个物种/形态时，程序会先创建基础 Showdown 行，再按开关追加：

```text
<Species>
EVs: ...
IVs: ...
<Nature> Nature
- <推荐招式 1>
- <推荐招式 2>
...
```

之后通过 `RegenTemplate` 解析，并交给 PKHeX 合法化流程：

1. `template.ApplySetDetails(set)` 将请求字段放入模板。
2. 合法化引擎根据遭遇、版本、PID/IV 相关性、语言、闪光和其他限制寻找合法来源。
3. 合法个体生成后，再进行训练家、语言、球、缎带、战斗版本等全局处理。
4. 只有通过 `LegalityAnalysis` 的结果才会进入盒子。

推荐性格、IV、EV 不是只显示在日志里的提示，而是会进入合法化模板；但它们必须同时满足目标版本和遭遇的合法性约束。

## 六、推荐招式是怎么来的

推荐招式不是根据上面的攻击类型直接写死四招。程序调用当前物种/形态的 `GetMoveSet`，由 PKHeX 合法性分析选择当前遭遇可用的建议招式，然后把招式名称追加到 Showdown 文本。

因此：

- 不同版本、形态、遭遇来源可能得到不同招式。
- 等级、进化链、版本可用性和遭遇来源可能导致招式变化。
- 推荐招式的规则与性格/EV 的种族值启发式规则是两套逻辑。

## 七、自定义 Showdown 构筑的优先级

Living Dex 可以通过 `LivingDexCustomShowdownSets` 按物种/形态提供自定义 Showdown 数据。

自定义字段优先于自动推荐：

| 自定义内容 | 自动推荐行为 |
| --- | --- |
| 自定义有性格 | 使用自定义性格，不追加推荐性格 |
| 自定义有 `IVs:` | 使用自定义 IV，不追加推荐 IV |
| 自定义有 `EVs:` | 使用自定义 EV，不追加推荐 EV |
| 自定义有招式行 | 使用自定义招式，不追加推荐招式 |
| 自定义缺少某字段 | 该字段仍可由推荐构筑补齐 |

如果自定义文本本身无法解析，会被跳过，不会作为合法构筑使用。

## 八、合法化失败时的回退规则

当完整构筑无法在当前遭遇中合法生成时，程序会按顺序尝试降低限制：

1. `FullBuild`：性格、IV、EV、招式、道具、特性和版本过滤全部保留。
2. `WithoutMoves`：移除请求招式。
3. `WithoutHeldItem`：移除道具要求。
4. `WithoutAbility`：移除特性要求。
5. `WithoutCompetitiveStats`：移除推荐性格、IV、EV。
6. `WithoutVersionFilters`：放宽版本过滤。

闪光、头目或转移来源还有额外回退：

- 闪光构筑失败时，可能放宽推荐构筑以保留闪光。
- 头目构筑失败时，可能生成非头目但合法的个体。
- 闪光锁定目标可能只能生成非闪光。
- 可转移目标可能改用兼容来源版本。

因此，推荐构筑是“在合法性允许范围内优先满足”的规则，不是无视游戏限制的强制改值。日志中的 `Stage` 可以用来判断最终结果是否经过了回退；如果出现 `WithoutCompetitiveStats`、`ShinyBuildFallback` 或其他放宽阶段，最终性格/IV/EV 可能与推荐模板不同。

ZA 的“闪光 + 头目 + 全形态”快速路径有额外保护：快速合法结果会先补齐并重新验证推荐性格、IV、EV、招式，不能通过合法性分析就继续走严格路径，不会直接返回一个关闭推荐构筑的结果。

## 九、相关全局合法化设置

推荐构筑是否能够严格写入，还受到以下全局设置影响：

| 设置 | 默认值 | 影响 |
| --- | --- | --- |
| `MatchRequestedBuild` | `true` | 是否匹配模板中的性格、IV、招式等构筑字段 |
| `MatchRequestedEVs` | `true` | 是否在合法个体生成后应用请求 EV |
| `RequestedNatureMatchPolicy` | `AllowMintAdjusted` | 请求性格的匹配策略 |
| `ConstrainedIVStrategy` | `StrictRequestedIVs` | 旧世代 PID/IV 相关性下如何处理请求 IV |
| `Timeout` | `15` 秒 | 每个目标的合法化时间限制 |

建议需要严格推荐构筑时保持：

```text
UseRecommendedBattleBuild = true
MatchRequestedBuild = true
MatchRequestedEVs = true
UseRecommendedBattleNature = true
UseRecommendedBattleIVs = true
UseRecommendedBattleEVs = true
UseRecommendedBattleMoves = true
```

## 十、源码和测试依据

核心规则：

- `PKHeX.Core.AutoMod/Enhancements/LivingDexRecommendedBuild.cs`
- `PKHeX.Core.AutoMod/Enhancements/ModLogic.cs` 的 `AddRecommendedBattleBuild`
- `PKHeX.Core.AutoMod/Enhancements/ModLogic.cs` 的 `TryGenerateRequestedPKM`

主要回归测试：

- `AutoModTests/LivingDexRecommendedBuildTests.cs`
- `AutoModTests/LivingDexPerformanceRegressionTests.cs`
- `AutoModTests/LivingDexSettingsMappingTests.cs`

当前测试覆盖了特殊坦克、特攻手、戏法空间 IV、子开关关闭、ZA 闪光/头目/全形态以及推荐构筑合法性。
