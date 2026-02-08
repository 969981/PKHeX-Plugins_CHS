# ALM 扩展 Showdown 语法参考

Auto Legality Mod (ALM) 在标准 PKHeX Showdown 格式基础上扩展了多种语法。

## 重要说明

⚠️ **PKHeX.Core 的 `ShowdownSet` 类不支持 ALM 扩展语法！**

必须使用 ALM 的 `RegenTemplate` 包装器来正确解析这些扩展属性。

## 正确使用方式

### ❌ 错误方式（不支持 Alpha）

```csharp
// 这样 Alpha: Yes 会被忽略！
var showdown = new ShowdownSet(text);
var pk = sav.GetLegal(showdown);  // Alpha 不会生效
```

### ✅ 正确方式（支持 Alpha）

```csharp
// 使用 RegenTemplate 包装器
var showdown = new ShowdownSet(text);
var regenTemplate = new RegenTemplate(showdown);  // 这里会解析 Alpha: Yes
var almres = sav.GetLegalFromSet(regenTemplate);  // 正确应用 Alpha
var pk = almres.Created;
```

## ALM 扩展语法

### 1. Alpha（头目）属性

**语法：** `Alpha: Yes`

**适用游戏：** PLA, ZA

**示例：**
```
Garchomp
Alpha: Yes
```

**代码验证：**
```csharp
var regenTemplate = new RegenTemplate(new ShowdownSet(text));
Console.WriteLine(regenTemplate.Regen.Extra.Alpha);  // True
```

---

### 2. Shiny（闪光）类型

**语法：** 
- `Shiny: Yes` - 标准闪光
- `Shiny: Star` - 星星闪光
- `Shiny: Square` - 方块闪光

**示例：**
```
Pikachu
Shiny: Square
```

**注意：** `Shiny: Yes` 是标准 Showdown 语法，PKHeX.Core 直接支持。

---

### 3. Ball（精灵球）

**语法：** `Ball: <BallName>`

**示例：**
```
Mewtwo
Ball: Master Ball
```

---

### 4. Language（语言）

**语法：** `Language: <LanguageName>`

**可选值：** Japanese, English, French, Italian, German, Spanish, Korean, ChineseS, ChineseT

**示例：**
```
Ditto
Language: Japanese
```

---

### 5. Ability（特性）编号

**语法：** `Ability: <1|2|H>`

**示例：**
```
Garchomp
Ability: H
```

---

### 6. OT（训练家）信息

**语法：**
```
OT: <Name>
TID: <TrainerID>
SID: <SecretID>
OTGender: <Male|Female>
```

**示例：**
```
Pikachu
OT: Ash
TID: 12345
SID: 54321
OTGender: Male
```

---

### 7. 批处理命令

**语法：** `.<PropertyName>=<Value>`

**示例：**
```
Garchomp
.IsAlpha=true
.CurrentFriendship=255
.MetDate=20260208
```

**注意：** 批处理命令直接设置 PKM 属性，是最灵活的方式。

---

## 完整示例

### PLA 头目 Garchomp

```
Garchomp
Level: 100
Alpha: Yes
Shiny: Yes
Ball: Jet Ball
Language: ChineseS
- Earthquake
- Dragon Claw
- Swords Dance
- Outrage
```

### 使用批处理命令的替代方案

```
Garchomp
Level: 100
.IsAlpha=true
Shiny: Yes
Ball: Jet Ball
- Earthquake
- Dragon Claw
- Swords Dance
- Outrage
```

## 解析流程

```
输入文本
    ↓
ShowdownSet (PKHeX.Core)
    - 解析标准属性 (Species, Shiny, Nature, etc.)
    - 无法识别的行 → InvalidLines
    ↓
RegenTemplate (ALM)
    - 构造时读取 InvalidLines
    - 解析 ALM 扩展语法 (Alpha, Ball, Language, etc.)
    - 存储到 Regen.Extra
    ↓
GetLegalFromSet (ALM)
    - 使用 Regen.Extra 过滤遭遇
    - IsRequestedAlphaValid() 确保 Alpha 遭遇
    - 生成符合条件的宝可梦
```

## 测试代码

```csharp
[Fact]
public void TestAlphaGeneration()
{
    // 初始化
    TestUtil.InitializePKHeXEnvironment();
    APILegality.EnableDevMode = true;

    // 设置训练家
    var sav = BlankSaveFile.Get(GameVersion.PLA, "ALM");
    TrainerSettings.Register(sav);
    RecentTrainerCache.SetRecentTrainer(sav);

    // 解析文本
    const string text = "Garchomp\nLevel: 100\nAlpha: Yes";
    var showdown = new ShowdownSet(text);
    var regenTemplate = new RegenTemplate(showdown);

    // 验证解析
    Assert.True(regenTemplate.Regen.Extra.Alpha);

    // 生成宝可梦
    var almres = sav.GetLegalFromSet(regenTemplate);
    var pk = almres.Created;

    // 验证结果
    Assert.Equal(LegalizationResult.Regenerated, almres.Status);
    Assert.True(((PA8)pk).IsAlpha);
}
```

## 常见问题

### Q: Alpha: Yes 不生效？

**检查清单：**
1. ✅ 是否使用 `RegenTemplate` 而不是直接用 `ShowdownSet`？
2. ✅ 是否调用 `GetLegalFromSet` 而不是其他方法？
3. ✅ 目标游戏是否是 PLA 或 ZA？
4. ✅ 该宝可梦是否有头目遭遇数据？

### Q: 如果 Alpha: Yes 仍然不行怎么办？

使用批处理命令作为备选：
```
Garchomp
.IsAlpha=true
```

---
*文档版本: 1.0*
*更新日期: 2026-02-08*
