# LiveHeX 自动写入逻辑与批量操作行为解析

本文档深入解析为什么 LiveHeX 在手动操作时会自动写入，而在批量修改（如 Batch Editor）时不会自动同步到游戏机，并提取相关的核心代码逻辑。

## 1. 自动写入的核心机制 (The Auto-Write Mechanism)

LiveHeX 的“自动写入”功能完全依赖于 **GUI 事件订阅**。它监听 PKHeX 主界面上每一个格子的变化。

### 核心代码提取

在 `LiveHeXUI.cs` 初始化时，它订阅了 `SaveDataEditor` 的事件：
```csharp
// LiveHeXUI.cs (Line 85)
x.Slots.Publisher.Subscribe(this);
```

当界面上的格子发生变化时，会触发 `NotifySlotChanged`：
```csharp
// LiveHeXUI.cs (Line 101)
public void NotifySlotChanged(ISlotInfo slot, SlotTouchType type, PKM pkm)
{
    // 1. 检查开关：如果未勾选 "Auto-Write" 或机器人未连接，直接退出
    if (!checkBox2.Checked || !Remote.Bot.Connected)
        return;

    // 2. 检查槽位类型：必须是盒子里的槽位 (SlotInfoBox)，忽略队伍等其他槽位
    if (slot is not SlotInfoBox SIB)
        return;

    // 3. 关键判定：检查操作类型是否属于“内容变更”
    if (!type.IsContentChange())
        return;

    // 4. 执行写入：将变更后的 PKM 数据发送给机器
    SAV.SAV.AdaptToSaveFile(pkm);
    Remote.Bot.SendSlot(RamOffsets.WriteBoxData(Remote.Bot.Version) ? pkm.EncryptedBoxData : pkm.EncryptedPartyData, SIB.Box, SIB.Slot);
}
```

### 为什么“拖动”有效？
当你用鼠标拖动宝可梦（Move/Set）时，PKHeX 的 GUI 层会明确发出一个 `SlotTouchType` 为 `Set` 或 `Move` 的事件。
`type.IsContentChange()` 会返回 `true`，从而触发第 4 步的 `SendSlot`，将数据写入 Switch 内存。

---

## 2. 为什么批量命令 (Batch Editor) 无效？

虽然 Batch Editor 修改了存档里的数据，但它通常**不会触发 GUI 层的逐个 Slot 变更事件**，或者其触发方式不满足 LiveHeX 的判定条件。

### 原因分析：
1.  **数据层 vs 表现层**: Batch Editor 直接操作底层的 `SaveFile` 数据结构。虽然操作完成后它会调用 `ReloadSlots()` 来刷新界面显示，但这通常被视为一次“重绘” (Refresh) 而非用户的“交互式修改” (Interaction)。
2.  **事件屏蔽**: 为了性能考虑，PKHeX 在进行大规模批量操作时，可能会抑制单独的 Slot 事件，避免界面频繁闪烁或触发不必要的重绘逻辑。
3.  **LiveHeX 的保护机制**: 即使 Batch Editor 触发了某种事件，如果事件类型不是明确的 `ContentChange` (如用户的主动 `Set` 操作)，LiveHeX 会在第 3 步 `if (!type.IsContentChange()) return;` 处拦截，防止误操作或死循环。

### 补救措施
因此，在执行完 Batch Editor 后，虽然 PKHeX 的界面上显示宝可梦变了，但 Switch 内存里还是旧数据。
你需要：
*   **手动触发**: 点击 LiveHeX 面板上的 **"Write Current Box"** (写入当前盒子) 按钮。这会强制调用 `Remote.WriteBox(currentBox)`，将整个盒子的数据一次性同步到 Switch。
*   **拖动触发**: 也就是你发现的“土办法”，拖动一下会触发单次 `NotifySlotChanged`，从而写入那一只宝可梦。

## 3. 总结

*   **手动拖动** -> 触发 `SlotTouchType.Set` -> LiveHeX 捕获事件 -> **自动写入**。
*   **批量修改** -> 仅仅修改 `SaveFile` 数据 -> GUI 刷新显示 -> LiveHeX 认为这不是用户的一次“操作” -> **不写入**。

这是一个设计上的权衡，既为了性能，也为了防止在进行大规模数据处理时意外覆写游戏内存。
