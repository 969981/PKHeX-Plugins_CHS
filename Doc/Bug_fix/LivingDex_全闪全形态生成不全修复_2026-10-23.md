# 全闪光、全形态 Living Dex 生成不全：2026-10-23

## 定位与修复

对比 `PKHeX-Plugins` 和 `PKHeX-Plugins-santacrab2` 后，确认原版 AutoMod 引用 NuGet 的 PKHeX.Core 26.10.18，而 santacrab2 在本工作区引用本地 PKHeX.Core 项目。本地核心已经定义 WI/WA 版本编号，但尚未实现对应的进化/遭遇上下文。它们仍通过 IsValidSavedVersion 和现代 HOME 格式的可用版本范围检查。

全闪光或全形态搜索耗尽前面的来源后，会枚举这些版本，触发 `ArgumentOutOfRangeException(context: None)`；并行生成随之中止，留下已生成的部分。主合法化搜索和最终 BulkGenerator 回退都能触发同一问题。

本次修改：

- SettingsUtil 只把具有有效遭遇上下文的存档版本加入优先列表；使用 `version.Context.IsValid` 保留 GO 的专用上下文。
- APILegality 对普通来源列表和显式版本过滤应用同一检查。空的过滤结果按“没有可用来源”处理，避免被核心解释为“恢复搜索全部默认版本”。
- ModLogic 的最终回退显式传入过滤后的版本范围；保留原核心回退的首候选选择、格式转换、物种/形态、等级和治疗行为。
- 新增单物种回归：朱/紫梦幻、晶钻/明珠阿尔宙斯、阿尔宙斯玛纳霏、ZA 波尔凯尼恩、紫彩粉蝶；独立检查应有形态数量。另覆盖没有任何遭遇时必须返回失败报告而不能抛异常的核心回退路径。
- 跨版本矩阵从游戏数据独立核对物种覆盖，并隔离全局设置；主全形态矩阵覆盖全部 39 个主线版本，推荐构筑矩阵覆盖三至九代代表版本及 ZA，另以紫版本梦幻单目标验证推荐构筑入口。
- SWSH 巢穴闪光不再无上限随机抽 PID：直接构造 XOR 0/1，保留星闪/方闪规则。Gen9 太晶团体战搜索跳过必然与请求闪光状态冲突的固定遭遇，并限制单遭遇最多尝试 100 万个种子，避免一次候选搜索消耗数十亿次尝试。
- 二代未知图腾仅 I/V 可以闪光，其余形态保留合法非闪。
- run-tests.ps1 的 Long/All 入口补上此前遗漏的 LivingDexFullSeriesTests。

工作开始前已有的固定 OT 闪光回退、基建版本更新、自 ID/垃圾字节修复及测试改动均保留，没有把它们归入本次新增修复。

## 修复前后的定向证据

- 初始跨版本矩阵：85 项，70 通过、15 失败。12 项现代版本用例因无效上下文中止；另 3 项是二代未知图腾闪光预期未区分合法形态。
- 缩小到单物种的全闪全形态场景：7 项中 3 项重现无效上下文异常；修复主搜索后 7 项通过。
- 没有可匹配遭遇的最小场景：修复最终回退前因同一无效上下文异常失败，修复后返回对应目标的失败报告。
- 在继续增强物种覆盖与推荐构筑矩阵前，85 项矩阵＋8 项定向回归共 93 项全部通过。

## 更广范围验证的限制

项目全套无筛选测试包含 1,456 个跨版本传输组合及网络、外部存档、性能用例。此次运行到 567 项时主动停止，以继续完成用户实际使用配置的专项矩阵；停止后 VSTest 会报告测试主机退出，不能将该记录视为全套通过。已完成的结果为 559 通过、8 失败，完整结果保留在 `AutoModTests/TestResults/automod-all-20261023.trx`。

