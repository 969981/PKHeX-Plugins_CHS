# santacrab2 上游选择性同步（2026-11-28）

- CHS 基线：`c0dcf17950561ccbe514eab9adf8fa0715fdac1e`（develop）
- 上游基线：`75443c69d79f6e9f9a7b6de16329a48185f681ed`（cherrytree）

## 本轮移植
- [b5e1259](https://github.com/santacrab2/PKHeX-Plugins/commit/b5e12590231ba988308898f60d9a4f1fd58a3bd7) / 41ec81c：Gen 1 野生及静态遭遇应用训练家语言与 OT，排除 Porygon 等交易来源，保留 CHS 的 trainerOverride。
- [5b81876](https://github.com/santacrab2/PKHeX-Plugins/commit/5b81876fa10a798a399c895a576b5ad1ffe23a0b)：WA8 HOME 礼物不再随机修改身高体重；不替换依赖。
- [01d2e95](https://github.com/santacrab2/PKHeX-Plugins/commit/01d2e95f9ce3884a732d862eb06421ce32a7e983)：Smogon EV/IV 尾字段解析、Inheritance 格式排除；另修复默认数组共享导致的跨配置污染，并新增测试。
- [6f12c72](https://github.com/santacrab2/PKHeX-Plugins/commit/6f12c72d474f105f0360256fc79b1329657a9e95)：批量导入部分失败仍刷新盒子，保留返回的错误码。

## 已有等价或更强实现，跳过
- 9cd9d0f：64 位 Seed 生成已传入训练家。
- f5a6f2c：SettingsUtil 已过滤不支持的遭遇版本，并显式处理空列表。
- 3cab32b/e8642fc：遭遇优先级已排除 None、去重。
- a97dc9f/75443c6：CHS 图鉴取消控制、Hex 编辑器无连接分支已有独立实现。

## 暂缓
- LiveHex 开发模式补零（b13c011/6f3ffc5/8e80759）：不采用以全零数据代替实机读取的逻辑；需结合实际 PA9 槽位长度进行独立测试。
- 上游 NuGet/版本变更、工作流、快捷键及完整文件覆盖：保留 CHS 的源码引用、fallback DLL、中文界面和 Living Dex 专有功能。
- b13c011 新增 GO/HOME 事件测试集、其余分支历史及完整跨世代回归：后续独立验收。

本轮新增 Smogon 单测尚未实际运行，须通过 Windows .NET 10 编译及回归后才能合并。

## 第二轮（CI 46112232520 / 46112243468）
- 两次 restore 成功，build 因已有 GenerateSeed64 三参数调用与 July fallback DLL 的两参数接口不匹配而失败。
- 对照 kwsch/PKHeX 26.07.07 与 26.10.18 的 IGenerateSeed64 源码，增加双签名适配器，优先 trainer-aware，不更新 DLL。
- 移植 b13c011 的 Celebi、Electrode-Hisui、Weezing-Galar、Gimmighoul-Roaming 四个独立回归测试，并增加 Gen 1/2 OT/语言测试。
- ZA 连接仅添加截断读取保护，保留 344 字节现有解码行为；未实机验证，不制造全零数据。
- 全世代 Living Dex 完整矩阵、真实 WA8 礼物尺寸、两种 Core 实际执行验收仍待完成。

- 新增原版 WA8 9018/9019/9020 三个固定体型配信测试，使用 Core 内置数据库生成并验证身高、体重及 Scale 保持不变。
- CI 加入 Gen3 Jirachi、Gen7 Zygarde、BDSP 到 PLA Arceus 代表性回归；完整图鉴矩阵为手动启用的四组长时测试，尚未运行。

- 第二轮 CI 46112495923 / 46112500958 已越过 Seed64 编译错误，暴露旧 DLL 无 EncounterTypeGroup.None 成员的问题；改用枚举值 0 保留上游过滤语义，兼容旧 DLL。

## 第三轮（f7456dc）
- Push 46112600129、PR 46112603762 均完整编译成功；定向测试 23/25，通过率 92%。
- 剩余两项：Core 旧世代 Jumbo 名称解析为 0；法语 Celebi 指定配信无法生成。
- 在 CHS RegenTemplate.SanitizeForm 恢复四种南瓜体型的别名映射。将原先直接调用不可修改的 Core 方法的测试改为实际 CHS 再生成边界，并扩展七个断言；不声称原始 Core API 已修复。
- Celebi 测试禁止默认 50->100 级调整，传入目标世代，保留原始来源/合法性要求，新增 Core 版本与匹配配信卡数据诊断；暂不判定根因已修复。
- 新增独立源码构建 CI，固定 kwsch/PKHeX 26.10.18 对应 bfe89c74a3f5265805e364b79bc04ad38ebbc5ea，不替换仓库内置 DLL。即使定向测试失败，也运行代表性图鉴测试及上传标明 candidate 的编译产物。

## 第四轮（7e36f90）
- Push 46113193768 / PR 46113196385：旧 DLL 与 26.10.18 源码均编译成功，各 30/31 定向测试；旧 DLL 代表性 Living Dex 7/7，候选插件产物已生成。
- 旧 Core 26.7.7.0 的 Celebi WC8 卡只有 108/520/1024，地点 40006/40003/40003，均等级 60；指定 59995 等级 50 的来源无法生成。新版相同配置合法性通过。
- Celebi 用例改成明确的双版本验收合同：旧 Core 必须返回 Failed，且批量导入不写入盒子；新 Core 必须生成合法、指定来源/地点/语言/等级/球种。不是跳过失败用例，也不伪造配信数据。旧版仍不支持该配置，若实际使用需更新整个 PKHeX 环境。
- 新版 Core 唯一失败为前导空行：在 CHS ParseSet 输入边界进行规范化，接入文本列表导入及蛋生成；不宣称原版 Core 解析器已修改。
- 增加源码模式代表性图鉴回归与 CI 模式标识。内置 DLL、develop、Cindy PR #2 保持不变。

## 第五轮（54b3426）
- Push 46113537345 与 PR 46113541010 的 fallback/source 四个实际 CI job 全部 success；两个模式均为 0 warnings / 0 errors、定向 31/31、代表性 Living Dex 7/7。
- 旧 Core 缺失 Celebi 配信时必须明确失败并禁止导入；新版必须完整合法生成。上述双版本验收均已通过。
- 本轮仅修改 CI 与文档：保留手动触发入口，增加 push commit message 包含 [full-living-dex] 的显式触发路径；完整矩阵必须等待两个 Core 的定向 CI 均通过，PR 事件不重复执行。矩阵保持原四组 fallback 测试（39 普通版本、39 异色版本、7 推荐构筑版本、2 头目版本），总计 87 个版本级测试用例，实际耗时/结果待 CI。
- 不修改 develop、内置 DLL、Cindy PR #2；不合并 PR #3，待完整图鉴矩阵验收。

## 第六轮：SYNC-036～044
- 保留 CI 46113728012 的原始旧 DLL 全量基线，不取消、不修改其 commit。
- 新增双 Core 全量矩阵 4 suite × 2 mode（174 个版本级用例），最多同时运行四个 job。保留两组精确样本额外测试；分别上传 TRX 与 JSON。
- SYNC-040：Pikachu 自定义构筑严格校验原始/修正性格、6 IV、6 EV、四招式集合；全量推荐模式另输出独立种族值 profile 预期/实际差异。没有统一固定的推荐招式表，因此全量记录实际招式，不把合法降级直接视为错误。
- SYNC-041：ZA Blastoise 样本断言异色与实际头目标记；全量头目报告记录实际 Alpha/非 Alpha 数量和个体，尚未建立独立全物种 Alpha 可获得性 oracle。
- SYNC-043：每版本每模式记录纯生成耗时、数量、吞吐、合法性与属性差异，后续据实分析。未做受控性能 benchmark。
- SYNC-044：保留 develop、PR #2、DLL 原状，完整矩阵通过前不合并。

## 第七轮：完整矩阵首轮失败修复
- 46113728012：普通 39/39、异色 38/39、推荐 7/7、头目 2/2；共 86/87。46113983320 旧 Core 异色同样 38/39，两次复现 BU（初代蓝）Bulbasaur:0，合法 EncounterStatic1 / Shiny.Random 却非异色。
- 不增加锁闪例外。GB 非异色回退和 Core 最终候选回退增加受限 DV 恢复：只处理原候选合法、随机异色的 GBPKM，且无自定义构筑；克隆后枚举 8 个异色攻击 DV，保持物种/形态/训练家，完整 LegalityAnalysis 通过才接受。原始合法候选不变。此为针对已观察到回退的修复，不声称已定位最初生成失败的全部原因。
- 新增 7 个 GB 版本每个 12 次妙蛙种子异色回归（84 次生成/每个 Core），并触发全量矩阵。原有 CI 不取消。推荐、头目精确样本及新 Core 全量仍待报告。
