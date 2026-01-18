# AutoLegalityMod 设置深度解析 (ALM Settings Deep Dive)

本文档不仅解释每个设置的含义，还深入解析其背后的**代码实现 (Implementation)** 和**工作原理 (Logic)**，帮助开发者和高级用户理解 ALM 是如何运作的。

## 1. 训练家设置 (Trainer Settings)

### AllowTrainerOverride
*   **含义**: 允许 Showdown 文本覆盖训练家信息。
*   **对应代码**: `PluginSettings.AllowTrainerOverride` -> `APILegality.AllowTrainerOverride`
*   **实现位置**: `APILegality.GetTrainer`
*   **核心逻辑**:
    ```csharp
    // APILegality.cs
    if (AllowTrainerOverride && regen is { HasTrainerSettings: true, Trainer: not null })
        return regen.Trainer.MutateLanguage(mutate, ver);
    ```
    程序检查当前处理的 `RegenTemplate` 是否包含训练家数据（解析自文本中的 `OT: xxx` / `TID: 12345` 等）。如果开启此选项且数据存在，直接使用该数据，跳过后续的数据库查找。

### UseTrainerFolder
*   **含义**: 启用基于 `trainers` 文件夹的训练家数据匹配。
*   **对应代码**: `PluginSettings.UseTrainerFolder` -> `APILegality.UseTrainerData`
*   **实现位置**: `APILegality.GetTrainer` -> `TrainerSettings.GetSavedTrainerData`
*   **核心逻辑**:
    1.  ALM 启动时，`TrainerSettings` 类会扫描与 `PKHeX.exe` 同目录下的 `trainers` 文件夹。
    2.  它递归加载文件夹内所有的 `.pk*` 文件，并将其注册到内存中的 `TrainerDatabase`。
    3.  当生成宝可梦时，`GetSavedTrainerData(generation, ...)` 会被调用。
    4.  数据库会查找是否有一个已注册的训练家文件匹配当前的**世代 (Generation)**、**版本 (Version)** 和**语言 (Language)**。
    5.  如果找到，就使用那个文件的 OT/TID/SID/性别。这允许你把自己的存档里的宝可梦放进去，生成的宝可梦就像是你亲手抓的一样。

## 2. 合法性设置 (Legality Settings)

### Timeout (超时)
*   **含义**: 生成单只宝可梦的最大允许时间（单位：秒）。
*   **对应代码**: `PluginSettings.Timeout` -> `APILegality.Timeout`
*   **实现位置**: `APILegality.GetLegalFromTemplate`
*   **核心逻辑**:
    ```csharp
    // APILegality.cs
    var timer = Stopwatch.StartNew();
    foreach (var enc in encounters)
    {
        if (timer.Elapsed.TotalSeconds >= Timeout)
        {
            satisfied = LegalizationResult.Timeout;
            return template;
        }
        // ... 继续尝试下一个遭遇
    }
    ```
    ALM 会遍历成百上千个可能的遭遇（Encounters）。如果某个遭遇通过极其复杂的遗传链（如 3 代遗传到 8 代）极其耗时，或者遭遇数量太多，导致总时间超过 `Timeout`，循环会被强制终止，返回超时错误。

### PrioritizeEncounters (遭遇优先级)
*   **含义**: 定义寻找合法来源的优先顺序。
*   **对应代码**: `PluginSettings.PrioritizeEncounters` -> `EncounterMovesetGenerator.PriorityList`
*   **实现位置**: `ShowdownSetLoader.SetAPILegalitySettings`
*   **核心逻辑**:
    当 ALM 生成可能的遭遇列表时，它会生成多种来源：孵蛋 (Egg)、定点 (Static)、野生 (Slot)、交换 (Trade)、配信 (Mystery)。
    此设置直接改变了这些遭遇在列表中的**排序**。
    例如，如果 `Egg` 排在 `Slot` 前面，且两者都能产生合法的皮卡丘，ALM 会先尝试处理 `Egg` 的遭遇。一旦 `Egg` 遭遇成功生成合法宝可梦，程序就会停止并返回结果（因为找到了一个合法的）。这意味着优先级高的来源更容易被选中。