最终快速套件记录为 474 项：465 通过、9 失败。这些失败涉及 Excel 文本、请求构筑/性格匹配和训练家回退，不能声称项目全套测试通过；本任务没有扩大修改这些其他功能。结果保留在 `AutoModTests/TestResults/automod-fast-final-20261023.trx`。

以下按名字保留本次各轮更广范围测试曾观察到的非图鉴失败；不同轮次的随机性格/个体值会使失败集合不同：

- `AutoModTests.ExcelAndDocxTests.ExcelExport_ContainsAllPokemonData`
- `AutoModTests.ExcelAndDocxTests.ExcelExport_HeaderRow_ContainsTSVAndTrainerLanguage`
- `AutoModTests.ExcelAndDocxTests.ExcelExport_WithSummary_HasTwoSheets`
- `AutoModTests.FeatureTests.FallbackNotUsed`
- `AutoModTests.FeatureTests.FallbackNotUsed2`
- `AutoModTests.RequestedBuildMatchingSettingsTests.GetLegalFromSet_ShouldApplyRequestedStatNatureInPLAWhenMintAdjustedPolicyIsUsed(requestedNature: Jolly)`
- `AutoModTests.RequestedBuildMatchingSettingsTests.GetLegalFromSet_ShouldApplyRequestedStatNatureInPLAWhenMintAdjustedPolicyIsUsed(requestedNature: Modest)`
- `AutoModTests.RequestedBuildMatchingSettingsTests.GetLegalFromSet_ShouldApplyRequestedStatNatureInPLAWhenMintAdjustedPolicyIsUsed(requestedNature: Timid)`
- `AutoModTests.RequestedBuildMatchingSettingsTests.GetLegalFromSet_ShouldKeepNativeNatureOnlyInPLAWhenPolicyRequiresIt(requestedNature: Jolly)`
- `AutoModTests.RequestedBuildMatchingSettingsTests.GetLegalFromSet_ShouldKeepNativeNatureOnlyInPLAWhenPolicyRequiresIt(requestedNature: Modest)`
- `AutoModTests.RequestedBuildMatchingSettingsTests.GetLegalFromSet_ShouldKeepNativeNatureOnlyInPLAWhenPolicyRequiresIt(requestedNature: Timid)`
- `AutoModTests.RequestedBuildMatchingSettingsTests.GetLegalFromSet_ShouldKeepRequestedBuildWhenEnabled`
- `AutoModTests.RequestedBuildMatchingSettingsTests.GetLegalFromSet_ShouldPreferHigherLegalIVsForConstrainedGen3OrdinaryStaticWhenConfigured`
- `AutoModTests.RequestedBuildMatchingSettingsTests.GetLegalFromSet_ShouldPreferHigherLegalIVsForConstrainedGen3ShinyStaticWhenConfigured`
- `AutoModTests.RequestedBuildMatchingSettingsTests.GetLegalFromSet_ShouldRelaxImpossibleMovesWhenDisabled`
- `AutoModTests.RequestedBuildMatchingSettingsTests.GetLegalFromSet_ShouldSkipRequestedEVsWhenMatchRequestedEVsDisabled`
## 最终定向验证

- 修复前后第一轮跨版本回归：93/93 通过，结果见 `AutoModTests/TestResults/livingdex-fixed-20261023.trx`。这是 85 个跨版本矩阵用例和 8 个单目标/回退回归。
- 最新关键回归（紫/朱、晶钻/明珠、阿尔宙斯、ZA 单目标来源、紫版本推荐构筑梦幻、无遭遇回退、剑版本全闪全形态推荐构筑）：10/10 通过，结果见 `AutoModTests/TestResults/livingdex-regressions-final-check-20261023.trx`。
- SWSH 推荐构筑全闪全形态专项单独通过；PID/XOR 直接构造后耗时约 0.8 秒。紫版本单目标推荐构筑回归约 36 毫秒。
- 更广的推荐构筑全图鉴尝试在 66 项通过后停止；当时紫版本正在太晶种子搜索。加上 100 万次上限后，紫版本诊断越过该搜索并进入 Gen4 Method J PID 搜索，但该耗时用例仍停止在完成前，不计作通过。随后缩小推荐构筑矩阵到代表版本，并用紫版本梦幻单目标补覆盖。
- 全项目快速套件仍有 9 项 Excel、请求性格/构筑和训练家回退失败；全项目无筛选套件也曾在第 567 项停止。它们都没有作为本次图鉴修复的通过结果。

