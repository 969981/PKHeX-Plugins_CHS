# Living Dex 修复原理与提速指南

## 1. 结论先说

本次修复解决了两个容易混淆的问题：

1. `0/1000` 中的 `1000` 是 ZA `MaxSpeciesID` 的扫描上限，不是实际要生成的宝可梦数量。
2. 用户截图中的 `36` 来自一次被取消的运行，不是完整结果。对应诊断日志明确写着 `Cancelled=True`。

修复后的 R11（包含 R9 的提速、R10 的全国图鉴顺序，以及本次自 ID 语言继承修复）保留了 R10 在实际 PKHeX 空白 ZA 存档上的基线：

```text
全形态 + 闪光 + Alpha + 推荐构筑：430/430，失败 0，Cancelled=False，约 8.6 秒
默认单形态 + 非闪光 + 非 Alpha：364/364，失败 0，约 1.4 秒
```

实际 UI 日志：
`D:\Game\Pokemon\PKHeX\plugins\santacrab2\logs\living-dex-ZA-20260730-191604.log`

## 2. 先区分三个数量

| 名称 | 含义 | ZA 示例 |
| --- | --- | ---: |
| `MaxSpeciesID` | 个人表的编号扫描上限，包含未在当前游戏出现的编号 | 1000 |
| `ProcessedTargets` | 经过“在游戏中、可出现、可装盒、形态合法”过滤后的图鉴目标数 | 默认约 364；全形态约 430 |
| `Generated` | 实际通过合法性检查并写入盒子的个体数 | 完整运行时应等于 `ProcessedTargets` |

因此，`0/1000` 只说明状态窗口正在遍历编号范围；它不能用来判断最终全图鉴应有多少只。完整生成的判定是：

```text
Cancelled == false
FailedTargets.Length == 0
Generated == ProcessedTargets
```

## 3. 原来的慢路径为什么慢

旧实现按物种串行处理：一个物种完成后才开始下一个物种。每个目标还可能重复调用合法化器：

```text
物种/形态
  └─ 推荐构筑完整尝试
      ├─ 保留技能
      ├─ 去掉技能
      ├─ 去掉道具
      ├─ 去掉特性
      ├─ 去掉竞争属性
      └─ 去掉版本过滤
```

在 ZA 中，闪光、Alpha、PID、个体值、性格等字段可能由同一个随机种子关联。推荐性格、六围、努力值和招式一起请求时，很多组合不能直接修改，只能交给通用合法化器逐阶段尝试。

所以截图中的配置实际上同时打开了最重的组合：

```text
IncludeForms=True
SetShiny=True
SetAlpha=True
UseRecommendedBattleBuild=True
UseRecommendedBattleNature/IVs/EVs/Moves=True
```

旧 R8 运行了很久后被取消，日志保留了当时已经完成的 36 个目标。这些个体是有效的部分结果，但不应被当成完整全图鉴。

## 4. 修复一：受控并行生成

`GenerateLivingDexCore` 现在用受控的 `Parallel.For` 调度物种，默认最多 8 个 worker：

```text
编号 1..MaxSpeciesID
        │
        ├─ Worker 1：处理一批物种，产生局部结果
        ├─ Worker 2：处理一批物种，产生局部结果
        ├─ ...
        └─ Worker 8：处理一批物种，产生局部结果
                       │
                       └─ 主状态合并、排序、写入盒子
```

并行化不是简单地把原来的 `List<PKM>.Add` 放进 `Parallel.For`。为避免数据损坏，做了四层隔离：

1. 每个 worker 先写自己的 `LivingDexSpeciesResult`，不直接修改共享列表。
2. `ProcessedTargets`、`Generated`、进度计数使用原子操作。
3. 生成回调统一串行投递，兼容现有 UI 盒子队列和普通 `List<PKM>` 调用方。
4. 结果、失败目标和诊断记录在合并阶段加锁，最后按 `Species/Form` 排序。

速度近似从：

```text
T_serial = t1 + t2 + ... + tn
```

变为：

```text
T_parallel ≈ T_serial / min(8, CPU 核心数) + 合并开销
```

合法化本身仍是主要成本，并行只减少等待，不改变合法性规则。

