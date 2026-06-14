# AutoLegalityMod 设置选项详解 (ALM Settings Guide)

本文档详细解析了 AutoLegalityMod (ALM) 的所有配置选项。你可以在 PKHeX 的菜单栏 `Tools` -> `Auto-Legality Mod` -> `Settings` 中找到这些设置。

> **注意**: 修改设置后，ALM 会自动将配置保存到 `almconfig.json` 文件中。

## 1. 训练家设置 (Trainer Settings)

这些设置控制生成的宝可梦的初训家 (Original Trainer, OT) 信息。

*   **AllowTrainerOverride**
    *   **含义**: 允许通过 Showdown 文本（如 `OT: Ash`、`TID: 12345`）覆盖下面的默认训练家数据。
    *   **默认**: `True`
    *   **推荐**: 保持开启，以便灵活生成特定训练家的宝可梦。
*   **UseTrainerFolder**
    *   **含义**: 启用基于 `trainers` 文件夹的高级匹配功能。如果开启，ALM 会优先尝试从该文件夹中读取真实存档的训练家信息（如 TID/SID/性别/游戏版本匹配的存档），从而生成合法的“自己 ID”的宝可梦。
    *   **默认**: `True`
*   **DefaultOT / DefaultTID16 / DefaultSID16**
    *   **含义**: 如果没有通过 Showdown 指定，也没有找到匹配的真实存档数据，将使用这些默认值作为初训家信息。
    *   **默认**: `ALM` / `54321` / `12345`

## 2. 连接设置 (Connection Settings)

控制 LiveHeX 与 Switch 的连接。

*   **LatestIP / LatestPort**
    *   **含义**: 记录上次成功连接的 Switch IP 地址和端口。
    *   **默认**: `192.168.1.65` / `6000`

## 3. 合法性设置 (Legality Settings)

控制如何生成合法的宝可梦数据。

*   **Timeout**
    *   **含义**: 生成每只宝可梦的最大计算时间（秒）。如果超过此时间仍未找到合法路径，将视为失败。
    *   **默认**: `15` 秒
    *   **建议**: 如果经常遇到超时，可适当增加到 30 秒。
*   **PrioritizeEncounters**
    *   **含义**: 定义寻找合法来源的优先顺序。
    *   **默认顺序**: 
        1.  `Egg` (孵蛋)
        2.  `Static` (定点/神兽)
        3.  `Trade` (游戏内交换)
        4.  `Slot` (野生遭遇)
        5.  `Mystery` (神秘礼物/配信)
    *   **作用**: 例如你想生成一只皮卡丘，它既可以孵蛋也可以野外抓。如果你把 `Egg` 排在第一，ALM 会优先生成一只孵蛋的皮卡丘（通常个体值更好）。
*   **EnableEasterEggs**
    *   **含义**: 如果宝可梦无法合法化（失败），是否生成一只“彩蛋宝可梦”（如大牙狸）来提示错误。
    *   **默认**: `False` (源码中可能为 True，视版本而定)

## 4. 定制化设置 (Customization Settings)

控制生成宝可梦的外观和非战斗细节。

*   **MatchRequestedBuild**
    *   **含义**: 请求构筑匹配总开关。开启后，ALM 会尽量按照导入模板里的性格、努力值、招式与个体要求去生成；关闭后，会优先放宽这些约束来先拿到合法结果。
    *   **默认**: `True`
    *   **说明**: 下面的 `RequestedNatureMatchPolicy` 和 `MatchRequestedEVs` 只会在它开启时生效。
*   **RequestedNatureMatchPolicy**
    *   **含义**: 控制“请求性格”怎么匹配。
    *   **默认**: `AllowMintAdjusted`
    *   **选项**:
        *   `Ignore`: 不把请求性格当成约束，生成时允许直接忽略模板性格。
        *   `NativeOnly`: 只接受原生性格命中请求性格，不使用薄荷修正来兜底。
        *   `AllowMintAdjusted`: 先尝试原生性格；如果目标版本支持能力修正性格，再允许用 `StatNature` 达成请求性格效果。
    *   **适用说明**: 对 `SWSH / BDSP / PLA / SV` 这类支持能力修正性格的格式，推荐保持 `AllowMintAdjusted`，这样更容易保住对战向性格效果。
*   **MatchRequestedEVs**
    *   **含义**: 是否在成功生成后写入导入模板里的请求努力值。
    *   **默认**: `True`
    *   **说明**: 它的优先级低于性格策略。也就是 ALM 会先决定性格是否原生命中、是否允许薄荷修正，再决定是否保留模板 EV。
