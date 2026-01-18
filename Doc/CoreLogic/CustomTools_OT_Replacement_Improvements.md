# CustomTools 自ID工具改进说明

## ?? 改进概述

**文件：** `AutoLegalityMod\Plugins\CustomTools.cs`  
**改进日期：** 2024  
**状态：** ? 已完成

本次改进完善了箱子自ID替换工具，增加了版本对应检查、前代游戏提醒以及版本匹配优化功能。

---

## ?? 主要改进

### 1. **版本匹配优先策略**

#### 改进前
- 优先尝试改变宝可梦版本为存档版本
- 如果失败才尝试保持原版本

#### 改进后
- **优先保持宝可梦的原始版本**（如果在同版本对内）
- 只有在保持版本失败时才改变为存档版本

```csharp
// 优先尝试保持原版本（如果是同版本对）
if (IsSameVersionPair(pk, sav))
{
    var result = TryReplaceKeepVersion(pk, trainerData, sav, canClearTracker);
    if (result != null)
    {
        System.Diagnostics.Debug.WriteLine($"成功替换（保持版本）: {pk.Species} - {pk.Version}");
        return result;
    }
}

// 如果保持版本失败，尝试改变为存档版本
var resultWithVersion = TryReplaceWithVersion(pk, trainerData, sav, canClearTracker);
```

**优势：**
- ? 更好地保持宝可梦的原始来源
- ? 减少不必要的版本改变
- ? 提高替换成功率

---

### 2. **版本对应检查与警告**

#### 新增功能：版本匹配验证

当使用trainers文件夹时，系统会自动检查：
1. 宝可梦文件版本是否与存档版本在同一版本对
2. 是否是Switch前代游戏（第1-7世代）

#### 警告类型

##### 2.1 版本不匹配警告

```
?? 版本不匹配警告 ??

当前存档版本: 朱（朱紫版本对）
trainers文件中的宝可梦版本: 剑（剑盾版本对）

建议提供与存档相同版本对的宝可梦文件，
以确保最佳的替换效果。

使用不同版本对的训练家信息可能导致：
1. 部分宝可梦无法成功替换
2. 宝可梦的来源版本会被改变
```

##### 2.2 Switch前代游戏提示

```
?? 提示 ??

当前使用的是Switch前世代游戏（究极日月）的训练家信息。

宝可梦的来源版本将保持为原始版本（同版本对内）。
```

##### 2.3 缺少文件警告（前代游戏）

```
?? 重要提示 ??

当前存档是Switch前世代游戏（究极日月）。

未在trainers文件夹中找到 .pk7 文件。

请提供对应游戏的宝可梦文件（.pk7格式）到trainers文件夹，
以便正确读取训练家信息。

现在将使用当前存档的训练家信息继续操作。
```

---

### 3. **版本对信息显示**

#### 新增方法：GetVersionPairInfo

```csharp
private static string GetVersionPairInfo(GameVersion version)
{
    return version switch
    {
        GameVersion.SW => "剑（剑盾版本对）",
        GameVersion.SH => "盾（剑盾版本对）",
        GameVersion.BD => "晶灿钻石（BDSP版本对）",
        GameVersion.SP => "明亮珍珠（BDSP版本对）",
        GameVersion.PLA => "传说 阿尔宙斯（单版本）",
        GameVersion.GP => "Let's Go 皮卡丘（LGPE版本对）",
        GameVersion.GE => "Let's Go 伊布（LGPE版本对）",
        GameVersion.SL => "朱（朱紫版本对）",
        GameVersion.VL => "紫（朱紫版本对）",
        GameVersion.ZA => "传说 Z-A（单版本）",
        _ => version.ToString()
    };
}
```

**显示效果：**
```
训练家信息：

OT: 训练家名
TID: 12345
SID: 67890
性别: 男
语言: 简体中文
存档版本: 朱（朱紫版本对）
数据来源: trainers文件夹 (SL)
```

---

### 4. **前代游戏检测**

#### 新增方法：IsPreSwitchGeneration

```csharp
private static bool IsPreSwitchGeneration(SaveFile sav)
{
    return sav.Generation <= 7;
}
```

