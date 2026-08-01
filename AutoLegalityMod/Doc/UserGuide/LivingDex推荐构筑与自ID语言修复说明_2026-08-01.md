# Living Dex 推荐构筑、自 ID 与语言修复记录

- 日期：2026-08-01
- 适用模块：`AutoLegalityMod / Living Dex`
- 构建标识：`SC-2026-08-01-R14-LD-RECOMMENDED-BUILD-TRAINER-CONFIG-FAST-PATCH`

## 问题背景

本次修复针对全图鉴生成和多语言适配中出现的以下问题：

1. 全图鉴生成时没有稳定应用匹配的性格、努力值、个体值和推荐招式。
2. 生成的宝可梦没有稳定使用插件设置中配置的 OT、TID、SID，容易误用当前存档数据或让诊断日志产生误导。
3. 当前存档的训练家名称是简体中文，但宝可梦语言仍显示为 `ENG (English)`。
4. PKHeX 的界面语言、存档训练家语言和宝可梦自身语言属于不同数据来源，不能简单地将界面语言直接覆盖到所有宝可梦。
5. ZA 的闪光/头目/全形态快速路径为了性能关闭了推荐构筑，直接返回了没有推荐性格和努力值的合法个体。
6. ZA 的推荐性格失败后会进入兼容转移来源兜底，旧逻辑会把来源训练家名改成“当前 OT + S”，从而破坏自 ID。

## 修复内容

### 1. Living Dex 默认启用推荐构筑

`UseRecommendedBattleBuild` 的默认值改为 `true`。启用后，全图鉴生成会按各个独立开关应用推荐构筑：

- 推荐性格
- 推荐个体值
- 推荐努力值
- 推荐招式

已有配置文件如果明确写入了 `UseRecommendedBattleBuild: false`，仍会尊重用户的显式设置。需要恢复默认推荐构筑时，可在插件设置的 Living Dex 分类中将该选项打开。

### 2. 使用插件配置的训练家数据生成自 ID

启用 `UseTrainerData` 后，普通 Living Dex 现在沿用合法化引擎的训练家选择顺序：

1. 优先使用目标版本对应的 `trainers/` 样本。
2. 没有匹配样本时，使用插件设置中的 `DefaultOT`、`DefaultTID16`、`DefaultSID16`。

因此，对于截图中 ZA 没有对应训练家样本的情况，生成结果会严格使用设置窗口里的 OT、TID 和 SID。当前存档中的 OT/TID/SID 不会再无条件覆盖这组配置；若调用方明确提供了训练家覆盖数据，则显式覆盖仍然优先。

转移 Living Dex、孵蛋 Living Dex 也使用同一训练家选择结果；显式转移来源仍以来源训练家为准。普通 Living Dex 在启用训练家数据时会跳过固定 NPC/礼物遭遇，合法的蛋来源仍可使用。兼容转移来源会沿用已选训练家 OT/TID/SID，不再追加“+ S”。

### 3. ZA 快速路径也必须保留推荐构筑

ZA 的闪光、头目、全形态组合仍保留快速合法遭遇生成，但快速结果在返回前会补齐并校验：

- 推荐性格
- 推荐个体值
- 推荐努力值
- 推荐招式

若直接补齐后无法通过合法性分析，才继续进入原有的严格推荐构筑和合法化回退流程；不会再把“关闭推荐构筑”的结果直接返回给用户。

### 4. 修复简体中文自 ID 的语言推断

语言判断按以下优先级处理：

1. Showdown 或调用方明确指定的宝可梦语言优先。
2. 存档中已经明确设置的非英语语言优先。
3. 训练家样本/默认 OT 含中文字符，且 PKHeX 界面语言为 `zh-Hans` 时，推断为 `ChineseS`（简体中文）。
4. 界面语言为 `zh-Hant` 时，推断为 `ChineseT`（繁体中文）。
5. 其他无法确定的情况保持英语回退，并继续交由合法性分析判定。

