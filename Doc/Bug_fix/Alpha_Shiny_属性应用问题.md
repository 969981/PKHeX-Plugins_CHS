# Alpha/Shiny 属性应用 Bug 分析与解决

## 问题描述

用户反馈：使用 `Alpha: Yes` 和 `Shiny: Yes` 属性时，生成的宝可梦没有正确应用这些属性。

**诊断结果：**
```
ShowdownSet解析结果:
  Species: 445    ← ✅ 物种正确识别
  Shiny: False    ← ❌ Alpha 被忽略了

生成结果: Regenerated
IsAlpha: False    ← ❌ 最终宝可梦没有头目属性
```

## 根本原因

### ⚠️ PKHeX.Core 的 `ShowdownSet` 不支持 `Alpha: Yes`！

`Alpha: Yes` 不是标准 Showdown 格式，PKHeX.Core 的 `ShowdownSet` 解析器只识别标准属性。

**但是！** ALM 的 `RegenTemplate` **确实支持** `Alpha: Yes`。

问题在于：**没有使用正确的 ALM 封装方法**。

## 解决方案

### ❌ 错误代码（Alpha 不生效）

```csharp
// 直接使用 ShowdownSet - Alpha: Yes 会被忽略！
var showdown = new ShowdownSet(text);
var pk = sav.GetLegal(showdown);  // ❌ Alpha 不会生效
```

### ✅ 正确代码（Alpha 生效）

```csharp
// 使用 RegenTemplate 包装器
var showdown = new ShowdownSet(text);
var regenTemplate = new RegenTemplate(showdown);  // ✅ 这里解析 Alpha: Yes
var almres = sav.GetLegalFromSet(regenTemplate);  // ✅ 正确应用 Alpha
var pk = almres.Created;

// 验证
if (pk is IAlphaReadOnly alpha)
{
    Console.WriteLine($"IsAlpha: {alpha.IsAlpha}");  // True
}
```

## 解析流程图

```
输入文本: "Garchomp\nAlpha: Yes"
              ↓
┌─────────────────────────────────────────────────────────┐
│  ShowdownSet (PKHeX.Core)                               │
│  ├── Species: 445 ✅                                    │
│  ├── Shiny: False                                       │
│  └── InvalidLines: ["Alpha: Yes"] ← 无法识别的行       │
└─────────────────────────────────────────────────────────┘
              ↓
┌─────────────────────────────────────────────────────────┐
│  RegenTemplate (ALM)                        ⭐ 关键步骤 │
│  ├── 读取 ShowdownSet.InvalidLines                      │
│  ├── 解析 "Alpha: Yes" → Regen.Extra.Alpha = true       │
│  └── 保存到 Regen 对象                                  │
└─────────────────────────────────────────────────────────┘
              ↓
┌─────────────────────────────────────────────────────────┐
│  GetLegalFromSet (ALM)                                  │
│  ├── IsRequestedAlphaValid() 过滤只保留 Alpha 遭遇      │
│  ├── 生成符合条件的宝可梦                               │
│  └── 返回 IsAlpha = true 的 PA8                         │
└─────────────────────────────────────────────────────────┘
```

## 测试验证

我们的单元测试已验证 ALM 正确支持 `Alpha: Yes`：

```
PLAAlphaGeneration_ShouldPreserveAlphaStatus: ✅ PASSED
  Species: 445
  HasExtraSettings: True
  Extra.Alpha: True
  Status: Regenerated
  PKM Type: PA8
  PKM IsAlpha: True  ← ✅ 正确！
  Is Legal: True
```

## 备选方案

如果 `Alpha: Yes` 仍然不行，可使用批处理命令：

```
Garchomp
.IsAlpha=true
```

批处理命令 `.IsAlpha=true` 直接设置 PKM 属性，不依赖遭遇数据。

## 前置条件

1. **游戏版本必须是 PLA 或 ZA**
   - 其他游戏（SV, SWSH 等）不支持头目

2. **必须使用 ALM 的方法**
   - `RegenTemplate` 包装器
   - `GetLegalFromSet` 方法

3. **该宝可梦必须有头目遭遇**
   - 不是所有宝可梦都有头目遭遇数据

## 相关文档

- [ALM 扩展语法参考](../Showdown/ALM_扩展语法参考.md)

---
*文档更新日期: 2026-02-08*
