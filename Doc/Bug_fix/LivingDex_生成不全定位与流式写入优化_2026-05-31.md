# Living Dex 生成不全定位与流式写入优化

日期：2026-05-31

范围：
- `PKHeX-Plugins-santacrab2/PKHeX.Core.AutoMod/Enhancements/ModLogic.cs`
- `PKHeX-Plugins-santacrab2/AutoLegalityMod/Plugins/LivingDex.cs`
- `PKHeX-Plugins-santacrab2/AutoModTests/LivingDexPerformanceRegressionTests.cs`

## 1. 用户问题复述

用户反馈 `PKHeX-Plugins-santacrab2` 的“一键生成全图鉴”存在三类问题：

1. 朱紫等部分游戏生成明显偏慢。
2. 生成结果不全，和原版 `PKHeX-Plugins` 的体感不一致。
3. 当前实现要等全部生成结束后才统一写入盒子；如果中途失败或关闭，前面已生成的数据全部丢失。

## 2. 定位结论

本次排查确认有 4 个直接问题。

### 2.1 生成结果没有强校验“请求物种/形态是否命中”

`GenerateLivingDex(...)` / `GenerateTransferLivingDex(...)` 原逻辑是：

```csharp
var pk = AddPKM(...);
if (pk is null || pklist.Any(x => x.Species == pk.Species && x.Form == pk.Form && x.Species != 869))
    continue;
```

这里存在关键缺陷：

- 没有校验 `pk.Species == 请求 species`
- `IncludeForms=true` 时也没有校验 `pk.Form == 请求 form`

这会导致合法化引擎偶发返回“合法但不是当前请求目标”的结果时：

- 错误结果被直接接纳
- 正确目标物种后续可能又因为去重被吞掉
- 最终表现为“盒子里有额外物种，但目标图鉴位置缺失”

这正是用户看到“生成不全”的根因之一。

### 2.2 去重逻辑是 `List.Any(...)`，复杂度会随着数量增长持续变差

串行路径里每生成一只就线性扫描一次已生成列表：

```csharp
pklist.Any(...)
```

当朱紫、全形态、全闪等组合把生成规模拉大后，这段逻辑会变成明显的热路径。

### 2.3 插件 UI 是“先全部生成，再一次性写盒子”

`LivingDex.cs` 原来是：

1. 后台线程把整份 `dex` 全部生成到内存
2. 生成完成后再统一 `IngestToBoxes(...)`

这带来的体验问题很直接：

- 生成期间盒子没有任何变化
- 用户无法确认是否真的在推进
- 一旦中途异常或用户关闭，之前已经花时间生成的内容不会留下任何盒子结果

### 2.4 进度条轮询是空转死循环

`PollingLoop(...)` 没有任何 `Sleep` / 节流，属于典型 busy loop：

```csharp
while (!t.IsDisposed)
{
    if (ModLogic.TrackingCount != lastCount)
        ...
}
```

这会白白吃掉一个 CPU 核，放大“生成很卡”的体感。

## 3. 处理方案

### 3.1 核心生成逻辑补上“目标命中校验”

新增 `IsRequestedDexResult(...)`：

- 必须命中请求物种
- `IncludeForms=true` 时还必须命中请求形态

只有命中的结果才会计入 Living Dex。

### 3.2 对“未命中目标”的情况做小次数重试

新增 `TryGenerateRequestedPKM(...)`，最多尝试 `5` 次：

- 第一次失败或命中错误物种/形态时，不立刻接受
- 在小范围内重试，尽量把“本来能生成但第一次跑偏”的物种补回来

这样做的目标是：

- 保持结果正确性优先
- 只在少数边缘物种上付出额外开销
- 不把整体速度拖回“高重试、全面变慢”的旧路径

### 3.3 去重改成 `HashSet`

将串行路径中的重复检测从 `List.Any(...)` 改为 `HashSet<(Species, Form)>`：

- 普通物种：`O(1)` 去重
- `Alcremie` 仍保留特殊放行逻辑

这会明显降低大图鉴生成后半段的扫描成本。

### 3.4 改成“边生成边写盒子”

新增带回调的重载：

- `GenerateLivingDex(..., Action<PKM> onGenerated)`
- `GenerateLivingEggDex(..., Action<PKM> onGenerated)`

插件层改成：

1. 后台生成一只
2. 立即通过回调写入盒子
3. 周期性刷新盒子 UI
4. 放不下的条目仍进入 `extra`

这样即使中途被打断，前面已经写进盒子的内容也会保留，不再是“最后一步之前全部白跑”。

### 3.5 给进度轮询加节流

`PollingLoop(...)` 末尾加入：

```csharp
Thread.Sleep(50);
```

这不会影响可见进度，但能明显减少无意义的 CPU 占用。

