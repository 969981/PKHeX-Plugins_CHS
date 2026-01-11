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
