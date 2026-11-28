# TeamTests 旧队伍样例失败分析（2026-10-24）

## 现象

长测基线为 37/44；失败的 7 个 `TeamTests` 用例都能在 Git HEAD 基线上复现。失败来自归档队伍中无法按原请求生成合法宝可梦的样例，并非本次全图鉴改动引入。

这些旧样例启用了 `MatchRequestedBuild`。遇到互相冲突的遗传招式、无法匹配的历史配信来源，或目标格式无法表达的转移来源数据时，合法化器会返回 `Failed`，产物也未通过合法性检查。这里记录并约束这些历史失败，不能据此说旧样例已被修成合法。

## 七个失败用例及其样例数

| 队伍文件 | 目标版本 | 基线失败请求数 | 主要原因 |
| --- | --- | ---: | --- |
| `Anubis - pk3.txt` | US/SN/OR/X/B2/B/Pt 各 7；E 为 10 | 每个目标版本单独计数 | 第三世代无法同时遗传的招式组合；E 还有 Tyrogue、Magby、Makuhita 等额外冲突 |
| `Anubis - pk4.txt` | US/SN/OR/X/B2/B/Pt 各 2 | 每个目标版本单独计数 | 第四世代不可能的遗传招式组合，包括 Aerodactyl、Skarmory 样例 |
| `Anubis - pk5.txt` | SW 为 1；US/SN/OR/X/B2 各 3 | 每个目标版本单独计数 | 遗传招式冲突，以及 Gothorita 的无效招式、Smeargle 的配信来源或语言不匹配；Cottonee 也有招式组合冲突 |
| `Anubis - pa8.txt` | BD | 59 | PLA 来源到 BDSP 的遭遇来源、转移位置、Alpha 标记、缎带和配信元数据不匹配 |
| `Anubis transferred - pk8.txt` | SW | 1 | Pikachu 的 Extreme Speed 与所请求的配信/来源元数据冲突 |
| `RoC - pa8.txt` | BD | 55 | PLA 到 BDSP 的来源与转移数据、Alpha 标记及配信信息不匹配 |
| `RoC - pk5.txt` | SW/US/SN/OR/X/B2 各 4 | 每个目标版本单独计数 | BW 来源无效、Genesect 元数据冲突，以及后续世代训练家记忆/来源链不匹配 |

表中数量是失败的请求数，不是报告中的诊断条目数。同一只宝可梦可能报告多个错误，因此不能直接数诊断行；例如 Anubis PK3 的 X 目标和 PK5 的多个目标都出现过这种情况。

## 测试审计方式

`AutoModTests/TeamTests.cs` 现在对上述文件和目标版本逐项记录预期失败请求数，并检查失败产物仍是 `LegalizationResult.Failed` 且 `LegalityAnalysis.Valid` 为 `false`。同时校验代表性原因文本。发现新的失败或已知失败消失时，测试会报出对应文件、版本和失败样例；失败日志会在断言前写入。

这让长测能够显式区分已复现的历史样例问题和新回归，不会把这些失败产物当作合法宝可梦。

## 偶发性 PID/性格失败修复

重复生成 `Anubis transferred - pk7.txt` 时，US 目标偶尔会让 `Misdreavus (F)` 以 `PID-Nature mismatch.` 失败。根因是 Colosseum 影子宝可梦生成器在有限搜索窗口内未命中罕见但可行的闪光、性格和性别组合后，立即改用无约束生成；后续按请求写入性格时，PID 与性格不再匹配。

`EncounterShadow3Colo.SetPINGA_Regular` 现在会从四个独立随机种子分别尝试原始条件，再使用原有无约束兜底。`TeamTests` 不再豁免 `Misdreavus (F)`，US 目标必须回到零失败。这样保留了不可能请求的兜底行为，同时避免一次有限搜索未命中就放弃可实现的请求。
