# CustomTools 工具类重构

## 概述

将 `CustomTools.OT.cs` 中的通用、可复用逻辑提取到 `CustomTools.Util.cs`，消除代码重复，提升可维护性和可测试性。

## 架构

```
CustomTools (partial class)
├── CustomTools.cs        — 菜单注册
├── CustomTools.Util.cs   — 通用工具 (本次重构)
├── CustomTools.OT.cs     — OT替换业务逻辑
├── CustomTools.Tracker.cs— 追踪码清除业务逻辑
├── CustomTools.Trash.cs  — 垃圾字节清除业务逻辑
└── CustomTools.Gender.cs — 性别编辑业务逻辑
```

## Util.cs 方法分类

### 版本/世代辅助
| 方法 | 说明 |
|------|------|
| `IsSameVersionPair(PKM, SaveFile)` | 宝可梦与存档是否同版本对 |
| `IsSameVersionPair(GameVersion, GameVersion)` | 两个版本值是否同版本对 |
| `IsPreSwitchGeneration(SaveFile)` | 是否Switch前世代(Gen1-7非LGPE) |
| `GetFileExtensionForGeneration(SaveFile)` | 世代→文件扩展名 |
| `GetVersionPairInfo(GameVersion)` | 版本→中文描述 |
| `GetLanguageName(int)` | 语言ID→中文名称 |

### HOME追踪码辅助
| 方法 | 说明 |
|------|------|
| `CanClearHomeTracker(PKM, SaveFile)` | 追踪码是否可安全清除 |
| `IsHomeSpecialDistribution(PKM)` | 是否HOME独占配信 |

### 训练家操作
| 方法 | 说明 |
|------|------|
| `IsMatchingSaveTrainer(PKM, SaveFile)` | OT/TID/SID是否匹配 |
| `ApplyTrainerInfo(PKM, TrainerData)` | 写入训练家信息 |
| `ClearHandlerInfo(PKM)` | 清除HT名称和性别 |
| `ResetHandlerMemories(PKM)` | 重置所有HT记忆属性 |

### 反射辅助 / 垃圾字节
| 方法 | 说明 |
|------|------|
| `SetPropertyValue(obj, name, value)` | 反射安全设置属性 |
| `GetPropertyValue(obj, name)` | 反射安全获取属性 |
| `ClearOTTrash(PKM, string)` | 清除OT垃圾字节 |
| `ClearHTTrash(PKM, string)` | 清除HT垃圾字节 |

### 数据类
- `TrainerData` — 训练家基本信息
- `TrainerDataResult` — 训练家数据获取结果（含警告）

## 重构亮点：ResetHandlerMemories

**重构前** (60行，14个重复块):
```csharp
var prop = t.GetProperty("HandlerMemory");
if (prop != null && prop.CanWrite)
    prop.SetValue(clone, Convert.ChangeType(0, prop.PropertyType));
// ×14 ...
```

**重构后** (3行):
```csharp
foreach (var name in HandlerMemoryProperties)
    SetPropertyValue(pk, name, 0);
```

## 单元测试

`CustomToolsUtilTests.cs` — 23个测试用例：
- `GetVersionPairInfo` — 10种版本 + 未知版本回退
- `GetLanguageName` — 9种语言 + 未知语言
- `GetFileExtensionForGeneration` — 9种版本
- `IsSameVersionPair` (GameVersion重载) — 10种组合
- `IsMatchingSaveTrainer` — 匹配/不匹配
- `ApplyTrainerInfo` — 字段赋值验证
- `Set/GetPropertyValue` — 正常/不存在/null
- `ResetHandlerMemories`/`ClearHandlerInfo` — 不抛异常
