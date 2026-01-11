# 一键合法化与彩蛋机制详解 (Auto-Legality & Easter Eggs)

本文档详细解析了 AutoLegalityMod 如何处理 Showdown 文本的合法化转换，以及当合法化失败时触发的“彩蛋 (Easter Egg)”机制。

## 1. 合法化流程 (The Legality Process)

当你在 LiveHeX 中“导入”或“合法化”一只宝可梦时，核心流程如下：

### A. 准备阶段
代码入口：`Legalizer.ImportToExisting` 或 `GetLegalFromSet`。
1.  **解析**: 将 Showdown 文本转换为 `RegenTemplate`。
2.  **空白实例化**: 根据当前游戏版本，创建一个“白板” (Blank) 宝可梦。
3.  **优化**: 调用 `EncounterMovesetGenerator.OptimizeCriteria` 来预判最佳的寻找策略（例如如果是孵蛋，优化 IV 搜索）。

### B. 尝试生成 (TryAPIConvert)
这是最关键的一步，调用 `tr.TryAPIConvert()`：

1.  **寻找遭遇**: `APILegality` 会遍历数据库，寻找能满足 Showdown 设定（特别是招式）的所有遭遇。
2.  **筛选与匹配**:
    *   **成功 (LegalizationResult.Regenerated)**: 找到匹配的遭遇，填充数值，返回合法宝可梦。
    *   **失败 (Timeout / Failed)**: 遍历了所有可能的遭遇，或者超过了设定时间 (Timeout)，仍无法生成合法的组合。

---

## 2. 失败处理与彩蛋 (Failure & Easter Eggs)

当合法化失败时，插件不会直接报错崩溃，而是根据设置决定是否“玩个梗”。

**控制开关**: `Legalizer.EnableEasterEggs` (默认为 `true`)

### A. 什么时候会失败？ (Failure Scenarios)
1.  **招式不合法**: 你给皮卡丘配了“大字爆炎”，没有任何遭遇能学会。
2.  **版本不匹配**: 你要在《宝可梦 红/蓝》里生成一只基格尔德。
3.  **组合冲突**: 要一只“梦特 + 甜蜜球 + 3代定点教学招式”的组合，但这在历史上从未同时实现过。
4.  **超时**: 计算太过复杂（如极其复杂的遗传链），在 15 秒内没算出来。

### B. 彩蛋生成逻辑 (Easter Egg Generation)
如果在 `GetLegalFromSet` 中发现状态不是 `Regenerated` 且开启了彩蛋：

```csharp
// Legalizer.cs
if (EnableEasterEggs)
{
    var easteregg = tr.GetEasterEggFromSet(set, template);
    return almres with { Created = easteregg };
}
```

程序会调用 `EasterEggs.cs` 生成一只带有嘲讽意味的“彩蛋宝可梦”，并把它**强制**塞进你的箱子里。虽然箱子里有了这只宝可梦，但 API 返回的状态依然是 `Failed`，并且错误日志会记录。

### C. 彩蛋列表 (Meme List)
插件根据当前连接的游戏版本，生成特定的“梗”物种和昵称：

| 世代/游戏        | 梗物种 (Species)    | 默认昵称 (Nickname) | 含义/出处                               |
| :--------------- | :------------------ | :------------------ | :-------------------------------------- |
| **Gen 1**        | 地鼠 (Diglett)      | "HOWDOIHAK"         | "How do I hack?" (远古梗)               |
| **Gen 2**        | 壶壶 (Shuckle)      | "DONT FCKLE"        | "Don't fuckle with Shuckle"             |
| **Gen 3**        | 乐天河童 (Ludicolo) | "CANTA"             | 像 Miror B 一样跳舞                     |
| **Gen 4**        | 大牙狸 (Bidoof)     | "U R A DOOF"        | "You are a doofus" (你是笨蛋)           |
| **Gen 5**        | 泥巴鱼 (Stunfisk)   | "PANCAKE"           | 像煎饼一样                              |
| **Gen 7**        | 科斯莫古 (Cosmog)   | "GET IN BAG"        | "Get in the bag, Nebby!" (莉莉艾的名言) |
| **Gen 8 (SwSh)** | 咬咬龟 (Chewtle)    | "CUTLE"             | 谐音梗                                  |
| **BDSP**         | 大牙狸 (Bidoof)     | "CHIBIDOOF"         | 二头身大牙狸                            |
| **PLA**          | 多边兽 (Porygon)    | "BAD DATA BOI"      | 洗翠地区不该存在的电子数据              |
| **Gen 9 (SV)**   | 海地鼠 (Wiglett)    | "WIGGLE"            | 摇摆                                    |
| **其他**         | 梦幻 (Mew)          | "OwG"               | 默认保底                                |

### 3. 如何关闭彩蛋？
如果你是一个严肃的开发者或用户，不想要这些嘲讽，可以在代码中设置：
```csharp
Legalizer.EnableEasterEggs = false;
```
这样失败时，程序将不会返回任何宝可梦（通常导致空槽位或错误弹窗），而不是生成一只大牙狸嘲讽你。