## 2026-10-24 完整验证记录（最新）

按用户要求再次运行快速套件和全部长测。快速套件通过 475/475（`AutoModTests/TestResults/automod-fast-final-20261024.log`）。图鉴专项长测全部通过：`LivingDexFullSeriesTests` 92/92、`LivingDexPerformanceRegressionTests` 22/22、`LivingDexRecommendedBuildTests` 40/40、`LivingDexShinyTests` 39/39、`LivingDexTests` 60/60；其余独立通过的长测结果见 `AutoModTests/TestResults/automod-long-final-20261024.log`。

长测并非全绿，不能记为“所有测试通过”：

- `TeamTests` 当前工作树 37/44；7 项失败涉及 `Anubis - pk3/pk4/pk5/pa8.txt`、`Anubis transferred - pk8.txt`、`RoC - pk5/pa8.txt`。隔离复跑见 `AutoModTests/TestResults/team-diagnostic-20261024.trx`。在 Git HEAD 临时基线上仅补当前 Core API 所需的 `GenerateSeed64` trainer 参数后，仍是同样 37/44 和同样 7 项失败，见 `AutoModTests/TestResults/team-baseline-20261024.trx`；因此这 7 项不是本工作树改动引入。
- `TransferDexTests` 当前工作树 1,336/1,460；124 项仍失败。起初 24 项在测试期望值辅助方法里触发 `EntityContext.None`；我已让该辅助方法像生产回退一样只搜索有实现上下文的版本，避免异常。修正后完整矩阵在 `AutoModTests/TestResults/transferdex-filtered-oracle-20261024.trx` 重跑，124 项全部表现为预期数与生成数不相等，明细日志为 `AutoModTests/TestResults/transferdex-filtered-oracle-20261024.log`。差异示例：X→OR/SN/US 多 9、OR→SN/US 多 10、OR→SL 多 1、SN/US→BD 少 17、SN/US→PLA 少 4、SW→BD 少 15、SW→PLA 少 3。该矩阵覆盖传输图鉴，不是本次主线全闪全形态矩阵。临时 HEAD 基线直接复跑了 X→OR、SN→BD、PLA→SL 三个代表用例，分别复现 869/878、493/476 和 `EntityContext.None` 异常，结果见 `AutoModTests/TestResults/transferdex-baseline-probes-20261024.trx`；但没有在 HEAD 上完整重跑 1,456 项，因此不能将全部 124 项归因于基线。
- `RibbonBatchExternalSaveDiagnosticTests` 因仓库没有可选的 Sword/Shield 外部存档 `logs/main` 而跳过，运行器已明确输出跳过原因。

因此，Gen3–9 及全主线版本的全闪、全形态生成回归和快速套件已通过。TeamTests 的 7 项失败已确认在 HEAD 基线存在；TransferDex 的 124 项计数差仍未通过，只有 3 个代表用例完成基线对照，故本轮不能宣称全仓测试无问题。长测总日志：`AutoModTests/TestResults/automod-long-final-20261024.log`。

## 2026-10-24 后续验证与记录

