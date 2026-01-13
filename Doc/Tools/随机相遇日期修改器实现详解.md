# 随机相遇日期修改器实现详解

本文档详细解析了“梦想佳小工具”插件中“随机相遇日期修改器”功能的实现细节。该功能允许用户为指定箱子范围内的宝可梦批量生成随机的相遇日期 (Met Date)。

## 1. 功能概述

*   **入口**: 插件菜单 -> 梦想佳小工具 -> 箱子批量随机相遇日期。
*   **目标**: 批量修改宝可梦的 `MetDate` 属性。
*   **约束**:
    *   支持自定义日期范围（起始日期 ~ 结束日期）。
    *   支持选择应用范围（所有箱子 或 指定起止箱子）。
    *   **智能修正**: 如果修改后的相遇日期早于蛋生成日期 (Egg Met Date)，会自动更新蛋日期。
    *   **世代保护**: 自动跳过不支持相遇日期的第 3 世代及更早的宝可梦。

## 2. 涉及文件

实现该功能主要涉及以下三个文件：

1.  **`AutoLegalityMod\Plugins\CustomTools.cs`**: 插件主逻辑文件，包含菜单入口和批量处理算法。
2.  **`AutoLegalityMod\GUI\RandomMetDateModifier.cs`**: 用户交互界面逻辑。
3.  **`AutoLegalityMod\GUI\RandomMetDateModifier.Designer.cs`**: 界面布局定义。

## 3. 实现细节

### 3.1 用户界面 (`RandomMetDateModifier`)

我们设计了一个模态对话框 (`Form`) 来获取用户输入。

*   **日期选择**: 使用两个 `DateTimePicker` 控件，分别对应起始日期 (`dtpStart`) 和结束日期 (`dtpEnd`)。
*   **箱子选择**:
    *   提供一个复选框 `chkAllBoxes` (“所有箱子”)。
    *   两个 `NumericUpDown` 控件用于指定 `StartBox` 和 `EndBox`。
    *   **联动逻辑**: 当勾选“所有箱子”时，禁用数字输入框，防止歧义。
*   **输入校验**: 在点击“应用”时，检查：
    *   起始日期是否晚于结束日期。
    *   起始箱子是否大于结束箱子（仅在非全选模式下）。

### 3.2 核心逻辑 (`CustomTools.cs`)

主处理逻辑位于 `RandomizeMetDateBoxes` 方法中。

#### A. 参数获取与初始化
代码首先弹出 UI 获取用户设定的范围，并计算日期差值（`range`）：
```csharp
using var prompt = new AutoModPlugins.GUI.RandomMetDateModifier(sav.BoxCount);
if (prompt.ShowDialog() != DialogResult.OK) return;

// ... 获取 startBox, endBox ...
var dateStart = prompt.StartDate;
var dateEnd = prompt.EndDate;

// 确保日期顺序正确
if (dateStart > dateEnd) (dateStart, dateEnd) = (dateEnd, dateStart);
int range = (dateEnd - dateStart).Days;
```

#### B. 遍历与过滤
使用双重循环遍历指定箱子和槽位。
**关键过滤**: 跳过空槽位、非法校验和以及 **第 3 世代及以下即 (GBA/GB)** 的宝可梦，因为它们根本没有“相遇日期”这个数据结构。
```csharp
if (pk.Species == 0 || !pk.ChecksumValid) continue;

// 【关键】Gen 3 及以下没有 Met Date，必须跳过防止逻辑错误
if (pk.Format < 4) continue;
```

#### C. 随机化与类型转换
使用 `Util.Rand.Next` 生成随机天数偏移。
**注意**: `PKM.MetDate` 在底层通常使用 `DateOnly` 类型（取决于 PKHeX 版本，最新版已全面转向 `DateOnly`），因此需要从 `DateTime` 转换。
```csharp
var randDays = Util.Rand.Next(range + 1);
var newDate = dateStart.AddDays(randDays);
var newDateOnly = DateOnly.FromDateTime(newDate); // 转换为 DateOnly

pk.MetDate = newDateOnly;
```

#### D. 蛋日期一致性维护
在宝可梦的数据结构中，如果它是孵化出来的，会有两个日期：`MetDate` (孵化/相遇日期) 和 `EggMetDate` (也就是获得蛋的日期)。
逻辑上，**获得蛋的日期不可能晚于孵化日期**。为了保持合法性，如果随机生成的新相遇日期早于原有的蛋日期，我们必须同步将蛋日期提前。
```csharp
// 如果存在蛋日期且蛋日期 > 新的相遇日期，则修正蛋日期
if (pk.EggLocation != 0 && pk.EggMetDate > pk.MetDate)
    pk.EggMetDate = pk.MetDate;
```

#### E. 保存与刷新
最后调用 `pk.Heal()` 刷新校验和，并标记存档已修改。
```csharp
pk.Heal(); // 刷新 Checksum
modified = true;
// ...
if (modified) sav.SetBoxData(data, i); // 保存回存档
```

## 4. 总结

该功能的实现遵循了 PKHeX 插件开发的标准模式：**UI 获取参数 -> 遍历数据 -> 逻辑判断与修改 -> 刷新与保存**。特别注意了跨世代数据结构的差异（Gen 3 Skip）和内部逻辑的一致性（Egg Date Fix），确保了修改的安全性。
