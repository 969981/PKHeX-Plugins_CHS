# 批量性别编辑功能 (Batch Gender Editing)

## 功能概述

在"梦想佳小工具 → Box Tools"子菜单中新增四个批量性别编辑操作：

| 菜单项 | 英文标识 | 功能 |
|--------|----------|------|
| 箱子批量设为公 | Set All Male for Boxes | 将所有盒子宝可梦设为♂ |
| 箱子批量设为母 | Set All Female for Boxes | 将所有盒子宝可梦设为♀ |
| 箱子批量随机性别 | Randomize Gender for Boxes | 真随机分配♂或♀（50/50概率） |
| 箱子批量翻转性别 | Flip Gender for Boxes | 翻转当前性别（♂↔♀） |

## 涉及文件

| 文件 | 变动类型 |
|------|----------|
| `CustomTools.Gender.cs` | 新建 — 核心逻辑 |
| `CustomTools.cs` | 修改 — 菜单注册 |
| `Resources.resx` / `Resources.Designer.cs` | 修改 — 图标资源 |
| `almlang_*.txt` (9个语言) | 修改 — 本地化 |
| `GenderEditTests.cs` | 新建 — 单元测试 |
| `img_source/icon_gender_*.png` | 新建 — 高分辨率图标 |
| `img/icon_gender_*.png` | 新建 — 32×32 图标 |

## 核心设计

### 性别判断 — `HasDualGender(PKM pk)`

通过 `PersonalInfo` 属性判断宝可梦是否支持多种性别：

```csharp
internal static bool HasDualGender(PKM pk)
{
    var pi = pk.PersonalInfo;
    return !pi.OnlyMale && !pi.OnlyFemale && !pi.Genderless;
}
```

跳过以下宝可梦：
- **无性别** (`Genderless`)：磁怪、巨金怪等
- **仅♂** (`OnlyMale`)：尼多力诺、铁甲暴龙等
- **仅♀** (`OnlyFemale`)：尼多后、袋兽等

### 性别变更 — `TrySetGender(PKM pk, byte targetGender)`

```csharp
internal static bool TrySetGender(PKM pk, byte targetGender)
{
    byte original = pk.Gender;
    if (original == targetGender)
        return false;

    pk.Gender = targetGender;
    pk.RefreshChecksum();

    if (new LegalityAnalysis(pk).Valid)
        return true;

    pk.Gender = original;
    pk.RefreshChecksum();
    return false;
}
```

关键点：
1. 已是目标性别 → 直接返回 `false`
2. 修改后执行 `LegalityAnalysis` 合法性校验
3. 不合法 → 还原原始性别 + Checksum

### 随机性别 vs 翻转性别

| 操作 | 逻辑 |
|------|------|
| **随机性别** | `Random.Next(2)` 真随机 50/50 概率选择♂(0)或♀(1) |
| **翻转性别** | 当前♂→♀，当前♀→♂（确定性翻转） |

### 盒子遍历模式

采用 `GetBoxData` / `SetBoxData` 模式（与 `CustomTools.SmartStat.cs` 一致）。

## 多语言支持

| 语言 | 文件 |
|------|------|
| English | `almlang_en.txt` |
| Deutsch | `almlang_de.txt` |
| Español | `almlang_es.txt` |
| Français | `almlang_fr.txt` |
| Italiano | `almlang_it.txt` |
| 日本語 | `almlang_ja.txt` |
| 한국어 | `almlang_ko.txt` |
| 简体中文 | `almlang_zh-Hans.txt` |
| 繁體中文 | `almlang_zh-Hant.txt` |

## 图标

四个图标均使用 Python Pillow 程序化生成：
- `icon_gender_male.png` — 蓝色盒子 + ♂ 符号
- `icon_gender_female.png` — 粉色盒子 + ♀ 符号
- `icon_gender_random.png` — 紫色盒子 + ♂♀ 交换箭头
- `icon_gender_flip.png` — 绿色盒子 + 上下翻转箭头

高分辨率原图保存在 `Resources/img_source/`，通过 `optimize_icons.ps1` 脚本缩放为 32×32。
