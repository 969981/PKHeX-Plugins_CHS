# Living Dex 并行生成提速与线程安全修复（2026-07-30）

面向使用者的原理、提速模型、验证命令和部署步骤见：[Living Dex 修复原理与提速指南](../LivingHeX/LivingDex_修复原理与提速指南_2026-07-30.md)。

## 现象

用户反馈 `PKHeX-Plugins-santacrab2` 的 Living Dex 长时间停留在 `0/1000 completed`，而同目录的 `PKHeX-Plugins/PKHeX-Plugins` 生成明显更快。进程并未崩溃，慢点是 `GenerateLivingDexCore` 逐物种串行执行合法化；`1000` 是 ZA 的 `MaxSpeciesID`，不是实际可生成目标数量。

## 根因对比

| 项目 | 对照仓库 | santacrab2 修复前 | 修复后 |
| --- | --- | --- | --- |
| 物种调度 | `Parallel.For` | 普通 `for` | 受控 `Parallel.For` |
| 诊断结果 | 只返回个体列表 | 需要目标结果、失败原因和进度 | 每个 worker 先生成本地结果，再合并诊断 |
| 回调安全 | `ConcurrentBag` | 直接回调 | 生成回调串行投递，兼容 `List<PKM>` 和 UI 队列 |
| 输出顺序 | 并行结果需排序 | 按完成先后直接写入 | 有序缓冲按全国图鉴编号释放，盒子保持 National Dex 顺序 |
| 进度计数 | 非原子 | `TrackingCount++` | `Interlocked.Increment` |
| 合法化超时 | 旧实现可能在每只个体上写全局值 | 每次转换修改 `APILegality.Timeout` | 入口作用域统一限制，worker 只读 |
| 推荐原生性格 | 无该回退 | worker 之间竞争静态 `RequestedNatureMatchPolicy` | `AsyncLocal` 执行上下文覆盖，worker 互不污染 |

## 修复方案

1. 将 `1..MaxSpeciesID` 拆为最多 8 个并发 worker；每个物种只由一个 worker 处理，保留完整的可装盒形态过滤、闪光/Alpha 回退、兼容转移和诊断记录。
2. 每个 worker 使用局部 `HashSet` 去重，生成结果、失败目标和目标诊断在主状态中安全合并；最终非流式接口仍按 `Species/Form` 排序。
3. `onGenerated` 与 `onProgress` 通过回调锁投递，避免现有调用方的普通 `List<PKM>` 在并发生成时损坏；合法化本身不再被整段全局锁串行化。
4. `APILegality.RequestedNatureMatchPolicy` 增加当前执行上下文的临时覆盖，推荐构筑的原生性格阶段可以并行运行，退出后恢复调用方设置。
5. 保留 `CancellationToken`：取消时返回已经完成的目标，不把部分结果误报为完整生成。

## TDD 与测试记录

### RED

新增公开接口回归测试 `GenerateLivingDex_ReportsProgressFromMultipleWorkers`，在旧串行实现上只能观察到 1 个进度线程，测试失败。

### GREEN

应用并行调度、原子计数、回调合并和上下文性格策略后，该测试通过，能观察到多个 worker 线程。

本次本机验证（Debug、`--no-restore`；NuGet 漏洞索引不可达的 `NU1900` 仅为警告）：

| 用例 | 结果 |
| --- | --- |
| 多 worker 进度回归 | 1/1 通过 |
| ZA 默认全图鉴 | `364/364` 目标，0 失败，约 `1.4 s` |
| PLA/ZA 全形态闪光 Alpha | 2/2 通过 |
| Y 全形态闪光推荐构筑 | 1/1 通过 |
| 推荐构筑基础回归 | 3/3 通过 |
| 合法化设置作用域恢复 | 1/1 通过 |
| 39 个主线版本默认全图鉴 | `39/39` 通过，Release 约 `5 s` |
| 全系列全形态矩阵（非闪光、闪光、PLA/ZA Alpha） | `80/80` 通过，约 `6 分 27 秒` |

ZA 的 `MaxSpeciesID=1000` 包含未在 ZA 中出现的编号，因此 UI 显示 `0/1000` 是遍历上限；真正的默认目标数由 `PersonalTable.IsSpeciesInGame` 决定，本次为 364。修复后首批个体会在并行 worker 完成后流式进入盒子，不再等待前序 1 个物种串行完成。

完整跨版本全形态矩阵本次在并行实现下 `80/80` 通过（约 6 分 27 秒）；此前串行实现曾在 15 分钟上限内无法完成。完整性口径与版本集合仍见 [全系列全图鉴生成验证记录_2026-07-30.md](../Testing/全系列全图鉴生成验证记录_2026-07-30.md)。