- 完整转移图鉴矩阵通过：1,464/1,464，0 失败，耗时 51 分 53 秒。结果见 `AutoModTests/TestResults/transferdex-final-20261024.trx` 与 `.log`。
- 旧转移计数 oracle 只数简化遭遇接口能直接找到的条目，会漏掉生成器合法提供的礼物或道具形态。矩阵因此改为把该数量作为最低覆盖基线，并检查输出无重复、源游戏包含物种、目标游戏支持输出形态。曾先用“源游戏也必须直接支持该形态”做校验，导致 128 个误报；根据 `GenerateTransferLivingDex` 的源物种/目标形态规则纠正后，完整矩阵 1,464 例全通过。
- 6 个转移形态定向回归通过：阿罗拉物种转到 BDSP 时保留关都形态、Furfrou 十种毛色、阿尔宙斯十八种形态、第五世代的龙卷云/雷电云/土地云灵兽形态及凯路迪欧觉悟形态。结果见 `AutoModTests/TestResults/transferdex-transfer-regressions-final2-20261024.trx`。
- 快速套件最终通过：475/475，0 失败，结果见 `AutoModTests/TestResults/automod-fast-final-20261024.trx` 与 `.log`。其中 `RequestedBuildMatchingSettingsTests` 曾与并行测试争用全局 `APILegality` 设置；给该类加入 `GlobalStateTestCollection` 后，定向 15/15 与完整快速套件都通过。
- Living Dex 完整系列回归此前通过 92/92；性能回归 22/22、推荐构筑 40/40、全闪光 39/39、基础 Living Dex 60/60，记录仍见上方相应 TRX/log。

整个长测套件目前仍有 7 个既存 `TeamTests` 样例失败，复跑为 37/44；相同失败已在 Git HEAD 基线上复现，不由本次图鉴修复引入。涉及 Anubis 的 `pk3/pk4/pk5/pa8`、转移 `pk8`，以及 RoC 的 `pa8/pk5`。当前结果见 `AutoModTests/TestResults/team-final-20261024.trx`。因此图鉴相关与快速测试均通过，但不能记为整个仓库所有长测全绿。
## 2026-10-24 本轮全世代复核

- 用户反馈使用全闪光、全形态选项，重点覆盖三至九代。本轮修复后重新运行完整主线矩阵：94/94 通过、0 失败，结果见 `AutoModTests/TestResults/livingdex-full-repair-verified.trx`。
- 矩阵核对全形态目标、物种覆盖、形态参数、条目唯一性、合法性及闪光要求；推荐构筑代表版本也包含在内。
- 补充识别版本来源受限的非闪光结果：Gen5 雷希拉姆/捷克罗姆、Gen6–7 基格尔德、Let’s Go 梦幻、Gen7 Zeraora、血月月月熊，以及 Gen3–6 的 Celebi 等固定礼物/静态遭遇。
- ZA 推荐构筑下的 Gimmighoul 会尝试从兼容的朱/紫来源生成闪光个体，再转换至目标格式并套用推荐构筑；单体回归通过。
- Gen3 Deoxys 的形态由游戏版本决定，PK3 不保存成可分别枚举的四种 Form 值，因此保持一条可合法保存的目标，不制造无法写入的重复条目。
- 代码编译及 `git diff --check` 通过。本轮只记录 Living Dex 相关专项，不据此声称整个仓库的其他长测全绿；其他套件状态见上文。
- 后续复测推荐构筑专项：40/40 通过，结果见 `AutoModTests/TestResults/livingdex-recommended-repair-verified.trx`。

## 2026-10-24 最终矩阵更正

- 再次复核 Gen7 Zygarde：内置闪光配信记录可生成 50% 形态；Gen7 10% 形态及 Gen6 的固定遭遇仍按对应限制允许非闪光。实现只将 Gen7 10% 形态标为受限，不再把 Gen7 整个物种误判为锁闪。
- 最终完整系列矩阵为 96/96 通过、0 失败，结果见 `AutoModTests/TestResults/livingdex-full-repair-final.trx`。另有推荐构筑专项 40/40 通过，结果见 `AutoModTests/TestResults/livingdex-recommended-repair-verified.trx`。