**支持的前代游戏：**
- 第1世代：红/绿/蓝/黄
- 第2世代：金/银/水晶
- 第3世代：红宝石/蓝宝石/绿宝石/火红/叶绿
- 第4世代：钻石/珍珠/白金/心金/魂银
- 第5世代：黑/白/黑2/白2
- 第6世代：X/Y/终极红宝石/始源蓝宝石
- 第7世代：日/月/究极日月/Let's Go皮卡丘/伊布

---

### 5. **TrainerDataResult 类**

#### 新增数据结构

```csharp
private class TrainerDataResult
{
    public TrainerData? Data { get; set; }
    public string SourceVersion { get; set; } = string.Empty;
    public string? Warning { get; set; }
}
```

**字段说明：**
- `Data`: 训练家数据
- `SourceVersion`: 数据来源版本（用于显示）
- `Warning`: 警告信息（如果有）

---

## ?? 工作流程

### 使用trainers文件夹的流程

```
1. 用户选择使用trainers文件夹
   ↓
2. 系统查找对应扩展名的文件
   ↓
3. 选择最新的文件
   ↓
4. 解析宝可梦数据
   ↓
5. 版本匹配检查
   ├─ 同版本对 ?
   │  ├─ Switch前代游戏 → 显示提示信息
   │  └─ 其他游戏 → 正常继续
   │
   └─ 不同版本对 ??
      └─ 显示版本不匹配警告
         ↓
6. 用户确认是否继续
   ↓
7. 显示训练家信息
   ↓
8. 执行自ID替换
   ├─ 优先保持原版本（同版本对内）
   └─ 如失败，尝试改变版本
```

---

## ?? 版本对照表

### Switch系列（第8-9世代）

| 游戏         | 版本对 | 文件扩展名 | 备注   |
| ------------ | ------ | ---------- | ------ |
| 剑/盾        | SW/SH  | .pk8       | 双版本 |
| BDSP         | BD/SP  | .pb8       | 双版本 |
| 传说阿尔宙斯 | PLA    | .pa8       | 单版本 |
| 朱/紫        | SL/VL  | .pk9       | 双版本 |
| 传说Z-A      | ZA     | .pa9       | 单版本 |

### Switch前代（第7世代及以前）

| 世代    | 游戏示例      | 文件扩展名 |
| ------- | ------------- | ---------- |
| 第7世代 | 究极日月      | .pk7       |
| 第7世代 | Let's Go      | .pb7       |
| 第6世代 | X/Y/ORAS      | .pk6       |
| 第5世代 | 黑/白         | .pk5       |
| 第4世代 | 钻石/珍珠     | .pk4       |
| 第3世代 | 红宝石/蓝宝石 | .pk3       |
| 第2世代 | 金/银         | .pk2       |
| 第1世代 | 红/绿         | .pk1       |

---

## ? 改进效果

### 1. **更智能的版本处理**

**示例场景：**
- 存档：朱（SL）
- 盒子宝可梦：来自紫（VL）
- trainers文件：朱（SL）

**改进前：**
- 宝可梦版本会被改为朱（SL）

**改进后：**
- 宝可梦版本保持为紫（VL）
- 只替换训练家信息
- ? 保持了宝可梦的原始来源

### 2. **清晰的版本信息**

**改进前：**
```
数据来源: trainers文件夹
```

**改进后：**
```
存档版本: 朱（朱紫版本对）
数据来源: trainers文件夹 (SL)
```

### 3. **前代游戏友好提示**

**改进前：**
- 没有特别提示
- 用户可能不知道需要提供对应游戏的文件

**改进后：**
```
?? 重要提示 ??

当前存档是Switch前世代游戏（究极日月）。

未在trainers文件夹中找到 .pk7 文件。

请提供对应游戏的宝可梦文件（.pk7格式）到trainers文件夹。
```

---

## ?? 使用建议

### 1. **同版本对使用**

? **推荐做法：**
- 剑盾存档 → 提供剑盾宝可梦（.pk8）
- 朱紫存档 → 提供朱紫宝可梦（.pk9）
- BDSP存档 → 提供BDSP宝可梦（.pb8）

? **效果：**
- 宝可梦版本保持不变
- 自动清除追踪码（非HOME配信）
- 替换成功率最高

### 2. **不同版本对使用**

?? **注意事项：**
- 可能导致部分宝可梦无法替换
- 宝可梦版本会被改变
- 建议根据提示准备正确版本的文件