*   **ConstrainedIVStrategy**
    *   **含义**: 控制三至五代这类 PID/个体值相关性较强的场景里，如何处理请求 IV。
    *   **默认**: `StrictRequestedIVs`
    *   **选项**:
        *   `StrictRequestedIVs`: 保持原本的请求 IV 语义，不额外为了高个体而重复挑选候选。
        *   `PreferHighestLegalIVs`: 在强相关场景里保住合法性与请求性格后，额外多找几次合法候选，并优先选择天然 IV 更高的结果。
        *   `PreferHighestLegalIVsPreserveCompetitiveZeroes`: 在当前已覆盖的强相关旧世代场景里，继续追求更高天然 IV，但会优先保住显式请求的 `0 Atk / 0 Spe`。
    *   **当前覆盖范围**: 目前已经覆盖旧世代普通遭遇、高相关的旧世代闪光场景，以及旧世代配信/特殊蛋场景；现代世代与更多特殊来源还会继续扩。
*   **ForceSpecifiedBall**
    *   **含义**: 如果 Showdown 文本里指定了球种（如 `Ball: Love Ball`），强制尝试使用该球种，即使它不合法（这可能导致最终生成的宝可梦不合法）。
    *   **默认**: `True`
*   **GameVersionPriority**
    *   **含义**: 当有多个游戏版本都能获得该宝可梦时，优先选择哪个版本。
    *   **选项**:
        *   `NewestFirst`: 最新的版本优先（例如优先选 朱紫，然后是 剑盾）。
        *   `NativeOnly`: 仅使用当前存档的游戏版本。
    *   **默认**: `NewestFirst`
*   **SetAllLegalRibbons**
    *   **含义**: 自动给生成的宝可梦戴上所有合法的奖章（缎带）。
    *   **默认**: `True`
*   **SetMatchingBalls**
    *   **含义**: 如果未指定球种，尝试根据宝可梦的配色自动选择最匹配的球（例如给水系宝可梦配诱饵球或潜水球）。
    *   **默认**: `True`
*   **ForceLevel100for50**
    *   **含义**: 如果 Showdown 文本写了 `Level: 50`，强制改为 100 级生成（为了把皇冠用的满个体值练好，或者单纯为了满级）。
    *   **默认**: `True`

### 4.1 当前这轮已落地的构筑匹配逻辑

本轮已经实装的行为如下：

*   如果 `MatchRequestedBuild = False`，ALM 会放宽模板性格、招式与个体要求，并跳过请求 EV。
*   如果 `RequestedNatureMatchPolicy = Ignore`，ALM 会忽略模板性格，但仍可继续按当前设置处理其他部分。
*   如果 `RequestedNatureMatchPolicy = NativeOnly`，ALM 会尽量保住原生性格，不会额外使用薄荷性格来凑请求性格。
*   如果 `RequestedNatureMatchPolicy = AllowMintAdjusted`，在支持 `StatNature` 的格式里，会优先尝试保住请求性格效果。
*   如果 `MatchRequestedEVs = False`，即使模板写了 EV，也不会在最终结果里强制写入这些努力值。
*   如果 `ConstrainedIVStrategy = PreferHighestLegalIVs`，在当前已覆盖的旧世代普通遭遇、高相关闪光场景与旧世代配信/特殊蛋场景里，ALM 不再满足于“第一个合法结果”，而是会继续抽样并优先挑选天然 IV 更高的合法候选。
*   如果 `ConstrainedIVStrategy = PreferHighestLegalIVsPreserveCompetitiveZeroes`，在当前已覆盖的旧世代场景里，ALM 会尽量同时保住更高天然 IV 与显式请求的 `0 Atk / 0 Spe`，包括相同的旧世代配信/特殊蛋路径。

尚未在这轮实装的部分：

*   更广泛的三四代配信本体与其它特殊相关性来源的高 IV 候选优化。

## 5. 活体图鉴设置 (Living Dex Settings)

专用于 "Generate Living Dex" 功能。

*   **IncludeForms**: 是否生成所有形态（如未知图腾所有字母）。
*   **SetShiny**: 是否全部生成闪光。
*   **SetAlpha**: 是否生成头目（仅限阿尔宙斯传说）。

## 6. 杂项 (Miscellaneous)

*   **UseCompetitiveMarkings**
    *   **含义**: 自动根据个体值涂写“标记”（蓝色达标，红色未达标）。
    *   **默认**: `True`
*   **ImportFormat**
    *   **含义**: 导出 Showdown 文本时的格式风格。