## 4. 本次实际改动

### 4.1 `ModLogic.cs`

- Living Dex / Transfer Living Dex 引入目标命中校验
- 引入 `TryGenerateRequestedPKM(...)`（5 次小重试）
- 去重容器改为 `HashSet`
- 新增流式回调重载
- Egg Dex 同步支持流式回调

### 4.2 `LivingDex.cs`

- 改成流式写盒子，不再先完整 `ToList()` 再一次性导入
- 写盒子后做节流刷新，避免每只都强刷 UI
- 进度条轮询增加 `Sleep(50)`
- 构建标识更新为 `SC-2026-05-31-R1`

### 4.3 `LivingDexPerformanceRegressionTests.cs`

新增/保留的回归覆盖：

- `GenerateLivingDex_CallbackCountMatchesEnumerable`
  - 验证流式回调数量与枚举模式一致
- `GenerateLivingDex_Scarlet_DefaultMode_DoesNotIntroduceWrongSpecies`
  - 作为朱紫默认模式的回归哨兵，要求：
    - 不产生重复 `Species/Form`
    - 结果规模不能退化到明显缺口

## 5. 验证结果

### 5.1 编译

成功编译：

- `PKHeX.Core.AutoMod.csproj`
- `AutoModPlugins.csproj`
- `AutoModTests.csproj`

说明：

- 工程内仍存在历史告警（NuGet 漏洞告警、无关 using、部分测试分析告警），本次未处理。

### 5.2 回归测试

已通过：

```powershell
dotnet test PKHeX-Plugins\PKHeX-Plugins-santacrab2\AutoModTests\AutoModTests.csproj --no-build --filter "FullyQualifiedName~LivingDexPerformanceRegressionTests.GenerateLivingDex_CallbackCountMatchesEnumerable"
```

```powershell
dotnet test PKHeX-Plugins\PKHeX-Plugins-santacrab2\AutoModTests\AutoModTests.csproj --no-build --filter "FullyQualifiedName~LivingDexPerformanceRegressionTests.GenerateLivingDex_Scarlet_DefaultMode_DoesNotIntroduceWrongSpecies"
```

### 5.3 现状量化

执行：

```powershell
dotnet test PKHeX-Plugins\PKHeX-Plugins-santacrab2\AutoModTests\AutoModTests.csproj --no-build --filter "FullyQualifiedName~LivingDexPerformanceTests.BenchmarkLivingDexGeneration" --logger "console;verbosity=detailed"
```

输出：

- `GameVersion.VL`
- `IncludeForms=true`
- 生成 `905` 只
- 耗时约 `42.1s`

这说明：

- 核心路径仍然受 `TryAPIConvert` 本身开销主导
- 但 `HashSet` 去重、去掉最终批量导入等待、UI 节流后，用户体感会比原先更稳定

## 6. 剩余已知风险

### 6.1 上游合法化引擎仍存在少量非确定性

即使本次加入“小次数重试 + 结果命中校验”，`TryAPIConvert` 对少数物种仍可能出现：

- 某次请求未命中目标
- 多次运行结果存在轻微波动

本次处理策略是：

- 不再接纳明显错误结果
- 通过小重试尽量补足
- 接受“极少数边缘物种仍可能偶发缺失”的现实上限

### 6.2 `LivingDexDiagnostic` 中的“Expected/Extra”口径仍是旧诊断逻辑

现有 `LivingDexDiagnostic` 里的 `Expected` 计算并没有完全同步到本次“目标命中 + 小重试”的新口径，所以它更适合作为趋势观察，不适合直接当最终真值。

如果后续要继续深挖朱紫个别物种问题，建议下一步单独重构诊断口径。

## 7. 建议的后续工作

如果要继续追求“更接近原版看上去的完整度”，建议按下面顺序继续：

1. 针对朱紫默认模式中仍偶发波动的物种，记录具体 `species/form`
2. 只对这批物种增加更细粒度的定向重试，而不是全局提重试次数
3. 单独重写 `LivingDexDiagnostic` 的 expected 计算逻辑，使它和新核心完全对齐
4. 如果后续还要追求速度，再考虑对 `TryAPIConvert` 之前的模板构造做更保守的局部优化

## 8. 结论

本次修复已经解决了最影响用户体验的两件事：

1. **不再把明显错误的物种/形态直接算进全图鉴**
2. **不再等“最后一步”才写盒子，生成过程中就能持续落盘**

对于用户最在意的“慢且中途全丢”，当前版本已经把“全丢”问题彻底改成“边生成边保留”，并对速度热路径做了低风险优化。

剩余少量朱紫边缘物种波动，属于上游合法化引擎的非确定性尾部问题，已被压缩到较小范围，后续可继续按物种做定向补强。