### EnableEasterEggs (彩蛋)
*   **含义**: 失败时生成“梗”宝可梦。
*   **对应代码**: `PluginSettings.EnableEasterEggs` -> `Legalizer.EnableEasterEggs`
*   **实现位置**: `Legalizer.Legalize`
*   **核心逻辑**:
    当 `GetLegalFromSet` 返回的状态不是 `Regenerated`（即失败或超时）时：
    ```csharp
    // Legalizer.cs
    if (EnableEasterEggs)
    {
        var easteregg = tr.GetEasterEggFromSet(set, template);
        return almres with { Created = easteregg };
    }
    ```
    它会根据 `EasterEggs.cs` 中的表（如 Gen 4 -> Bidoof），强制把返回的宝可梦替换为那只“嘲讽”宝可梦，虽然标记为失败，但你的箱子里会出现这只宝可梦。

## 3. 定制化设置 (Customization Settings)

### ForceSpecifiedBall (强制球种)
*   **含义**: 强制使用文本中指定的球种，即使它可能导致合法性问题或需要特殊检查。
*   **对应代码**: `PluginSettings.ForceSpecifiedBall` -> `APILegality.ForceSpecifiedBall`
*   **实现位置**: `APILegality.IsRequestedBallValid`
*   **核心逻辑**:
    ```csharp
    // APILegality.cs
    if (set is RegenTemplate rt && enc.FixedBall != Ball.None && ForceSpecifiedBall)
    {
        var reqball = rt.Regen.Extra.Ball;
        if (reqball != enc.FixedBall) return false;
    }
    ```
    它的作用是**双向**的：
    1.  如果在 Showdown 中指定了球，且该遭遇（如活动配信）强制绑定了另一种球（FixedBall，如贵重球），ALM 会**拒绝**这个遭遇，因为它不匹配你强制要求的球。
    2.  如果遭遇没有绑定球（如野生遭遇），ALM 会在后续步骤（`SetSuggestedBall`）中强制应用你要求的球。

### SetMatchingBalls (自动球种匹配)
*   **含义**: 未指定球种时，根据颜色自动选择。
*   **对应代码**: `PluginSettings.SetMatchingBalls` -> `APILegality.SetMatchingBalls`
*   **实现位置**: `APILegality.ApplySetDetails` -> `PKM.SetSuggestedBall`
*   **核心逻辑**:
    在合法化流程的最后阶段（Aesthetics），如果 Showdown 文本没有指定 `Ball: xxx`：
    *   `True`: 调用 `Aesthetics.GetMatchingBall`，根据宝可梦的颜色（如 Kyogre 是蓝色）自动选择颜色相近的合法球种（如 Dive Ball 或 Net Ball）。
    *   `False`: 默认使用标准红白球 (Poké Ball)。

### GameVersionPriority (版本优先级)
*   **含义**: 选择来源版本的策略。
*   **对应代码**: `PluginSettings.GameVersionPriority` -> `APILegality.GameVersionPriority`
*   **实现位置**: `APILegality.FilteredGameList`
*   **核心逻辑**:
    在获取遭遇列表前，ALM 先列出所有可能的游戏版本。此设置决定这个列表的排序：
    *   `NewestFirst`: `[SV, SwSh, USUM, SM...]`。ALM 会先尝试在该宝可梦最新的登场作品中生成它。
    *   `NativeOnly`: 仅尝试当前存档的版本。
    这直接影响宝可梦的**来源标记**（Origin Game）。

## 4. 连接设置 (Connection Settings)

*   **含义**: 这部分主要由 `LiveHeXController` 使用，不直接影响合法化逻辑，而是影响 LiveHeX 插件如何连接 Switch。
*   **LatestIP / Port**: 简单的字符串存储，用于 UI 回填。
