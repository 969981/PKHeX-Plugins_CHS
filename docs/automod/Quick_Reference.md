# ?? CustomTools 快速参考卡片

## ?? 版本对匹配规则

| 存档类型           | 可修改的宝可梦来源 | 不可修改              |
| ------------------ | ------------------ | --------------------- |
| **剑盾 (SW/SH)**   | 剑、盾             | BDSP、PLA、LGPE、朱紫 |
| **BDSP (BD/SP)**   | 明珠、钻石         | 剑盾、PLA、LGPE、朱紫 |
| **朱紫 (SL/VL)**   | 朱、紫             | 剑盾、BDSP、PLA、LGPE |
| **LGPE (GP/GE)**   | 皮卡丘、伊布       | 剑盾、BDSP、PLA、朱紫 |
| **阿尔宙斯 (PLA)** | 仅阿尔宙斯         | 所有其他版本          |
| **ZA**             | 仅ZA               | 所有其他版本          |

## ?? HOME特殊配信保护列表

| 宝可梦     | 编号 | 条件     | 追踪码处理 |
| ---------- | ---- | -------- | ---------- |
| 玛机雅娜   | 801  | 剑盾版本 | ? 清除     |
| 玛机雅娜   | 801  | 其他版本 | ? 保留     |
| 美洛耶塔   | 648  | 闪光     | ? 保留     |
| 雷吉奇卡斯 | 486  | 闪光     | ? 保留     |
| 玛纳菲     | 490  | 闪光     | ? 保留     |
| 眷恋云     | 905  | 闪光     | ? 保留     |

## ?? 操作流程图

```
开始
  ↓
打开存档
  ↓
选择功能 → ┌─ 箱子自ID替换
           │   ↓
           │ 选择数据来源 → ┌─ trainers文件夹
           │              └─ 当前存档
           │   ↓
           │ 确认训练家信息
           │   ↓
           │ 遍历所有宝可梦
           │   ↓
           │ 判断版本对 ────────→ 不同版本对 → 跳过
           │   ↓ 同版本对
           │ 检查HOME配信 ───────→ 特殊配信 → 跳过
           │   ↓ 普通宝可梦
           │ 清除追踪码
           │   ↓
           │ 替换OT/TID/SID
           │   ↓
           │ 合法性检查 ─────────→ 不合法 → 跳过
           │   ↓ 合法
           │ 写回存档
           │
           └─ 箱子训练家垃圾字节清除
               ↓
             清除OT垃圾字节
               ↓
             清除HT垃圾字节
               ↓
             写回存档
  ↓
刷新显示
  ↓
显示结果
  ↓
结束
```

## ?? trainers 文件夹规范

```
PKHeX.exe 所在目录/
└── trainers/
    ├── Trainer_SW.pk8      # 剑盾训练家
    ├── Trainer_BDSP.pb8    # BDSP训练家
    ├── Trainer_PLA.pa8     # 阿尔宙斯训练家
    ├── Trainer_LGPE.pb7    # LGPE训练家
    └── Trainer_SV.pk9      # 朱紫训练家
```

## ?? 文件扩展名对照表

| 世代  | 游戏        | 扩展名 |
| ----- | ----------- | ------ |
| Gen 7 | LGPE        | `.pb7` |
| Gen 7 | 日月/究日月 | `.pk7` |
| Gen 8 | 剑盾        | `.pk8` |
| Gen 8 | BDSP        | `.pb8` |
| Gen 8 | 阿尔宙斯    | `.pa8` |
| Gen 9 | 朱紫        | `.pk9` |
| Gen 9 | ZA          | `.pa9` |

## ?? 禁用插件

### OTReplacer 禁用方法

**文件：** `AutoLegalityMod\Plugins\OTReplacer.cs`  
**行数：** 21-24

```csharp
// 注释掉这4行代码
//var ctrl = new ToolStripMenuItem(Name) { Image = Resources.settings };
//ctrl.Click += ReplaceAllOT;
//ctrl.Name = "Menu_OTReplacer";
//modmenu.DropDownItems.Add(ctrl);
```

### ApplyOTToAllBoxes 状态

**文件：** `AutoLegalityMod\Plugins\ApplyOTToAllBoxes.cs`  
**状态：** 已全部注释，无需额外操作

## ?? 菜单结构

```
PKHeX 主菜单
└── 工具 (Tools)
    └── 自动合法插件 (Auto-Legality Mod)
        ├── 自制小工具 ?
        │   ├── 箱子自ID替换
        │   └── 箱子训练家垃圾字节清除
        │
        └── 箱子精灵自ID替换 (OTReplacer - 可禁用)
```

## ?? 代码统计

| 文件                        | 行数 | 功能         |
| --------------------------- | ---- | ------------ |
| CustomTools.cs              | ~700 | 核心功能实现 |
| CustomTools_Usage.md        | ~500 | 用户文档     |
| Plugin_Development_Guide.md | ~900 | 开发文档     |

## ?? 关键函数速查

```csharp
// 版本对判断
IsSameVersionPair(PKM pk, SaveFile sav)

// HOME特殊配信检测
IsHomeSpecialDistribution(PKM pk)

// 追踪码清除判断
CanClearHomeTracker(PKM pk, SaveFile sav)

// 替换OT（改变版本）
TryReplaceWithVersion(PKM pk, TrainerData td, SaveFile sav, bool clear)

// 替换OT（保持版本）
TryReplaceKeepVersion(PKM pk, TrainerData td, SaveFile sav, bool clear)

// 应用训练家信息
ApplyTrainerInfo(PKM pk, TrainerData td)

// 清除OT垃圾字节
ClearOTTrash(PKM pk, string otName)

// 清除HT垃圾字节
ClearHTTrash(PKM pk, string htName)
```

## ?? 测试用例

### ? 应该成功的情况

1. 剑盾存档 + 剑的宝可梦 → ? 成功
2. 剑盾存档 + 盾的宝可梦 → ? 成功
3. BDSP存档 + BD的宝可梦 → ? 成功
4. 朱紫存档 + 朱的宝可梦 → ? 成功
5. 剑盾的玛机雅娜（有追踪码） → ? 成功（清除追踪码）

### ? 应该跳过的情况

1. 剑盾存档 + BDSP的宝可梦 → ? 跳过
2. BDSP存档 + 剑盾的宝可梦 → ? 跳过
3. 朱紫存档 + 剑盾的宝可梦 → ? 跳过
4. 闪光美洛耶塔（有追踪码） → ? 跳过
5. 闪光玛纳菲（有追踪码） → ? 跳过
6. 不合法的宝可梦 → ? 跳过

## ?? 提示与技巧

### 1. 查看调试输出
Visual Studio → 视图 → 输出 → 调试

### 2. 批量处理前备份
始终备份存档文件！

### 3. trainers 文件夹位置
确保在 PKHeX.exe 的同级目录

### 4. 文件命名
trainers 文件夹中的文件可以任意命名，系统会选择最新的

### 5. 多版本训练家
可以在 trainers 文件夹中放置多个不同版本的文件

---

**快速访问：**
- ?? [完整使用文档](CustomTools_Usage.md)
- ?? [开发手册](Plugin_Development_Guide.md)
- ?? [更新说明](README_CustomTools.md)

---

**版本：** v1.0.0  
**最后更新：** 2024
