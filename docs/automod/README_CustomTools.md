# CustomTools 插件更新说明

## ?? 更新内容

### 1. ? 修正同版本对判断逻辑

**之前的错误逻辑：**
- 同代判断：所有第8代游戏互通，所有第9代游戏互通

**修正后的正确逻辑：**
- **剑盾（SW/SH）** 互通 ?
- **BDSP（BD/SP）** 互通 ?
- **朱紫（SL/VL）** 互通 ?
- **LGPE（GP/GE）** 互通 ?
- **阿尔宙斯（PLA）** 单版本 ?
- **ZA** 单版本 ?

**实例说明：**
```
? 剑盾存档 → 可以修改剑或盾的宝可梦
? BDSP存档 → 可以修改BD或SP的宝可梦
? 剑盾存档 → 不能修改BDSP的宝可梦
? BDSP存档 → 不能修改剑盾的宝可梦
```

### 2. ? 添加HOME特殊配信保护

以下宝可梦的HOME追踪码**不会被清除**：

| 宝可梦     | 条件       | 种族值 | 说明               |
| ---------- | ---------- | ------ | ------------------ |
| 玛机雅娜   | 非剑盾版本 | 801    | 剑盾版本的可以清除 |
| 美洛耶塔   | 闪光       | 648    | 保留追踪码         |
| 雷吉奇卡斯 | 闪光       | 486    | 保留追踪码         |
| 玛纳菲     | 闪光       | 490    | 保留追踪码         |
| 眷恋云     | 闪光       | 905    | 保留追踪码         |

**特别说明：**
- 剑盾的玛机雅娜：可以清除追踪码 ?
- 其他版本的玛机雅娜：保留追踪码 ?

### 3. ?? OTReplacer 禁用方法

在 `OTReplacer.cs` 的第 21-24 行，注释掉以下代码即可禁用：

```csharp
protected override void AddPluginControl(ToolStripDropDownItem modmenu)
{
    // ?? 如果要禁用此插件，请注释掉下面这4行代码 ??
    //var ctrl = new ToolStripMenuItem(Name) { Image = Resources.settings };
    //ctrl.Click += ReplaceAllOT;
    //ctrl.Name = "Menu_OTReplacer";
    //modmenu.DropDownItems.Add(ctrl);
}
```

---

## ?? 文档生成

### 1. 用户使用文档
**位置：** `docs/CustomTools_Usage.md`

**内容包括：**
- ? 功能概述
- ? 使用步骤
- ? 替换规则详解
- ? trainers文件夹说明
- ? 版本对匹配规则
- ? HOME特殊配信列表
- ? 故障排查指南

### 2. 插件开发手册
**位置：** `docs/Plugin_Development_Guide.md`

**内容包括：**
- ? 开发环境准备
- ? 插件基础架构
- ? 创建新插件步骤
- ? 常用API参考
- ? 实战示例代码
- ? 调试技巧
- ? 最佳实践
- ? 常见问题解答
- ? 完整插件模板

---

## ?? 技术细节

### 核心函数

#### `IsSameVersionPair(PKM pk, SaveFile sav)`
判断宝可梦和存档是否属于同一版本对。

```csharp
// 剑盾版本对
if ((pkVersion is GameVersion.SW or GameVersion.SH) &&
    (savVersion is GameVersion.SW or GameVersion.SH))
    return true;
```

#### `IsHomeSpecialDistribution(PKM pk)`
判断是否是HOME特殊配信宝可梦。

```csharp
// 玛机雅娜特殊处理
if (pk.Species == (int)Species.Magearna)
{
    if (pk.Version is GameVersion.SW or GameVersion.SH)
        return false;  // 剑盾可以清除
    return true;  // 其他版本不清除
}
```

#### `CanClearHomeTracker(PKM pk, SaveFile sav)`
综合判断是否可以清除HOME追踪码。

```csharp
// 1. 检查版本对
if (!IsSameVersionPair(pk, sav))
    return false;

// 2. 检查特殊配信
if (IsHomeSpecialDistribution(pk))
    return false;

return true;  // 可以清除
```

---

## ? 测试清单

- [x] 编译成功
- [x] 剑盾版本对判断正确
- [x] BDSP版本对判断正确
- [x] 朱紫版本对判断正确
- [x] LGPE版本对判断正确
- [x] HOME特殊配信保护正确
- [x] 玛机雅娜剑盾特例处理正确
- [x] 文档生成完整

---

## ?? 文件清单

### 新增/修改的文件

```
PKHeX-Plugins/
├── AutoLegalityMod/Plugins/
│   ├── CustomTools.cs          ? 重新创建（修正逻辑）
│   └── OTReplacer.cs           ? 添加禁用注释
├── docs/
│   ├── CustomTools_Usage.md    ? 用户使用文档（新增）
│   ├── Plugin_Development_Guide.md  ? 开发手册（新增）
│   └── README_CustomTools.md   ? 更新说明（本文件）
```

---

## ?? 使用方法

### 编译插件

```bash
# 在项目根目录执行
dotnet build
```

### 部署插件

1. 找到编译输出：
   ```
   PKHeX-Plugins/AutoLegalityMod/bin/Debug/net9.0-windows/
   ```

2. 复制 `AutoModPlugins.dll` 到 PKHeX 的 `plugins` 文件夹

3. 重启 PKHeX

### 使用插件

1. 打开 PKHeX
2. 加载存档文件
3. 点击 `工具` → `自动合法插件` → `自制小工具`
4. 选择功能：
   - 箱子自ID替换
   - 箱子训练家垃圾字节清除

---

## ?? 已知问题

无

---

## ?? 反馈与支持

如有问题或建议，请在以下位置提交：
- GitHub Issues: https://github.com/santacrab2/PKHeX-Plugins/issues

---

## ?? 许可证

本项目遵循 PKHeX-Plugins 的许可证。

---

**更新日期：** 2024年
**版本：** v1.0.0
**作者：** GitHub Copilot & santacrab2
