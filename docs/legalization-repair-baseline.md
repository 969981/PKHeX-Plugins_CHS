# 一键合法化修复基线 V1

基于 develop c07f203，对生产 API `SaveFile.LegalizeWithTrashAndTerminator` 做特征测试，本阶段不改生产算法。按 13 个代表游戏构造合规的合成个体（非真实玩家存档），分别破坏单类属性。普通合法对照不得被改动；所有修复结果必须保留输入物种、形态、闪光、蛋状态，源数据不得修改，非法替代为安全失败。修复率本轮仅观察，不设通过率目标。

## 代码审计证据

- `RegenSet(PKM)` 无条件加入原版本过滤和 MetLocation/MetDate/MetLevel 批量回写，并重加已有缎带；错误源字段可能污染重新生成结果。
- `FilteredGameList` 在批量命令启用时优先使用单版本过滤。
- `GetLegalFromTemplate` 在优化搜索超时时返回 bestLegal 但标记 Timeout，包装器和 TryRegenerateForRepair 不接受此状态；仍需确定性测试确认。
- `TryAPIConvert` 训练家处理后的合法性复验失败即返回 Failed，不再搜索。
- `LegalizeWithTrashAndTerminator` 局部仅处理垃圾字节和招式；失败返回原始对象，未向调用方传播结构化搜索诊断。

## 实验条件

生成对照使用宽松构筑、NativeOnly、30 秒预算；修复使用实际插件相关默认配置（15 秒、严格 IV、强制球种、训练家覆盖、全合法缎带、战斗版本），不加载用户自定义训练家文件；CI 开发模式绕过版本检查，双 Core 构建分别验证兼容性。继承 TestUtil 的 PKHeX 合法性设置（包括缺少 HOME tracker 仅 Fishy），因此不代表真实 HOME 可传输。RNG 生成并非固定随机种子，保留原始和破坏后的原始 Data Base64 便于复现；对照来源版本和输入需随报告核对。结果按游戏和故障记录 JSON，前后合法性报告、耗时、原始合法对照属性变化与源对象是否被修改。

分类：AlreadyLegal、NotInvalid（故障并未导致非法，不计入修复率分母）、Repaired、Unrepaired、Exception、ControlChanged、InvalidReplacement。不能将 Unrepaired 自动解释为不存在合法解，也不能仅据耗时认定 Timeout。后续将增加结构化诊断及确定性固定样本回放。fixture 生成失败独立记录，不能从分母静默删除。CI 成功表示安全断言通过，不代表所有非法个体均已修复。

后续优先：复验来源回写、严格版本过滤和超时丢弃合法候选；再对照最小修复和分阶段修复，保持默认 Showdown 导入语义不变。禁止伪造 HOME tracker。

## 第一轮实测（46553910012）

source/fallback 各自 8/13 个合法对照、37/60 修复成功、23 未修复、14 未造成非法、8 合法对照未变。两环境分类一致。失败集中于 EV 6、遭遇地点 6、遭遇等级 4、结束符 4、特性 3。X/US/GP/PLA 生成对照失败（空招式），B 对照遭遇匹配失败。本轮增加独立 Core 遭遇转换作为对照生成回退，记录 FixtureMethod；不改变实际修复算法。新对照不可直接与旧对照计算配对提升。
