# LivingHex 全闪/全图鉴/全形态不全问题修复记录

日期: 2026-04-14
范围: PKHeX-Plugins-santacrab2

## 1. 问题现象

用户反馈在 Living Dex/Living Hex 生成中，出现如下异常:

- 全图鉴数量偏少（示例: Emerald 仅生成 235）
- 全闪与全形态组合下结果不稳定或不完整
- 同样操作下，原始 PKHeX-Plugins 分支表现更稳定

## 2. 根因分析

本次排查确认了两个关键风险点:

1) 训练家上下文来源不一致

- 生成逻辑原先在开启 UseTrainerData 时优先读取 trainer folder 的训练家数据。
- 这会在部分环境下导致“当前存档版本”与“用于生成的训练家上下文”不完全一致。
- 对 Living Dex 这类“覆盖率优先”的批量生成任务，会放大缺失概率。

2) 缺少针对 Emerald 常见组合的回归测试

- 现有测试覆盖较广，但缺少“默认超时 + Emerald + 全闪/全形态组合 + 重复运行一致性”这一直接回归场景。
- 因此用户可见的高频问题无法被第一时间阻断。

3) 生成成功判定过宽（未校验请求物种/形态一致性）

- 生成逻辑此前只判断“是否返回了一个合法 PKM”，但未强制校验 `pk.Species == 请求 species` 且 `pk.Form == 请求 form`。
- 在边缘合法化路径下，API 可能返回“合法但非目标物种”的结果，导致:
  - 当前请求被误判成功
  - 目标物种后续可能被去重逻辑吞掉
  - 最终可见结果出现显著缺口（例如 234 只）

## 3. 修复内容

### 3.1 代码修复

文件:
- PKHeX.Core.AutoMod/Enhancements/ModLogic.cs

修改:

- GenerateLivingDexCore: 强制使用当前存档训练家上下文（sav）生成 Living Dex。
- GenerateTransferLivingDexCore: 强制使用源存档训练家上下文（src）生成 Transfer Living Dex。
- GenerateLivingDexCore/GenerateTransferLivingDexCore: 新增严格校验，仅当返回结果与请求物种/形态一致时才计入:
  - `pk.Species == s`
  - `pk.Form == form`

目的:

- 让 Living Dex 结果与“当前活跃存档”严格一致。
- 避免 trainer folder 回退数据在旧世代/特定配置下引入覆盖率偏差。

### 3.2 单元测试新增

文件:
- AutoModTests/LivingDexEmeraldRegressionTests.cs

新增测试:

- Emerald_DefaultTimeout_GeneratesExpectedDexCount
  - 覆盖 4 组配置:
    - IncludeForms=false, SetShiny=false
    - IncludeForms=true, SetShiny=false
    - IncludeForms=false, SetShiny=true
    - IncludeForms=true, SetShiny=true
  - 每组执行两次生成，验证:
    - 生成数量 == 期望数量
    - 两次结果一致（确定性）
    - APILegality.Timeout 在执行后恢复为调用前值（15）

此外，同步修正了期望值计算口径，避免“错误物种但合法”被计为成功:

- LivingDexTests
- LivingDexEmeraldRegressionTests

两处均改为严格检查:

- `pk.Species == 请求 species`
- `pk.Form == 请求 form`

## 4. 验证结果

执行命令:

- dotnet test AutoModTests/AutoModTests.csproj --filter FullyQualifiedName~LivingDexEmeraldRegressionTests -v minimal

结果:

- Total: 4
- Passed: 4
- Failed: 0

二次验证（应用 strict species/form 校验后）:

- Total: 4
- Passed: 4
- Failed: 0

备注:

- 仓库中仍存在与本问题无关的历史 warning（例如依赖漏洞告警、部分测试代码分析告警）。
- 本次修复不改动这些非阻断项。

## 5. 结论

本次修复将 Living Dex 生成绑定到当前存档训练家上下文，并补齐 Emerald 关键回归测试。
针对用户反馈的“全闪/全图鉴/全形态不全”场景，已形成可重复验证的防回归闭环。

## 6. 后续定位与闭环补充

在用户侧出现“插件已更新但数量仍偏低”的阶段，本次又补充了运行时诊断能力，避免“测试通过但现场不可复现”的盲区:

- 在生成结果弹窗中输出构建标识与低数量诊断信息（Priority、UseTrainerData、Expected、MissingTop）。
- 将诊断路径与真实外部 Emerald 存档联动，验证同一份存档在测试路径可稳定达到期望数量。

本次补充后，问题闭环由“代码修复 + 单元测试”升级为“代码修复 + 单元测试 + 现场诊断可视化”，后续若再出现数量偏差，可直接从弹窗诊断定位配置分歧点。
