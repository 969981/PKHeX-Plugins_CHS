# 多进程 Worker 化 PoC：设计、实现与测试记录

## 1. 目标
- 在不破坏现有单进程稳定性的前提下，实现 Living Dex 生成的“多进程并行”第一版 PoC。
- 保持默认行为不变（默认关闭），启用失败自动回退单进程。

## 2. 核心设计
- 主进程负责：
  - 按物种编号分片（species range）。
  - 生成每个 worker 的 job.json。
  - 并行启动 worker 进程并等待完成。
  - 汇总 result.json 并反序列化 PKM。
- 子进程（Worker）负责：
  - 读取 job.json。
  - 仅生成指定物种区间。
  - 输出 base64 的 PKM 数据到 result.json。

## 3. 已实现内容
### 3.1 配置扩展
- `LivingDexConfig` 新增：
  - `UseMultiProcessWorker`
  - `WorkerCount`
  - `WorkerExecutablePath`
- `PluginSettings` 与 `ShowdownSetLoader.SetAPILegalitySettings` 已打通上述参数注入。

### 3.2 ModLogic 主流程
- `GenerateLivingDex(...)`：
  - 启用 worker 时先尝试 `TryGenerateLivingDexMultiProcess(...)`。
  - 任一条件不满足/异常时自动回退 `GenerateLivingDexRange(...)`。
- 新增 `GenerateLivingDexRange(...)`：支持按 `start/end species` 范围生成。
- 新增工具：
  - `BuildSpeciesRanges(...)`
  - `ResolveWorkerExecutablePath(...)`
  - `StartWorkerProcess(...)`

### 3.3 Worker 可执行项目
- 新增项目：`PKHeX.Core.AutoMod.Worker`
- 入口参数：
  - `--job <path>`
  - `--result <path>`
- 协议：
  - 输入：trainer snapshot + config + species range
  - 输出：`Success` + `PokemonDataBase64`

### 3.4 协议模型
- 新增 `PKHeX.Core.AutoMod/Enhancements/LivingDexWorkerContracts.cs`
  - `LivingDexWorkerJob`
  - `LivingDexWorkerResult`
  - `LivingDexWorkerTrainerSnapshot`
  - `LivingDexWorkerApiSettings`

## 4. 测试新增
- 新增 `AutoModTests/LivingDexWorkerPoCTests.cs`
  - `BuildSpeciesRanges_CoversAllSpeciesWithoutOverlap`
  - `GenerateLivingDexRange_RespectsRequestedSpeciesBounds`
  - `GenerateLivingDex_MissingWorkerFallsBackToSequential`
  - `WorkerProcess_SmallRangeJob_ProducesResult`

## 5. 实测命令与结果
- `dotnet build PKHeX.Core.AutoMod.Worker/PKHeX.Core.AutoMod.Worker.csproj -c Debug`
  - 结果：通过
- `dotnet build AutoModTests/AutoModTests.csproj -c Debug -m:1 -p:UseSharedCompilation=false`
  - 结果：通过
- `dotnet test AutoModTests/AutoModTests.csproj --no-build --filter "FullyQualifiedName~LivingDexWorkerPoCTests"`
  - 结果：通过（4/4）
- `dotnet test AutoModTests/AutoModTests.csproj --no-build --filter "FullyQualifiedName~LivingDexPerformanceRegressionTests"`
  - 结果：通过（3/3）
- `dotnet test AutoModTests/AutoModTests.csproj --no-build --filter "FullyQualifiedName~EggTests.LivingEggDexLanguage"`
  - 结果：通过（4/4）

## 6. 当前 PoC 边界
- 这是 PoC 版本，优先确保可回退与稳定性。
- 目前 worker 路径依赖配置或自动探测规则，适合开发期验证。
- 生产级还建议补充：
  - Worker 生命周期与超时中断策略
  - 失败分片重试与更细粒度错误日志
  - 更完整的性能基准（按世代、按配置）