## 5. 修复二：并行生成、全国图鉴顺序输出

并行 worker 的完成先后天然是不确定的。如果直接把 worker 的结果交给盒子写入器，Species 3 可能先于 Species 1 写入，导致盒子顺序不是全国图鉴顺序。

现在使用“有序释放”而不是“串行生成”：

1. worker 继续并行合法化，并把结果放入按物种编号索引的缓冲区。
2. `nextSpeciesToStream` 指向下一个允许写入的全国图鉴编号。
3. 只有从该编号开始连续到达的结果才会触发 `onGenerated`；同一物种内保持形态枚举顺序。
4. 进度回调仍按 worker 完成即时上报，因此不会为了排序重新把合法化串行化。

取消时，已经完成的缓冲结果也会按编号刷出；未开始的目标不会伪造结果。回归测试会故意让 Species 1 延迟，再断言流式输出仍然升序。

## 6. 修复三：ZA 高批量快速路径

对于“ZA + 全形态 + 全闪 + Alpha + 推荐构筑”的高批量场景，代码先尝试一次不带推荐战斗字段的合法闪光/Alpha 实体：

```text
先尝试：合法来源 + 闪光/Alpha
  ├─ 成功：立即接受，进入盒子
  └─ 失败：继续原来的推荐构筑和兼容转移 fallback
```

这样做的依据是项目领域规则：

- 推荐构筑是偏好，不是合法性硬约束。
- 全图鉴完整性优先于性格、IV、EV、招式全部命中。
- ZA 的种子关联遭遇不能把这些字段当成独立自由变量。

快速路径只针对高批量 ZA Alpha/闪光组合；其他版本、普通推荐构筑和单目标推荐性格测试仍保留原来的精确路径。换句话说，这不是关闭合法性检查，而是把“先得到合法图鉴个体”放在“反复尝试一个可能无法实现的推荐构筑”之前。

## 7. 修复四：线程安全与设置恢复

合法化器包含一些全局设置，例如：

- `APILegality.Timeout`
- `GameVersionPriority` / `PriorityOrder`
- 推荐性格匹配策略
- 训练家数据、球、战斗版本和遭遇优先级

并行 worker 如果直接修改这些静态值，会出现 worker 之间相互覆盖、结果随机变化的问题。本次修复做了以下处理：

- 每次公开生成入口使用 `EnterSettingsScope()`，运行结束自动恢复调用方设置。
- 推荐原生性格策略使用执行上下文隔离，worker 之间不互相污染。
- 超时在生成入口统一限制，worker 内只读，不再每只个体写全局超时。
- 取消只停止尚未开始的目标，已经合法生成的个体保留，并在摘要中写出 `Cancelled=True`。

## 8. 自 ID 语言继承修复

### 8.1 问题边界

开启自 ID/训练家数据后，生成流程会正确使用自 ID 样本的 OT、TID/SID 等身份数据，但旧路径在“未显式指定 `Language:`”时仍把存档或最近处理人的语言传给合法化器。于是自 ID 样本为简体中文时，盒内个体仍可能显示 `ENG (English)`。

这里要区分两个领域概念：

- **来源训练家语言**：写入宝可梦 `Language` 字段，决定原始个体使用的语言。
- **当前处理人语言**：写入处理人字段，表示当前存档/处理人，不应覆盖自 ID 的来源语言。

### 8.2 修复策略

Living Dex 现在把已选中的自 ID 训练家样本作为“语言回退来源”传入生成链：

1. 先按原有遭遇优先级和构筑回退生成合法个体，保留兼容转移、闪光锁和特殊事件来源规则。
2. 当 Showdown/自定义构筑没有显式语言时，尝试把个体语言改为自 ID 样本语言。
3. 同步清理未手动命名个体的昵称并刷新校验和，再运行一次 `LegalityAnalysis`。
4. 只有合法性复检通过才接受新语言；旧世代不支持该语言时保留该来源可合法使用的安全语言。
5. 显式 `Language:`、`trainerOverride` 和远方孤岛梦幻等特殊来源优先级不被覆盖。

这样既能让自 ID 语言真正反映到普通全图鉴，又不会为了强行改语言破坏 PID/来源/OT 长度等合法性约束。

