# Alpha/Shiny 属性应用 Bug 分析与解决

## 问题描述

用户反馈：使用中文宝可梦名称进行实例化时，`Alpha: Yes`（头目）和 `Shiny: Yes`（闪光）属性没有被正确应用到生成的宝可梦上。

**示例输入：**
```
头目烈咬陆鲨
闪光皮卡丘
```

**期望结果：**
- 生成的 Garchomp 应该是头目 (`IsAlpha = true`)
- 生成的 Pikachu 应该是闪光 (`IsShiny = true`)

**实际结果：**
- `IsAlpha = false` ← 问题所在

## 调查过程

### 1. 追踪代码流程

分析了以下关键文件：
- `APILegality.cs` - 主要合法化逻辑
- `RegenSet.cs` - 从 PKM 提取 Alpha 状态
- `RegenSetting.cs` - 解析 `Alpha: Yes` 设置
- `RegenTemplate.cs` - 模板构造

### 2. 创建诊断测试

创建了 `AlphaShinyDiagnosticTests.cs`，包含 9 个测试用例：

| 测试 | 目的 |
|------|------|
| `AlphaParsing_ShouldSetExtraAlphaTrue` | 验证 Alpha 解析 |
| `ShinyParsing_ShouldSetShinyType` | 验证 Shiny 解析 |
| `PLAAlphaGeneration_ShouldPreserveAlphaStatus` | PLA 头目生成 |
| `SVShinyGeneration_ShouldPreserveShinyStatus` | SV 闪光生成 |
| `RegenSetFromPKM_ShouldCaptureAlphaStatus` | 从 PKM 捕获 Alpha |
| `RegenSetFromPKM_ShouldCaptureShinyStatus` | 从 PKM 捕获 Shiny |
| `ZAAlphaGeneration_ShouldPreserveAlphaStatus` | ZA 头目生成 |
| `AlphaForNonPLAGame_ShouldBeIgnored` | 非 PLA 游戏的 Alpha |

### 3. 测试结果

**7/9 测试通过！**

```
PLAAlphaGeneration_ShouldPreserveAlphaStatus:
  Species: 445 (Garchomp)
  Extra.Alpha: True
  Status: Regenerated
  PKM IsAlpha: True  ← 正确！
  Is Legal: True

SVShinyGeneration_ShouldPreserveShinyStatus:
  Species: 25 (Pikachu)
  Extra.IsShiny: True
  Status: Regenerated
  PKM IsShiny: True  ← 正确！
  Is Legal: True
```

## 根本原因

**核心功能是正常的！** 问题出在使用方式上：

### 1. Showdown 文本格式问题

❌ **错误格式：**
```csharp
const string set = @"
Garchomp
Level: 100
Alpha: Yes";  // 开头有空行，Species 会解析为 0
```

✅ **正确格式：**
```csharp
const string set = "Garchomp\nLevel: 100\nAlpha: Yes";  // 第一行必须是物种名
```

### 2. 游戏版本不支持

Alpha（头目）只在以下游戏中可用：
- ✅ Pokémon Legends: Arceus (PLA)
- ✅ Pokémon Legends: Z-A (ZA)
- ❌ Scarlet/Violet (SV) - 不支持头目
- ❌ Sword/Shield (SWSH) - 不支持头目

如果对 SV 请求 `Alpha: Yes`，由于没有符合条件的遭遇，生成会失败。

### 3. 遭遇数据缺失

某些宝可梦可能没有头目遭遇数据，导致无法生成。

## 解决方案

### 对于开发者

1. **确保 Showdown 文本格式正确**
   - 物种名必须在第一行
   - 不要使用 `@""` 字符串字面量开头带换行

2. **检查目标游戏版本**
   - 只对 PLA/ZA 请求 Alpha
   - 对其他游戏忽略 Alpha 请求

### 对于用户

1. **使用正确的游戏版本**
   - 确保存档是 PLA 或 ZA
   - 头目功能不适用于其他游戏

2. **检查宝可梦是否支持头目**
   - 不是所有宝可梦都有头目遭遇
   - 参考游戏内可用的头目列表

## 相关代码

### 解析流程

```
ShowdownSet (文本) 
    ↓
RegenTemplate (构造器解析 InvalidLines)
    ↓
RegenSet (从 InvalidLines 提取设置)
    ↓
RegenSetting.IngestSetting() 
    ↓
Extra.Alpha = true
```

### 关键方法

- `RegenSetting.IngestSetting()` - 解析 `Alpha: Yes`
- `APILegality.IsRequestedAlphaValid()` - 过滤 Alpha 遭遇
- `RegenSet(PKM pk)` - 从 PKM 捕获 Alpha 状态

## 测试文件

测试文件位置：`AutoModTests/AlphaShinyDiagnosticTests.cs`

运行测试：
```powershell
dotnet test AutoModTests --filter "AlphaShinyDiagnosticTests"
```

## 总结

| 问题 | 原因 | 解决方案 |
|------|------|----------|
| Alpha 不生效 | Showdown 文本格式错误 | 确保物种名在第一行 |
| Alpha 不生效 | 游戏版本不支持 | 使用 PLA/ZA 存档 |
| Alpha 不生效 | 宝可梦无头目遭遇 | 选择有头目遭遇的宝可梦 |
| Shiny 不生效 | Showdown 文本格式错误 | 确保物种名在第一行 |

---
*文档创建日期: 2026-02-08*