## 使用与部署

修复编译后需要关闭正在运行的 PKHeX，再将新的 `PKHeX.Core.AutoMod.dll` 与 `AutoModPlugins.dll` 部署到实际插件目录并重新启动。弹窗中的 `[Core DLL]` 与构建时间戳可用于确认没有加载旧 DLL。

## 截图复现与 R9 复测

用户提供的 `living-dex-ZA-20260730-174918.log` 属于 `SC-2026-07-12-R8`，其中：

```text
Generated=36
ProcessedTargets=36
FailedTargets=0
Cancelled=True
```

因此 36 只不是 ZA 全图鉴的完整目标数，而是关闭/取消状态窗口后保留下来的部分结果。该日志同时说明 R8 已经在取消时正确保留已完成条目，但旧路径在“全形态 + 闪光 + Alpha + 推荐构筑”组合下会在取消前只完成很少的目标。

R9 增加 ZA 种子关联闪光/Alpha 的批量快速路径：先尝试一次合法的闪光/Alpha 实体，推荐战斗构筑作为偏好回退，不让每个目标重复跑完整 fallback 链。公开接口复测结果为：

| 配置 | 结果 |
| --- | --- |
| ZA，全形态、闪光、Alpha、推荐构筑（截图同配置） | `430/430`，0 失败，`8.6 s` |
| ZA，默认单形态、非闪光、非 Alpha | `364/364`，0 失败，约 `1.4 s` |

R9 的交互回归测试为 `GenerateLivingDex_ZA_RecommendedShinyAlphaAllForms_CompletesWithinInteractiveBudget`；测试同时断言 `Cancelled=False`、失败目标为零、目标数大于 300，并把实际生成数量写入测试输出。弹窗应显示 `[Build: SC-2026-07-30-R9-LD-PARALLEL]`；若仍显示 R8，说明 PKHeX 仍加载旧插件目录中的 DLL。

并行输出顺序回归测试为 `GenerateLivingDex_StreamsEntriesInNationalDexOrder`：故意延迟 Species 1，仍断言流式回调按 Species 升序输出，确保盒子使用全国图鉴顺序且不牺牲 worker 并行度。

## R10 全国图鉴顺序修复

R9 的并行合法化会让 worker 按完成先后回调，导致盒子可能出现 Species 3 先于 Species 1 的情况。R10 增加按物种编号的有序结果缓冲：合法化继续并行，`onGenerated` 只按连续的全国图鉴编号释放；进度回调仍即时上报。构建标记更新为 `SC-2026-07-30-R10-LD-PARALLEL-NATIONAL-ORDER`。

实际部署后的 UI 复测日志为 `D:\Game\Pokemon\PKHeX\plugins\santacrab2\logs\living-dex-ZA-20260730-191604.log`，记录 `Generated=430`、`ProcessedTargets=430`、`FailedTargets=0`、`Cancelled=False`，并包含 R9 构建标记与当前核心 DLL SHA-256。

## R11 自 ID 语言继承修复

### 现象与根因

启用自 ID 训练家数据时，OT、TID/SID 等身份数据来自选中的训练家样本，但未显式写出 `Language:` 的 Living Dex 模板仍可能沿用当前存档/最近处理人的语言。因此自 ID 样本为简体中文时，盒内个体的 `Language` 仍显示 `English (2)`。

### 修复边界

`ModLogic` 现在把选中的自 ID 样本作为语言回退来源，并在合法结果生成后执行语言-only 修正：未显式指定语言时尝试使用自 ID 语言，清理未手动命名个体的昵称、刷新校验和，然后重新执行 `LegalityAnalysis`。不合法的语言组合会被拒绝并保留来源世代允许的安全语言；显式 Showdown 语言、兼容转移来源覆盖和特殊事件来源不被改写。这样不会把“语言继承”误实现成改变来源 OT/ID，也不会破坏远方孤岛梦幻的日语限制。

### TDD 记录

新增 `GenerateLivingDex_UsesSelectedTrainerDataLanguageWhenUsingTrainerData` 公开接口回归：

- RED：自 ID 样本为 `ChineseS (9)`、当前存档和缓存为英文时，旧实现生成结果为 `English (2)`。
- GREEN：修复后生成结果全部为 `ChineseS (9)`，失败目标为零。
- R11 回归：自 ID 样本语言与存档语言兜底测试 `2/2`、性能/并发/顺序测试 `11/11`、推荐构筑 `39/39`、全系列全形态矩阵 `80/80`。

构建标记更新为 `SC-2026-07-30-R11-LD-NATIONAL-ORDER-SELF-ID-LANGUAGE`。部署后以该标记确认 PKHeX 没有继续加载旧 R10 DLL。