### 3. **Switch前代游戏**

?? **重要提示：**
- 务必提供对应游戏的宝可梦文件
- 例如：究极日月 → 提供 .pk7 文件
- 系统会特别提示缺少文件的情况

---

## ?? 技术细节

### 版本对判断逻辑

```csharp
private static bool IsSameVersionPair(PKM pk, SaveFile sav)
{
    var pkVersion = pk.Version;
    var savVersion = sav.Version;

    // 剑盾版本对
    if ((pkVersion is GameVersion.SW or GameVersion.SH) &&
        (savVersion is GameVersion.SW or GameVersion.SH))
        return true;

    // ... 其他版本对
    
    return false;
}
```

### 警告生成逻辑

```csharp
// 检查版本是否匹配
string? warning = null;
if (!IsSameVersionPair(pk, sav))
{
    warning = $"?? 版本不匹配警告 ??\n\n" +
             $"当前存档版本: {GetVersionPairInfo(sav.Version)}\n" +
             $"trainers文件中的宝可梦版本: {GetVersionPairInfo(pk.Version)}";
}
// 如果是Switch前代游戏，额外提示
else if (IsPreSwitchGeneration(sav))
{
    warning = $"?? 提示 ??\n\n" +
             $"当前使用的是Switch前世代游戏的训练家信息。";
}
```

---

## ?? 操作说明文档

### 功能说明

此操作将会：
1. ? **优先保持宝可梦的原始版本**（同版本对内）
2. ? 清除同版本对非HOME配信的追踪码
3. ? 跳过不同版本对的宝可梦
4. ? 只替换合法的宝可梦

### 操作步骤

1. **打开存档文件**
   - 在PKHeX中打开目标存档

2. **点击"箱子自ID替换"**
   - 工具 → 梦想佳小工具 → 箱子自ID替换

3. **选择数据来源**
   - 是：使用trainers文件夹
   - 否：使用当前存档
   - 取消：取消操作

4. **查看警告信息**（如果有）
   - 版本不匹配警告
   - Switch前代游戏提示
   - 缺少文件警告

5. **确认训练家信息**
   - 查看OT、TID、SID等信息
   - 确认存档版本和数据来源

6. **执行替换**
   - 等待处理完成
   - 查看替换结果

---

## ? 测试场景

### 场景1：同版本对（推荐）

**测试条件：**
- 存档：朱（SL）
- trainers文件：朱（SL）的宝可梦
- 盒子：紫（VL）的宝可梦

**预期结果：**
- ? 宝可梦版本保持为紫（VL）
- ? 训练家信息替换成功
- ? 追踪码被清除（非HOME配信）
- ? 无警告信息

### 场景2：不同版本对

**测试条件：**
- 存档：朱（SL）
- trainers文件：剑（SW）的宝可梦
- 盒子：朱（SL）的宝可梦

**预期结果：**
- ?? 显示版本不匹配警告
- ?? 部分宝可梦可能无法替换
- ?? 版本会被改变

### 场景3：Switch前代游戏

**测试条件：**
- 存档：究极日月（UM）
- trainers文件：究极日月（UM）的宝可梦（.pk7）
- 盒子：究极日月（UM）的宝可梦

**预期结果：**
- ?? 显示前代游戏提示
- ? 宝可梦版本保持不变
- ? 训练家信息替换成功

### 场景4：缺少文件（前代游戏）

**测试条件：**
- 存档：究极日月（UM）
- trainers文件夹：空（没有.pk7文件）

**预期结果：**
- ?? 显示缺少文件警告
- ?? 提示需要提供.pk7文件
- ? 使用存档数据继续操作

---

## ?? 相关文档

- [CustomTools 使用指南](CustomTools_UserGuide.md)
- [版本对照表](Version_Compatibility.md)
- [trainers文件夹配置](Trainers_Folder_Setup.md)

---

## ?? 更新历史

| 版本 | 日期 | 改进内容                                     |
| ---- | ---- | -------------------------------------------- |
| v3.0 | 2024 | 添加版本对应检查、前代游戏提醒、版本匹配优化 |
| v2.0 | -    | 添加trainers文件夹支持                       |
| v1.0 | -    | 初始版本                                     |

---

**文档版本：** v3.0  
**最后更新：** 2024  
**维护者：** GitHub Copilot
