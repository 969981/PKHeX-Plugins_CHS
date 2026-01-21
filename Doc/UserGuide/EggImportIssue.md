# 蛋导入失败问题分析与修复方案

## 问题描述

当用户尝试使用从 PKHeX 复制的蛋 Showdown 文本导入时：

```text
蛋 (Bulbasaur) (F)
Ability: Overgrow
Level: 1
Friendship: 0
Tera Type: Poison
Careful Nature
- Tackle
- Growl
```

AutoMod 报错：**"Set Invalid: 没有可用的匹配遭遇：已耗尽 550/552 个可能的遭遇"**

---

## 根本原因

| 导出方式 | 包含 `.IsEgg=True`？ | 结果 |
|---|---|---|
| PKHeX 右键 -> 复制 Showdown | ❌ 不包含 | 导入失败 |
| `new RegenTemplate(pkm).Text` | ✅ 包含 | 导入成功 |

**原因**：PKHeX 的标准 `ShowdownSet` 类只导出标准 Showdown 格式，不包含 AutoMod 扩展字段。

"蛋" 只是**昵称**，不是指令。AutoMod 看到 `Bulbasaur` 后会尝试查找野生遭遇，但 Bulbasaur 在 Gen 9 中没有野生遭遇，所以失败。

---

## 解决方案

### 方法 1：手动添加 `.IsEgg=True`（推荐）

在 Showdown 文本末尾添加批量命令：

```text
Bulbasaur (F)
Ability: Overgrow
Level: 1
Careful Nature
.IsEgg=True
- Tackle
- Growl
```

**或者**使用 `Egg: Yes` 格式：

```text
Bulbasaur (F)
Ability: Overgrow
Level: 1
Careful Nature
Egg: Yes
- Tackle
- Growl
```

### 方法 2：使用 AutoMod 的"导出到剪贴板"功能

如果 AutoMod 提供了专门的导出功能,它会使用 `RegenTemplate` 来生成包含 `.IsEgg=True` 的完整文本。

### 方法 3：移除不必要的字段

对于蛋来说，以下字段通常不需要（或会被重新计算）：
- `Nickname: 蛋` - 移除，让系统自动设置
- `Friendship: 0` - 移除，系统会设置孵化周期
- `Tera Type` - 可选

**简化后的格式**：

```text
Bulbasaur (F)
Ability: Overgrow
Level: 1
Careful Nature
Egg: Yes
```

---

## 技术细节

### 为什么 `Egg: Yes` 和 `.IsEgg=True` 都能工作？

| 语法 | 解析位置 | 处理方式 |
|---|---|---|
| `Egg: Yes` | `RegenSetting.IngestSetting()` | 设置 `Extra.Egg = true` |
| `.IsEgg=True` | `RegenSet` 构造函数 | 添加到 `Batch.Instructions` |

两者最终都会在 `APILegality.GeneratePKMs()` 中被检测，当 `regen.Regen.Extra.Egg` 为 `true` 或批量指令包含 `.IsEgg` 时，系统会调用 `GenerateEgg()` 而不是 `GeneratePKMs()`。

### 推荐的标准格式

```text
物种名 @ 持有物品
Ability: 特性名
Level: 1
Nature: 性格
Shiny: Yes/Star/Square  (可选)
Ball: 球种名           (可选)
Egg: Yes               (必填 - 触发蛋生成)
- 招式1
- 招式2
- 招式3
- 招式4
```




---

```md
问题已修复！

根本原因：APILegality.cs 中的蛋生成触发逻辑只检查 rs.Regen.Extra.Egg（对应 Egg: Yes 语法），完全忽略了批量指令中的 .IsEgg=True。

修复内容：

csharp
// 修改前
if (set is RegenTemplate rs && rs.Regen.Extra.Egg)
// 修改后
bool isEggRequest = set is RegenTemplate rs && 
    (rs.Regen.Extra.Egg || rs.Regen.Batch.Instructions.Any(
        i => i.PropertyName == "IsEgg" && i.PropertyValue.Equals("True", StringComparison.OrdinalIgnoreCase)));
测试结果：

IsEggBatchCommand ✅ 通过
EggYesSyntax ✅ 通过
现在两种语法都能正确触发蛋生成：

Egg: Yes
.IsEgg=True
APILegality.cs
Open

```



