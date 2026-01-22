# PKHeX-Plugins Optimization & Fixes Log (2026-01-22)

This document records the fixes and optimizations applied to the AutoLegalityMod plugin.

## 1. Localization Fixes

### Issue
- Chinese (Simplified/Traditional) language switching was broken, showing Japanese or English fallbacks.
- Traditional Chinese (`zh-TW`) was not loading at all.
- Some menu items were not translating correctly.

### Fixes
- **Corrected Language Codes**: 
  - Renamed `almlang_zh.txt` to `almlang_zh-Hans.txt` (Simplified Chinese).
  - Renamed `almlang_zh-TW.txt` to `almlang_zh-Hant.txt` (Traditional Chinese).
  - This matches PKHeX's internal language codes.
- **Updated Resource Loading**:
  - Updated `Resources.resx` to reference the new file names.
  - Added missing `almlang_zh_Hans` and `almlang_zh_Hant` properties to `Resources.Designer.cs`.
- **Fixed Code Logic**:
  - Fixed a double-prefix bug in `WinFormsTranslator.cs` where external file lookup was incorrectly searching for `almlang_almlang_{lang}.txt`. It now correctly looks for `almlang_{lang}.txt`.

## 2. Menu Cleanups

### Issue
- Duplicate "Export to Showdown" menu items were appearing (one for Box, one for Active Pokemon).
- "Export Box" item was sometimes showing as untranslated English.

### Fixes
- **Removed Duplicate**: Removed the `Menu_ExportActivetoShowdown` ("Export Active to ALM Showdown Template") item from `ExportBoxToShowdown.cs` to reduce clutter.
- **Fixed Translation**: Reverted hardcoded Chinese strings in source code to English keys (`Export Box to ALM Showdown Template`), ensuring the translation system correctly picks up the localized string from `almlang_*.txt` files.

## 3. Icon Enhancements & Optimization

### Issue
- "Custom Tools" submenu items all shared the same generic icon.
- Generated placeholder icons were extremely large (~500KB each), bloating the plugin size.

### Updates
- **New Icons**: Generated 7 unique, distinctive icons for the Custom Tools submenus:
  - `icon_ot_replace`: Box OT Replacement
  - `icon_clear_trash`: Clear Box Trainer Trash
  - `icon_ribbons`: Set All Legal Ribbons
  - `icon_relearn_moves`: Set All Legal Relearn Moves
  - `icon_smart_evs`: Set Smart EVs & Nature
  - `icon_random_date`: Randomize Met Date
  - `icon_trainer_template`: Generate Trainer Templates
- **Optimization**:
  - Resized all new icons to **32x32 pixels** using high-quality bicubic resampling.
  - **File Size Reduction**: Reduced from ~500KB per icon to **~2KB per icon** (~99.5% reduction).

## 4. Summary of Changed Files
- `AutoLegalityMod/Resources/text/almlang_zh-Hans.txt` (Renamed)
- `AutoLegalityMod/Resources/text/almlang_zh-Hant.txt` (Renamed)
- `AutoLegalityMod/Properties/Resources.resx`
- `AutoLegalityMod/Properties/Resources.Designer.cs`
- `AutoLegalityMod/GUI/WinFormsTranslator.cs`
- `AutoLegalityMod/Plugins/ExportBoxToShowdown.cs`
- `AutoLegalityMod/Plugins/CustomTools/CustomTools.cs`
- `AutoLegalityMod/Plugins/TrainerTemplates.cs`
- `AutoLegalityMod/Resources/img/icon_*.png` (New optimized assets)

---

# PKHeX-Plugins 优化与修复日志 (2026-01-22)

本文档记录了对 AutoLegalityMod 插件进行的修复和优化。

## 1. 本地化修复

### 问题
- 简体中文/繁体中文切换存在问题，错误显示为日语或英语。
- 繁体中文 (`zh-TW`) 完全无法加载。
- 部分菜单项未正确翻译。

### 修复
- **修正语言代码**: 
  - 将 `almlang_zh.txt` 重命名为 `almlang_zh-Hans.txt` (简体中文)。
  - 将 `almlang_zh-TW.txt` 重命名为 `almlang_zh-Hant.txt` (繁体中文)。
  - 这与 PKHeX 内部使用的语言代码保持一致。
- **更新资源加载**:
  - 更新 `Resources.resx` 以引用新的文件名称。
  - 在 `Resources.Designer.cs` 中添加了缺失的 `almlang_zh_Hans` 和 `almlang_zh_Hant` 属性。
- **修复代码逻辑**:
  - 修复了 `WinFormsTranslator.cs` 中的双重前缀错误，该错误导致外部文件查找错误地搜索 `almlang_almlang_{lang}.txt`。现在它可以正确查找 `almlang_{lang}.txt`。

## 2. 菜单清理

### 问题
- 出现了重复的“导出到 Showdown”菜单项（一个用于盒子，一个用于当前宝可梦）。
- “导出盒子”菜单项有时显示为未翻译的英文。

### 修复
- **移除重复项**: 从 `ExportBoxToShowdown.cs` 中移除了 `Menu_ExportActivetoShowdown` ("导出活动到ALM Showdown模板") 菜单项，以减少杂乱。
- **修复翻译**: 将源代码中的硬编码中文字符串还原为英文键值 (`Export Box to ALM Showdown Template`)，确保翻译系统能够正确地从 `almlang_*.txt` 文件中获取本地化字符串。

## 3. 图标增强与优化

### 问题
- “自制小工具 (Custom Tools)” 子菜单项全部使用相同的通用图标。
- 生成的占位符图标非常大（每个约 500KB），导致插件体积膨胀。

### 更新
- **新图标**: 为 Custom Tools 子菜单生成了 7 个独特的识别图标：
  - `icon_ot_replace`: 箱子自ID替换 (Box OT Replacement)
  - `icon_clear_trash`: 箱子训练家垃圾字节清除 (Clear Box Trainer Trash)
  - `icon_ribbons`: 箱子批量添加全合规缎带 (Set All Legal Ribbons)
  - `icon_relearn_moves`: 箱子批量设置全合规重学技能 (Set All Legal Relearn Moves)
  - `icon_smart_evs`: 箱子批量设置智能努力值与性格 (Set Smart EVs & Nature)
  - `icon_random_date`: 箱子批量随机相遇日期 (Randomize Met Date)
  - `icon_trainer_template`: 生成训练师模板 (Generate Trainer Templates)
- **优化**:
  - 使用高质量双三次重采样将所有新图标调整为 **32x32 像素**。
  - **文件大小缩减**: 将每个图标的大小从约 500KB 减少到 **约 2KB** (减少了约 99.5%)。

## 4. 变更文件汇总
- `AutoLegalityMod/Resources/text/almlang_zh-Hans.txt` (重命名)
- `AutoLegalityMod/Resources/text/almlang_zh-Hant.txt` (重命名)
- `AutoLegalityMod/Properties/Resources.resx`
- `AutoLegalityMod/Properties/Resources.Designer.cs`
- `AutoLegalityMod/GUI/WinFormsTranslator.cs`
- `AutoLegalityMod/Plugins/ExportBoxToShowdown.cs`
- `AutoLegalityMod/Plugins/CustomTools/CustomTools.cs`
- `AutoLegalityMod/Plugins/TrainerTemplates.cs`
- `AutoLegalityMod/Resources/img/icon_*.png` (新的优化资源)
