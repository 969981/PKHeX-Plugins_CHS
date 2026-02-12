# 批量追踪码清除功能 (Batch Tracker Clearing)

## 功能概述

在"梦想佳小工具 → Box Tools"子菜单中新增两个追踪码清除操作：

| 菜单项 | 英文标识 | 功能 |
|--------|----------|------|
| 箱子清除当前世代追踪码 | Clear Native Tracker | 清除当前存档同版本对的宝可梦追踪码 |
| 箱子清除所有追踪码 | Clear All Trackers | 无条件清除所有追踪码 |

## 涉及文件

| 文件 | 变动类型 |
|------|----------|
| `CustomTools.Tracker.cs` | 新建 — 追踪码清除逻辑 |
| `CustomTools.cs` | 修改 — 菜单注册 |
| `Resources.resx` / `Resources.Designer.cs` | 修改 — 图标资源 |
| `almlang_*.txt` (9个语言) | 修改 — 本地化 |
| `img_source/icon_tracker_*.png` | 新建 — 高分辨率图标 |
| `img/icon_tracker_*.png` | 新建 — 32×32 图标 |

## 核心设计

### 清除当前世代追踪码 — `ClearNativeTrackerBoxes`

复用 `CustomTools.OT.cs` 中已有的判断逻辑：

1. **`IsPreSwitchGeneration(sav)`** — 仅 Switch 世代存档支持追踪码
2. **`CanClearHomeTracker(pk, sav)`** — 检查：
   - `IsSameVersionPair(pk, sav)` — 宝可梦版本与存档同组（如朱/紫、剑/盾）
   - `!IsHomeSpecialDistribution(pk)` — 排除 HOME 特殊配信（玛机雅娜、美洛耶塔等）
3. 清除后执行 `LegalityAnalysis` 合法性校验，不合法则还原

### 清除所有追踪码 — `ClearAllTrackerBoxes`

无条件模式：
- 不检查版本对
- 不排除 HOME 配信
- 不进行合法性校验
- ⚠️ 清除后可能导致部分宝可梦不合法

### HOME 特殊配信检测 — `IsHomeSpecialDistribution(pk)`

排除以下通过 HOME 独占获取的宝可梦（已有逻辑）：
- 玛机雅娜（非剑盾版本，捕获地 30018）
- 闪光美洛耶塔 / 凯路迪欧 / 玛纳霏 / 眷恋云（捕获地 40078/40086）

## 多语言支持

9 种语言全覆盖：en / de / es / fr / it / ja / ko / zh-Hans / zh-Hant

## 图标

- `icon_tracker_native.png` — 蓝色盒子 + 指纹×标记（安全/受控）
- `icon_tracker_clear_all.png` — 红色盒子 + 大×标记（危险/全清）
