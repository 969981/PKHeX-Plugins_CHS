# 智能批量努力值/性格分配 (Smart EV/Nature Assignment) 技术深度解析

本文档详细介绍了 `CustomTools.cs` 中新增的“智能批量努力值/性格设置”功能的实现逻辑、技术细节以及如何通过单元测试验证其正确性。

## 1. 核心设计理念

该功能的设计目标是：**在保证合法性的前提下，一键为全箱子宝可梦分配最合理的对战配置。**

关键点包括：
- **自动定位 (Archetype Detection)**: 根据种族值自动判断宝可梦是“速攻手”、“坦克”还是“空间手”。
- **合法性优先 (Legality-First)**: 绝不破坏宝可梦的合法性。如果修改性格会导致不合法（如 PID 锁定的性格），则自动撤销修改。
- **现代化支持 (Gen 8+ Mints)**: 优先使用薄荷（StatNature）修改能力，保留宝可梦的原始性格（Flavor Nature）。

---

## 2. 宝可梦定位逻辑 (`GetArchetype`)

定位逻辑是整个功能的大脑。我们通过宝可梦的种族值将其分为以下几种“变体”（Archetypes）：

### 优先级顺序
代码按照以下顺序进行判断，确保特殊定位（如极端坦克）不会被误判为普通攻击手：

1.  **极端坦克 (Extreme Tanks)**:
    - 如果防御或特防 > 120 且显著高于另一项，优先判定为坦克（如 **钢铠鸦**、**幸福蛋**）。
2.  **戏法空间 (Trick Room)**:
    - 如果速度 < 60，判断攻击或特攻是否有显著优势。
3.  **双刀手 (Mixed Sweaper)**:
    - 攻击和特攻都很高（> 90）且差距极小（<= 10）。
4.  **普通速攻手 (Sweepers)**:
    - 优势攻击项 > 另一项且速度较快（>= 70）或攻击项极高（> 100）（如 **多龙巴鲁托**、**烈咬陆鲨**）。
5.  **平衡/均衡型 (Balanced)**:
    - 如果都不符合，则根据防御 bias 分配平衡努力值。

### 核心代码片段
```csharp
internal static Archetype GetArchetype(PKM pk)
{
    var pi = pk.PersonalInfo;
    // ... 获取 HP, Atk, Def, Spa, SpD, Spe ...

    // 1. 优先判定极端坦克
    if (def > 120 && def > spd + 15) return Archetype.PhysicalTank;
    if (spd > 120 && spd > def + 15) return Archetype.SpecialTank;

    // 2. 判定空间
    if (spe < 60) {
        if (atk > spa + 15) return Archetype.TrickRoomPhysical;
        if (spa > atk + 15) return Archetype.TrickRoomSpecial;
    }

    // 3. 判定精密双刀 (阈值设为 10 以防误判多龙等专门攻击手)
    if (atk > 90 && spa > 90 && Math.Abs(atk - spa) <= 10) return Archetype.MixedSweeper;

    // 4. 判定速攻手
    if (atk > spa + 15 && (spe >= 70 || atk > 100)) return Archetype.PhysicalSweeper;
    if (spa > atk + 15 && (spe >= 70 || spa > 100)) return Archetype.SpecialSweeper;

    // ... 其他逻辑 ...
}
```

---

## 3. 模板应用逻辑 (`ApplyArchetype`)

### 努力值分配 (EVs)
- **速攻手**: 252 攻击/特攻 + 252 速度 + 4 特防。
- **坦克**: 252 HP + 252 防御/特防 + 4 另一项防御。
- **空间手**: 如果是空间定位，会自动将**速度个体值 (IV) 设为 0**。

### 性格与薄荷 (Nature/StatNature)
我们采用了“尝试并撤销”的合法性保护策略：

1.  **备份**: 记录原始性格。
2.  **应用**: 
    - 如果是 Gen 8+，同时设置 `StatNature` 和 `Nature` 为目标性格（如爽朗/胆小）。
    - 如果是 Gen 7-，仅设置 `Nature`。
3.  **验证**: 调用 `LegalityAnalysis`。
4.  **撤销**: 
    - 如果不合法，**立即将 `Nature` 还原为备份的原始值**。
    - 在 Gen 8+ 中，即使性格被还原，`StatNature`（薄荷）通常依然可以保留，从而在不破坏合法性的前提下获得理想数值。

---

## 4. 自动化测试验证 (`SmartStatTests.cs`)

为了确保逻辑的稳健性，我们编写了 10 个关键单元测试：

- **典型案例验证**:
    - **多龙巴鲁托 (Dragapult)**: 验证其虽然特攻也高，但依然被正确判为“物理速攻手”而非“双刀”。
    - **钢铠鸦 (Skarmory)**: 验证即使速度不低，依然被正确判为“物理坦克”。
    - **幸福蛋 (Blissey)**: 验证其虽然速度慢，但因为特防极高，被判为“特防坦克”而非“空间特攻”。
- **合法性逻辑验证**:
    - **Gen 8+ 保护**: 验证皮卡丘在分配后，即使性格因为某种原因必须保留，薄荷（StatNature）也能成功应用。
    - **Gen 3 保护**: 验证在 PID 锁定的 3 代宝可梦上，不合法的性格更改会被强制撤销。

### 测试结果
```text
测试运行成功。
测试总数: 10
     通过数: 10
总时间: 0.7230 秒
```

---

## 总结
这次改变不仅增加了一个实用的批量工具，更在底层引入了一套完善的**种族值分析系统**和**合法性安全网**。它能像人类玩家一样思考宝可梦的最佳配置，同时又有着机器才有的精准和对合法性的严苛。
