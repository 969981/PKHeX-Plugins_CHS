# ALM 个性化属性匹配设置规划

## 1. 背景

本规划针对 `自动合法插件设置 -> 个性化` 下新增一个“匹配请求属性”的设置项。

这里的“请求属性”按当前代码语义，指 ALM 在导入 `ShowdownSet` / `RegenTemplate` 时会主动尝试匹配的以下内容：

- 个体值（IV）
- 性格（Nature）
- 努力值（EV）
- 技能（Moves）

本次规划的目标不是新增一套全新的数值逻辑，而是把“是否严格匹配这些请求属性”从硬编码行为提升为一个可配置项。

## 2. 现状结论

### 2.1 现在其实已经默认会匹配

当前 ALM 生成流程里，这四类属性默认都会参与合法化：

- `ShowdownSetLoader.SetAPILegalitySettings(...)` 把插件设置同步到 `APILegality`
- `ITrainerInfo.GetLegalFromTemplate(...)` 会基于传入的 `IBattleTemplate` 生成合法个体
- `APILegality.ApplySetDetails(...)` 最终调用：
  - `pk.SetALMMoves(set, enc)`
  - `pk.SetEV(set)`
  - `pk.SetHyperTrainingFlags(set, enc, criteria)`
  - `pk.SetPINGA(set, ...)`，其中又会处理性格与 IV

也就是说，当前缺的不是“支持匹配”，而是“允许用户关闭严格匹配”。

### 2.2 这不是 `CustomTools.SmartStat` 那条线

仓库里已经有一套“智能努力值与性格”的箱子批处理能力：

- `AutoLegalityMod/Plugins/CustomTools/CustomTools.SmartStat.cs`
- `AutoModTests/SmartStatTests.cs`

但那条线处理的是“已经存在于盒子中的宝可梦”，属于批量编辑工具。

本次需求更适合挂在：

- `PluginSettings`
- `ShowdownSetLoader.SetAPILegalitySettings(...)`
- `APILegality`

也就是“生成阶段是否严格遵守请求模板”的配置。

## 3. 关键设计问题与推荐答案

### 问题 1：做一个总开关，还是拆成四个开关？

推荐答案：**先做一个总开关。**

建议属性名：

- `MatchRequestedBuild`

建议中文描述：

- `严格匹配请求的个体、性格、努力值与技能；关闭后将放宽这些限制以优先生成合法个体。`

原因：

- 用户当前诉求本身就是一个整体概念，不是四个独立诉求。
- `PropertyGrid` 里“个性化”已经有较多布尔项，继续拆四个开关会让 UI 迅速膨胀。
- 这四项里只有 `EV` 真正属于纯后处理，`IV / 性格 / 技能` 都会影响合法路径选择，拆得太细以后会出现更多组合行为要解释。

后续如果你确认有细粒度需求，再从这个总开关演进成四个子开关更稳。

### 问题 2：这个开关应该作用在哪一层？

推荐答案：**作用在生成入口的“有效模板（effective template）”层，不要只在最后一步跳过赋值。**

不推荐的做法：

- 只在 `ApplySetDetails(...)` 里跳过 `SetALMMoves / SetEV / SetNature / SetIVs`

原因：

- `Moves` 会参与 `GenerateEncounters(...)`
- `Nature / IVs` 会参与 `EncounterCriteria.GetCriteria(...)`、`SetSpecialCriteria(...)`、`PreSetPIDIV(...)`
- 如果只跳过最后赋值，会出现“前面按严格条件筛遭遇，后面却不落这些属性”的割裂行为

推荐做法：

- 在进入 `GetLegalFromTemplate(...)` 前，基于原始 `IBattleTemplate` 构造一个“有效模板”
- 当 `MatchRequestedBuild == false` 时，对有效模板做统一放宽

这样遭遇筛选、PID/IV 处理、最终落值会保持一致。

### 问题 3：关闭这个设置后，四类属性分别怎么放宽？

推荐答案如下：

- `Nature`：设为 `Nature.Random`
- `IVs`：全部改为未指定（建议用 `-1`）
- `Moves`：全部清空（`0,0,0,0`），让 ALM 走建议招式/遭遇默认招式路径
- `EVs`：不按请求模板写入，同时跳过 `EV 总和 > 510` 的约束检查

这里 `EV` 要单独处理，原因是：

- 现有 `ShowdownEdits.SetEV(...)` 对 Gen1/2 有“全 0 视为满 EV”的特殊语义
- 因此不能简单把 `EVs` 改成全 0 再复用现有逻辑

结论：`IV / 性格 / 技能` 适合通过“有效模板放宽”处理，`EV` 适合保留一个独立布尔判断来跳过应用。

### 问题 4：默认值应该是什么？

推荐答案：**默认 `true`。**

原因：

- 这样不会破坏当前行为
- 老用户升级后不会突然发现导入的配招和数值不再被遵守
- 兼容现有测试与既有文档预期

## 4. 推荐实现方案

### 4.1 设置层

新增：

- 文件：`AutoLegalityMod/PluginSettings.cs`
- 分类：`Customization`
- 属性：`public bool MatchRequestedBuild { get; set; } = true;`

同步修改：