该规则只处理“空白/旧存档语言仍为 ENG，但配置的自 ID 使用中文名称”的常见不一致情况，不会覆盖用户明确设置的语言。

### 5. 诊断日志区分配置值和实际写入值

成功提示和 `logs/living-dex-*.log` 现在同时记录：

- `TrainerOT/TID16/SID16/TrainerLanguage`：实际用于生成、并写入个体的数据。
- `ConfiguredTrainerOT/ConfiguredTrainerTID16/ConfiguredTrainerSID16`：设置窗口中的默认回退数据。

这样可以直接确认是训练家样本优先，还是默认配置生效，不会再把“配置默认值”误认为“实际生成值”。

## 配置项区别

| 配置项 | 作用范围 |
| --- | --- |
| `UseRecommendedBattleBuild` | Living Dex 推荐构筑总开关 |
| `UseRecommendedBattleNature` | Living Dex 推荐性格 |
| `UseRecommendedBattleIVs` | Living Dex 推荐个体值 |
| `UseRecommendedBattleEVs` | Living Dex 推荐努力值 |
| `UseRecommendedBattleMoves` | Living Dex 推荐招式 |
| `MatchRequestedBuild` | Showdown 请求/模板导入时匹配完整构筑 |
| `MatchRequestedEVs` | Showdown 请求/模板导入时匹配努力值 |

`MatchRequestedBuild` 和 `MatchRequestedEVs` 主要服务于 Showdown 请求导入，不是全图鉴推荐构筑的总开关。全图鉴生成应使用 Living Dex 分类下的 `UseRecommendedBattleBuild` 及其子选项。

## 语言数据说明

- `GameInfo.CurrentLanguage`：PKHeX 当前界面语言。
- `SaveFile.Language`：存档或训练家数据中的游戏语言。
- 宝可梦的 `Language`：最终写入宝可梦数据并参与合法性检查的语言。

三者可能因空白存档、旧配置或训练家样例数据而不一致。修复后的生成流程会优先保留显式来源数据，并仅在能够确认是中文自 ID 的情况下进行简体/繁体中文推断。

## 涉及文件

- `AutoLegalityMod/PluginSettings.cs`
- `PKHeX.Core.AutoMod/Enhancements/ModLogic.cs`
- `PKHeX.Core.AutoMod/Enhancements/LivingDexDiagnosticLog.cs`
- `PKHeX.Core.AutoMod/AutoMod/APILegality.cs`
- `PKHeX.Core.AutoMod/AutoMod/Util/LivingDexUtils.cs`
- `AutoLegalityMod/Plugins/LivingDex.cs`
- `AutoModTests/LivingDexPerformanceRegressionTests.cs`
- `AutoModTests/LivingDexSettingsMappingTests.cs`

## 验证结果

- `dotnet build AutoLegalityMod\\AutoModPlugins.csproj --no-restore --nologo`：通过，0 个警告、0 个错误。
- Living Dex 推荐构筑、配置映射、配置训练家和简体中文自 ID 回归测试：通过。
- ZA 自 ID/简体中文回归测试覆盖了实际截图对应的 `GameVersion.ZA` 场景，确认兼容转移兜底不会再生成“当前 OT + S”。
- 新增的“闪光 + 头目 + 全形态仍保留推荐构筑”回归测试通过。
- 完整 ZA 闪光/头目/全形态性能回归通过：430+ 目标，持续时间约 50 秒。

## 2026-08-01 追加：987/1000 卡顿修复

### 原因

Living Dex 生成线程会把已生成的个体放入队列，界面定时器每次取 32 只写入盒子。旧逻辑在每个 32 只批次后都调用 `SaveFileEditor.ReloadSlots()`；该方法会重建所有可见盒子并重新执行盒子显示/合法性流水线。第二次对已有大量个体的存档生成时，刷新成本会不断放大，界面进度因此可能停在 `987/1000 completed`，看起来像生成线程卡死。