### 8.3 回归测试

新增两项公开接口测试：`GenerateLivingDex_UsesSelectedTrainerDataLanguageWhenUsingTrainerData` 把自 ID 样本设为简体中文、把当前存档和最近处理人设为英文；`GenerateLivingDex_PreservesSaveLanguageWhenNoTrainerSampleMatches` 验证没有匹配样本时仍使用存档自 ID 语言。两项测试都断言所有生成结果语言正确且没有失败目标，旧实现先红，再由上述语言回退和合法性复检变绿。

## 9. 如何验证修复有效

### 9.1 构建

在仓库根目录执行：

```powershell
dotnet build PKHeX-Plugins\PKHeX-Plugins-santacrab2\AutoLegalityMod\AutoModPlugins.csproj `
  -c Release --no-restore --nologo
```

预期：0 errors。离线环境可能出现 `NU1900`（无法访问 NuGet 漏洞索引），该警告不影响本地编译。

### 9.2 针对截图配置的回归

```powershell
dotnet test PKHeX-Plugins\PKHeX-Plugins-santacrab2\AutoModTests\AutoModTests.csproj `
  -c Release --no-restore `
  --filter "FullyQualifiedName~GenerateLivingDex_ZA_RecommendedShinyAlphaAllForms_CompletesWithinInteractiveBudget"
```

必须满足：

```text
Cancelled=False
FailedTargets=0
ProcessedTargets > 300
Generated == ProcessedTargets
```

### 9.3 并发和性能回归

```powershell
dotnet test PKHeX-Plugins\PKHeX-Plugins-santacrab2\AutoModTests\AutoModTests.csproj `
  -c Release --no-restore `
  --filter "FullyQualifiedName~LivingDexPerformanceRegressionTests"
```

R11 结果为 `11/11` 通过（包含全国图鉴顺序、自 ID 样本语言和无匹配样本时的存档语言兜底）；推荐构筑回归为 `39/39`，PLA/ZA 全形态闪光 Alpha 控制用例为 `2/2`，全系列全形态矩阵为 `80/80`。

## 10. 如何部署到实际 PKHeX

1. 关闭正在运行的 PKHeX，避免旧程序集仍驻留在进程中。
2. 将 Release 输出的以下文件复制到实际插件目录 `D:\Game\Pokemon\PKHeX\plugins\santacrab2`：

   - `AutoModPlugins.dll`
   - `PKHeX.Core.AutoMod.dll`
   - `PKHeX.Core.Enhancements.dll`
   - `PKHeX.Core.Injection.dll`

3. 重新启动 PKHeX。
4. 点击 Living Dex，确认弹窗包含：

   ```text
   [Build: SC-2026-07-30-R11-LD-NATIONAL-ORDER-SELF-ID-LANGUAGE]
   ```

5. 再检查插件目录下的 `logs\living-dex-ZA-*.log`：

   ```text
   Generated == ProcessedTargets
   FailedTargets=0
   Cancelled=False
   ```

如果仍显示 `SC-2026-07-12-R8`，说明 PKHeX 加载的是旧 DLL；如果显示 `Cancelled=True`，说明状态窗口或任务被关闭/取消，日志中的数量只是部分结果。

## 11. 代码和记录入口

- 生成核心：[ModLogic.cs](../../PKHeX.Core.AutoMod/Enhancements/ModLogic.cs)
- Living Dex UI：[LivingDex.cs](../../AutoLegalityMod/Plugins/LivingDex.cs)
- 性能回归：[LivingDexPerformanceRegressionTests.cs](../../AutoModTests/LivingDexPerformanceRegressionTests.cs)
- 修复记录：[LivingDex_并行生成提速与线程安全修复_2026-07-30.md](../Bug_fix/LivingDex_并行生成提速与线程安全修复_2026-07-30.md)
- 自 ID 语言说明：[训练家语言继承问题.md](../Bug_fix/训练家语言继承问题.md)
- 全系列测试：[全系列全图鉴生成验证记录_2026-07-30.md](../Testing/全系列全图鉴生成验证记录_2026-07-30.md)

提交版本：`fix: preserve self-id language in living dex generation`（以当前分支最新提交为准）。