- `AutoLegalityMod/app.config`
- `AutoLegalityMod/Resources/text/almlang_*.txt`

说明：

- 需要补 description 与 category 文本
- 中英文资源都应补齐，避免 `PropertyGrid` 出现裸键名

### 4.2 设置注入层

修改：

- `AutoLegalityMod/GUI/ShowdownSetLoader.cs`

在 `SetAPILegalitySettings(...)` 中新增：

- `APILegality.MatchRequestedBuild = settings.MatchRequestedBuild;`

### 4.3 核心逻辑层

修改：

- `PKHeX.Core.AutoMod/AutoMod/APILegality.cs`

建议新增：

- `public static bool MatchRequestedBuild { get; set; } = true;`
- 一个内部辅助方法，例如 `GetEffectiveTemplate(IBattleTemplate set)`

建议逻辑：

1. 若 `MatchRequestedBuild == true`，直接返回原模板。
2. 若为 `false`：
   - 将 `ShowdownSet` / `IBattleTemplate` 转成可修改的 `RegenTemplate`
   - 放宽 `Nature / IVs / Moves`
   - 保留物种、形态、等级、闪光、球种、版本、训练家等非本次目标字段
3. 后续 `GetAllEncounters(...)`、`EncounterCriteria.GetCriteria(...)`、`PreSetPIDIV(...)`、`ApplySetDetails(...)` 全部使用这个有效模板。

同时在以下位置加 `MatchRequestedBuild` 或等价判断：

- `IsEncounterValid(...)` 内的 EV 上限检查
- `ApplySetDetails(...)` 内的 `pk.SetEV(set)` 调用

### 4.4 为什么推荐 `RegenTemplate` 作为中间载体

原因：

- `RegenTemplate` 本身就是当前 ALM 的“可编辑战斗模板”
- `Nature`、`Moves` 可直接重写
- `IVs`、`EVs` 虽然属性本身只读，但数组元素可改
- 它已经被广泛用于 `ShowdownSet` 到合法化流程之间的桥接

这会比在多个私有方法中到处判断 `if (!MatchRequestedBuild)` 更集中、更容易维护。

## 5. TDD 落地建议

按 TDD 方式，建议走“单个行为一条红绿循环”，不要一次性把四类属性和 UI 都堆进去。

### 第一轮：默认值不改变现有行为

新增测试，走公共接口：

- 输入：标准 `ShowdownSet`
- 调用：`sav.GetLegalFromSet(set)`
- 断言：`MatchRequestedBuild = true` 时，现有测试样例的性格/配招/数值行为不变

目的：

- 给这次重构兜底，确保只是“增加可选配置”，不是“改默认逻辑”

### 第二轮：关闭后放宽技能约束

新增测试：

- 构造一个在严格配招下容易失败、但放宽后应能生成合法个体的 `ShowdownSet`
- 断言：
  - `MatchRequestedBuild = true` 时失败或超时
  - `MatchRequestedBuild = false` 时能生成合法个体

这是最能体现设置价值的一轮测试。

### 第三轮：关闭后不再强制请求性格/IV

新增测试：

- 输入包含明确 `Nature` 和特殊 `IVs`（例如 `0 Atk` / `0 Spe`）的集合
- 断言关闭设置后：
  - 生成结果仍合法
  - 结果不必再等于请求的性格或 IV

### 第四轮：关闭后不应用请求 EV

新增测试：

- 输入一个有明确 EV 分配的集合
- 断言关闭设置后：
  - 结果合法
  - 不再严格等于输入 EV

注意这轮要覆盖 Gen8+ 普通格式，避免先被 Gen1/2 的特殊 EV 语义干扰。

## 6. 推荐测试文件

建议新增一个专门测试文件：

- `AutoModTests/RequestedBuildMatchingSettingsTests.cs`

推荐只测公共行为：

- `sav.GetLegalFromSet(...)`
- 必要时通过 `RegenTemplate(new ShowdownSet(text))` 构造输入

不建议直接测试：

- `GetEffectiveTemplate(...)`
- `ApplySetDetails(...)`
- `SetPINGA(...)`

原因是这些都是实现细节，后续重构时不应成为测试负担。

## 7. 实施顺序建议

推荐分两阶段：

### 阶段 A：先完成核心逻辑与测试

- `PluginSettings`
- `ShowdownSetLoader`
- `APILegality`
- `AutoModTests`

先把行为做对。

### 阶段 B：再补 UI 文案与用户文档

- `almlang_*`
- `Doc/UserGuide/ALM_Settings.md`

这样可以避免文案先写死，但实现细节后面又改。

## 8. 本规划的最终建议

如果按“投入最小、收益最大、风险可控”的角度，我建议这样落地：

1. 在 `个性化` 下新增一个总开关 `MatchRequestedBuild`，默认 `true`
2. 关闭时，在生成入口统一放宽 `Nature / IVs / Moves`
3. `EV` 单独跳过应用，不复用“全 0 EV”语义
4. 用 `sav.GetLegalFromSet(...)` 做集成式测试覆盖默认与关闭两条路径
5. 等这版稳定后，再考虑是否拆成四个子开关

这个方案和当前代码结构最贴合，也最容易在不破坏现有默认行为的前提下把需求接进去。