### 修复

- 仍按 32 只小批次写入，保持存档写入顺序和取消响应。
- 盒子界面刷新改为累计 256 只后执行一次。
- 生成结束时补做一次剩余刷新。
- 进度文本独立读取生成器的已处理目标数，不再等待昂贵的盒子刷新后才更新。

### 本轮验证

- 真实配置（完整 43 项 `PriorityOrder`、ZA、闪光、头目、全形态、推荐构筑、自 ID）核心回归：通过，约 57 秒。
- 实际 GUI 第一次生成：日志记录 `Generated=428 / ProcessedTargets=430`，运行正常结束。
- 实际 GUI 在已有盒子内容上第二次生成：日志正常写出，未再停在 `987/1000`。
- 运行实际 PKHeX 时必须让主程序内嵌的 `PKHeX.Core` 与插件构建使用的 Core 保持同一构建；单独替换插件 DLL 无法更新单文件 EXE 内嵌的旧 Core。

## 2026-08-01 追加：七代 USUM 首轮不全、第二轮卡住

### 现象与原因

七代 `SAV7USUM` 的进度条使用 `sav.MaxSpeciesID`，因此 `0/807` 表示第一个物种工作单元尚未返回，不是盒子数量。旧实现同时存在三个放大因素：

1. Living Dex 按物种并发调用七代 PID/IV 关联和旧世代转换逻辑；这些合法化路径内部共享可变状态，并发完成顺序会导致首批工作长时间阻塞，第二次运行还可能读到前一轮残留状态。
2. 推荐构筑失败时，单个目标最多执行 6 个回退阶段，每个阶段再尝试 5 次；每次合法化最多等待 15 秒，早期转移物种因此可能长时间没有进度。
3. `GetLegalFromTemplateTimeout` 旧实现用 `Task.Run` 做外部超时，但超时后不会取消内部合法化任务。任务继续在后台访问共享七代状态，第一次运行结束后会挤占线程池，表现为第二次卡住。

### 修复规则

- `EntityContext.Gen7` 的 Living Dex 物种处理改为串行；ZA、SV 等较新世代仍保留并行路径。
- 七代推荐构筑回退缩减为“完整构筑 → 去招式 → 去竞争属性”，每个阶段只尝试一次；未启用推荐构筑时仍使用单一完整构筑路径。
- 七代先用一次关闭推荐字段的合法遭遇生成，再应用推荐性格、IV、EV 和建议招式，并重新执行合法性分析；快速结果不合法才进入回退搜索。
- `GetLegalFromTemplateTimeout` 改为使用合法化引擎自身的计时检查，避免超时后留下孤儿后台任务；最终结果仍由 `APILegality.Timeout` 控制。

### 验证记录

- USUM 实际推荐配置（简体中文、自 ID、全形态、闪光、推荐性格/IV/EV/招式）首批 50 个物种共 66 个目标：`Generated=66; ProcessedTargets=66; FailedTargets=0; Cancelled=False`，约 72 秒。
- 同一进程连续运行两次（前 20 个物种共 23 个目标）：两次均 `Generated=23; ProcessedTargets=23; FailedTargets=0; Cancelled=False`，约 57 秒 / 72 秒，第二次没有卡住。
- USUM 后段 758–807 物种共 77 个目标：`Generated=77; ProcessedTargets=77; FailedTargets=0; Cancelled=False`，约 1 秒。
- 普通 USUM 全形态回归：通过；推荐构筑和 ZA 推荐构筑回归：通过。
- 实际 PKHeX GUI 的 USUM 冒烟运行从 `19/807` 增长到 `104/807`、`200/807`；本次为避免占用环境而主动关闭，摘要记录 `Generated=227; ProcessedTargets=228; FailedTargets=1`，唯一失败为无可用遭遇的未知图腾，不是线程卡死。

运行新版本后，请确认成功提示中的构建标识为：

`SC-2026-08-01-R15-LD-USUM-STABLE`
