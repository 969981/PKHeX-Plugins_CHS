# PKHeX-Plugins 插件开发说明手册

## 目录

1. [概述](#概述)
2. [开发环境准备](#开发环境准备)
3. [插件基础架构](#插件基础架构)
4. [创建新插件](#创建新插件)
5. [常用API参考](#常用api参考)
6. [实战示例](#实战示例)
7. [调试技巧](#调试技巧)
8. [最佳实践](#最佳实践)
9. [常见问题](#常见问题)

---

## 概述

PKHeX-Plugins 是 PKHeX 的插件扩展系统，允许开发者创建自定义功能来增强 PKHeX 的能力。

### 支持的功能类型

- ? 批量操作宝可梦数据
- ? 自定义菜单项
- ? 存档文件处理
- ? 自动化任务
- ? 数据导入/导出
- ? 合法性检查增强

---

## 开发环境准备

### 必备软件

1. **Visual Studio 2022** 或更高版本
2. **.NET 9 SDK**
3. **Git** (可选，用于版本控制)

### 克隆项目

```bash
git clone https://github.com/santacrab2/PKHeX-Plugins.git
cd PKHeX-Plugins
```

### 项目结构

```
PKHeX-Plugins/
├── AutoLegalityMod/          # 主插件项目
│   ├── Plugins/              # 插件文件夹 ?
│   │   ├── AutoModPlugin.cs  # 插件基类
│   │   ├── CustomTools.cs    # 示例：自制小工具
│   │   ├── OTReplacer.cs     # 示例：OT替换器
│   │   └── ...
│   ├── Properties/           # 资源文件
│   │   └── Resources.resx    # 图标等资源
│   └── AutoModPlugins.csproj # 项目文件
├── PKHeX.Core.AutoMod/       # 核心库
├── PKHeX.Core.Enhancements/  # 增强功能
└── PKHeX.Core.Injection/     # 注入功能
```

---

## 插件基础架构

### 插件基类：AutoModPlugin

所有插件都必须继承 `AutoModPlugin` 抽象类。

```csharp
using AutoModPlugins.Properties;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using System.Windows.Forms;

namespace AutoModPlugins;

public abstract class AutoModPlugin
{
    // 插件名称（显示在菜单中）
    public abstract string Name { get; }
    
    // 插件优先级（控制菜单顺序）
    public abstract int Priority { get; }
    
    // 添加菜单控件
    protected abstract void AddPluginControl(ToolStripDropDownItem modmenu);
    
    // 访问PKHeX主窗体
    public static ISaveFileProvider SaveFileEditor { get; set; } = null!;
}
```

### 关键属性说明

| 属性             | 类型                | 说明                             |
| ---------------- | ------------------- | -------------------------------- |
| `Name`           | `string`            | 插件显示名称                     |
| `Priority`       | `int`               | 菜单排序优先级（数字越小越靠前） |
| `SaveFileEditor` | `ISaveFileProvider` | 访问当前存档和PKHeX功能          |

---

## 创建新插件

### 步骤1：创建插件类文件

在 `AutoLegalityMod/Plugins/` 文件夹中创建新的 `.cs` 文件。

**文件名示例：** `MyCustomPlugin.cs`

### 步骤2：编写基础代码

```csharp
using AutoModPlugins.Properties;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using System;
using System.Windows.Forms;

namespace AutoModPlugins;

/// <summary>
/// 我的自定义插件 - 描述插件功能
/// </summary>
public class MyCustomPlugin : AutoModPlugin
{
    // 1. 设置插件名称
    public override string Name => "我的自定义插件";
    
    // 2. 设置优先级
    public override int Priority => 1;
    
    // 3. 添加菜单项
    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        // 创建菜单项
        var menuItem = new ToolStripMenuItem(Name)
        {
            Image = Resources.settings  // 使用内置图标
        };
        
        // 绑定点击事件
        menuItem.Click += OnMenuItemClick;
        menuItem.Name = "Menu_MyCustomPlugin";
        
        // 添加到菜单
        modmenu.DropDownItems.Add(menuItem);
    }
    
    // 4. 实现功能逻辑
    private void OnMenuItemClick(object? sender, EventArgs e)
    {
        // 获取当前存档
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }
        
        // TODO: 在这里实现你的功能
        WinFormsUtil.Alert("功能执行成功！");
        
        // 刷新显示
        SaveFileEditor.ReloadSlots();
    }
}
```

### 步骤3：编译并测试

1. 按 `F6` 编译项目
2. 将生成的 DLL 复制到 PKHeX 的 `plugins` 文件夹
3. 启动 PKHeX，在菜单中查看新插件

---

## 常用API参考

### 访问存档数据

```csharp
// 获取当前存档
var sav = SaveFileEditor.SAV;

// 存档基本信息
string trainerName = sav.OT;           // 训练家名称
ushort tid = sav.TID16;                // TID
ushort sid = sav.SID16;                // SID
int gender = sav.Gender;               // 性别 (0=男, 1=女)
int language = sav.Language;           // 语言
GameVersion version = sav.Version;     // 游戏版本
int generation = sav.Generation;       // 世代

// 盒子信息
int boxCount = sav.BoxCount;           // 盒子数量
int slotCount = sav.BoxSlotCount;      // 每个盒子的格子数
```

### 操作宝可梦数据

```csharp
// 读取宝可梦
PKM pk = sav.GetBoxSlotAtIndex(box, slot);

// 检查是否为空
if (pk.Species == 0 || !pk.ChecksumValid)
    return;  // 空格子或损坏的数据

// 基本属性
int species = pk.Species;              // 种族
string nickname = pk.Nickname;         // 昵称
int level = pk.CurrentLevel;           // 等级
bool isShiny = pk.IsShiny;             // 是否闪光
int nature = pk.Nature;                // 性格

// 训练家信息
string ot = pk.OriginalTrainerName;    // 原训练家
ushort otTID = pk.TID16;               // 原训练家TID
ushort otSID = pk.SID16;               // 原训练家SID
int otGender = pk.OriginalTrainerGender; // 原训练家性别

// 克隆宝可梦
PKM clone = pk.Clone();

// 修改属性后刷新
clone.RefreshChecksum();

// 写回存档
sav.SetBoxSlotAtIndex(clone, box, slot);

// 刷新显示
SaveFileEditor.ReloadSlots();
```

### 合法性检查

```csharp
using PKHeX.Core.AutoMod;

// 执行合法性分析
var la = new LegalityAnalysis(pk);

// 检查是否合法
if (la.Valid)
{
    // 宝可梦合法
}
else
{
    // 不合法，查看原因
    string report = la.Report();
}
```

### 用户交互

```csharp
// 显示提示信息
WinFormsUtil.Alert("操作成功！");

// 显示确认对话框
var result = WinFormsUtil.Prompt(
    MessageBoxButtons.YesNo, 
    "是否继续操作？"
);

if (result == DialogResult.Yes)
{
    // 用户点击了"是"
}

// 显示三选项对话框
var result = WinFormsUtil.Prompt(
    MessageBoxButtons.YesNoCancel,
    "选择操作方式：\n是：选项A\n否：选项B\n取消：取消操作"
);

switch (result)
{
    case DialogResult.Yes:
        // 选项A
        break;
    case DialogResult.No:
        // 选项B
        break;
    case DialogResult.Cancel:
        return;  // 取消
}
```

### 文件操作

```csharp
using System.IO;

// 读取宝可梦文件
byte[] data = File.ReadAllBytes(filePath);
PKM pk = EntityFormat.GetFromBytes(data);

// 保存宝可梦文件
byte[] pkData = pk.DecryptedPartyData;
File.WriteAllBytes(filePath, pkData);

// 获取当前目录
string currentDir = Directory.GetCurrentDirectory();

// 检查文件夹是否存在
if (Directory.Exists(folderPath))
{
    // 文件夹存在
}

// 查找文件
string[] files = Directory.GetFiles(
    folderPath, 
    "*.pk9",              // 文件模式
    SearchOption.AllDirectories  // 递归搜索
);
```

### 调试输出

```csharp
using System.Diagnostics;

// 输出调试信息
Debug.WriteLine("调试信息");
Debug.WriteLine($"变量值: {value}");

// 条件调试
Debug.Assert(condition, "条件失败时的消息");
```

---

## 实战示例

### 示例1：批量修改等级

```csharp
public class LevelModifier : AutoModPlugin
{
    public override string Name => "批量修改等级";
    public override int Priority => 10;

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        var menuItem = new ToolStripMenuItem(Name) { Image = Resources.settings };
        menuItem.Click += ModifyLevels;
        modmenu.DropDownItems.Add(menuItem);
    }

    private void ModifyLevels(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null) return;

        // 询问目标等级
        var input = Microsoft.VisualBasic.Interaction.InputBox(
            "请输入目标等级 (1-100):", 
            "批量修改等级", 
            "100"
        );

        if (!int.TryParse(input, out int targetLevel) || 
            targetLevel < 1 || targetLevel > 100)
        {
            WinFormsUtil.Alert("无效的等级！");
            return;
        }

        int count = 0;

        // 遍历所有盒子
        for (int box = 0; box < sav.BoxCount; box++)
        {
            for (int slot = 0; slot < sav.BoxSlotCount; slot++)
            {
                var pk = sav.GetBoxSlotAtIndex(box, slot);
                if (pk.Species == 0) continue;

                var clone = pk.Clone();
                
                // 修改等级
                clone.CurrentLevel = targetLevel;
                
                // 刷新经验值
                clone.Experience = PKX.GetEXP(targetLevel, clone.PersonalInfo.EXPGrowth);
                
                clone.RefreshChecksum();
                
                sav.SetBoxSlotAtIndex(clone, box, slot);
                count++;
            }
        }

        SaveFileEditor.ReloadSlots();
        WinFormsUtil.Alert($"已修改 {count} 只宝可梦的等级为 {targetLevel}！");
    }
}
```

### 示例2：带子菜单的复杂插件

```csharp
public class AdvancedTools : AutoModPlugin
{
    public override string Name => "高级工具";
    public override int Priority => 5;

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        // 创建父菜单
        var parentMenu = new ToolStripMenuItem(Name) { Image = Resources.settings };
        parentMenu.Name = "Menu_AdvancedTools";

        // 添加子菜单项1
        var subMenu1 = new ToolStripMenuItem("功能1") { Image = Resources.settings };
        subMenu1.Click += Feature1;
        parentMenu.DropDownItems.Add(subMenu1);

        // 添加子菜单项2
        var subMenu2 = new ToolStripMenuItem("功能2") { Image = Resources.settings };
        subMenu2.Click += Feature2;
        parentMenu.DropDownItems.Add(subMenu2);

        // 添加分隔符
        parentMenu.DropDownItems.Add(new ToolStripSeparator());

        // 添加子菜单项3
        var subMenu3 = new ToolStripMenuItem("关于") { Image = Resources.settings };
        subMenu3.Click += ShowAbout;
        parentMenu.DropDownItems.Add(subMenu3);

        // 将父菜单添加到主菜单
        modmenu.DropDownItems.Add(parentMenu);
    }

    private void Feature1(object? sender, EventArgs e)
    {
        WinFormsUtil.Alert("功能1 执行");
    }

    private void Feature2(object? sender, EventArgs e)
    {
        WinFormsUtil.Alert("功能2 执行");
    }

    private void ShowAbout(object? sender, EventArgs e)
    {
        WinFormsUtil.Alert("高级工具 v1.0\n作者：Your Name");
    }
}
```

### 示例3：数据导出功能

```csharp
using System.Text;

public class DataExporter : AutoModPlugin
{
    public override string Name => "数据导出";
    public override int Priority => 15;

    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        var menuItem = new ToolStripMenuItem(Name) { Image = Resources.settings };
        menuItem.Click += ExportData;
        modmenu.DropDownItems.Add(menuItem);
    }

    private void ExportData(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null) return;

        var sb = new StringBuilder();
        sb.AppendLine($"训练家: {sav.OT}");
        sb.AppendLine($"TID: {sav.TID16:D5}");
        sb.AppendLine($"SID: {sav.SID16:D5}");
        sb.AppendLine();
        sb.AppendLine("=== 宝可梦列表 ===");

        for (int box = 0; box < sav.BoxCount; box++)
        {
            for (int slot = 0; slot < sav.BoxSlotCount; slot++)
            {
                var pk = sav.GetBoxSlotAtIndex(box, slot);
                if (pk.Species == 0) continue;

                sb.AppendLine($"盒子{box+1} 位置{slot+1}: " +
                            $"{pk.Nickname} (Lv.{pk.CurrentLevel}) " +
                            $"{(pk.IsShiny ? "★" : "")}");
            }
        }

        // 保存到文件
        string filePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            $"存档数据_{DateTime.Now:yyyyMMdd_HHmmss}.txt"
        );

        File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);

        WinFormsUtil.Alert($"数据已导出到:\n{filePath}");
    }
}
```

---

## 调试技巧

### 1. 使用Debug输出

```csharp
Debug.WriteLine($"开始处理盒子 {box}, 格子 {slot}");
Debug.WriteLine($"宝可梦: {pk.Species}, OT: {pk.OriginalTrainerName}");
```

### 2. Visual Studio 调试

1. 在 Visual Studio 中设置断点
2. 按 `F5` 启动调试
3. 在 PKHeX 中触发插件功能

### 3. 异常处理

```csharp
try
{
    // 可能出错的代码
    var pk = sav.GetBoxSlotAtIndex(box, slot);
    // ...
}
catch (Exception ex)
{
    Debug.WriteLine($"错误: {ex.Message}");
    Debug.WriteLine($"堆栈: {ex.StackTrace}");
    WinFormsUtil.Alert($"发生错误: {ex.Message}");
}
```

### 4. 查看输出窗口

Visual Studio → 视图 → 输出 → 选择"调试"

---

## 最佳实践

### 1. 代码组织

```csharp
public class WellOrganizedPlugin : AutoModPlugin
{
    // 常量定义
    private const int MAX_LEVEL = 100;
    
    // 属性
    public override string Name => "规范插件";
    public override int Priority => 1;
    
    // 菜单控制
    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        // ...
    }
    
    // 事件处理器
    private void OnMenuClick(object? sender, EventArgs e)
    {
        if (!ValidateSaveFile())
            return;
            
        ProcessPokemon();
    }
    
    // 辅助方法
    private bool ValidateSaveFile()
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return false;
        }
        return true;
    }
    
    private void ProcessPokemon()
    {
        // 主要逻辑
    }
}
```

### 2. 错误处理

- ? 总是检查 `SaveFileEditor.SAV` 是否为 null
- ? 验证用户输入
- ? 使用 try-catch 捕获异常
- ? 提供友好的错误提示

### 3. 性能优化

```csharp
// ? 不推荐：重复访问
for (int i = 0; i < sav.BoxCount; i++)
{
    for (int j = 0; j < sav.BoxSlotCount; j++)
    {
        // 每次循环都访问属性
    }
}

// ? 推荐：缓存值
int boxCount = sav.BoxCount;
int slotCount = sav.BoxSlotCount;

for (int i = 0; i < boxCount; i++)
{
    for (int j = 0; j < slotCount; j++)
    {
        // 使用缓存的值
    }
}
```

### 4. 用户体验

- ? 操作前显示确认对话框
- ? 操作后显示成功消息
- ? 长时间操作显示进度
- ? 提供清晰的错误提示

---

## 常见问题

### Q1: 如何禁用旧插件？

**方法1：注释菜单代码**
```csharp
protected override void AddPluginControl(ToolStripDropDownItem modmenu)
{
    // 注释掉以下代码即可禁用
    // var ctrl = new ToolStripMenuItem(Name);
    // ctrl.Click += MyMethod;
    // modmenu.DropDownItems.Add(ctrl);
}
```

**方法2：条件编译**
```csharp
#if false  // 改为 true 启用
protected override void AddPluginControl(ToolStripDropDownItem modmenu)
{
    // ...
}
#endif
```

### Q2: 如何访问不同世代的特定属性？

```csharp
// 检查世代
if (pk.Generation >= 8)
{
    // Gen 8+ 特有功能
    if (pk is IHomeTrack ht)
    {
        ulong tracker = ht.Tracker;
    }
}

// 使用反射访问
var type = pk.GetType();
var prop = type.GetProperty("DynamaxLevel");
if (prop != null && prop.CanRead)
{
    var value = prop.GetValue(pk);
}
```

### Q3: 如何添加自定义图标？

1. 在 `Properties/Resources.resx` 中添加图片资源
2. 使用资源：
```csharp
var menuItem = new ToolStripMenuItem(Name)
{
    Image = Resources.MyCustomIcon  // 使用自定义图标
};
```

### Q4: 如何获取宝可梦的种族名称？

```csharp
using PKHeX.Core;

// 获取指定语言的种族名
string speciesName = GameInfo.GetStrings("zh").Species[pk.Species];

// 获取当前语言的种族名
string name = GameInfo.Strings.Species[pk.Species];
```

### Q5: 如何判断宝可梦的版本对？

参考 `CustomTools.cs` 中的 `IsSameVersionPair` 方法：

```csharp
private static bool IsSameVersionPair(PKM pk, SaveFile sav)
{
    var pkVersion = pk.Version;
    var savVersion = sav.Version;

    // 剑盾版本对
    if ((pkVersion is GameVersion.SW or GameVersion.SH) &&
        (savVersion is GameVersion.SW or GameVersion.SH))
        return true;

    // 添加其他版本对...
    
    return false;
}
```

---

## 版本兼容性

### .NET 版本
- 当前项目：**.NET 9**
- C# 版本：**13.0**

### PKHeX Core 版本
- 确保使用与 PKHeX 主程序匹配的版本

### 游戏世代支持
- Gen 1-9 完全支持
- 各世代特有功能需要版本检查

---

## 资源链接

- [PKHeX 官方仓库](https://github.com/kwsch/PKHeX)
- [PKHeX-Plugins 仓库](https://github.com/santacrab2/PKHeX-Plugins)
- [PKHeX.Core API 文档](https://github.com/kwsch/PKHeX/tree/master/PKHeX.Core)

---

## 贡献指南

1. Fork 项目
2. 创建功能分支 (`git checkout -b feature/AmazingFeature`)
3. 提交更改 (`git commit -m 'Add some AmazingFeature'`)
4. 推送到分支 (`git push origin feature/AmazingFeature`)
5. 创建 Pull Request

---

## 许可证

本项目遵循 PKHeX-Plugins 的许可证。

---

## 示例插件模板

### 完整模板代码

```csharp
using AutoModPlugins.Properties;
using PKHeX.Core;
using PKHeX.Core.AutoMod;
using System;
using System.Windows.Forms;

namespace AutoModPlugins;

/// <summary>
/// 插件模板 - 简单描述插件功能
/// </summary>
public class PluginTemplate : AutoModPlugin
{
    #region 插件基本信息
    
    public override string Name => "插件模板";
    public override int Priority => 100;
    
    #endregion

    #region 菜单控制
    
    protected override void AddPluginControl(ToolStripDropDownItem modmenu)
    {
        var menuItem = new ToolStripMenuItem(Name)
        {
            Image = Resources.settings,
            Name = "Menu_PluginTemplate"
        };
        
        menuItem.Click += OnExecute;
        modmenu.DropDownItems.Add(menuItem);
    }
    
    #endregion

    #region 事件处理
    
    private void OnExecute(object? sender, EventArgs e)
    {
        // 1. 验证存档
        if (!ValidateSaveFile(out var sav))
            return;

        // 2. 用户确认
        if (!ConfirmOperation())
            return;

        // 3. 执行操作
        try
        {
            int count = ProcessAllBoxes(sav);
            
            // 4. 刷新显示
            SaveFileEditor.ReloadSlots();
            
            // 5. 显示结果
            WinFormsUtil.Alert($"操作完成！处理了 {count} 只宝可梦。");
        }
        catch (Exception ex)
        {
            HandleError(ex);
        }
    }
    
    #endregion

    #region 辅助方法
    
    private bool ValidateSaveFile(out SaveFile? sav)
    {
        sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return false;
        }
        return true;
    }

    private bool ConfirmOperation()
    {
        var result = WinFormsUtil.Prompt(
            MessageBoxButtons.YesNo,
            "确定要执行此操作吗？"
        );
        return result == DialogResult.Yes;
    }

    private int ProcessAllBoxes(SaveFile sav)
    {
        int count = 0;
        
        for (int box = 0; box < sav.BoxCount; box++)
        {
            for (int slot = 0; slot < sav.BoxSlotCount; slot++)
            {
                var pk = sav.GetBoxSlotAtIndex(box, slot);
                if (pk.Species == 0 || !pk.ChecksumValid)
                    continue;

                if (ProcessPokemon(pk, sav, box, slot))
                    count++;
            }
        }
        
        return count;
    }

    private bool ProcessPokemon(PKM pk, SaveFile sav, int box, int slot)
    {
        // TODO: 在这里实现具体的处理逻辑
        
        var clone = pk.Clone();
        
        // 修改宝可梦数据
        // clone.PropertyName = newValue;
        
        clone.RefreshChecksum();
        
        // 合法性检查（可选）
        var la = new LegalityAnalysis(clone);
        if (!la.Valid)
            return false;
        
        sav.SetBoxSlotAtIndex(clone, box, slot);
        return true;
    }

    private void HandleError(Exception ex)
    {
        System.Diagnostics.Debug.WriteLine($"错误: {ex.Message}");
        System.Diagnostics.Debug.WriteLine($"堆栈: {ex.StackTrace}");
        WinFormsUtil.Alert($"操作失败: {ex.Message}");
    }
    
    #endregion
}
```

---

**Happy Coding! ???**
