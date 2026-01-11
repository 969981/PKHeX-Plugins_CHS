# LiveHeX 集成与数据加载机制 (LiveHeX Integration Manual)

本文档详细解析了 AutoLegalityMod (ALM) 中的 LiveHeX 模块如何与 PKHeX 主程序集成，以及如何将游戏内存中的 Slot 数据转换为 PKHeX 可视化的宝可梦信息。

## 1. 插件架构与集成 (Integration Architecture)

LiveHeX 并非独立程序，而是作为 PKHeX 的一个组件（Plugin）运行。

### 入口点 (Entry Point)
*   **类**: `AutoModPlugins.AutoModPlugin`
*   **位置**: `AutoLegalityMod\Plugins\AutoModPlugin.cs`
*   **机制**: 实现了 `IPlugin` 接口。PKHeX 启动时会调用 `Initialize` 方法。
    *   **注入点**: `LoadMenuStrip(Menu)` 方法会在 PKHeX 的 "Tools" 菜单下添加 "Auto-Legality Mod" 子菜单。
    *   **获取上下文**: 通过 `Initialize` 参数获取 `ISaveFileProvider` (当前的存档管理对象) 和 `IPKMView` (当前的编辑器视图)。

### UI 启动
当用户点击菜单中的 "LiveHeX" 功能时，会实例化 `LiveHeXUI` 窗体：
```csharp
// LiveHeXUI.cs
public LiveHeXUI(ISaveFileProvider sav, IPKMView editor, PluginSettings settings)
{
    // 初始化控制器
    Remote = new LiveHeXController(sav, editor, CurrentInjectionType);
    // ...
}
```

---

## 2. 连接与控制 (Connection & Control)

核心控制逻辑封装在 `Start/Stop` 之外，主要由 `LiveHeXController` 负责。

*   **控制器**: `PKHeX.Core.Injection\BotController\LiveHexController.cs`
*   **机器人**: `PKHeX.Core.Injection\BotController\PokeSysBotMini.cs`

`LiveHeXController` 充当了中间件 (Middleware) 的角色：
1.  **前端**: 接收 UI 指令（如“读取当前盒子”）。
2.  **后端**: 调用 `PokeSysBotMini` 与游戏机通信。
3.  **核心**: 操作 PKHeX 的 `SAV` (SaveFile) 对象来解析数据。

---

## 3. Slot 数据读取与转换流程 (Data Loading Flow)

这是用户最关心的部分：**如何把存放在游戏内存 (RAM) 中的二进制 Slot 数据，变成 PKHeX 界面上的一只皮卡丘？**

流程分为两个主要场景：**读取单个 Slot** 和 **读取整箱**。

### A. 读取单个 Slot (Read Active Slot)
当你在 LiveHeX 中右键点击某个格子并选择“查看”时：

1.  **定位**: `Bot.ReadSlot(box, slot)` 被调用。
    *   `PokeSysBotMini` 根据游戏版本计算内存偏移量：`Offset = BoxStart + (SlotSize + GapSize) * SlotIndex`。
    *   通过 `ICommunicator` 读取指定长度的字节数组（例如 SV 中是 344 字节）。

2.  **解密与实例化**:
    *   获取到原始字节 (`byte[]`)。
    *   **关键步骤**: `SAV.SAV.GetDecryptedPKM(data)`。
    *   控制器利用 PKHeX 当前加载的存档 (`SAV`) 的上下文，识别数据的加密方式并解密，将其转换为一个 `PKM` 对象。

3.  **加载到 UI**:
    *   `Editor.PopulateFields(pkm)`。
    *   将生成的 `PKM` 对象填充到 PKHeX 左侧的主编辑器栏中，用户此时可以看到等级、招式等详细信息。

### B. 读取整箱 (Read Box)
这是 LiveHeX 刷新界面的主要方式。

**代码实现**: `LiveHeXController.cs` -> `ReadBox(int box)`

```csharp
public void ReadBox(int box)
{
    var sav = SAV.SAV; // 获取 PKHeX 的当前存档对象
    
    // 1. 计算整箱数据大小
    var len = sav.BoxSlotCount * (RamOffsets.GetSlotSize(Bot.Version) + RamOffsets.GetGapSize(Bot.Version));
    
    // 2. 从游戏机读取大块内存
    var data = Bot.ReadBox(box, len);
    
    // 3. 将二进制数据注入到存档对象中
    sav.SetBoxBinary(data, box);
    
    // 4. 通知 PKHeX 刷新界面
    SAV.ReloadSlots();
}
```

**深度解析**:
1.  **批量读取**: 相比于逐个读取 Slot，直接读取整块内存（例如 30 只宝可梦的数据）效率更高。
2.  **无需手动解析**: LiveHeX 很聪明地利用了 PKHeX 现有的 `SetBoxBinary` 方法。它直接把从 Switch 内存里读出来的那一段数据，“塞”进了 PKHeX 当前虚拟存档的对应盒子里。
3.  **UI 刷新**: `SAV.ReloadSlots()` 是 PKHeX 的内部方法，它会重新扫描当前存档的所有 Box，并更新右侧的 Box Grid UI。因为我们在第 3 步已经修改了存档的底层数据，所以刷新后，界面上就会显示出刚刚读取到的游戏内宝可梦。

---

## 4. 总结 (Summary)

LiveHeX 的魔法在于它并没有重新发明轮子，而是充当了 **Switch 内存** 和 **PKHeX 虚拟存档** 之间的搬运工。

1.  它知道去哪里搬运 (`RamOffsets`, `PokeSysBotMini`)。
2.  它搬运回来后，直接交给 PKHeX 的 `SaveFile` 处理 (`GetDecryptedPKM`, `SetBoxBinary`)。
3.  最后触发 PKHeX 的 UI 刷新 (`ReloadSlots`, `PopulateFields`)，让用户看到实时数据。
